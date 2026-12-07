namespace SportHub.API.Services;

public sealed class VenueClock(TimeProvider? timeProvider = null)
{
    public static readonly TimeZoneInfo TimeZone = ResolveTimeZone();
    public static readonly TimeSpan Offset = TimeSpan.FromHours(7);
    public static VenueClock System { get; } = new(TimeProvider.System);

    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;

    public DateTime UtcNow => DateTime.SpecifyKind(clock.GetUtcNow().UtcDateTime, DateTimeKind.Utc);
    public DateTime LocalNow => ToVenueLocal(UtcNow);

    public static DateTime ToVenueLocal(DateTime utc)
    {
        var utcNormalized = utc.Kind == DateTimeKind.Utc
            ? utc
            : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utcNormalized, TimeZone);
        return DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
    }

    public static DateTime ToUtc(DateTime localUnspecified)
    {
        var unspecified = DateTime.SpecifyKind(localUnspecified, DateTimeKind.Unspecified);
        var utc = TimeZoneInfo.ConvertTimeToUtc(unspecified, TimeZone);
        return DateTime.SpecifyKind(utc, DateTimeKind.Utc);
    }

    public static DateTime RequireUnspecifiedLocal(DateTime value, string fieldName)
    {
        if (value.Kind != DateTimeKind.Unspecified)
        {
            throw new BookingRequestException(
                400,
                $"{fieldName} phải là giờ địa phương (UTC+7) không kèm múi giờ/Z.",
                code: "INVALID_LOCAL_DATETIME");
        }
        return value;
    }

    private static TimeZoneInfo ResolveTimeZone()
    {
        foreach (var id in new[] { "Asia/Ho_Chi_Minh", "SE Asia Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone(
            "Asia/Ho_Chi_Minh",
            TimeSpan.FromHours(7),
            "Indochina Time",
            "Indochina Time");
    }
}
