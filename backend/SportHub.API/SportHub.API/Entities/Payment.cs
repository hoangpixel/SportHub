using SportHub.API.Enums;

namespace SportHub.API.Entities
{
    public class Payment
    {
        public int Id { get; set; }

        public int BookingId { get; set; }
        public Booking Booking { get; set; } = null!;

        public decimal Amount { get; set; }
        public PaymentMethod PaymentMethod { get; set; }
        public PaymentStatus Status { get; set; } = PaymentStatus.Pending;
        public DateTime? PaidAt { get; set; }
        public string? RequestId { get; set; }
        public bool IsMock { get; set; }
        public int PriceRevision { get; set; }
        public string? InvalidationReason { get; set; }
    }
}
