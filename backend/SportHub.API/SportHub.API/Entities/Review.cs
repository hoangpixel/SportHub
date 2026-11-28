using System.ComponentModel.DataAnnotations;

namespace SportHub.API.Entities
{
    public class Review
    {
        public int Id { get; set; }

        public int BookingId { get; set; }
        public Booking Booking { get; set; } = null!;

        public int CourtId { get; set; }
        // public Court Court { get; set; } = null!;

        public int UserId { get; set; }
        public User User { get; set; } = null!;

        public const int MaxCommentLength = 2000;
        [Range(1, 5)]
        public int Rating { get; set; }
        [MaxLength(MaxCommentLength)]
        public string? Comment { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAtUtc { get; set; }
        public bool IsHidden { get; set; }
        [MaxLength(500)]
        public string? ModerationReason { get; set; }
        public int? ModeratedByUserId { get; set; }
        public DateTime? ModeratedAtUtc { get; set; }
    }
}
