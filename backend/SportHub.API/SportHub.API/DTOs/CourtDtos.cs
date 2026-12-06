using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs
{
    public class CourtSummaryDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int VenueId { get; set; }
        public string? VenueName { get; set; }
        public int SportId { get; set; }
        public string? SportName { get; set; }
        public int? DefaultMatchDurationMinutes { get; set; }
        public string? ImageUrl { get; set; }
        public bool IsActive { get; set; }
        public string Status { get; set; } = "AVAILABLE";
        public string? CourtType { get; set; }
        public int? Capacity { get; set; }
        public bool RecurringEnabled { get; set; }
        public bool OpenPlayEnabled { get; set; }
        public int OpenPlayMaxCapacity { get; set; }
        public int OpenPlayCloseBeforeMinutes { get; set; }
        [Range(0, 9999999999d)]
        public decimal? BasePrice { get; set; }
        [Range(0, 9999999999d)]
        public decimal? PeakPrice { get; set; }
        public string? VenueAddress { get; set; }
        public string? City { get; set; }
        public string? District { get; set; }
        public string? Ward { get; set; }
        public decimal? MinPrice { get; set; }
        public string? Description { get; set; }
    }

    public class CourtDetailDto : CourtSummaryDto
    {
        public List<CourtScheduleDto> Schedules { get; set; } = new();
        public List<CourtPriceDto> Prices { get; set; } = new();
    }

    public class CreateCourtDto
    {
        [RegularExpression("^(AVAILABLE|MAINTENANCE|UNAVAILABLE|INACTIVE)$")]
        public string Status { get; set; } = "AVAILABLE";
        [Range(1, int.MaxValue)]
        public int VenueId { get; set; }
        [Range(1, int.MaxValue)]
        public int SportId { get; set; }
        [Required, StringLength(150)]
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        [StringLength(500)]
        public string? ImageUrl { get; set; }
        [StringLength(100)]
        public string? CourtType { get; set; }
        [Range(1, 10000)]
        public int? Capacity { get; set; }
        public bool? OpenPlayEnabled { get; set; }
        [Range(2, 100)]
        public int? OpenPlayMaxCapacity { get; set; }
        [Range(0, 10080)]
        public int? OpenPlayCloseBeforeMinutes { get; set; }
        [Range(0, 9999999999d)]
        public decimal? BasePrice { get; set; }
        [Range(0, 9999999999d)]
        public decimal? PeakPrice { get; set; }
    }

    public class UpdateCourtDto
    {
        [Range(1, int.MaxValue)]
        public int? SportId { get; set; }
        [Required, StringLength(150)]
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        [StringLength(500)]
        public string? ImageUrl { get; set; }
        public bool IsActive { get; set; } = true;
        [StringLength(100)]
        public string? CourtType { get; set; }
        [Range(1, 10000)]
        public int? Capacity { get; set; }
        public bool? OpenPlayEnabled { get; set; }
        [Range(2, 100)]
        public int? OpenPlayMaxCapacity { get; set; }
        [Range(0, 10080)]
        public int? OpenPlayCloseBeforeMinutes { get; set; }
        [Range(0, 9999999999d)]
        public decimal? BasePrice { get; set; }
        [Range(0, 9999999999d)]
        public decimal? PeakPrice { get; set; }
        [RegularExpression("^(AVAILABLE|MAINTENANCE|UNAVAILABLE|INACTIVE)$")]
        public string? Status { get; set; }
    }

    public class CourtQueryParameters
    {
        public string? Keyword { get; set; }
        public int? SportId { get; set; }
        public int? VenueId { get; set; }
        public string? City { get; set; }
        public string? District { get; set; }
        public string? Ward { get; set; }
        public string? CourtType { get; set; }
        [Range(1, 10000)]
        public int? MinCapacity { get; set; }
        public DateTime? Date { get; set; }
        public TimeSpan? StartTime { get; set; }
        public TimeSpan? EndTime { get; set; }
        public bool OnlyAvailable { get; set; }
        [Range(0, 9999999999d)]
        public decimal? MinPrice { get; set; }
        [Range(0, 9999999999d)]
        public decimal? MaxPrice { get; set; }
        public string? SortBy { get; set; } // "name", "name_desc", "price_asc", "price_desc", "newest"
        [Range(1, 1000000)]
        public int PageNumber { get; set; } = 1;
        [Range(1, 100)]
        public int PageSize { get; set; } = 10;
    }

    public class CourtBaseSlotDto : CourtPeakHourDto
    {
        public int TimeSlotId { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public decimal Price { get; set; }
        public bool IsAvailable { get; set; } = true;
        public bool IsPast { get; set; }
        public bool IsOccupied { get; set; }
    }

    public class AutoGenerateCourtPricesDto
    {
        [Range(1, 1440)]
        public int? DurationMinutes { get; set; }
        [Range(0, 9999999999d)]
        public decimal BasePrice { get; set; }
        [Range(0, 9999999999d)]
        public decimal? PeakPrice { get; set; }
        [System.ComponentModel.Description("Peak start inclusive; start/end must be supplied together. Persisted on generated prices.")]
        public TimeSpan? PeakStartTime { get; set; }
        [System.ComponentModel.Description("Peak end exclusive, including next midnight as 1.00:00:00 (24:00).")]
        public TimeSpan? PeakEndTime { get; set; }
        [Range(0, 6)]
        public int? DayOfWeek { get; set; }
    }
}
