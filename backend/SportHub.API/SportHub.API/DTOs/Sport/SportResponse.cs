using System.Text.Json.Serialization;

namespace SportHub.API.DTOs.Sport
{
    public class SportResponse
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public int DefaultMatchDurationMinutes { get; set; } = 60;

        public string? IconUrl { get; set; }

        public string Status { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; }

        public DateTime? UpdatedAt { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SportRankInitializationResponse? RankInitialization { get; set; }
    }

    public sealed record SportRankInitializationResponse(int Created, int AlreadyPresent, bool Deferred);
}
