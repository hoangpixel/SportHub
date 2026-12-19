using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities;

[Table("booking_participants")]
public sealed class BookingParticipant
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Column("booking_id")]
    public int BookingId { get; set; }
    public Booking Booking { get; set; } = null!;

    [Column("user_id")]
    public int? UserId { get; set; }
    public User? User { get; set; }

    [MaxLength(150)]
    [Column("guest_name")]
    public string? GuestName { get; set; }

    [MaxLength(20)]
    [Column("guest_phone")]
    public string? GuestPhone { get; set; }

    [Column("added_by_user_id")]
    public int? AddedByUserId { get; set; }
    public User? AddedByUser { get; set; }

    [Required]
    [MaxLength(30)]
    [Column("status")]
    public string Status { get; set; } = "JOINED";

    [Column("joined_at")]
    public DateTime JoinedAt { get; set; }

    [Column("left_at")]
    public DateTime? LeftAt { get; set; }

    public int? OpenPlayGroupLeaderId { get; set; }
    public int? RemovedByUserId { get; set; }
    public string? RemovalReason { get; set; }
}
