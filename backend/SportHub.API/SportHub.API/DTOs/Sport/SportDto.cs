namespace SportHub.API.DTOs.Sport
{
    public class SportDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int DefaultMatchDurationMinutes { get; set; }
        public string? IconUrl { get; set; }
        public string Status { get; set; } = string.Empty;
    }
}
