using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed record BookingHoldOptions
{
    public int Minutes { get; }
    public int SweepSeconds { get; }
    public BookingHoldOptions(int minutes = 15, int sweepSeconds = 30)
    {
        if (minutes is < 1 or > 120 || sweepSeconds is < 1 or > 3600)
        {
            throw new ArgumentOutOfRangeException(nameof(minutes));
        }
        Minutes = minutes;
        SweepSeconds = sweepSeconds;
    }
}

public sealed class PendingBookingPolicy(TimeProvider clock, BookingHoldOptions options)
{
    public static PendingBookingPolicy Default { get; } = new(TimeProvider.System, new());
    public DateTime UtcNow => clock.GetUtcNow().UtcDateTime;
    public DateTime Deadline(DateTime created, DateTime firstLocalStart) => new[]
    {
        created.AddMinutes(options.Minutes),
        VenueClock.ToUtc(firstLocalStart)
    }.Min();
    public bool IsExpired(Booking booking) => booking.HoldExpiresAtUtc.HasValue && booking.HoldExpiresAtUtc <= UtcNow;
    public string Status(
        Booking booking,
        bool success = false) =>
        !success
        && (booking.CancellationReason == "HOLD_EXPIRED"
        || booking.Status == BookingStatus.Pending
            && IsExpired(booking)) ? "EXPIRED" : booking.Status.ToString().ToUpperInvariant();
    public void RequireLive(Booking booking)
    {
        if (booking.Status != BookingStatus.Pending || !booking.HoldExpiresAtUtc.HasValue || IsExpired(booking))
        {
            throw new BookingRequestException(409, "Don khong con PENDING con han giu cho. Hay tai lai va chon slot moi.");
        }
    }
}
