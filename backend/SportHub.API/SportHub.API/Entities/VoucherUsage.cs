namespace SportHub.API.Entities
{
    public class VoucherUsage
    {
        public int Id { get; set; }

        public int VoucherId { get; set; }
        public Voucher Voucher { get; set; } = null!;

        public int UserId { get; set; }
        public User User { get; set; } = null!;

        public int BookingId { get; set; }
        public Booking Booking { get; set; } = null!;

        public DateTime UsedAt { get; set; }
    }
}