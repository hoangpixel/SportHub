using SportHub.API.Enums;

namespace SportHub.API.Entities
{
    public class Payment
    {
        public int Id { get; set; }

        public int? BookingId { get; set; }
        public Booking? Booking { get; set; }
        public int? BookingGroupId { get; set; }
        public BookingGroup? BookingGroup { get; set; }

        public decimal Amount { get; set; }
        public PaymentMethod PaymentMethod { get; set; }
        public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
        public DateTime? PaidAt { get; set; }
        public string? RequestId { get; set; }
        public bool IsMock { get; set; }
        public long? OrderCode { get; set; }
        public string? PaymentLinkId { get; set; }
        public string? CheckoutUrl { get; set; }
        public string? QrCode { get; set; }
        public DateTime? PaymentExpiresAtUtc { get; set; }
        public bool IsDemo { get; set; }
        public decimal ReceivedAmount { get; set; }
        public string? ReconciliationReason { get; set; }
        public int PriceRevision { get; set; }
        public string? InvalidationReason { get; set; }
    }
}
