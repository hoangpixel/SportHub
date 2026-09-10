namespace SportHub.API.DTOs
{
    public class CourtSummaryDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int VenueId { get; set; }
        public string? VenueName { get; set; }
        public int SportId { get; set; }
        public string? ImageUrl { get; set; }
        public bool IsActive { get; set; }
    }

    public class CourtDetailDto : CourtSummaryDto
    {
        public string? Description { get; set; }
        public string? VenueAddress { get; set; }
        public List<CourtScheduleDto> Schedules { get; set; } = new();
        public List<CourtPriceDto> Prices { get; set; } = new();
    }

    public class CreateCourtDto
    {
        public int VenueId { get; set; }
        public int SportId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? ImageUrl { get; set; }
    }

    public class UpdateCourtDto
    {
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? ImageUrl { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class CourtQueryParameters
    {
        public string? Keyword { get; set; }
        public int? SportId { get; set; }
        public int? VenueId { get; set; }
        public decimal? MinPrice { get; set; }
        public decimal? MaxPrice { get; set; }
        public string? SortBy { get; set; } // "name", "name_desc", "price_asc", "price_desc", "newest"
        public int PageNumber { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }

    public class CourtBaseSlotDto
    {
        public int TimeSlotId { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public decimal Price { get; set; }
        public bool IsAvailable { get; set; } = true;
    }
}
