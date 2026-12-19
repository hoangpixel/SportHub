using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;

namespace SportHub.API.Services;

public static class BookingNotificationTypes
{
    public const string OpenPlayAutoCancelledMinNotMet = "OPEN_PLAY_AUTO_CANCELLED_MIN_NOT_MET";
    public const string OpenPlayAdminCancelled = "OPEN_PLAY_ADMIN_CANCELLED";
    public const string BookingAdminCancelled = "BOOKING_ADMIN_CANCELLED";
}

public static class BookingNotificationEnqueuer
{
    public static async Task<int> EnqueueOpenPlayCancellationAsync(
        AppDbContext context,
        Booking booking,
        string notificationType,
        string reason,
        int currentPlayers,
        int minPlayers,
        int refundDays,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var participantUserIds = await context.BookingParticipants.AsNoTracking()
            .Where(p => p.BookingId == booking.Id && p.Status == "JOINED" && p.UserId.HasValue)
            .Select(p => p.UserId!.Value)
            .ToListAsync(cancellationToken);

        var recipientIds = new HashSet<int>(participantUserIds);
        if (booking.UserId.HasValue)
        {
            recipientIds.Add(booking.UserId.Value);
        }
        if (recipientIds.Count == 0)
        {
            return 0;
        }
        var users = await context.Users.AsNoTracking()
            .Where(u => recipientIds.Contains(u.Id))
            .Select(u => new
            {
                u.Id,
                u.Email,
                u.Username,
                FullName = u.Profile != null ? u.Profile.FullName : null
            })
            .ToListAsync(cancellationToken);

        var usersById = users.ToDictionary(u => u.Id);
        foreach (var recipientId in recipientIds)
        {
            if (!usersById.TryGetValue(recipientId, out var user) || string.IsNullOrWhiteSpace(user.Email))
            {
                throw new InvalidOperationException(
                    $"Registered user {recipientId} on booking {booking.Id} is missing a valid Email address for notification '{notificationType}'.");
            }
        }

        var existingRecipientIds = (await context.NotificationOutboxes
            .AsNoTracking()
            .Where(o => o.Type == notificationType
                && o.BookingId == booking.Id
                && recipientIds.Contains(o.RecipientUserId))
            .Select(o => o.RecipientUserId)
            .ToListAsync(cancellationToken))
            .ToHashSet();

        var firstSlot = await (from detail in context.BookingDetails.AsNoTracking()
                               join court in context.Courts.AsNoTracking() on detail.CourtId equals court.Id
                               join venue in context.Venues.AsNoTracking() on court.VenueId equals venue.Id
                               join slot in context.TimeSlots.AsNoTracking() on detail.TimeSlotId equals slot.Id
                               where detail.BookingId == booking.Id
                               orderby detail.Date, slot.StartTime
                               select new
                               {
                                   VenueName = venue.Name,
                                   CourtName = court.Name,
                                   detail.Date,
                                   slot.StartTime
                               }).FirstOrDefaultAsync(cancellationToken);

        var enqueued = 0;
        foreach (var recipientId in recipientIds.Order())
        {
            if (existingRecipientIds.Contains(recipientId))
            {
                continue;
            }
            var user = usersById[recipientId];
            var isHost = booking.UserId.HasValue && booking.UserId.Value == recipientId;
            var payload = JsonSerializer.Serialize(new
            {
                bookingId = booking.Id,
                bookingCode = booking.BookingCode,
                title = booking.OpenPlayTitle ?? "Buổi Open Play",
                venueName = firstSlot?.VenueName,
                courtName = firstSlot?.CourtName,
                playDate = firstSlot?.Date.ToString("yyyy-MM-dd") ?? booking.BookingDate.ToString("yyyy-MM-dd"),
                startTime = firstSlot?.StartTime.ToString(@"hh\:mm"),
                reason,
                currentPlayers,
                minPlayers,
                isHost,
                refundAmount = isHost ? booking.RefundAmount : null,
                refundDays,
                recipientName = string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName.Trim()
            });

            context.NotificationOutboxes.Add(new NotificationOutbox
            {
                Type = notificationType,
                BookingId = booking.Id,
                RecipientUserId = recipientId,
                RecipientEmail = user.Email.Trim(),
                PayloadJson = payload,
                Status = "PENDING",
                Attempts = 0,
                NextAttemptAtUtc = utcNow,
                CreatedAtUtc = utcNow
            });
            enqueued++;
        }

        return enqueued;
    }
}
