namespace SportHub.API.DTOs.Booking
{
    public class CreateBookingRequest
    {
        public int CourtId { get; set; }
        public Guid RequestId { get; set; }
        public decimal? ExpectedTotal { get; set; }
        public string? Note { get; set; }
        public string? VoucherCode { get; set; }
        [System.ComponentModel.DataAnnotations.MaxLength(20)]
        public string? Phone { get; set; }

        public DateTime Date { get; set; }

        public List<int> TimeSlotIds { get; set; } = new();
    }
}
