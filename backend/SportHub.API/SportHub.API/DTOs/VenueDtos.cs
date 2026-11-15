namespace SportHub.API.DTOs
{
    using System.ComponentModel.DataAnnotations;

    public class VenueDto
    {
        public int Id { get; set; }
        public int OwnerId { get; set; }
        public string? OwnerUsername { get; set; }
        public string? OwnerName { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string? City { get; set; }
        public string? District { get; set; }
        public string? Description { get; set; }
        public string? ImageUrl { get; set; }
        public string? PhoneNumber { get; set; }
        public bool IsActive { get; set; }
        public int TotalCourts { get; set; }
        public string? Ward { get; set; }
        public TimeSpan? OpenTime { get; set; }
        public TimeSpan? CloseTime { get; set; }
    }

    public class CreateVenueDto
    {
        public int OwnerId { get; set; }
        [Required, StringLength(200)]
        public string Name { get; set; } = string.Empty;
        [Required, StringLength(255)]
        public string Address { get; set; } = string.Empty;
        [StringLength(100)]
        public string? City { get; set; }
        [StringLength(100)]
        public string? District { get; set; }
        [StringLength(100)]
        public string? Ward { get; set; }
        public TimeSpan? OpenTime { get; set; }
        public TimeSpan? CloseTime { get; set; }
        public string? Description { get; set; }
        [StringLength(500)]
        public string? ImageUrl { get; set; }
        [StringLength(20)]
        public string? PhoneNumber { get; set; }
    }

    public class UpdateVenueDto
    {
        [Required, StringLength(200)]
        public string Name { get; set; } = string.Empty;
        [Required, StringLength(255)]
        public string Address { get; set; } = string.Empty;
        [StringLength(100)]
        public string? City { get; set; }
        [StringLength(100)]
        public string? District { get; set; }
        [StringLength(100)]
        public string? Ward { get; set; }
        public TimeSpan? OpenTime { get; set; }
        public TimeSpan? CloseTime { get; set; }
        public string? Description { get; set; }
        [StringLength(500)]
        public string? ImageUrl { get; set; }
        [StringLength(20)]
        public string? PhoneNumber { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class CourtScheduleDto
    {
        public int Id { get; set; }
        public int CourtId { get; set; }
        public DayOfWeek DayOfWeek { get; set; }
        public TimeSpan OpenTime { get; set; }
        public TimeSpan CloseTime { get; set; }
        public bool IsClosed { get; set; }
    }

    public class SetCourtScheduleDto
    {
        [System.Text.Json.Serialization.JsonRequired]
        public DayOfWeek DayOfWeek { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public TimeSpan OpenTime { get; set; }
        [System.Text.Json.Serialization.JsonRequired]
        public TimeSpan CloseTime { get; set; }
        public bool IsClosed { get; set; } = false;
    }

    public class CourtPriceDto
    {
        public int Id { get; set; }
        public int CourtId { get; set; }
        public int TimeSlotId { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public DayOfWeek? DayOfWeek { get; set; }
        public decimal Price { get; set; }
        public DateTime? EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public bool IsActive { get; set; }
    }

    public class SetCourtPriceDto
    {
        [Range(1, int.MaxValue)]
        public int TimeSlotId { get; set; }
        public DayOfWeek? DayOfWeek { get; set; }
        [Range(0, 9999999999d), System.Text.Json.Serialization.JsonRequired]
        public decimal Price { get; set; }
        public DateTime? EffectiveFrom { get; set; }
        public DateTime? EffectiveTo { get; set; }
        public bool IsActive { get; set; } = true;
    }


}
