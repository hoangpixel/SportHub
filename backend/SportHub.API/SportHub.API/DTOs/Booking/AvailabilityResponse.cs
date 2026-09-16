namespace SportHub.API.DTOs.Booking
{
    public class AvailabilityResponse
    {
        public int CourtId { get; set; }

        public DateTime Date { get; set; }

        public List<AvailabilitySlotResponse> Slots { get; set; } = new();
    }

    public class AvailabilitySlotResponse
    {
        public int TimeSlotId { get; set; }

        public decimal Price { get; set; }

        public bool IsAvailable { get; set; }

        public string? Reason { get; set; }
    }
}