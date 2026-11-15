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
        Ward = court.Venue.Ward, SportId = court.SportId,
        SportName = court.Sport != null ? court.Sport.Name : null,
        DefaultMatchDurationMinutes = court.Sport != null ? court.Sport.DefaultMatchDurationMinutes : null,
        ImageUrl = court.ImageUrl,
        CourtType = court.CourtType, Capacity = court.Capacity, Status = court.Status, Description = court.Description,
        IsActive = court.Status != "INACTIVE",
        BasePrice = court.CourtPrices.Where(price => price.Status == "ACTIVE" && price.TimeSlot!.Status == "ACTIVE"
            && (!price.EffectiveFrom.HasValue || price.EffectiveFrom <= date)
            && (!price.EffectiveTo.HasValue || price.EffectiveTo >= date)
            && (price.DayOfWeek == null || price.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek))
            && (price.DayOfWeek != null || !court.CourtPrices.Any(specific => specific.TimeSlotId == price.TimeSlotId
                && specific.Status == "ACTIVE" && specific.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek)
                && (!specific.EffectiveFrom.HasValue || specific.EffectiveFrom <= date)
                && (!specific.EffectiveTo.HasValue || specific.EffectiveTo >= date))))
            .Min(price => (decimal?)price.Price),
        PeakPrice = court.CourtPrices.Where(price => price.Status == "ACTIVE" && price.TimeSlot!.Status == "ACTIVE"
            && (!price.EffectiveFrom.HasValue || price.EffectiveFrom <= date)
            && (!price.EffectiveTo.HasValue || price.EffectiveTo >= date)
            && (price.DayOfWeek == null || price.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek))
            && (price.DayOfWeek != null || !court.CourtPrices.Any(specific => specific.TimeSlotId == price.TimeSlotId
                && specific.Status == "ACTIVE" && specific.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek)
                && (!specific.EffectiveFrom.HasValue || specific.EffectiveFrom <= date)
                && (!specific.EffectiveTo.HasValue || specific.EffectiveTo >= date))))
            .Max(price => (decimal?)price.Price),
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
            return BadRequest(new { message = "Gi� t?i thi?u ph?i nh? hon ho?c b?ng gi� t?i da." });
        if ((filters.OnlyAvailable || filters.StartTime.HasValue || filters.EndTime.HasValue) && !filters.Date.HasValue
            || filters.Date.HasValue && (filters.Date.Value.Date < CourtUsageReader.LocalNow.Date || filters.Date.Value.TimeOfDay != TimeSpan.Zero || filters.Date.Value.Year >= 9999)
            || filters.StartTime.HasValue != filters.EndTime.HasValue
            || filters.StartTime.HasValue && !ValidRange(filters.StartTime.Value, filters.EndTime!.Value))
            return BadRequest(new { message = "C?n ng�y t? h�m nay v� kho?ng gi? h?p l? d? l?c l?ch s�n." });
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
        var court = await context.Courts.Include(court => court.Venue).Include(court => court.CourtSchedules).Include(court => court.Sport)
            .Include(court => court.CourtPrices).ThenInclude(price => price.TimeSlot)
            .FirstOrDefaultAsync(court => court.Id == id && court.Status != "INACTIVE" && court.Venue!.Status == "ACTIVE");
        if (court == null) return NotFound();
        return Ok(new CourtDetailDto
        {
            Id = court.Id, Name = court.Name, VenueId = court.VenueId, VenueName = court.Venue!.Name,
            VenueAddress = court.Venue.Address, City = court.Venue.City, District = court.Venue.District,
            Ward = court.Venue.Ward, SportId = court.SportId,
        SportName = court.Sport != null ? court.Sport.Name : null,
        DefaultMatchDurationMinutes = court.Sport != null ? court.Sport.DefaultMatchDurationMinutes : null,
        ImageUrl = court.ImageUrl,
            CourtType = court.CourtType, Capacity = court.Capacity, Status = court.Status,
            IsActive = court.Status != "INACTIVE", Description = court.Description,
            Schedules = court.CourtSchedules.Select(ToSchedule).ToList(),
            Prices = court.CourtPrices.Where(price => price.Status == "ACTIVE" && price.TimeSlot?.Status == "ACTIVE").Select(ToPrice).ToList()
        });
    }

    [Authorize]
    [HttpGet("/api/owner/courts")]
    public async Task<IActionResult> GetManagedCourts([FromQuery] int? venueId)
    {
        if ((!VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER"))) return Forbid();
        var ownerId = VenueAccess.UserId(User);
        var query = context.Courts.AsQueryable();
        if (!VenueAccess.IsAdmin(User)) query = query.Where(court => court.Venue!.OwnerId == ownerId);
        if (venueId.HasValue) query = query.Where(court => court.VenueId == venueId);
        return Ok(await query.OrderBy(court => court.Name).Select(Summary(CourtUsageReader.LocalNow.Date)).ToListAsync());
    }

    [Authorize]
    [HttpPost("/api/owner/courts")]
    public async Task<IActionResult> CreateCourt(CreateCourtDto dto)
    {
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;
        var venue = await context.Venues.FindAsync(dto.VenueId);
        if (venue == null) return NotFound();
        if (!VenueAccess.CanManage(User, venue.OwnerId)) return Forbid();
        var sport = await context.Sports.FirstOrDefaultAsync(s => s.Id == dto.SportId && s.Status == "ACTIVE");
        if (venue.Status != "ACTIVE" || sport == null)
            return BadRequest(new { message = "Cơ sở hoặc môn thể thao không hoạt động." });

        var court = new Court
        {
            VenueId = dto.VenueId,
            SportId = dto.SportId,
            Name = dto.Name.Trim(),
            Description = dto.Description,
            ImageUrl = string.IsNullOrWhiteSpace(dto.ImageUrl) ? DefaultCourtImage(sport.Name, dto.Name) : dto.ImageUrl.Trim(),
            CourtType = dto.CourtType,
            Capacity = dto.Capacity,
            Status = dto.Status ?? "AVAILABLE"
        };
        context.Courts.Add(court);
        await context.SaveChangesAsync();

        // 1. Tự động sinh CourtSchedules 7 ngày trong tuần theo giờ mở/đóng cửa cơ sở
        var openTime = venue.OpenTime ?? new TimeSpan(6, 0, 0);
        var closeTime = (venue.CloseTime.HasValue && venue.CloseTime.Value > openTime) ? venue.CloseTime.Value : new TimeSpan(23, 0, 0);
        for (int day = 1; day <= 7; day++)
        {
            context.CourtSchedules.Add(new CourtSchedule
            {
                CourtId = court.Id,
                DayOfWeek = day,
                OpenTime = openTime,
                CloseTime = closeTime,
                IsActive = true
            });
        }

        // 2. Tự động cấu hình khung giờ linh hoạt theo môn thể thao của sân
        int matchDuration = sport.DefaultMatchDurationMinutes > 0 ? sport.DefaultMatchDurationMinutes : 60;
        var durationSpan = TimeSpan.FromMinutes(matchDuration);

        var activeSlots = await context.TimeSlots.Where(t => t.Status == "ACTIVE").ToListAsync();
        var durationSlots = activeSlots
            .Where(t => Math.Abs((t.EndTime - t.StartTime).TotalMinutes - matchDuration) < 1)
            .OrderBy(t => t.StartTime)
            .ToList();

        // Nếu chưa có sẵn khung giờ đúng độ dài môn này trong DB, tự động sinh bộ khung giờ phù hợp
        if (durationSlots.Count == 0)
        {
            var cur = openTime;
            while (cur + durationSpan <= closeTime)
            {
                var next = cur + durationSpan;
                var existing = await context.TimeSlots.FirstOrDefaultAsync(s => s.StartTime == cur && s.EndTime == next);
                if (existing == null)
                {
                    existing = new TimeSlot { StartTime = cur, EndTime = next, Status = "ACTIVE" };
                    context.TimeSlots.Add(existing);
                    await context.SaveChangesAsync();
                }
                durationSlots.Add(existing);
                cur = next;
            }
        }

        // 3. Tự động sinh CourtPrices cho sân này theo đúng giá người dùng nhập
        decimal basePrice = dto.BasePrice is > 0 ? dto.BasePrice.Value : (matchDuration >= 90 ? 250000m : 150000m);
        decimal peakPrice = dto.PeakPrice is > 0 ? dto.PeakPrice.Value : Math.Round(basePrice * 1.3m, 0);
        foreach (var slot in durationSlots)
        {
            decimal slotPrice = (slot.StartTime >= new TimeSpan(17, 0, 0) && slot.StartTime < new TimeSpan(21, 0, 0))
                ? peakPrice
                : basePrice;

            context.CourtPrices.Add(new CourtPrice
            {
                CourtId = court.Id,
                TimeSlotId = slot.Id,
                DayOfWeek = null,
                Price = slotPrice,
                Status = "ACTIVE",
                CreatedAt = DateTime.UtcNow
            });
        }

        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();

        return CreatedAtAction(nameof(GetCourt), new { id = court.Id }, await context.Courts.Where(item => item.Id == court.Id).Select(Summary(CourtUsageReader.LocalNow.Date)).SingleAsync());
    }

    [Authorize]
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
        var sportNameForImg = await context.Sports.Where(s => s.Id == (dto.SportId ?? court.SportId)).Select(s => s.Name).FirstOrDefaultAsync();
        court.Name = dto.Name.Trim(); court.Description = dto.Description; court.ImageUrl = string.IsNullOrWhiteSpace(dto.ImageUrl) ? DefaultCourtImage(sportNameForImg, dto.Name) : dto.ImageUrl.Trim();
        court.CourtType = dto.CourtType; court.Capacity = dto.Capacity; court.Status = status;
        court.UpdatedAt = DateTime.UtcNow;
        if (dto.BasePrice is > 0 || dto.PeakPrice is > 0)
        {
            var existingPrices = await context.CourtPrices.Include(p => p.TimeSlot).Where(p => p.CourtId == id && p.Status == "ACTIVE").ToListAsync();
            foreach (var p in existingPrices)
            {
                bool isPeak = p.TimeSlot != null && p.TimeSlot.StartTime >= new TimeSpan(17, 0, 0) && p.TimeSlot.StartTime < new TimeSpan(21, 0, 0);
                if (isPeak && dto.PeakPrice is > 0) p.Price = dto.PeakPrice.Value;
                else if (!isPeak && dto.BasePrice is > 0) p.Price = dto.BasePrice.Value;
            }
        }
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return NoContent();
    }

    [Authorize]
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

    [Authorize]
    [HttpGet("/api/owner/courts/{id:int}/schedule")]
    public async Task<IActionResult> GetCourtSchedule(int id)
    {
        var access = await CheckAccess(id);
        if (access != null) return access;
        return Ok((await context.CourtSchedules.Where(schedule => schedule.CourtId == id).OrderBy(schedule => schedule.DayOfWeek).ToListAsync()).Select(ToSchedule));
    }

    [Authorize]
    [HttpPut("/api/owner/courts/{id:int}/schedule")]
    public async Task<IActionResult> UpdateCourtSchedule(int id, List<SetCourtScheduleDto> schedules)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var access = await CheckAccess(id);
        if (access != null) return access;
        if (schedules.Count > 7 || schedules.GroupBy(schedule => schedule.DayOfWeek).Any(group => group.Count() > 1)
            || schedules.Any(schedule => !Enum.IsDefined(schedule.DayOfWeek) || !ValidRange(schedule.OpenTime, schedule.CloseTime)))
            return BadRequest(new { message = "M?i th? ch? c� m?t l?ch, gi? ph?i h?p l? trong kho?ng 00:00 d?n 24:00." });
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
                return Conflict(new { message = "L?ch m?i ?nh hu?ng booking ho?c tr?n d?u d� du?c ghi nh?n." });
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

    [Authorize]
    [HttpGet("/api/owner/courts/{id:int}/prices")]
    public async Task<IActionResult> GetCourtPrices(int id)
    {
        var access = await CheckAccess(id);
        if (access != null) return access;
        return Ok((await context.CourtPrices.Include(price => price.TimeSlot).Where(price => price.CourtId == id)
            .OrderBy(price => price.TimeSlot!.StartTime).ToListAsync()).Select(ToPrice));
    }

    [Authorize]
    [HttpPut("/api/owner/courts/{id:int}/prices")]
    public async Task<IActionResult> UpdateCourtPrices(int id, List<SetCourtPriceDto> prices)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var access = await CheckAccess(id);
        if (access != null) return access;
        if (prices.Any(price => price.DayOfWeek.HasValue && !Enum.IsDefined(price.DayOfWeek.Value)
            || price.EffectiveFrom > price.EffectiveTo
            || price.EffectiveFrom?.TimeOfDay > TimeSpan.Zero || price.EffectiveTo?.TimeOfDay > TimeSpan.Zero))
            return BadRequest(new { message = "Th? ho?c ng�y hi?u l?c kh�ng h?p l?." });
        var slotIds = prices.Select(price => price.TimeSlotId).Distinct().ToList();
        if (await context.TimeSlots.CountAsync(slot => slotIds.Contains(slot.Id) && slot.Status == "ACTIVE") != slotIds.Count)
            return BadRequest(new { message = "B?ng gi� ch? du?c tham chi?u khung gi? dang ho?t d?ng." });
        var activePrices = prices.Where(price => price.IsActive).ToList();
        if (activePrices.Any(price => activePrices.Any(other => !ReferenceEquals(price, other)
            && price.TimeSlotId == other.TimeSlotId && price.DayOfWeek == other.DayOfWeek
            && (price.EffectiveFrom ?? DateTime.MinValue) <= (other.EffectiveTo ?? DateTime.MaxValue)
            && (other.EffectiveFrom ?? DateTime.MinValue) <= (price.EffectiveTo ?? DateTime.MaxValue))))
            return Conflict(new { message = "C�c b?ng gi� c�ng khung gi? v� th? kh�ng du?c ch?ng ng�y hi?u l?c." });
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

    [Authorize]
    [HttpPost("/api/owner/courts/{id:int}/auto-generate-prices")]
    public async Task<IActionResult> AutoGenerateCourtPrices(int id, [FromBody] AutoGenerateCourtPricesDto dto)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var access = await CheckAccess(id);
        if (access != null) return access;

        var court = await context.Courts
            .Include(c => c.Venue)
            .Include(c => c.Sport)
            .Include(c => c.CourtSchedules)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (court == null) return NotFound();

        var openTime = court.CourtSchedules.FirstOrDefault(s => s.IsActive)?.OpenTime
            ?? court.Venue?.OpenTime
            ?? new TimeSpan(6, 0, 0);

        var closeTime = court.CourtSchedules.FirstOrDefault(s => s.IsActive)?.CloseTime
            ?? (court.Venue?.CloseTime.HasValue == true && court.Venue.CloseTime.Value > openTime ? court.Venue.CloseTime.Value : new TimeSpan(23, 0, 0));

        int duration = dto.DurationMinutes.GetValueOrDefault();
        if (duration <= 0)
        {
            duration = court.Sport?.DefaultMatchDurationMinutes > 0
                ? court.Sport.DefaultMatchDurationMinutes
                : (court.SportId == 1 ? 90 : 60);
        }
        var durationSpan = TimeSpan.FromMinutes(duration);

        var slots = new List<TimeSlot>();
        var cur = openTime;
        while (cur + durationSpan <= closeTime)
        {
            var next = cur + durationSpan;
            var existingSlot = await context.TimeSlots.FirstOrDefaultAsync(s => s.StartTime == cur && s.EndTime == next);
            if (existingSlot == null)
            {
                existingSlot = new TimeSlot { StartTime = cur, EndTime = next, Status = "ACTIVE" };
                context.TimeSlots.Add(existingSlot);
                await context.SaveChangesAsync();
            }
            else if (existingSlot.Status != "ACTIVE")
            {
                existingSlot.Status = "ACTIVE";
                await context.SaveChangesAsync();
            }
            slots.Add(existingSlot);
            cur = next;
        }

        var peakStart = dto.PeakStartTime ?? new TimeSpan(17, 0, 0);
        var peakEnd = dto.PeakEndTime ?? new TimeSpan(21, 0, 0);

        var targetDay = dto.DayOfWeek.HasValue ? (int?)ToDay((DayOfWeek)dto.DayOfWeek.Value) : null;
        var oldPrices = await context.CourtPrices
            .Where(p => p.CourtId == id && (targetDay == null ? p.DayOfWeek == null : p.DayOfWeek == targetDay))
            .ToListAsync();
        context.CourtPrices.RemoveRange(oldPrices);

        var newPrices = new List<CourtPrice>();
        foreach (var slot in slots)
        {
            bool isPeak = slot.StartTime >= peakStart && slot.StartTime < peakEnd;
            decimal price = (isPeak && dto.PeakPrice.HasValue && dto.PeakPrice.Value > 0) ? dto.PeakPrice.Value : dto.BasePrice;

            var cp = new CourtPrice
            {
                CourtId = id,
                TimeSlotId = slot.Id,
                DayOfWeek = targetDay,
                Price = price,
                Status = "ACTIVE",
                CreatedAt = DateTime.UtcNow
            };
            newPrices.Add(cp);
            context.CourtPrices.Add(cp);
        }

        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();

        return Ok(newPrices.Select(ToPrice).ToList());
    }

    [AllowAnonymous]
    [HttpGet("{id:int}/base-slots")]
    [HttpGet("{id:int}/availability-base")]
    public async Task<IActionResult> GetCourtBaseSlots(int id, [FromQuery] DateTime? date)
    {
        if (!date.HasValue || date.Value.TimeOfDay != TimeSpan.Zero) return BadRequest(new { message = "C?n ng�y h?p l? d?ng YYYY-MM-DD." });
        var slots = await BaseSlots(id, date.Value);
        return slots == null ? NotFound() : Ok(slots);
    }

    [AllowAnonymous]
    [HttpGet("{id:int}/availability")]
    public async Task<IActionResult> GetAvailability(int id, [FromQuery] DateTime? date)
    {
        if (!date.HasValue || date.Value.TimeOfDay != TimeSpan.Zero || date.Value.Date < CourtUsageReader.LocalNow.Date || date.Value.Year >= 9999)
            return BadRequest(new { message = "Ng�y tra c?u ph?i t? h�m nay tr? di." });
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
        return reservations.Reservations.Count > 0 ? Conflict(new { message = "S�n c�n booking ho?c l?ch thi d?u chua k?t th�c." }) : null;
    }

    private static string DefaultCourtImage(string? sportName, string? courtName)
    {
        var s = $"{sportName} {courtName}".ToLowerInvariant();
        if (s.Contains("cầu lông") || s.Contains("cau long") || s.Contains("badminton")) return "/images/venue-badminton.png";
        if (s.Contains("tennis") || s.Contains("quần vợt") || s.Contains("quan vot")) return "/images/venue-tennis.png";
        if (s.Contains("bóng rổ") || s.Contains("bong ro") || s.Contains("basketball")) return "/images/venue-basketball.png";
        if (s.Contains("pickleball")) return "/images/venue-pickleball.png";
        return "/images/venue-football.png";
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
