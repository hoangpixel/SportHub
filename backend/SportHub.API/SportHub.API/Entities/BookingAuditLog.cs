using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities;

[Table("booking_audit_logs")]
public sealed class BookingAuditLog
{
    [Key]
    public int Id { get; set; }

    public int BookingId { get; set; }
    public Booking Booking { get; set; } = null!;

    [Required]
    [MaxLength(50)]
    public string Action { get; set; } = string.Empty;

    public int? ActorUserId { get; set; }
    public User? ActorUser { get; set; }

    [MaxLength(30)]
    public string? ActorRole { get; set; }

    [MaxLength(500)]
    public string? ReasonText { get; set; }

    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}
