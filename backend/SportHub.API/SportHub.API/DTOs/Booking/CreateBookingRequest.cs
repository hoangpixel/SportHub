namespace SportHub.API.DTOs.Booking
{
    public class CreateBookingRequest
    {
        public int CourtId { get; set; }

        public DateTime Date { get; set; }

        public List<int> TimeSlotIds { get; set; } = new();
    }
}