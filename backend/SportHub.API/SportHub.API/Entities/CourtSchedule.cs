using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities
{
    [Table("court_schedules")]
    public class CourtSchedule
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Required]
        [Column("court_id")]
        public int CourtId { get; set; }

        [Required]
        [Column("day_of_week")]
        public int DayOfWeek { get; set; } // 0: Sunday -> 6: Saturday

        [Required]
        [Column("open_time")]
        public TimeSpan OpenTime { get; set; }

        [Required]
        [Column("close_time")]
        public TimeSpan CloseTime { get; set; }

        [Column("is_active")]
        public bool? IsActive { get; set; } = true;

        [Column("created_at")]
        public DateTime? CreatedAt { get; set; } = DateTime.Now;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; }

        [ForeignKey("CourtId")]
        public Court? Court { get; set; }
    }
}
