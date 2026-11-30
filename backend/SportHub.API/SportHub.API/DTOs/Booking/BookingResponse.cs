namespace SportHub.API.DTOs.Booking
{
    public class BookingResponse
    {
        public int Id { get; set; }
        public string BookingCode { get; set; } = string.Empty;

        public int UserId { get; set; }

        public DateTime BookingDate { get; set; }

        public string Status { get; set; } = string.Empty;

        public string? VoucherCode { get; set; }
        public string? ContactPhone { get; set; }
        public DateTime? HoldExpiresAtUtc { get; set; }
        public int PriceRevision { get; set; }

        public decimal Subtotal { get; set; }

        public decimal Discount { get; set; }

        public decimal TotalAmount { get; set; }
    }
}
