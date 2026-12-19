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
    private static Expression<Func<Court, CourtSummaryDto>> Summary(DateTime date) =>
        court => new CourtSummaryDto
        {
            Id = court.Id,
            Name = court.Name,
            VenueId = court.VenueId,
            VenueName = court.Venue!.Name,
            VenueAddress = court.Venue.Address,
            City = court.Venue.City,
            District = court.Venue.District,
            Ward = court.Venue.Ward,
            SportId = court.SportId,
            SportName = court.Sport != null ? court.Sport.Name : null,
            DefaultMatchDurationMinutes = court.Sport != null ? court.Sport.DefaultMatchDurationMinutes : null,
            ImageUrl = FacilityImage.Resolve(court.ImageUrl),
            CourtType = court.CourtType,
            Capacity = court.Capacity,
            Status = court.Status,
            RecurringEnabled = court.RecurringEnabled,
            OpenPlayEnabled = court.OpenPlayEnabled,
            OpenPlayMaxCapacity = court.OpenPlayMaxCapacity,
            OpenPlayCloseBeforeMinutes = court.OpenPlayCloseBeforeMinutes,
            Description = court.Description,
            IsActive = court.Status != "INACTIVE",
            BasePrice = court.CourtPrices.Where(price => price.Status == "ACTIVE" && price.TimeSlot!.Status == "ACTIVE"
                && (!price.EffectiveFrom.HasValue || price.EffectiveFrom <= date)
                && (!price.EffectiveTo.HasValue || price.EffectiveTo >= date)
                && (price.DayOfWeek == null
                    || price.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek))
                && (price.DayOfWeek != null
                    || !court.CourtPrices.Any(specific => specific.TimeSlotId == price.TimeSlotId
                    && specific.Status == "ACTIVE"
                    && specific.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek)
                    && (!specific.EffectiveFrom.HasValue || specific.EffectiveFrom <= date)
                    && (!specific.EffectiveTo.HasValue || specific.EffectiveTo >= date))))
            .Min(price => (decimal?)price.Price),
            PeakPrice = court.CourtPrices.Where(price => price.IsPeak == true
                && price.Status == "ACTIVE"
                && price.TimeSlot!.Status == "ACTIVE"
                && (!price.EffectiveFrom.HasValue || price.EffectiveFrom <= date)
                && (!price.EffectiveTo.HasValue || price.EffectiveTo >= date)
                && (price.DayOfWeek == null
                    || price.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek))
                && (price.DayOfWeek != null
                    || !court.CourtPrices.Any(specific => specific.TimeSlotId == price.TimeSlotId
                    && specific.Status == "ACTIVE"
                    && specific.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek)
                    && (!specific.EffectiveFrom.HasValue || specific.EffectiveFrom <= date)
                    && (!specific.EffectiveTo.HasValue || specific.EffectiveTo >= date))))
            .Max(price => (decimal?)price.Price),
            MinPrice = court.CourtPrices.Where(price => price.Status == "ACTIVE" && price.TimeSlot!.Status == "ACTIVE"
                && (!price.EffectiveFrom.HasValue || price.EffectiveFrom <= date)
                && (!price.EffectiveTo.HasValue || price.EffectiveTo >= date)
                && (price.DayOfWeek == null
                    || price.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek))
                && (price.DayOfWeek != null
                    || !court.CourtPrices.Any(specific => specific.TimeSlotId == price.TimeSlotId
                    && specific.Status == "ACTIVE"
                    && specific.DayOfWeek == (date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek)
                    && (!specific.EffectiveFrom.HasValue || specific.EffectiveFrom <= date)
                    && (!specific.EffectiveTo.HasValue || specific.EffectiveTo >= date))))
            .Min(price => (decimal?)price.Price)
        };

    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<PagedResponse<CourtSummaryDto>>> GetCourts([FromQuery] CourtQueryParameters filters)
    {
        if (filters.MinPrice > filters.MaxPrice)
        {
            return BadRequest(new { message = "Giá tối thiểu phải nhỏ hơn hoặc bằng giá tối đa." });
        }
        if ((filters.OnlyAvailable || filters.StartTime.HasValue || filters.EndTime.HasValue) && !filters.Date.HasValue
            || filters.Date.HasValue
                && (filters.Date.Value.Date < CourtUsageReader.LocalNow.Date
                || filters.Date.Value.TimeOfDay != TimeSpan.Zero
                || filters.Date.Value.Year >= 9999)
            || filters.StartTime.HasValue != filters.EndTime.HasValue
            || filters.StartTime.HasValue && !ValidRange(filters.StartTime.Value, filters.EndTime!.Value))
        {
            return BadRequest(new { message = "Cần ngày từ hôm nay và khoảng giờ hợp lệ để lọc lịch sân." });
        }
        var query = context.Courts.Where(court => court.Status != "INACTIVE"
            && court.Venue!.Status == "ACTIVE" && court.Sport!.Status == "ACTIVE");
        if (!string.IsNullOrWhiteSpace(filters.Keyword))
        {
            var keyword = filters.Keyword.Trim();
            query = query.Where(court => court.Name.Contains(keyword) || court.Venue!.Name.Contains(keyword)
                || court.Venue.Address.Contains(keyword));
        }
        if (filters.VenueId.HasValue)
        {
            query = query.Where(court => court.VenueId == filters.VenueId);
        }
        if (filters.SportId.HasValue)
        {
            query = query.Where(court => court.SportId == filters.SportId);
        }
        if (!string.IsNullOrWhiteSpace(filters.City))
        {
            query = query.Where(court => court.Venue!.City == filters.City);
        }
        if (!string.IsNullOrWhiteSpace(filters.District))
        {
            query = query.Where(court => court.Venue!.District == filters.District);
        }
        if (!string.IsNullOrWhiteSpace(filters.Ward))
        {
            query = query.Where(court => court.Venue!.Ward == filters.Ward);
        }
        if (!string.IsNullOrWhiteSpace(filters.CourtType))
        {
            query = query.Where(court => court.CourtType == filters.CourtType);
        }
        if (filters.MinCapacity.HasValue)
        {
            query = query.Where(court => court.Capacity >= filters.MinCapacity);
        }
        var priceDate = filters.Date ?? CourtUsageReader.LocalNow.Date;
        var priceDay = ToDay(priceDate.DayOfWeek);
        if (!filters.Date.HasValue && (filters.MinPrice.HasValue || filters.MaxPrice.HasValue))
        {
            query = query.Where(court => court.CourtPrices.Any(price => price.Status == "ACTIVE"
                && price.TimeSlot!.Status == "ACTIVE"
                && (!price.EffectiveFrom.HasValue || price.EffectiveFrom <= priceDate)
                && (!price.EffectiveTo.HasValue || price.EffectiveTo >= priceDate)
                && (price.DayOfWeek == null || price.DayOfWeek == priceDay)
                && (price.DayOfWeek != null
                    || !court.CourtPrices.Any(specific => specific.TimeSlotId == price.TimeSlotId
                    && specific.Status == "ACTIVE"
                    && specific.DayOfWeek == priceDay
                    && (!specific.EffectiveFrom.HasValue || specific.EffectiveFrom <= priceDate)
                    && (!specific.EffectiveTo.HasValue || specific.EffectiveTo >= priceDate)))
                && (!filters.MinPrice.HasValue || price.Price >= filters.MinPrice)
                && (!filters.MaxPrice.HasValue || price.Price <= filters.MaxPrice)));
        }
        if (filters.Date.HasValue)
        {
            var matchingIds = new List<int>();
            foreach (var courtId in await query.Select(court => court.Id).ToListAsync())
            {
                var slots = await BaseSlots(courtId, filters.Date.Value);
                if (slots == null || slots.Count == 0)
                {
                    continue;
                }
                var candidates = slots
                    .Where(slot => (!filters.StartTime.HasValue
                            || slot.StartTime >= filters.StartTime
                            && slot.EndTime <= filters.EndTime)
                        && (!filters.MinPrice.HasValue
                            || slot.Price >= filters.MinPrice)
                        && (!filters.MaxPrice.HasValue
                            || slot.Price <= filters.MaxPrice))
                    .ToList();
                if (candidates.Count == 0)
                {
                    continue;
                }
                if (filters.OnlyAvailable)
                {
                    var reservations = await usage.ReadAsync(
                        courtId,
                        filters.Date.Value,
                        filters.Date.Value.AddDays(1));
                    if (!reservations.IsKnown)
                    {
                        return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
                    }
                    candidates = candidates
                        .Where(slot => filters.Date.Value + slot.StartTime > CourtUsageReader.LocalNow
                            && !reservations.Reservations.Any(reservation => filters.Date.Value + slot.StartTime < reservation.End
                            && filters.Date.Value + slot.EndTime > reservation.Start))
                        .ToList();
                }
                if (candidates.Count > 0)
                {
                    matchingIds.Add(courtId);
                }
            }
            query = query.Where(court => matchingIds.Contains(court.Id));
        }
        var count = await query.CountAsync();
        var summaries = query.Select(Summary(priceDate));
        summaries = filters.SortBy?.ToLowerInvariant() switch
        {
            "name" => summaries.OrderBy(court => court.Name).ThenBy(court => court.Id),
            "name_desc" => summaries.OrderByDescending(court => court.Name).ThenBy(court => court.Id),
            "price_asc" => summaries
                .OrderBy(court => court.MinPrice == null)
                .ThenBy(court => court.MinPrice)
                .ThenBy(court => court.Id),
            "price_desc" => summaries
                .OrderBy(court => court.MinPrice == null)
                .ThenByDescending(court => court.MinPrice)
                .ThenBy(court => court.Id),
            _ => summaries.OrderByDescending(court => court.Id)
        };
        return Ok(new PagedResponse<CourtSummaryDto>
        {
            Items = await summaries
                .Skip((filters.PageNumber - 1) * filters.PageSize)
                .Take(filters.PageSize)
                .ToListAsync(),
            TotalItems = count,
            Page = filters.PageNumber,
            Size = filters.PageSize,
            TotalPages = (int)Math.Ceiling((double)count / filters.PageSize)
        });
    }

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public async Task<ActionResult<CourtDetailDto>> GetCourt(int id)
    {
        var court = await context.Courts
            .Include(court => court.Venue)
            .Include(court => court.CourtSchedules)
            .Include(court => court.Sport)
            .Include(court => court.CourtPrices)
            .ThenInclude(price => price.TimeSlot)
            .FirstOrDefaultAsync(court => court.Id == id
                && court.Status != "INACTIVE"
                && court.Venue!.Status == "ACTIVE");
        if (court == null)
        {
            return NotFound();
        }
        return Ok(new CourtDetailDto
        {
            Id = court.Id,
            Name = court.Name,
            VenueId = court.VenueId,
            VenueName = court.Venue!.Name,
            VenueAddress = court.Venue.Address,
            City = court.Venue.City,
            District = court.Venue.District,
            Ward = court.Venue.Ward,
            SportId = court.SportId,
            SportName = court.Sport != null ? court.Sport.Name : null,
            DefaultMatchDurationMinutes = court.Sport != null ? court.Sport.DefaultMatchDurationMinutes : null,
            ImageUrl = FacilityImage.Resolve(court.ImageUrl),
            CourtType = court.CourtType,
            Capacity = court.Capacity,
            Status = court.Status,
            RecurringEnabled = court.RecurringEnabled,
            OpenPlayEnabled = court.OpenPlayEnabled,
            OpenPlayMaxCapacity = court.OpenPlayMaxCapacity,
            OpenPlayCloseBeforeMinutes = court.OpenPlayCloseBeforeMinutes,
            IsActive = court.Status != "INACTIVE",
            Description = court.Description,
            Schedules = court.CourtSchedules.Select(ToSchedule).ToList(),
            Prices = court.CourtPrices
                .Where(price => price.Status == "ACTIVE"
                    && price.TimeSlot?.Status == "ACTIVE")
                .Select(ToPrice)
                .ToList()
        });
    }

    [Authorize(Policy = Permissions.ViewCourts)]
    [HttpGet("/api/owner/courts")]
    public async Task<IActionResult> GetManagedCourts([FromQuery] int? venueId)
    {
        if ((!VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER")))
        {
            return Forbid();
        }
        var ownerId = VenueAccess.UserId(User);
        var query = context.Courts.AsQueryable();
        if (!VenueAccess.IsAdmin(User))
        {
            query = query.Where(court => court.Venue!.OwnerId == ownerId);
        }
        if (venueId.HasValue)
        {
            query = query.Where(court => court.VenueId == venueId);
        }
        return Ok(await query
            .OrderBy(court => court.Name)
            .Select(Summary(CourtUsageReader.LocalNow.Date))
            .ToListAsync());
    }

    private IQueryable<Court> AssignedStaffCourts()
    {
        var userId = VenueAccess.UserId(User);
        var venues = ContractVenueScope.StaffVenues(context, userId, DateTime.UtcNow);
        return context.Courts.Where(court => venues.Contains(court.VenueId));
    }

    [Authorize(Policy = Permissions.ViewCourts)]
    [HttpGet("/api/staff/courts")]
    public async Task<IActionResult> GetAssignedCourts([FromQuery] int? venueId)
    {
        if (!VenueAccess.HasRole(User, "STAFF"))
        {
            return Forbid();
        }
        var query = AssignedStaffCourts();
        if (venueId.HasValue)
        {
            query = query.Where(court => court.VenueId == venueId);
        }
        return Ok(await query
            .OrderBy(court => court.Name)
            .Select(Summary(CourtUsageReader.LocalNow.Date))
            .ToListAsync());
    }

    [Authorize(Policy = Permissions.ViewCourts)]
    [HttpGet("/api/staff/courts/{id:int}/prices")]
    public async Task<IActionResult> GetAssignedCourtPrices(int id)
    {
        if (!VenueAccess.HasRole(User, "STAFF") || !await AssignedStaffCourts().AnyAsync(court => court.Id == id))
        {
            return Forbid();
        }
        return await ReadCourtPrices(id);
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [RequireOwnerEntitlement]
    [HttpPost("/api/owner/courts")]
    public async Task<IActionResult> CreateCourt(CreateCourtDto dto)
    {
        if (dto.Status is not ("AVAILABLE" or "MAINTENANCE" or "UNAVAILABLE" or "INACTIVE"))
        {
            return BadRequest(new { message = "Trạng thái sân không hợp lệ." });
        }
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;
        var sport = transaction is null
            ? await context.Sports.FindAsync(dto.SportId)
            : await RankSeasonWriteLock.FindAsync(context, dto.SportId);
        var venue = await context.Venues.FindAsync(dto.VenueId);
        if (venue == null)
        {
            return NotFound();
        }
        if (!VenueAccess.CanManage(User, venue.OwnerId))
        {
            return Forbid();
        }
        if (venue.Status != "ACTIVE" || sport?.Status != "ACTIVE")
        {
            return BadRequest(new { message = "Cơ sở hoặc môn thể thao không hoạt động." });
        }
        if (!CourtScheduleDefaults.ValidHours(venue.OpenTime, venue.CloseTime))
        {
            return BadRequest(new { message = CourtScheduleDefaults.MissingVenueHours });
        }
        var court = new Court
        {
            VenueId = dto.VenueId,
            SportId = dto.SportId,
            Name = dto.Name.Trim(),
            Description = dto.Description,
            ImageUrl = FacilityImage.Resolve(dto.ImageUrl),
            CourtType = dto.CourtType,
            Capacity = dto.Capacity,
            OpenPlayEnabled = dto.OpenPlayEnabled ?? true,
            OpenPlayMaxCapacity = dto.OpenPlayMaxCapacity ?? 100,
            OpenPlayCloseBeforeMinutes = dto.OpenPlayCloseBeforeMinutes ?? 0,
            Status = dto.Status ?? "AVAILABLE"
        };
        context.Courts.Add(court);
        context.CourtSchedules.AddRange(CourtScheduleDefaults.FromVenue(court, venue));
        await context.SaveChangesAsync();
        var openTime = venue.OpenTime!.Value;
        var closeTime = venue.CloseTime!.Value;

        // 2. Tự động cấu hình khung giờ linh hoạt theo môn thể thao của sân
        int matchDuration = sport.DefaultMatchDurationMinutes > 0 ? sport.DefaultMatchDurationMinutes : 60;
        var durationSpan = TimeSpan.FromMinutes(matchDuration);

        var activeSlots = await context.TimeSlots.Where(t => t.Status == "ACTIVE").ToListAsync();
        var durationSlots = activeSlots
            .Where(t => Math.Abs((t.EndTime - t.StartTime).TotalMinutes - matchDuration) < 1)
            .OrderBy(t => t.StartTime)
            .ToList();

        // Nếu chưa có sẵn khung giờ đúng độ dài môn này trong DB, tự động sinh bộ khung giờ phù hợp
        if (dto.BasePrice.HasValue && durationSlots.Count == 0)
        {
            var cur = openTime;
            while (cur + durationSpan <= closeTime)
            {
                var next = cur + durationSpan;
                var existing = await context.TimeSlots.FirstOrDefaultAsync(s => s.StartTime == cur
                    && s.EndTime == next);
                if (existing == null)
                {
                    existing = new TimeSlot
                    {
                        StartTime = cur,
                        EndTime = next,
                        Status = "ACTIVE"
                    };
                    context.TimeSlots.Add(existing);
                    await context.SaveChangesAsync();
                }
                durationSlots.Add(existing);
                cur = next;
            }
        }

        // 3. Tự động sinh CourtPrices cho sân này theo đúng giá người dùng nhập
        decimal basePrice = dto.BasePrice ?? 0m;
        decimal peakPrice = dto.PeakPrice ?? basePrice;
        foreach (var slot in durationSlots.Where(slot => dto.BasePrice.HasValue && slot.Status == "ACTIVE"
            && slot.StartTime >= openTime && slot.EndTime <= closeTime))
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
                IsPeak = slot.StartTime >= new TimeSpan(17, 0, 0) && slot.StartTime < new TimeSpan(21, 0, 0),
                PeakStartTime = new TimeSpan(17, 0, 0),
                PeakEndTime = new TimeSpan(21, 0, 0),
                Status = "ACTIVE",
                CreatedAt = DateTime.UtcNow
            });
        }

        await context.SaveChangesAsync();
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }
        return CreatedAtAction(
            nameof(GetCourt),
            new
            {
                id = court.Id
            },
            await context.Courts
            .Where(item => item.Id == court.Id)
            .Select(Summary(CourtUsageReader.LocalNow.Date))
            .SingleAsync());
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [RequireOwnerEntitlement]
    [HttpPut("/api/owner/courts/{id:int}")]
    public async Task<IActionResult> UpdateCourt(int id, UpdateCourtDto dto)
    {
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? scope;
        try
        {
            scope = await CourtWriteLock.BeginAsync(context, id, targetSportId: dto.SportId);
        }
        catch (BookingRequestException exception)
        {
            return Conflict(new { message = exception.Message });
        }
        await using var transaction = scope;
        var court = await context.Courts
            .Include(court => court.Venue)
            .FirstOrDefaultAsync(court => court.Id == id);
        if (court == null)
        {
            return NotFound();
        }
        if (!VenueAccess.CanManage(User, court.Venue!.OwnerId))
        {
            return Forbid();
        }
        if (dto.SportId.HasValue && dto.SportId != court.SportId)
        {
            if (!await context.Sports.AnyAsync(sport => sport.Id == dto.SportId && sport.Status == "ACTIVE"))
            {
                return BadRequest(new { message = "Mon the thao khong hoat dong." });
            }
            var history = await usage.HasCourtHistoryAsync(id);
            if (!history.HasValue)
            {
                return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
            }
            if (history.Value)
            {
                return Conflict(new
                {
                    message = "Khong doi mon cua san da co Booking/Match. Hay tao san moi de bao toan lich su."
                });
            }
        }
        if (dto.Status is not null && dto.Status is not ("AVAILABLE" or "MAINTENANCE" or "UNAVAILABLE" or "INACTIVE"))
        {
            return BadRequest(new { message = "Trạng thái sân không hợp lệ." });
        }
        var status = dto.Status ?? court.Status;
        if (status != court.Status)
        {
            if (await context.CourtUseSessions.AnyAsync(session => session.ActiveCourtId == id))
            {
                return Conflict(new { message = "Cần kết thúc phiên sử dụng sân trước khi đổi trạng thái." });
            }
            if (status != "AVAILABLE")
            {
                var error = await CheckUnused(id);
                if (error != null)
                {
                    return error;
                }
            }
        }
        if (dto.SportId.HasValue)
        {
            court.SportId = dto.SportId.Value;
        }
        court.Name = dto.Name.Trim();
        court.Description = dto.Description;
        court.ImageUrl = FacilityImage.Resolve(dto.ImageUrl);
        court.CourtType = dto.CourtType;
        court.Capacity = dto.Capacity;
        court.Status = status;
        court.OpenPlayEnabled = dto.OpenPlayEnabled ?? court.OpenPlayEnabled;
        court.OpenPlayMaxCapacity = dto.OpenPlayMaxCapacity ?? court.OpenPlayMaxCapacity;
        court.OpenPlayCloseBeforeMinutes = dto.OpenPlayCloseBeforeMinutes ?? court.OpenPlayCloseBeforeMinutes;
        court.UpdatedAt = DateTime.UtcNow;
        if (dto.BasePrice.HasValue || dto.PeakPrice.HasValue)
        {
            var existingPrices = await context.CourtPrices
                .Include(p => p.TimeSlot)
                .Where(p => p.CourtId == id
                    && p.Status == "ACTIVE")
                .ToListAsync();
            foreach (var p in existingPrices)
            {
                bool isPeak = p.IsPeak ?? (p.TimeSlot != null
                    && p.TimeSlot.StartTime >= new TimeSpan(
                    17,
                    0,
                    0)
                    && p.TimeSlot.StartTime < new TimeSpan(
                    21,
                    0,
                    0));
                if (isPeak && dto.PeakPrice.HasValue)
                {
                    p.Price = dto.PeakPrice.Value;
                }
                else if (!isPeak && dto.BasePrice.HasValue)
                {
                    p.Price = dto.BasePrice.Value;
                }
            }
        }
        await context.SaveChangesAsync();
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }
        return NoContent();
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [RequireOwnerEntitlement]
    [HttpDelete("/api/owner/courts/{id:int}")]
    public async Task<IActionResult> DeleteCourt(int id)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var court = await context.Courts.Include(item => item.Venue)
            .Include(item => item.CourtSchedules).Include(item => item.CourtPrices)
            .SingleOrDefaultAsync(item => item.Id == id);
        if (court is null)
        {
            return NotFound();
        }
        if (!VenueAccess.CanManage(User, court.Venue!.OwnerId))
        {
            return Forbid();
        }
        var history = await usage.HasCourtHistoryAsync(id);
        if (history is null)
        {
            return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
        }
        if (history.Value || await context.CourtUseSessions.AnyAsync(session => session.CourtId == id))
        {
            return Conflict(new
            {
                message = "Sân đã có dữ liệu đặt sân, thi đấu hoặc sử dụng nên không thể xóa."
            });
        }
        context.CourtSchedules.RemoveRange(court.CourtSchedules);
        context.CourtPrices.RemoveRange(court.CourtPrices);
        context.Courts.Remove(court);
        await context.SaveChangesAsync();
        if (transaction is not null)
        {
            await transaction.CommitAsync();
        }
        return NoContent();
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [RequireOwnerEntitlement]
    [HttpPut("/api/owner/courts/{id:int}/status")]
    public async Task<IActionResult> ToggleCourtStatus(int id, [FromQuery] bool isActive)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var court = await context.Courts
            .Include(court => court.Venue)
            .FirstOrDefaultAsync(court => court.Id == id);
        if (court == null)
        {
            return NotFound();
        }
        if (!VenueAccess.CanManage(User, court.Venue!.OwnerId))
        {
            return Forbid();
        }
        if (!isActive && court.Status != "INACTIVE")
        {
            var error = await CheckUnused(id);
            if (error != null)
            {
                return error;
            }
        }
        court.Status = isActive ? "AVAILABLE" : "INACTIVE";
        court.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }
        return NoContent();
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpGet("/api/owner/courts/{id:int}/schedule")]
    public async Task<IActionResult> GetCourtSchedule(int id)
    {
        var access = await CheckAccess(id);
        if (access != null)
        {
            return access;
        }
        return Ok((await context.CourtSchedules
            .Where(schedule => schedule.CourtId == id)
            .OrderBy(schedule => schedule.DayOfWeek)
            .ToListAsync()).Select(ToSchedule));
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [RequireOwnerEntitlement]
    [HttpPut("/api/owner/courts/{id:int}/schedule")]
    public async Task<IActionResult> UpdateCourtSchedule(
        int id,
        List<SetCourtScheduleDto> schedules,
        [FromQuery] bool initializeFromVenue = false)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var access = await CheckAccess(id);
        if (access != null)
        {
            return access;
        }
        var existing = await context.CourtSchedules
            .Where(schedule => schedule.CourtId == id)
            .ToListAsync();
        if (initializeFromVenue)
        {
            if (schedules.Count != 0)
            {
                return BadRequest(new
                {
                    message = "Chọn khởi tạo theo giờ cơ sở hoặc gửi lịch tự cấu hình."
                });
            }
            if (existing.Count != 0)
            {
                return Conflict(new
                {
                    message = "Sân đã có lịch tuần. Hãy tải lại để xem cấu hình hiện tại."
                });
            }
            var court = await context.Courts
                .Include(item => item.Venue)
                .SingleAsync(item => item.Id == id);
            var venue = court.Venue!;
            if (!CourtScheduleDefaults.ValidHours(venue.OpenTime, venue.CloseTime))
            {
                return BadRequest(new { message = CourtScheduleDefaults.MissingVenueHours });
            }
            context.CourtSchedules.AddRange(CourtScheduleDefaults.FromVenue(court, venue));
            await context.SaveChangesAsync();
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
            return NoContent();
        }
        if (schedules.Count > 7 || schedules
            .GroupBy(schedule => schedule.DayOfWeek)
            .Any(group => group.Count() > 1)
            || schedules.Any(schedule => !Enum.IsDefined(schedule.DayOfWeek)
                || !schedule.IsClosed
                && !ValidRange(schedule.OpenTime, schedule.CloseTime)))
        {
            return BadRequest(new
            {
                message = "Mỗi thứ chỉ có một lịch, giờ phải hợp lệ trong khoảng 00:00 đến 24:00."
            });
        }        // Preserve an explicit all-week closure so legacy initialization cannot reopen it.
        if (schedules.Count == 0)
        {
            schedules = Enum.GetValues<DayOfWeek>().Select(day => new SetCourtScheduleDto
            {
                DayOfWeek = day,
                IsClosed = true
            }).ToList();
        }
        var reducesAvailability = existing.Any(old => old.IsActive
            && !schedules.Any(next =>
            !next.IsClosed
                && ToDay(next.DayOfWeek) == old.DayOfWeek
                && next.OpenTime <= old.OpenTime
                && next.CloseTime >= old.CloseTime));
        if (reducesAvailability)
        {
            var reservations = await usage.ReadAsync(id, CourtUsageReader.LocalNow);
            if (!reservations.IsKnown)
            {
                return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
            }
            if (reservations.Reservations.Any(reservation => !schedules.Any(schedule => !schedule.IsClosed
                && schedule.DayOfWeek == reservation.Start.DayOfWeek
                && CourtScheduleDefaults.Covers(reservation, schedule.OpenTime, schedule.CloseTime))))
            {
                return Conflict(new
                {
                    message = "Lịch mới ảnh hưởng booking hoặc trận đấu đã được ghi nhận."
                });
            }
        }
        context.CourtSchedules.RemoveRange(existing.Where(old => !schedules.Any(next => ToDay(next.DayOfWeek) == old.DayOfWeek)));
        foreach (var schedule in schedules)
        {
            var saved = existing.FirstOrDefault(old => old.DayOfWeek == ToDay(schedule.DayOfWeek));
            if (saved == null)
            {
                saved = new CourtSchedule
                {
                    CourtId = id,
                    DayOfWeek = ToDay(schedule.DayOfWeek)
                };
                context.CourtSchedules.Add(saved);
            }
            var validHours = ValidRange(schedule.OpenTime, schedule.CloseTime);
            var open = validHours ? schedule.OpenTime : saved.OpenTime;
            var close = validHours ? schedule.CloseTime : saved.CloseTime;
            if (saved.Id != 0
                && saved.OpenTime == open
                && saved.CloseTime == close
                && saved.IsActive == !schedule.IsClosed)
            {
                continue;
            }
            saved.OpenTime = open;
            saved.CloseTime = close;
            saved.IsActive = !schedule.IsClosed;
            saved.UpdatedAt = DateTime.UtcNow;
        }
        await context.SaveChangesAsync();
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }
        return NoContent();
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpGet("/api/owner/courts/{id:int}/prices")]
    public async Task<IActionResult> GetCourtPrices(int id)
    {
        var access = await CheckAccess(id);
        if (access != null)
        {
            return access;
        }
        return await ReadCourtPrices(id);
    }

    private async Task<IActionResult> ReadCourtPrices(int id)
    {
        return Ok((await context.CourtPrices
            .Include(price => price.TimeSlot)
            .Where(price => price.CourtId == id)
            .OrderBy(price => price.TimeSlot!.StartTime)
            .ToListAsync()).Select(ToPrice));
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [RequireOwnerEntitlement]
    [HttpPut("/api/owner/courts/{id:int}/prices")]
    public async Task<IActionResult> UpdateCourtPrices(int id, List<SetCourtPriceDto> prices)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var access = await CheckAccess(id);
        if (access != null)
        {
            return access;
        }
        if (prices.Any(price => price.Price < 0 || price.Price > 9999999999m || price.TimeSlotId <= 0
            || price.DayOfWeek.HasValue && !Enum.IsDefined(price.DayOfWeek.Value)
            || price.EffectiveFrom > price.EffectiveTo
            || price.EffectiveFrom?.TimeOfDay > TimeSpan.Zero || price.EffectiveTo?.TimeOfDay > TimeSpan.Zero))
        {
            return BadRequest(new { message = "Thứ, giá hoặc ngày hiệu lực không hợp lệ." });
        }
        var slotIds = prices.Select(price => price.TimeSlotId).Distinct().ToList();
        if (await context.TimeSlots.CountAsync(slot => slotIds.Contains(slot.Id)
            && slot.Status == "ACTIVE") != slotIds.Count)
        {
            return BadRequest(new { message = "Bảng giá chỉ được tham chiếu khung giờ đang hoạt động." });
        }
        var activePrices = prices.Where(price => price.IsActive).ToList();
        if (activePrices.Any(price => activePrices.Any(other => !ReferenceEquals(price, other)
            && price.TimeSlotId == other.TimeSlotId && price.DayOfWeek == other.DayOfWeek
            && (price.EffectiveFrom ?? DateTime.MinValue) <= (other.EffectiveTo ?? DateTime.MaxValue)
            && (other.EffectiveFrom ?? DateTime.MinValue) <= (price.EffectiveTo ?? DateTime.MaxValue))))
        {
            return Conflict(new
            {
                message = "Các bảng giá cùng khung giờ và thứ không được chồng ngày hiệu lực."
            });
        }
        var existing = await context.CourtPrices.Where(price => price.CourtId == id).ToListAsync();
        var timeSlots = await context.TimeSlots
            .Where(slot => slotIds.Contains(slot.Id))
            .ToDictionaryAsync(slot => slot.Id);
        var replacements = new List<CourtPrice>();
        foreach (var price in prices)
        {
            var day = price.DayOfWeek.HasValue ? (int?)ToDay(price.DayOfWeek.Value) : null;
            var candidates = existing
                .Where(old => old.TimeSlotId == price.TimeSlotId && old.DayOfWeek == day)
                .ToList();
            var exact = candidates
                .Where(old => old.EffectiveFrom == price.EffectiveFrom
                    && old.EffectiveTo == price.EffectiveTo)
                .ToList();
            if (exact.Count > 0)
            {
                candidates = exact;
            }
            if (!price.PeakStartTime.HasValue && !price.PeakEndTime.HasValue
                && candidates.Select(old => new
                {
                    old.IsPeak,
                    old.PeakStartTime,
                    old.PeakEndTime
                }).Distinct().Count() > 1)
            {
                return Conflict(new
                {
                    message = "Có nhiều cấu hình cao điểm cũ. Cần chỉ định rõ cấu hình cho khoảng hiệu lực mới."
                });
            }
            var previous = candidates.FirstOrDefault();
            var start = price.PeakStartTime ?? previous?.PeakStartTime;
            var end = price.PeakEndTime ?? previous?.PeakEndTime;
            if (price.PeakStartTime.HasValue != price.PeakEndTime.HasValue || start.HasValue != end.HasValue
                || start.HasValue && !ValidRange(start.Value, end!.Value))
            {
                return BadRequest(new
                {
                    message = "Cần đủ giờ bắt đầu/kết thúc cao điểm hợp lệ, tối đa 24:00."
                });
            }
            var slot = timeSlots[price.TimeSlotId];
            var expectedPeak = start.HasValue ? (bool?)(slot.StartTime >= start && slot.StartTime < end) : null;
            if (price.IsPeak.HasValue && expectedPeak.HasValue && price.IsPeak != expectedPeak)
            {
                return BadRequest(new { message = "Cờ cao điểm không khớp khoảng giờ đã cấu hình." });
            }
            replacements.Add(new CourtPrice
            {
                CourtId = id,
                TimeSlotId = price.TimeSlotId,
                DayOfWeek = day,
                Price = price.Price,
                EffectiveFrom = price.EffectiveFrom,
                EffectiveTo = price.EffectiveTo,
                IsPeak = price.IsPeak ?? expectedPeak ?? previous?.IsPeak,
                PeakStartTime = start,
                PeakEndTime = end,
                Status = price.IsActive ? "ACTIVE" : "INACTIVE"
            });
        }
        var configured = replacements
            .Where(price => price.Status == "ACTIVE" && price.PeakStartTime.HasValue)
            .ToList();
        if (configured.Any(price => configured.Any(other => price.DayOfWeek == other.DayOfWeek
            && (price.PeakStartTime != other.PeakStartTime || price.PeakEndTime != other.PeakEndTime)
            && (price.EffectiveFrom ?? DateTime.MinValue) <= (other.EffectiveTo ?? DateTime.MaxValue)
            && (other.EffectiveFrom ?? DateTime.MinValue) <= (price.EffectiveTo ?? DateTime.MaxValue))))
        {
            return Conflict(new
            {
                message = "Cấu hình cao điểm cùng thứ không được mâu thuẫn trong khoảng hiệu lực chồng nhau."
            });
        }
        context.CourtPrices.RemoveRange(existing);
        context.CourtPrices.AddRange(replacements);
        await context.SaveChangesAsync();
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }
        return NoContent();
    }

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [RequireOwnerEntitlement]
    [HttpPost("/api/owner/courts/{id:int}/auto-generate-prices")]
    public async Task<IActionResult> AutoGenerateCourtPrices(
        int id,
        [FromBody] AutoGenerateCourtPricesDto dto)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var access = await CheckAccess(id);
        if (access != null)
        {
            return access;
        }
        var court = await context.Courts
            .Include(c => c.Venue)
            .Include(c => c.Sport)
            .Include(c => c.CourtSchedules)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (court == null)
        {
            return NotFound();
        }
        if (dto.DayOfWeek is < 0 or > 6 || dto.DurationMinutes is <= 0 or > 1440
            || dto.BasePrice < 0 || dto.BasePrice > 9999999999m || dto.PeakPrice < 0 || dto.PeakPrice > 9999999999m)
        {
            return BadRequest(new { message = "Thứ, thời lượng hoặc giá không hợp lệ." });
        }
        var peakStart = dto.PeakStartTime ?? new TimeSpan(17, 0, 0);
        var peakEnd = dto.PeakEndTime ?? new TimeSpan(21, 0, 0);
        var hasPeakConfiguration = dto.PeakStartTime.HasValue || dto.PeakPrice.HasValue;
        if (dto.PeakStartTime.HasValue != dto.PeakEndTime.HasValue || !ValidRange(peakStart, peakEnd))
        {
            return BadRequest(new { message = "Khoảng giờ cao điểm không hợp lệ." });
        }
        var targetDay = dto.DayOfWeek.HasValue ? (int?)ToDay((DayOfWeek)dto.DayOfWeek.Value) : null;
        var schedules = court.CourtSchedules
            .Where(schedule => targetDay == null ? schedule.IsActive : schedule.DayOfWeek == targetDay)
            .ToList();
        if (schedules.Count == 0 || schedules.Any(schedule => !schedule.IsActive))
        {
            return BadRequest(new { message = "Cần lịch hoạt động hợp lệ cho ngày áp dụng." });
        }
        var openTime = schedules.Max(schedule => schedule.OpenTime);
        var closeTime = schedules.Min(schedule => schedule.CloseTime);
        var duration = dto.DurationMinutes ?? court.Sport?.DefaultMatchDurationMinutes ?? 60;
        if (duration <= 0 || duration > 1440 || !ValidRange(openTime, closeTime)
            || TimeSpan.FromMinutes(duration) > closeTime - openTime)
        {
            return BadRequest(new
            {
                message = "Không có khung giờ hợp lệ; bảng giá hiện tại được giữ nguyên."
            });
        }
        var durationSpan = TimeSpan.FromMinutes(duration);

        var slots = new List<TimeSlot>();
        var cur = openTime;
        while (cur + durationSpan <= closeTime)
        {
            var next = cur + durationSpan;
            var existingSlot = await context.TimeSlots.FirstOrDefaultAsync(s => s.StartTime == cur
                && s.EndTime == next);
            if (existingSlot == null)
            {
                existingSlot = new TimeSlot
                {
                    StartTime = cur,
                    EndTime = next,
                    Status = "ACTIVE"
                };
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

        if (slots.Count == 0)
        {
            return BadRequest(new
            {
                message = "Không có khung giờ hợp lệ; bảng giá hiện tại được giữ nguyên."
            });
        }
        var oldPrices = await context.CourtPrices
            .Where(p => p.CourtId == id && (targetDay == null ? p.DayOfWeek == null : p.DayOfWeek == targetDay))
            .ToListAsync();
        context.CourtPrices.RemoveRange(oldPrices);

        var newPrices = new List<CourtPrice>();
        foreach (var slot in slots)
        {
            bool isPeak = hasPeakConfiguration && slot.StartTime >= peakStart && slot.StartTime < peakEnd;
            decimal price = (isPeak && dto.PeakPrice.HasValue) ? dto.PeakPrice.Value : dto.BasePrice;

            var cp = new CourtPrice
            {
                CourtId = id,
                TimeSlotId = slot.Id,
                DayOfWeek = targetDay,
                Price = price,
                IsPeak = isPeak,
                PeakStartTime = hasPeakConfiguration ? peakStart : null,
                PeakEndTime = hasPeakConfiguration ? peakEnd : null,
                Status = "ACTIVE",
                CreatedAt = DateTime.UtcNow
            };
            newPrices.Add(cp);
            context.CourtPrices.Add(cp);
        }

        await context.SaveChangesAsync();
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }
        return Ok(newPrices.Select(ToPrice).ToList());
    }

    [AllowAnonymous]
    [HttpGet("{id:int}/base-slots")]
    [HttpGet("{id:int}/availability-base")]
    public async Task<IActionResult> GetCourtBaseSlots(int id, [FromQuery] DateTime? date)
    {
        if (!date.HasValue || date.Value.TimeOfDay != TimeSpan.Zero)
        {
            return BadRequest(new { message = "Cần ngày hợp lệ dạng YYYY-MM-DD." });
        }
        var slots = await BaseSlots(id, date.Value);
        return slots == null ? NotFound() : Ok(slots);
    }

    [AllowAnonymous]
    [HttpGet("{id:int}/availability")]
    public async Task<IActionResult> GetAvailability(int id, [FromQuery] DateTime? date)
    {
        if (!date.HasValue || date.Value.TimeOfDay != TimeSpan.Zero || date.Value.Year >= 9999)
        {
            return BadRequest(new
            {
                message = "Ngày tra cứu phải hợp lệ, dạng YYYY-MM-DD và năm nhỏ hơn 9999."
            });
        }
        var slots = await BaseSlots(id, date.Value);
        if (slots == null)
        {
            return NotFound();
        }
        if (slots.Count == 0)
        {
            return Ok(slots);
        }
        var reservations = await usage.ReadAsync(id, date.Value, date.Value.AddDays(1));
        if (!reservations.IsKnown)
        {
            return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
        }
        var now = CourtUsageReader.LocalNow;
        foreach (var slot in slots)
        {
            var start = date.Value + slot.StartTime;
            var end = date.Value + slot.EndTime;
            slot.IsPast = start <= now;
            slot.IsOccupied = reservations.Reservations.Any(reservation => start < reservation.End
                && end > reservation.Start);
            slot.IsAvailable = !slot.IsPast && !slot.IsOccupied;
        }
        return Ok(slots);
    }

    private Task<List<CourtBaseSlotDto>?> BaseSlots(
        int id,
        DateTime date) => CourtPricing.GetSlotsAsync(
        context,
        id,
        date);

    private async Task<IActionResult?> CheckAccess(int id)
    {
        var ownerId = await context.Courts
            .Where(court => court.Id == id)
            .Select(court => (int?)court.Venue!.OwnerId)
            .FirstOrDefaultAsync();
        if (!ownerId.HasValue)
        {
            return NotFound();
        }
        return VenueAccess.CanManage(User, ownerId.Value) ? null : Forbid();
    }

    private async Task<IActionResult?> CheckUnused(int id)
    {
        var reservations = await usage.ReadAsync(id, CourtUsageReader.LocalNow);
        if (!reservations.IsKnown)
        {
            return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
        }
        return reservations.Reservations.Count > 0 ? Conflict(new
        {
            message = "Sân còn booking hoặc lịch thi đấu chưa kết thúc."
        }) : null;
    }

    private static int ToDay(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;
    private static bool ValidRange(
        TimeSpan start,
        TimeSpan end) =>
        start >= TimeSpan.Zero
        && start < end
        && end <= TimeSpan.FromDays(1);
    private static CourtScheduleDto ToSchedule(CourtSchedule schedule) => new()
    {
        Id = schedule.Id,
        CourtId = schedule.CourtId,
        DayOfWeek = (DayOfWeek)(schedule.DayOfWeek % 7),
        OpenTime = schedule.OpenTime,
        CloseTime = schedule.CloseTime,
        IsClosed = !schedule.IsActive
    };
    private static CourtPriceDto ToPrice(CourtPrice price) => new()
    {
        Id = price.Id,
        CourtId = price.CourtId,
        TimeSlotId = price.TimeSlotId,
        StartTime = price.TimeSlot!.StartTime,
        EndTime = price.TimeSlot.EndTime,
        DayOfWeek = price.DayOfWeek.HasValue ? (DayOfWeek?)(price.DayOfWeek.Value % 7) : null,
        Price = price.Price,
        EffectiveFrom = price.EffectiveFrom,
        EffectiveTo = price.EffectiveTo,
        IsActive = price.Status == "ACTIVE",
        IsPeak = price.IsPeak,
        PeakStartTime = price.PeakStartTime,
        PeakEndTime = price.PeakEndTime
    };
}
