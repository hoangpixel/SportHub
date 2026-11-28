namespace SportHub.API.Entities
{
    public class BookingDetail
    {
        public int Id { get; set; }

        public int BookingId { get; set; }
        public Booking Booking { get; set; } = null!;

        public int CourtId { get; set; }
        // public Court Court { get; set; } = null!;

        public int TimeSlotId { get; set; }
        // public TimeSlot TimeSlot { get; set; } = null!;

        public DateTime Date { get; set; }
        public decimal Price { get; set; }
    }
}