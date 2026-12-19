using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed class SupportNotificationWorker(IServiceScopeFactory scopes, IConfiguration config,
    ILogger<SupportNotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            // Explicit opt-in; deployment must apply/review migration BEFORE enabling the worker.
            if (config.GetValue<bool>("SupportNotifications:Enabled"))
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<SupportNotificationDispatcher>().TickAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch
                {
                    logger.LogWarning("Support notification worker failed; classification=STORAGE_OR_DISPATCH. No provider details logged.");
                }
            }
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}

public sealed class SupportNotificationDispatcher(AppDbContext db, SupportNotificationRecipients recipients,
    ISupportMailTransport mail, IHubContext<SupportHub> hub, SupportConnections connections, JwtHelper jwt,
    IConfiguration config)
{
    public const int MaximumAttempts = 5;
    public static TimeSpan Backoff(int attempts) => TimeSpan.FromSeconds(Math.Min(900, 10 * (1 << Math.Min(6, attempts))));
    public static string EmailStatus(SupportMailOutcome outcome) => outcome switch
    {
        SupportMailOutcome.Confirmed => "SENT",
        SupportMailOutcome.SafeToRetry => "PENDING",
        SupportMailOutcome.Failed => "FAILED",
        _ => "AMBIGUOUS"
    };

    public async Task TickAsync(CancellationToken token)
    {
        await ExpandAsync(token);
        await RecoverExpiredAsync(db, DateTime.UtcNow, token);
        var now = DateTime.UtcNow;
        var candidates = await db.Set<SupportNotificationDelivery>()
            .AsNoTracking()
            .Where(d => d.Status == "PENDING"
                && d.NextAttemptAt <= now)
            .OrderBy(d => d.Id)
            .Select(d => d.Id)
            .Take(20)
            .ToArrayAsync(token);
        foreach (var id in candidates)
        {
            await DispatchAsync(id, token);
        }
    }

    public static async Task RecoverExpiredAsync(AppDbContext db, DateTime now, CancellationToken token)
    {
        // LEASED has not crossed the external-call boundary and is safe to reacquire after a crash.
        await db.Set<SupportNotificationDelivery>()
            .Where(d => d.Status == "LEASED" && d.LeaseExpiresAt < now)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, "PENDING").SetProperty(d => d.NextAttemptAt, now), token);
        // A crashed SMTP invocation might have been accepted. Expired SENDING is NEVER retried for email.
        await db.Set<SupportNotificationDelivery>()
            .Where(d => d.Status == "SENDING"
                && d.Channel == "EMAIL"
                && d.LeaseExpiresAt < now)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, "AMBIGUOUS").SetProperty(d => d.LastError, "LEASE_EXPIRED_UNCERTAIN"), token);
        await db.Set<SupportNotificationDelivery>()
            .Where(d => d.Channel == "REALTIME" &&
            (d.Status == "SENDING" || d.Status == "AWAITING_ACK") && d.LeaseExpiresAt < now)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, "PENDING").SetProperty(d => d.NextAttemptAt, now), token);
    }

    private async Task ExpandAsync(CancellationToken token)
    {
        // Row lock serializes expansion across workers. No network/SMTP calls inside this transaction.
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, token);
        var rows = await db.Set<SupportNotificationOutbox>()
            .FromSqlRaw(
            "SELECT * FROM `SupportNotificationOutbox` WHERE `State`='PENDING' ORDER BY `Id` LIMIT 1 FOR UPDATE SKIP LOCKED")
            .ToListAsync(token);
        if (rows.SingleOrDefault() is { } item)
        {
            foreach (var recipient in await recipients.ResolveAsync(item.MessageId, token))
            {
                foreach (var channel in new[] { "REALTIME", "EMAIL" })
                {
                    var enabled = config.GetValue<bool>(channel == "EMAIL" ? "SupportEmail:Enabled" : "SupportRealtime:Enabled");
                    db.Add(new SupportNotificationDelivery
                    {
                        OutboxId = item.Id,
                        MessageId = item.MessageId,
                        RecipientUserId = recipient,
                        Channel = channel,
                        Status = enabled ? "PENDING" : "SUPPRESSED",
                        LastError = enabled ? null : "FEATURE_DISABLED",
                        NextAttemptAt = DateTime.UtcNow
                    });
                }
            }
            item.State = "EXPANDED";
            await db.SaveChangesAsync(token);
        }
        await transaction.CommitAsync(token);
        db.ChangeTracker.Clear();
    }

    private async Task DispatchAsync(long id, CancellationToken token)
    {
        var owner = Guid.NewGuid().ToString("N");
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(2);
        var deliveries = db.Set<SupportNotificationDelivery>();
        if (await AcquireLeaseAsync(db, id, owner, now, token) != 1)
        {
            return;
        }
        var row = await deliveries
            .AsNoTracking()
            .Include(d => d.Outbox)
            .SingleAsync(d => d.Id == id, token);
        string status, error = "";
        if (row.Attempts > MaximumAttempts)
        {
            status = "FAILED";
            error = "ATTEMPTS_EXHAUSTED";
        }
        else if (!await recipients.EligibleAsync(row.MessageId, row.RecipientUserId, token))
        {
            status = "SUPPRESSED";
            error = "ACCESS_REVOKED";
        }
        else if (!config.GetValue<bool>(row.Channel == "EMAIL" ? "SupportEmail:Enabled" : "SupportRealtime:Enabled"))
        {
            status = "SUPPRESSED";
            error = "FEATURE_DISABLED";
        }
        else if (row.Channel == "EMAIL")
        {
            var address = await db.Users
                .AsNoTracking()
                .Where(u => u.Id == row.RecipientUserId)
                .Select(u => u.Email)
                .SingleAsync(token);
            // Eligibility is deliberately rechecked after address resolution, immediately before SMTP invocation.
            status = await SupportMailAttempt.RunAsync(
                () => recipients.EligibleAsync(row.MessageId, row.RecipientUserId, token),
                async () => await MarkSendingAsync(db, id, owner, token)
                    ? await mail.SendAsync(address, row.Outbox.ConversationId, token) : SupportMailOutcome.SafeToRetry);
            error = status == "SENT" ? "" : "SMTP_" + status;
        }
        else
        {
            var sent = false;
            var admitted = false;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                foreach (var connection in connections.ForUser(row.RecipientUserId))
                {
                    if (!await SupportHub.CurrentAsync(connection, db, jwt, token))
                    {
                        connections.Remove(connection.Id);
                        continue;
                    }
                    if (!await recipients.EligibleAsync(row.MessageId, row.RecipientUserId, token))
                    {
                        break;
                    }
                    if (!admitted)
                    {
                        if (!await MarkSendingAsync(db, id, owner, token))
                        {
                            break;
                        }
                        admitted = true;
                    }
                    await hub.Clients.Client(connection.Id).SendAsync("SupportMessageCreated", new
                    {
                        eventId = row.Outbox.EventId,
                        conversationId = row.Outbox.ConversationId,
                        messageId = row.MessageId,
                        timestamp = DateTime.SpecifyKind(row.Outbox.CreatedAt, DateTimeKind.Utc)
                    }, timeout.Token);
                    sent = true;
                }
                status = sent ? "AWAITING_ACK" : "PENDING";
                error = sent ? "" : "NO_ACTIVE_CONNECTION";
            }
            catch
            {
                status = "PENDING";
                error = "REALTIME_UNCONFIRMED";
            }
        }
        if (status == "PENDING" && row.Attempts >= MaximumAttempts)
        {
            status = "FAILED";
        }
        var next = DateTime.UtcNow.Add(Backoff(row.Attempts));
        // An authenticated ACK may already have moved REALTIME to SENT. Never overwrite it.
        await deliveries
            .Where(d => d.Id == id
                && (d.Status == "LEASED"
                    || d.Status == "SENDING")
                && d.LeaseOwner == owner)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, status).SetProperty(d => d.LastError, error)
                .SetProperty(d => d.NextAttemptAt, next).SetProperty(d => d.LeaseOwner, (string?)null)
                .SetProperty(d => d.LeaseExpiresAt, status == "AWAITING_ACK" ? expires : (DateTime?)null), token);
    }

    public static Task<int> AcquireLeaseAsync(
        AppDbContext db,
        long id,
        string owner,
        DateTime now,
        CancellationToken token) =>
        db.Set<SupportNotificationDelivery>()
            .Where(d => d.Id == id && d.Status == "PENDING" && d.NextAttemptAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, "LEASED").SetProperty(d => d.LeaseOwner, owner)
                .SetProperty(d => d.LeaseExpiresAt, now.AddMinutes(2)).SetProperty(d => d.Attempts, d => d.Attempts + 1), token);

    public static async Task<bool> MarkSendingAsync(
        AppDbContext db,
        long id,
        string owner,
        CancellationToken token)
    {
        var now = DateTime.UtcNow;
        return await db.Set<SupportNotificationDelivery>()
            .Where(d => d.Id == id && d.Status == "LEASED" &&
            d.LeaseOwner == owner && d.LeaseExpiresAt > now)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, "SENDING"), token) == 1;
    }
}
