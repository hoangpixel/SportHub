using System.ComponentModel.DataAnnotations;

namespace SportHub.API.Entities;

// Attribution is captured before creating the provider link. A venue transfer never
// rewrites the owner of an existing payment. This is revenue, not an owner balance.
public sealed class PaymentAllocation
{
    public int PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;
    public int BookingDetailId { get; set; }
    public int OwnerId { get; set; }
    public int VenueId { get; set; }
    public int CourtId { get; set; }
    public decimal Amount { get; set; }
}

public sealed class PaymentReviewNote
{
    public int Id { get; set; }
    public int PaymentId { get; set; }
    public int AdminId { get; set; }
    [MaxLength(1000)] public string Note { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
}
