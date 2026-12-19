namespace SportHub.API.DTOs
{
    using System.ComponentModel.DataAnnotations;

    public sealed record VenuePriceRange(decimal UnitMinutes, decimal MinPrice, decimal MaxPrice);

    public class VenueDto
    {
        public int Id { get; set; }
        public int OwnerId { get; set; }
        public string? OwnerUsername { get; set; }
        public string? OwnerName { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public decimal? Latitude { get; set; }
        public decimal? Longitude { get; set; }
        public string? City { get; set; }
        public string? District { get; set; }
        public string? Description { get; set; }
        public string? ImageUrl { get; set; }
        public string? PhoneNumber { get; set; }
        public bool IsActive { get; set; }
        public int TotalCourts { get; set; }
        public decimal? AverageRating { get; set; }
        public int PublicReviewCount { get; set; }
        public IReadOnlyList<VenuePriceRange> PriceRanges { get; set; } = [];
        public string? Ward { get; set; }
        public TimeSpan? OpenTime { get; set; }
        public TimeSpan? CloseTime { get; set; }
    }

    public class VenueCoordinatesDto : IValidatableObject
    {
        [Range(typeof(decimal), "-90", "90")]
        public decimal? Latitude { get; set; }
        [Range(typeof(decimal), "-180", "180")]
        public decimal? Longitude { get; set; }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Latitude.HasValue != Longitude.HasValue)
            {
                yield return new ValidationResult("Cần cung cấp đồng thời vĩ độ và kinh độ.", [nameof(Latitude), nameof(Longitude)]);
            }
        }
    }

    public class CreateVenueDto : VenueCoordinatesDto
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

    public class UpdateVenueDto : VenueCoordinatesDto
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

    public class CourtPeakHourDto
    {
        [System.ComponentModel.Description("Explicit peak flag. Null means unknown legacy configuration, not a price-derived flag.")]
        public bool? IsPeak { get; set; }
        [System.ComponentModel.Description("Configured start inclusive. Start/end must be supplied together.")]
        public TimeSpan? PeakStartTime { get; set; }
        [System.ComponentModel.Description("Configured end exclusive; 24:00:00 (1.00:00:00 TimeSpan) is valid.")]
        public TimeSpan? PeakEndTime { get; set; }
    }

    public class CourtPriceDto : CourtPeakHourDto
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

    public class SetCourtPriceDto : CourtPeakHourDto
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
