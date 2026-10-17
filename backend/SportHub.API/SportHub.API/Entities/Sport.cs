using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities
{
    [Table("sports")]
    public class Sport
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Required, MaxLength(100)]
        [Column("name")]
        public string Name { get; set; } = string.Empty;

        [Column("description")]
        public string? Description { get; set; }

        [MaxLength(500)]
        [Column("icon_url")]
        public string? IconUrl { get; set; }

        [MaxLength(30)]
        [Column("status")]
        public string Status { get; set; } = "ACTIVE";

        [Column("default_match_duration_minutes")]
        public int? DefaultMatchDurationMinutes { get; set; }

        [Column("created_at")]
        public DateTime? CreatedAt { get; set; }

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; }

        public ICollection<Court> Courts { get; set; } = new List<Court>();
    }
}
