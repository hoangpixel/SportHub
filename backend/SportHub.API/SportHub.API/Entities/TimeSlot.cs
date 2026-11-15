using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities
{
    [Table("time_slots")]
    public class TimeSlot
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Required]
        [Column("start_time")]
        public TimeSpan StartTime { get; set; }

        [Required]
        [Column("end_time")]
        public TimeSpan EndTime { get; set; }

        [MaxLength(30)]
        [Column("status")]
        public string Status { get; set; } = "ACTIVE";

        public ICollection<CourtPrice> CourtPrices { get; set; } = new List<CourtPrice>();
    }
}
