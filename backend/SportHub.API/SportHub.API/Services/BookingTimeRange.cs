namespace SportHub.API.Services;

public sealed record BookingTimeRange(DateTime Start, DateTime End)
{
    public static BookingTimeRange? From(DateTime date, TimeSpan start, TimeSpan end)
    {
        if (date.TimeOfDay != TimeSpan.Zero
            || date.Year >= 9999
            || start < TimeSpan.Zero
            || start >= TimeSpan.FromDays(1)
            || end < TimeSpan.Zero
            || end > TimeSpan.FromDays(1)
            || end == start)
        {
            return null;
        }
        return new(date + start, date + end + (end < start ? TimeSpan.FromDays(1) : TimeSpan.Zero));
    }
}

