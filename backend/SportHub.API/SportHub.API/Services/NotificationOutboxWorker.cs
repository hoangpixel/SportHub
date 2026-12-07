using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;

namespace SportHub.API.Services;

public sealed class NotificationOutboxDispatcher(
    AppDbContext db,
    INotificationMailTransport mail,
    TimeProvider clock,
    ILogger<NotificationOutboxDispatcher> logger)
{
    public const int MaximumAttempts = 5;
    public static TimeSpan Backoff(int attempts) => TimeSpan.FromSeconds(Math.Min(900, 10 * (1 << Math.Min(6, attempts))));

    public async Task<int> TickAsync(CancellationToken token = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        await RecoverExpiredLeasesAsync(now, token);

        var candidateIds = await db.NotificationOutboxes.AsNoTracking()
            .Where(item => item.Status == "PENDING" && item.NextAttemptAtUtc <= now)
            .OrderBy(item => item.Id)
            .Select(item => item.Id)
            .Take(20)
            .ToListAsync(token);

        var processed = 0;
        foreach (var id in candidateIds)
        {
            token.ThrowIfCancellationRequested();
            if (await DispatchOneAsync(id, token))
            {
                processed++;
            }
        }

        return processed;
    }

    private async Task RecoverExpiredLeasesAsync(DateTime now, CancellationToken token)
    {
        var expired = await db.NotificationOutboxes
            .Where(item => item.Status == "LEASED" && item.LeaseExpiresAtUtc != null && item.LeaseExpiresAtUtc < now)
            .ToListAsync(token);
        if (expired.Count == 0)
        {
            return;
        }
        foreach (var item in expired)
        {
            item.Status = "AMBIGUOUS";
            item.LeaseExpiresAtUtc = null;
            item.LastError = "LEASE_EXPIRED_UNCERTAIN";
        }

        await db.SaveChangesAsync(token);
    }

    private async Task<bool> DispatchOneAsync(int id, CancellationToken token)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var item = await db.NotificationOutboxes.SingleOrDefaultAsync(x => x.Id == id, token);
        if (item == null || item.Status != "PENDING" || item.NextAttemptAtUtc > now)
        {
            return false;
        }
        if (string.IsNullOrWhiteSpace(item.RecipientEmail))
        {
            throw new InvalidOperationException($"NotificationOutbox {item.Id} for user {item.RecipientUserId} has null or empty RecipientEmail.");
        }
        item.Status = "LEASED";
        item.LeaseExpiresAtUtc = now.AddSeconds(60);
        await db.SaveChangesAsync(token);

        var (subject, htmlBody) = BookingEmailTemplates.Render(item.Type, item.PayloadJson);
        SupportMailOutcome outcome;
        try
        {
            outcome = await mail.SendAsync(item.RecipientEmail, subject, htmlBody, token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "NotificationOutbox {Id} threw during SMTP send; marking AMBIGUOUS", item.Id);
            outcome = SupportMailOutcome.Ambiguous;
        }

        var completedAt = clock.GetUtcNow().UtcDateTime;
        item.LeaseExpiresAtUtc = null;
        item.Attempts++;

        switch (outcome)
        {
            case SupportMailOutcome.Confirmed:
                item.Status = "SENT";
                item.LastError = null;
                break;
            case SupportMailOutcome.SafeToRetry:
                if (item.Attempts >= MaximumAttempts)
                {
                    item.Status = "FAILED";
                    item.LastError = "MAX_ATTEMPTS_EXCEEDED";
                }
                else
                {
                    item.Status = "PENDING";
                    item.NextAttemptAtUtc = completedAt.Add(Backoff(item.Attempts));
                    item.LastError = "TRANSIENT_RETRY";
                }
                break;
            case SupportMailOutcome.Failed:
                item.Status = "FAILED";
                item.LastError = "MAIL_MESSAGE_INVALID";
                break;
            default:
                item.Status = "AMBIGUOUS";
                item.LastError = "SMTP_OUTCOME_AMBIGUOUS";
                break;
        }

        await db.SaveChangesAsync(token);
        return true;
    }
}

public sealed class NotificationOutboxWorker(
    IServiceScopeFactory scopes,
    IConfiguration config,
    ILogger<NotificationOutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var enabled = config.GetValue<bool?>("BookingNotifications:Enabled") ?? true;
            if (enabled)
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<NotificationOutboxDispatcher>().TickAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "NotificationOutboxWorker tick failed");
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
