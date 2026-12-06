using System.ComponentModel.DataAnnotations;

namespace SportHub.API.Entities;

public sealed class RecurringBookingRequest
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int CourtId { get; set; }
    public Court Court { get; set; } = null!;
    public int? BookingGroupId { get; set; }
    public BookingGroup? BookingGroup { get; set; }
    [MaxLength(20)] public string Status { get; set; } = "REQUESTED";
    public int OfferVersion { get; set; }
    [MaxLength(60)] public string Contact { get; set; } = "";
    [MaxLength(1000)] public string? CustomerNote { get; set; }
    [MaxLength(1000)] public string? OfferNote { get; set; }
    [MaxLength(1000)] public string? RejectionReason { get; set; }
    public string RequestedSelection { get; set; } = "{}";
    public string RequestedQuote { get; set; } = "{}";
    public string? OfferedSelection { get; set; }
    public string? OfferedQuote { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
}
