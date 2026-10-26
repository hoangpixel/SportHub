namespace SportHub.API.Entities
{
    public class Sport
    {
        public int Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public string? IconUrl { get; set; }

        public int DefaultMatchDurationMinutes { get; set; } = 60;

        public string Status { get; set; } = "ACTIVE";

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public DateTime? UpdatedAt { get; set; }

        // Sport N - 1 UserSportRank
        public ICollection<UserSportRank> SportRanks { get; set; }
            = new List<UserSportRank>();
    }
}