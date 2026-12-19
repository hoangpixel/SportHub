using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities;

[Table("notification_outbox")]
public sealed class NotificationOutbox
{
    [Key]
    public int Id { get; set; }

    [Required]
    [MaxLength(50)]
    public string Type { get; set; } = string.Empty;

    public int BookingId { get; set; }
    public Booking Booking { get; set; } = null!;

    public int RecipientUserId { get; set; }
    public User RecipientUser { get; set; } = null!;

    [Required]
    [MaxLength(255)]
    public string RecipientEmail { get; set; } = string.Empty;

    [Required]
    public string PayloadJson { get; set; } = "{}";

    [Required]
    [MaxLength(20)]
    public string Status { get; set; } = "PENDING";

    public int Attempts { get; set; }
    public DateTime NextAttemptAtUtc { get; set; }
    public DateTime? LeaseExpiresAtUtc { get; set; }

    [MaxLength(500)]
    public string? LastError { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
