using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities
{
    [Table("court_prices")]
    public class CourtPrice
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Required]
        [Column("court_id")]
        public int CourtId { get; set; }

        [Required]
        [Column("time_slot_id")]
        public int TimeSlotId { get; set; }

        [Column("day_of_week")]
        public int? DayOfWeek { get; set; }

        [Column("price", TypeName = "decimal(12,2)")]
        public decimal Price { get; set; }

        [Column("is_peak")]
        public bool? IsPeak { get; set; }

        [Column("peak_start_time")]
        public TimeSpan? PeakStartTime { get; set; }

        [Column("peak_end_time")]
        public TimeSpan? PeakEndTime { get; set; }

        [Column("effective_from", TypeName = "date")]
        public DateTime? EffectiveFrom { get; set; }

        [Column("effective_to", TypeName = "date")]
        public DateTime? EffectiveTo { get; set; }

        [MaxLength(30)]
        [Column("status")]
        public string Status { get; set; } = "ACTIVE";

        [Column("created_at")]
        public DateTime? CreatedAt { get; set; } = DateTime.Now;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; }

        [ForeignKey("CourtId")]
        public Court? Court { get; set; }

        [ForeignKey("TimeSlotId")]
        public TimeSlot? TimeSlot { get; set; }
    }
}
