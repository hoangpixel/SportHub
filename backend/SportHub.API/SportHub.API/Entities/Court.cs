using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities
{
    [Table("courts")]
    public class Court
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Required]
        [Column("venue_id")]
        public int VenueId { get; set; }

        [Required]
        [Column("sport_id")]
        public int SportId { get; set; }

        [Required]
        [MaxLength(150)]
        [Column("name")]
        public string Name { get; set; } = string.Empty;

        [Column("description")]
        public string? Description { get; set; }

        [MaxLength(500)]
        [Column("image_url")]
        public string? ImageUrl { get; set; }

        [MaxLength(100)]
        [Column("court_type")]
        public string? CourtType { get; set; }

        [Column("capacity")]
        public int? Capacity { get; set; }

        [MaxLength(30)]
        [Column("status")]
        public string Status { get; set; } = "AVAILABLE";
        public bool OpenPlayEnabled { get; set; } = true;
        public int OpenPlayMaxCapacity { get; set; } = 100;
        public int OpenPlayCloseBeforeMinutes { get; set; }
        public bool RecurringEnabled { get; set; }
        public int RecurringDiscountOne { get; set; } = 5;
        public int RecurringDiscountTwo { get; set; } = 10;
        public int RecurringDiscountThree { get; set; } = 15;
        public int RecurringMinSessions { get; set; } = 4;

        [Column("created_at")]
        public DateTime? CreatedAt { get; set; } = DateTime.Now;

        [Column("updated_at")]
        public DateTime? UpdatedAt { get; set; }

        [ForeignKey("VenueId")]
        public Venue? Venue { get; set; }

        [ForeignKey("SportId")]
        public Sport? Sport { get; set; }

        public ICollection<CourtSchedule> CourtSchedules { get; set; } = new List<CourtSchedule>();
        public ICollection<CourtPrice> CourtPrices { get; set; } = new List<CourtPrice>();
    }
}
