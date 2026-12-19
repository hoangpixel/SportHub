using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed class OpenPlayCutoffService(
    AppDbContext context,
    TimeProvider clock,
    IConfiguration config,
    ILogger<OpenPlayCutoffService> logger)
{
    public int RefundDays => Math.Clamp(config.GetValue<int?>("Refund:DaysToRefund") ?? 3, 1, 60);

    public async Task<int> ProcessDueSessionsAsync(CancellationToken token = default)
    {
        var utcNow = clock.GetUtcNow().UtcDateTime;
        var localNow = VenueClock.ToVenueLocal(utcNow);

        var dueIds = await context.Bookings.AsNoTracking()
            .Where(b => b.BookingType == "OPEN_PLAY"
                && b.Status == BookingStatus.Confirmed
                && b.JoinDeadline != null
                && b.JoinDeadline <= localNow
                && b.OpenPlayAutoCancelProcessedAt == null)
            .OrderBy(b => b.JoinDeadline)
            .Select(b => b.Id)
            .Take(50)
            .ToListAsync(token);

        var processed = 0;
        foreach (var bookingId in dueIds)
        {
            token.ThrowIfCancellationRequested();
            if (await ProcessOneAsync(bookingId, token))
            {
                processed++;
            }
        }

        return processed;
    }

    public async Task<bool> ProcessOneAsync(int bookingId, CancellationToken token = default)
    {
        var utcNow = clock.GetUtcNow().UtcDateTime;
        var localNow = VenueClock.ToVenueLocal(utcNow);

        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await context.Bookings
            .Include(b => b.Payments)
            .SingleOrDefaultAsync(b => b.Id == bookingId, token);

        if (booking == null
            || booking.BookingType != "OPEN_PLAY"
            || booking.Status != BookingStatus.Confirmed
            || booking.OpenPlayAutoCancelProcessedAt != null
            || !booking.JoinDeadline.HasValue
            || booking.JoinDeadline.Value > localNow)
        {
            return false;
        }

        var joinedCount = await context.BookingParticipants.CountAsync(
            p => p.BookingId == booking.Id && p.Status == "JOINED", token)
            + (booking.OpenPlayExistingGroupSize ?? 1) - 1;
        var minPlayers = booking.MinPlayers ?? 2;

        if (joinedCount < minPlayers)
        {
            var reasonText = $"Tự động hủy do không đủ số người tối thiểu ({joinedCount}/{minPlayers}) tại thời điểm chốt danh sách.";
            booking.Status = BookingStatus.Cancelled;
            booking.CancellationReason = "OPEN_PLAY_MIN_NOT_MET";
            booking.CancelReasonText = reasonText;
            booking.CancelledByRole = "SYSTEM";
            booking.CancelledAtUtc = utcNow;
            booking.OpenPlayAutoCancelProcessedAt = utcNow;

            await PendingBookingService.InvalidateAttemptsAsync(context, booking.Id, "OPEN_PLAY_MIN_NOT_MET");
            await PendingBookingService.ReleaseVoucherReservationAsync(context, booking.Id);

            var successPayments = booking.Payments
                .Where(p => p.Status == PaymentStatus.Success)
                .ToList();
            if (successPayments.Count > 0)
            {
                var paidAmount = successPayments.Sum(p => p.Amount);
                booking.RefundStatus = "REFUND_PENDING";
                booking.RefundAmount = paidAmount;
                booking.RefundDueAtUtc = utcNow.AddDays(RefundDays);
                foreach (var p in successPayments)
                {
                    p.ReconciliationReason ??= "OPEN_PLAY_MIN_NOT_MET_REFUND_REQUIRED";
                }
            }
            else
            {
                booking.RefundStatus = "NOT_REQUIRED";
            }

            // Q4: throws InvalidOperationException if any registered participant/host (UserId != null) has null/empty Email.
            await BookingNotificationEnqueuer.EnqueueOpenPlayCancellationAsync(
                context,
                booking,
                BookingNotificationTypes.OpenPlayAutoCancelledMinNotMet,
                reasonText,
                joinedCount,
                minPlayers,
                RefundDays,
                utcNow,
                token);

            context.BookingAuditLogs.Add(new BookingAuditLog
            {
                BookingId = booking.Id,
                Action = "OPEN_PLAY_AUTO_CANCEL",
                ActorUserId = null,
                ActorRole = "SYSTEM",
                ReasonText = reasonText,
                BeforeJson = JsonSerializer.Serialize(new
                {
                    status = "Confirmed",
                    joinedCount,
                    minPlayers
                }),
                AfterJson = JsonSerializer.Serialize(new
                {
                    status = "Cancelled",
                    booking.RefundStatus,
                    booking.RefundAmount
                }),
                CreatedAtUtc = utcNow
            });

            logger.LogInformation(
                "Auto-cancelled Open Play booking {BookingId} ({Joined}/{Min})",
                booking.Id,
                joinedCount,
                minPlayers);
        }
        else
        {
            booking.OpenPlayAutoCancelProcessedAt = utcNow;
            logger.LogInformation(
                "Finalized Open Play booking {BookingId} at cutoff ({Joined}/{Min})",
                booking.Id,
                joinedCount,
                minPlayers);
        }

        await context.SaveChangesAsync(token);
        await scope.CommitAsync();
        return true;
    }
}

public sealed class OpenPlayCutoffWorker(
    IServiceScopeFactory scopes,
    IConfiguration config,
    ILogger<OpenPlayCutoffWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalSeconds = Math.Clamp(config.GetValue<int?>("OpenPlayCutoff:IntervalSeconds") ?? 30, 5, 3600);
        while (!stoppingToken.IsCancellationRequested)
        {
            var enabled = config.GetValue<bool?>("OpenPlayCutoff:Enabled") ?? true;
            if (enabled)
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<OpenPlayCutoffService>().ProcessDueSessionsAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "OpenPlayCutoffWorker tick failed");
                }
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
