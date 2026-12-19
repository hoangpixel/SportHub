using SportHub.API.Enums;

namespace SportHub.API.Entities
{
    public class Booking
    {
        public int Id { get; set; }

        public int? UserId { get; set; }
        public User? User { get; set; }

        [System.ComponentModel.DataAnnotations.MaxLength(150)]
        public string? GuestName { get; set; }
        [System.ComponentModel.DataAnnotations.MaxLength(20)]
        public string? GuestPhone { get; set; }

        public int? CreatedByUserId { get; set; }
        public User? CreatedByUser { get; set; }

        public string? BookingCode { get; set; }
        public string? Note { get; set; }
        public string BookingType { get; set; } = "PRIVATE";
        public int? MinPlayers { get; set; }
        public int? MaxPlayers { get; set; }
        public DateTime? JoinDeadline { get; set; }
        public string? OpenPlayTitle { get; set; }
        public string? OpenPlayLevel { get; set; }
        public string? OpenPlayDescription { get; set; }
        public long? OpenPlayFeePerPersonVnd { get; set; }
        public int? OpenPlayExistingGroupSize { get; set; }
        public DateTime? OpenPlayClosedAt { get; set; }
        public int? OpenPlayClosedByUserId { get; set; }
        public string? OpenPlayClosedReason { get; set; }
        [System.ComponentModel.DataAnnotations.MaxLength(20)]
        public string? ContactPhone { get; set; }
        public int? VoucherId { get; set; }
        public Voucher? Voucher { get; set; }
        public string? VoucherCode { get; set; }

        public DateTime? CreatedAtUtc { get; set; }
        public DateTime? HoldExpiresAtUtc { get; set; }
        public string? DeadlineSource { get; set; }
        public DateTime? CancelledAtUtc { get; set; }
        public string? CancellationReason { get; set; }
        public string? CancelReasonText { get; set; }
        public int? CancelledByUserId { get; set; }
        public User? CancelledByUser { get; set; }
        public string? CancelledByRole { get; set; }
        public string RefundStatus { get; set; } = "NONE";
        public decimal? RefundAmount { get; set; }
        public DateTime? RefundDueAtUtc { get; set; }
        public DateTime? RefundedAtUtc { get; set; }
        public int? RefundMarkedByUserId { get; set; }
        public User? RefundMarkedByUser { get; set; }
        public string? RefundNote { get; set; }
        public DateTime? OpenPlayAutoCancelProcessedAt { get; set; }
        public int? InitialPlayersSnapshot { get; set; }
        public int PriceRevision { get; set; }
        public string? RequestVoucherCode { get; set; }
        public decimal? RequestTotalAmount { get; set; }
        public DateTime BookingDate { get; set; }
        public BookingStatus Status { get; set; } = BookingStatus.Pending;

        public decimal Subtotal { get; set; }
        public decimal Discount { get; set; }
        public decimal TotalAmount { get; set; }

        public ICollection<BookingDetail> BookingDetails { get; set; } = new List<BookingDetail>();
        public int? BookingGroupId { get; set; }
        public BookingGroup? BookingGroup { get; set; }
        public ICollection<BookingParticipant> Participants { get; set; } = new List<BookingParticipant>();
        public ICollection<Payment> Payments { get; set; } = new List<Payment>();
        public ICollection<VoucherUsage> VoucherUsages { get; set; } = new List<VoucherUsage>();
        public Review? Review { get; set; }
    }
}
