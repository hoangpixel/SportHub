namespace SportHub.API.Helpers;

internal static class FacilityImage
{
    internal static string Resolve(string? imageUrl) => imageUrl?.Trim() switch
    {
        null or "" or "/images/venue-badminton.png" or "/images/venue-tennis.png"
            or "/images/venue-basketball.png" or "/images/venue-pickleball.png"
            or "/images/venue-football.png" => "/images/court_default.jpg",
        var customImage => customImage
    };
}
