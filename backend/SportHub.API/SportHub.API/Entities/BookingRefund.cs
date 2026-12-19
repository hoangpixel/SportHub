namespace SportHub.API.Entities;

public sealed class BookingRefund
{
    public int Id { get; set; }
    public int BookingId { get; set; }
    public Booking Booking { get; set; } = null!;
    public int PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;
    public string RequestId { get; set; } = string.Empty;
    public string Reference { get; set; } = string.Empty;
    public string PolicyVersion { get; set; } = string.Empty;
    public decimal PaidAmount { get; set; }
    public decimal Amount { get; set; }
    public int Percentage { get; set; }
    public DateTime RefundedAtUtc { get; set; }
    public bool IsMock { get; set; }
}
