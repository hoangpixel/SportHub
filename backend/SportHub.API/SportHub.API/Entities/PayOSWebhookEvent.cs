namespace SportHub.API.Entities;

// Retain verified events, including events that cannot confirm a booking.
public sealed class PayOSWebhookEvent
{
    public int Id { get; set; }
    public int? PaymentId { get; set; }
    public string EventKey { get; set; } = "";
    public long OrderCode { get; set; }
    public string PaymentLinkId { get; set; } = "";
    public string Reference { get; set; } = "";
    public decimal Amount { get; set; }
    public string Code { get; set; } = "";
    public string Currency { get; set; } = "";
    public DateTime ReceivedAtUtc { get; set; }
    public string ProviderTransactionTime { get; set; } = "";
    public string Outcome { get; set; } = "";
}
