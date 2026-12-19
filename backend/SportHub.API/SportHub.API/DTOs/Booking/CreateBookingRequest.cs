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

    public sealed class CreateOpenPlayRequest : CreateBookingRequest
    {
        [System.ComponentModel.DataAnnotations.MaxLength(99)]
        public List<SportHub.API.DTOs.OpenPlay.AddOpenPlayGuestRequest> Guests { get; set; } = [];

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(100, MinimumLength = 3)]
        public string Title { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.Required]
        [System.ComponentModel.DataAnnotations.StringLength(30, MinimumLength = 1)]
        public string Level { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.Range(2, 100)]
        public int MinPlayers { get; set; }

        [System.ComponentModel.DataAnnotations.Range(2, 100)]
        public int MaxPlayers { get; set; }

        [System.ComponentModel.DataAnnotations.Range(1, 100)]
        public int? InitialPlayers { get; set; }

        public DateTime JoinDeadline { get; set; }
    }
}
