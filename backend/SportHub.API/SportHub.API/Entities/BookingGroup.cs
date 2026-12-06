using System.ComponentModel.DataAnnotations;

namespace SportHub.API.Entities;

public sealed class BookingGroup
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public int CourtId { get; set; }
    public Court Court { get; set; } = null!;
    [MaxLength(64)] public string RequestId { get; set; } = "";
    [MaxLength(64)] public string RequestFingerprint { get; set; } = "";
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public int Months { get; set; }
    [MaxLength(100)] public string Weekdays { get; set; } = "";
    [MaxLength(1000)] public string FixedSlotIds { get; set; } = "";
    [MaxLength(20)] public string Status { get; set; } = "PENDING";
    public decimal Subtotal { get; set; }
    public int DiscountPercent { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public int TotalMinutes { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public ICollection<Booking> Bookings { get; set; } = new List<Booking>();
    public Payment? Payment { get; set; }
}
