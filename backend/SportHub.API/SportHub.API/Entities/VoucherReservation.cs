namespace SportHub.API.Entities;

public sealed class VoucherReservation
{
    public int Id { get; set; }
    public int VoucherId { get; set; }
    public Voucher Voucher { get; set; } = null!;
    public int? UserId { get; set; }
    public User? User { get; set; }
    [System.ComponentModel.DataAnnotations.MaxLength(20)]
    public string? GuestPhone { get; set; }
    public int BookingId { get; set; }
    public Booking Booking { get; set; } = null!;
    public DateTime ReservedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}
