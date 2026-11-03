using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.DTOs.Common;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Services;
using System.Linq.Expressions;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api/courts")]
public class CourtsController(AppDbContext context, CourtUsageReader usage) : ControllerBase
{
    private static Expression<Func<Court, CourtSummaryDto>> Summary(DateTime date) => court => new CourtSummaryDto
    {
        Id = court.Id, Name = court.Name, VenueId = court.VenueId, VenueName = court.Venue!.Name,
        VenueAddress = court.Venue.Address, City = court.Venue.City, District = court.Venue.District,
        Ward = court.Venue.Ward, SportId = court.SportId, ImageUrl = court.ImageUrl,
        CourtType = court.CourtType, Capacity = court.Capacity, Status = court.Status, Description = court.Description,
        IsActive = court.Status != "INACTIVE",
        MinPrice = court.CourtPrices.Where(price => price.Status == "ACTIVE" && price.TimeSlot!.Status == "ACTIVE"
            && (!price.EffectiveFrom.HasValue || price.EffectiveFrom <= date)
            && (!price.EffectiveTo.HasValue || price.EffectiveTo >= date)
            && (price.DayOfWeek == null || price.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek))
            && (price.DayOfWeek != null || !court.CourtPrices.Any(specific => specific.TimeSlotId == price.TimeSlotId
                && specific.Status == "ACTIVE" && specific.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek)
                && (!specific.EffectiveFrom.HasValue || specific.EffectiveFrom <= date)
                && (!specific.EffectiveTo.HasValue || specific.EffectiveTo >= date))))
            .Min(price => (decimal?)price.Price)
    };

    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<PagedResponse<CourtSummaryDto>>> GetCourts([FromQuery] CourtQueryParameters filters)
    {
        if (filters.MinPrice > filters.MaxPrice)
            return BadRequest(new { message = "Giá tối thiểu phải nhỏ hơn hoặc bằng giá tối đa." });
        if ((filters.OnlyAvailable || filters.StartTime.HasValue || filters.EndTime.HasValue) && !filters.Date.HasValue
            || filters.Date.HasValue && (filters.Date.Value.Date < CourtUsageReader.LocalNow.Date || filters.Date.Value.TimeOfDay != TimeSpan.Zero || filters.Date.Value.Year >= 9999)
            || filters.StartTime.HasValue != filters.EndTime.HasValue
            || filters.StartTime.HasValue && !ValidRange(filters.StartTime.Value, filters.EndTime!.Value))
            return BadRequest(new { message = "Cần ngày từ hôm nay và khoảng giờ hợp lệ để lọc lịch sân." });
        var query = context.Courts.Where(court => court.Status != "INACTIVE" && court.Venue!.Status == "ACTIVE");
        if (!string.IsNullOrWhiteSpace(filters.Keyword))
        {
            var keyword = filters.Keyword.Trim();
            query = query.Where(court => court.Name.Contains(keyword) || court.Venue!.Name.Contains(keyword)
                || court.Venue.Address.Contains(keyword));
        }
        if (filters.VenueId.HasValue) query = query.Where(court => court.VenueId == filters.VenueId);
        if (filters.SportId.HasValue) query = query.Where(court => court.SportId == filters.SportId);
        if (!string.IsNullOrWhiteSpace(filters.City)) query = query.Where(court => court.Venue!.City == filters.City);
        if (!string.IsNullOrWhiteSpace(filters.District)) query = query.Where(court => court.Venue!.District == filters.District);
        if (!string.IsNullOrWhiteSpace(filters.Ward)) query = query.Where(court => court.Venue!.Ward == filters.Ward);
        if (!string.IsNullOrWhiteSpace(filters.CourtType)) query = query.Where(court => court.CourtType == filters.CourtType);
        if (filters.MinCapacity.HasValue) query = query.Where(court => court.Capacity >= filters.MinCapacity);
        var priceDate = filters.Date ?? CourtUsageReader.LocalNow.Date;
        var priceDay = ToDay(priceDate.DayOfWeek);
        if (!filters.Date.HasValue && (filters.MinPrice.HasValue || filters.MaxPrice.HasValue))
            query = query.Where(court => court.CourtPrices.Any(price => price.Status == "ACTIVE"
                && price.TimeSlot!.Status == "ACTIVE"
                && (!price.EffectiveFrom.HasValue || price.EffectiveFrom <= priceDate)
                && (!price.EffectiveTo.HasValue || price.EffectiveTo >= priceDate)
                && (price.DayOfWeek == null || price.DayOfWeek == priceDay)
                && (price.DayOfWeek != null || !court.CourtPrices.Any(specific => specific.TimeSlotId == price.TimeSlotId
                    && specific.Status == "ACTIVE" && specific.DayOfWeek == priceDay
                    && (!specific.EffectiveFrom.HasValue || specific.EffectiveFrom <= priceDate)
                    && (!specific.EffectiveTo.HasValue || specific.EffectiveTo >= priceDate)))
                && (!filters.MinPrice.HasValue || price.Price >= filters.MinPrice)
                && (!filters.MaxPrice.HasValue || price.Price <= filters.MaxPrice)));

        if (filters.Date.HasValue)
        {
            var matchingIds = new List<int>();
            foreach (var courtId in await query.Select(court => court.Id).ToListAsync())
            {
                var slots = await BaseSlots(courtId, filters.Date.Value);
                if (slots == null || slots.Count == 0) continue;
                var candidates = slots.Where(slot => (!filters.StartTime.HasValue || slot.StartTime >= filters.StartTime && slot.EndTime <= filters.EndTime)
                    && (!filters.MinPrice.HasValue || slot.Price >= filters.MinPrice) && (!filters.MaxPrice.HasValue || slot.Price <= filters.MaxPrice)).ToList();
                if (candidates.Count == 0) continue;
                if (filters.OnlyAvailable)
                {
                    var reservations = await usage.ReadAsync(courtId, filters.Date.Value, filters.Date.Value.AddDays(1));
                    if (!reservations.IsKnown) return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
                    candidates = candidates.Where(slot => filters.Date.Value + slot.StartTime > CourtUsageReader.LocalNow
                        && !reservations.Reservations.Any(reservation => filters.Date.Value + slot.StartTime < reservation.End
                            && filters.Date.Value + slot.EndTime > reservation.Start)).ToList();
                }
                if (candidates.Count > 0) matchingIds.Add(courtId);
            }
            query = query.Where(court => matchingIds.Contains(court.Id));
        }
        var count = await query.CountAsync();
        var summaries = query.Select(Summary(priceDate));
        summaries = filters.SortBy?.ToLowerInvariant() switch
        {
            "name" => summaries.OrderBy(court => court.Name).ThenBy(court => court.Id),
            "name_desc" => summaries.OrderByDescending(court => court.Name).ThenBy(court => court.Id),
            "price_asc" => summaries.OrderBy(court => court.MinPrice == null).ThenBy(court => court.MinPrice).ThenBy(court => court.Id),
            "price_desc" => summaries.OrderBy(court => court.MinPrice == null).ThenByDescending(court => court.MinPrice).ThenBy(court => court.Id),
            _ => summaries.OrderByDescending(court => court.Id)
        };
        return Ok(new PagedResponse<CourtSummaryDto>
        {
            Items = await summaries.Skip((filters.PageNumber - 1) * filters.PageSize).Take(filters.PageSize).ToListAsync(),
            TotalItems = count, Page = filters.PageNumber, Size = filters.PageSize,
            TotalPages = (int)Math.Ceiling((double)count / filters.PageSize)
        });
    }

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public async Task<ActionResult<CourtDetailDto>> GetCourt(int id)
    {
        var court = await context.Courts.Include(court => court.Venue).Include(court => court.CourtSchedules)
            .Include(court => court.CourtPrices).ThenInclude(price => price.TimeSlot)
            .FirstOrDefaultAsync(court => court.Id == id && court.Status != "INACTIVE" && court.Venue!.Status == "ACTIVE");
        if (court == null) return NotFound();
        return Ok(new CourtDetailDto
        {
            Id = court.Id, Name = court.Name, VenueId = court.VenueId, VenueName = court.Venue!.Name,
            VenueAddress = court.Venue.Address, City = court.Venue.City, District = court.Venue.District,
            Ward = court.Venue.Ward, SportId = court.SportId, ImageUrl = court.ImageUrl,
            CourtType = court.CourtType, Capacity = court.Capacity, Status = court.Status,
            IsActive = court.Status != "INACTIVE", Description = court.Description,
            Schedules = court.CourtSchedules.Select(ToSchedule).ToList(),
            Prices = court.CourtPrices.Where(price => price.Status == "ACTIVE" && price.TimeSlot?.Status == "ACTIVE").Select(ToPrice).ToList()
        });
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpGet("/api/owner/courts")]
    public async Task<IActionResult> GetManagedCourts([FromQuery] int? venueId)
    {
        if (!VenueAccess.IsAdmin(User) && !User.IsInRole("OWNER")) return Forbid();
        var ownerId = VenueAccess.UserId(User);
        var query = context.Courts.AsQueryable();
        if (!VenueAccess.IsAdmin(User)) query = query.Where(court => court.Venue!.OwnerId == ownerId);
        if (venueId.HasValue) query = query.Where(court => court.VenueId == venueId);
        return Ok(await query.OrderBy(court => court.Name).Select(Summary(CourtUsageReader.LocalNow.Date)).ToListAsync());
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpPost("/api/owner/courts")]
    public async Task<IActionResult> CreateCourt(CreateCourtDto dto)
    {
        var venue = await context.Venues.FindAsync(dto.VenueId);
        if (venue == null) return NotFound();
        if (!VenueAccess.CanManage(User, venue.OwnerId)) return Forbid();
        if (venue.Status != "ACTIVE" || !await context.Sports.AnyAsync(sport => sport.Id == dto.SportId && sport.Status == "ACTIVE"))
            return BadRequest(new { message = "Cơ sở hoặc môn thể thao không hoạt động." });
        var court = new Court
        {
            VenueId = dto.VenueId, SportId = dto.SportId, Name = dto.Name.Trim(), Description = dto.Description,
            ImageUrl = dto.ImageUrl, CourtType = dto.CourtType, Capacity = dto.Capacity, Status = dto.Status
        };
        context.Courts.Add(court);
        await context.SaveChangesAsync();
        return CreatedAtAction(nameof(GetCourt), new { id = court.Id }, await context.Courts.Where(item => item.Id == court.Id).Select(Summary(CourtUsageReader.LocalNow.Date)).SingleAsync());
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpPut("/api/owner/courts/{id:int}")]
    public async Task<IActionResult> UpdateCourt(int id, UpdateCourtDto dto)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var court = await context.Courts.Include(court => court.Venue).FirstOrDefaultAsync(court => court.Id == id);
        if (court == null) return NotFound();
        if (!VenueAccess.CanManage(User, court.Venue!.OwnerId)) return Forbid();
        if (dto.SportId.HasValue && dto.SportId != court.SportId)
        {
            if (!await context.Sports.AnyAsync(sport => sport.Id == dto.SportId && sport.Status == "ACTIVE"))
                return BadRequest(new { message = "Mon the thao khong hoat dong." });
            var history = await usage.HasCourtHistoryAsync(id);
            if (!history.HasValue) return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
            if (history.Value) return Conflict(new { message = "Khong doi mon cua san da co Booking/Match. Hay tao san moi de bao toan lich su." });
        }
        var status = dto.Status ?? (dto.IsActive ? court.Status == "INACTIVE" ? "AVAILABLE" : court.Status : "INACTIVE");
        if (status != court.Status && status != "AVAILABLE")
        {
            var error = await CheckUnused(id);
            if (error != null) return error;
        }
        if (dto.SportId.HasValue) court.SportId = dto.SportId.Value;
        court.Name = dto.Name.Trim(); court.Description = dto.Description; court.ImageUrl = dto.ImageUrl;
        court.CourtType = dto.CourtType; court.Capacity = dto.Capacity; court.Status = status;
        court.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return NoContent();
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpPut("/api/owner/courts/{id:int}/status")]
    public async Task<IActionResult> ToggleCourtStatus(int id, [FromQuery] bool isActive)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var court = await context.Courts.Include(court => court.Venue).FirstOrDefaultAsync(court => court.Id == id);
        if (court == null) return NotFound();
        if (!VenueAccess.CanManage(User, court.Venue!.OwnerId)) return Forbid();
        if (!isActive && court.Status != "INACTIVE")
        {
            var error = await CheckUnused(id);
            if (error != null) return error;
        }
        court.Status = isActive ? "AVAILABLE" : "INACTIVE";
        court.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return NoContent();
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpGet("/api/owner/courts/{id:int}/schedule")]
    public async Task<IActionResult> GetCourtSchedule(int id)
    {
        var access = await CheckAccess(id);
        if (access != null) return access;
        return Ok((await context.CourtSchedules.Where(schedule => schedule.CourtId == id).OrderBy(schedule => schedule.DayOfWeek).ToListAsync()).Select(ToSchedule));
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpPut("/api/owner/courts/{id:int}/schedule")]
    public async Task<IActionResult> UpdateCourtSchedule(int id, List<SetCourtScheduleDto> schedules)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var access = await CheckAccess(id);
        if (access != null) return access;
        if (schedules.Count > 7 || schedules.GroupBy(schedule => schedule.DayOfWeek).Any(group => group.Count() > 1)
            || schedules.Any(schedule => !Enum.IsDefined(schedule.DayOfWeek) || !ValidRange(schedule.OpenTime, schedule.CloseTime)))
            return BadRequest(new { message = "Mỗi thứ chỉ có một lịch, giờ phải hợp lệ trong khoảng 00:00 đến 24:00." });
        var existing = await context.CourtSchedules.Where(schedule => schedule.CourtId == id).ToListAsync();
        var reducesAvailability = existing.Any(old => old.IsActive && !schedules.Any(next =>
            !next.IsClosed && ToDay(next.DayOfWeek) == old.DayOfWeek && next.OpenTime <= old.OpenTime && next.CloseTime >= old.CloseTime));
        if (reducesAvailability)
        {
            var reservations = await usage.ReadAsync(id, CourtUsageReader.LocalNow);
            if (!reservations.IsKnown) return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
            if (reservations.Reservations.Any(reservation => !schedules.Any(schedule => !schedule.IsClosed
                && schedule.DayOfWeek == reservation.Start.DayOfWeek
                && reservation.Start >= reservation.Start.Date + schedule.OpenTime
                && reservation.End <= reservation.Start.Date + schedule.CloseTime)))
                return Conflict(new { message = "Lịch mới ảnh hưởng booking hoặc trận đấu đã được ghi nhận." });
        }
        context.CourtSchedules.RemoveRange(existing.Where(old => !schedules.Any(next => ToDay(next.DayOfWeek) == old.DayOfWeek)));
        foreach (var schedule in schedules)
        {
            var saved = existing.FirstOrDefault(old => old.DayOfWeek == ToDay(schedule.DayOfWeek));
            if (saved == null)
            {
                saved = new CourtSchedule { CourtId = id, DayOfWeek = ToDay(schedule.DayOfWeek) };
                context.CourtSchedules.Add(saved);
            }
            saved.OpenTime = schedule.OpenTime;
            saved.CloseTime = schedule.CloseTime;
            saved.IsActive = !schedule.IsClosed;
            saved.UpdatedAt = DateTime.UtcNow;
        }
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return NoContent();
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpGet("/api/owner/courts/{id:int}/prices")]
    public async Task<IActionResult> GetCourtPrices(int id)
    {
        var access = await CheckAccess(id);
        if (access != null) return access;
        return Ok((await context.CourtPrices.Include(price => price.TimeSlot).Where(price => price.CourtId == id)
            .OrderBy(price => price.TimeSlot!.StartTime).ToListAsync()).Select(ToPrice));
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpPut("/api/owner/courts/{id:int}/prices")]
    public async Task<IActionResult> UpdateCourtPrices(int id, List<SetCourtPriceDto> prices)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var access = await CheckAccess(id);
        if (access != null) return access;
        if (prices.Any(price => price.DayOfWeek.HasValue && !Enum.IsDefined(price.DayOfWeek.Value)
            || price.EffectiveFrom > price.EffectiveTo
            || price.EffectiveFrom?.TimeOfDay > TimeSpan.Zero || price.EffectiveTo?.TimeOfDay > TimeSpan.Zero))
            return BadRequest(new { message = "Thứ hoặc ngày hiệu lực không hợp lệ." });
        var slotIds = prices.Select(price => price.TimeSlotId).Distinct().ToList();
        if (await context.TimeSlots.CountAsync(slot => slotIds.Contains(slot.Id) && slot.Status == "ACTIVE") != slotIds.Count)
            return BadRequest(new { message = "Bảng giá chỉ được tham chiếu khung giờ đang hoạt động." });
        var activePrices = prices.Where(price => price.IsActive).ToList();
        if (activePrices.Any(price => activePrices.Any(other => !ReferenceEquals(price, other)
            && price.TimeSlotId == other.TimeSlotId && price.DayOfWeek == other.DayOfWeek
            && (price.EffectiveFrom ?? DateTime.MinValue) <= (other.EffectiveTo ?? DateTime.MaxValue)
            && (other.EffectiveFrom ?? DateTime.MinValue) <= (price.EffectiveTo ?? DateTime.MaxValue))))
            return Conflict(new { message = "Các bảng giá cùng khung giờ và thứ không được chồng ngày hiệu lực." });
        var existing = await context.CourtPrices.Where(price => price.CourtId == id).ToListAsync();
        context.CourtPrices.RemoveRange(existing);
        context.CourtPrices.AddRange(prices.Select(price => new CourtPrice
        {
            CourtId = id, TimeSlotId = price.TimeSlotId, DayOfWeek = price.DayOfWeek.HasValue ? ToDay(price.DayOfWeek.Value) : null,
            Price = price.Price, EffectiveFrom = price.EffectiveFrom, EffectiveTo = price.EffectiveTo,
            Status = price.IsActive ? "ACTIVE" : "INACTIVE"
        }));
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return NoContent();
    }

    [AllowAnonymous]
    [HttpGet("{id:int}/base-slots")]
    [HttpGet("{id:int}/availability-base")]
    public async Task<IActionResult> GetCourtBaseSlots(int id, [FromQuery] DateTime? date)
    {
        if (!date.HasValue || date.Value.TimeOfDay != TimeSpan.Zero) return BadRequest(new { message = "Cần ngày hợp lệ dạng YYYY-MM-DD." });
        var slots = await BaseSlots(id, date.Value);
        return slots == null ? NotFound() : Ok(slots);
    }

    [AllowAnonymous]
    [HttpGet("{id:int}/availability")]
    public async Task<IActionResult> GetAvailability(int id, [FromQuery] DateTime? date)
    {
        if (!date.HasValue || date.Value.TimeOfDay != TimeSpan.Zero || date.Value.Date < CourtUsageReader.LocalNow.Date || date.Value.Year >= 9999)
            return BadRequest(new { message = "Ngày tra cứu phải từ hôm nay trở đi." });
        var slots = await BaseSlots(id, date.Value);
        if (slots == null) return NotFound();
        if (slots.Count == 0) return Ok(slots);
        var reservations = await usage.ReadAsync(id, date.Value, date.Value.AddDays(1));
        if (!reservations.IsKnown) return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
        foreach (var slot in slots)
        {
            var start = date.Value + slot.StartTime;
            var end = date.Value + slot.EndTime;
            slot.IsAvailable = start > CourtUsageReader.LocalNow && !reservations.Reservations.Any(reservation => start < reservation.End && end > reservation.Start);
        }
        return Ok(slots);
    }

    private Task<List<CourtBaseSlotDto>?> BaseSlots(int id, DateTime date) => CourtPricing.GetSlotsAsync(context, id, date);

    private async Task<IActionResult?> CheckAccess(int id)
    {
        var ownerId = await context.Courts.Where(court => court.Id == id).Select(court => (int?)court.Venue!.OwnerId).FirstOrDefaultAsync();
        if (!ownerId.HasValue) return NotFound();
        return VenueAccess.CanManage(User, ownerId.Value) ? null : Forbid();
    }

    private async Task<IActionResult?> CheckUnused(int id)
    {
        var reservations = await usage.ReadAsync(id, CourtUsageReader.LocalNow);
        if (!reservations.IsKnown) return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
        return reservations.Reservations.Count > 0 ? Conflict(new { message = "Sân còn booking hoặc lịch thi đấu chưa kết thúc." }) : null;
    }

    private static int ToDay(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;
    private static bool ValidRange(TimeSpan start, TimeSpan end) => start >= TimeSpan.Zero && start < end && end <= TimeSpan.FromDays(1);
    private static CourtScheduleDto ToSchedule(CourtSchedule schedule) => new()
    {
        Id = schedule.Id, CourtId = schedule.CourtId, DayOfWeek = (DayOfWeek)(schedule.DayOfWeek % 7),
        OpenTime = schedule.OpenTime, CloseTime = schedule.CloseTime, IsClosed = !schedule.IsActive
    };
    private static CourtPriceDto ToPrice(CourtPrice price) => new()
    {
        Id = price.Id, CourtId = price.CourtId, TimeSlotId = price.TimeSlotId,
        StartTime = price.TimeSlot!.StartTime, EndTime = price.TimeSlot.EndTime,
        DayOfWeek = price.DayOfWeek.HasValue ? (DayOfWeek?)(price.DayOfWeek.Value % 7) : null,
        Price = price.Price, EffectiveFrom = price.EffectiveFrom, EffectiveTo = price.EffectiveTo, IsActive = price.Status == "ACTIVE"
    };
}
