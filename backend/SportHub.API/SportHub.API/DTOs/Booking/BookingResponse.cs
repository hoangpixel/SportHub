namespace SportHub.API.DTOs.Booking
{
    public class BookingResponse
    {
        public int Id { get; set; }

        public int UserId { get; set; }

        public DateTime BookingDate { get; set; }

        public string Status { get; set; } = string.Empty;

        public decimal Subtotal { get; set; }

        public decimal Discount { get; set; }

        public decimal TotalAmount { get; set; }
    }
}