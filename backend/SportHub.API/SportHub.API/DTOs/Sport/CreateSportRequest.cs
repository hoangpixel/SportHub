using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.Sport
{
    public class CreateSportRequest
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        public int DefaultMatchDurationMinutes { get; set; } = 60;

        [MaxLength(500)]
        public string? IconUrl { get; set; }
    }
}