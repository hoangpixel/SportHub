using SportHub.API.Entities;

namespace SportHub.API.Services;

internal static class CourtScheduleDefaults
{
    public const string MissingVenueHours = "Vui lòng cấu hình giờ hoạt động của cơ sở: giờ mở cửa phải trước giờ đóng cửa.";

    public static bool ValidHours(TimeSpan? open, TimeSpan? close) =>
        open >= TimeSpan.Zero && open < close && close <= TimeSpan.FromDays(1);

    public static IEnumerable<CourtSchedule> FromVenue(Court court, Venue venue) =>
        Enumerable.Range(1, 7).Select(day => new CourtSchedule
        {
            Court = court,
            DayOfWeek = day,
            OpenTime = venue.OpenTime!.Value,
            CloseTime = venue.CloseTime!.Value
        });

    public static bool Covers(CourtReservation reservation, TimeSpan open, TimeSpan close) =>
        reservation.Start >= reservation.Start.Date + open && reservation.End - reservation.Start.Date <= close;
}
