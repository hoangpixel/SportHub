using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.Sport
{
    public class UpdateSportRequest
    {
        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = string.Empty;

        public string? Description { get; set; }

        [MaxLength(500)]
        public string? IconUrl { get; set; }

        [Required]
        [MaxLength(30)]
        public string Status { get; set; } = string.Empty;
    }
}