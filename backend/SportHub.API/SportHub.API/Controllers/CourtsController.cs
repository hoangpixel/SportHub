using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.DTOs.Common;
using SportHub.API.Entities;
using SportHub.API.Helpers;

namespace SportHub.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class CourtsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public CourtsController(AppDbContext context)
        {
            _context = context;
        }

        // GET: /api/courts (Search + Filter + Sort + Pagination bằng LINQ)
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<PagedResponse<CourtSummaryDto>>> GetCourts([FromQuery] CourtQueryParameters queryParams)
        {
            var query = _context.Courts
                .Include(c => c.Venue)
                .Where(c => c.Status != "INACTIVE" && c.Venue != null && c.Venue.Status == "ACTIVE");

            if (!string.IsNullOrWhiteSpace(queryParams.Keyword))
            {
                var keyword = queryParams.Keyword.Trim().ToLower();
                query = query.Where(c => c.Name.ToLower().Contains(keyword) || 
                                         (c.Venue != null && c.Venue.Name.ToLower().Contains(keyword)));
            }

            if (queryParams.SportId.HasValue)
            {
                query = query.Where(c => c.SportId == queryParams.SportId.Value);
            }

            if (queryParams.VenueId.HasValue)
            {
                query = query.Where(c => c.VenueId == queryParams.VenueId.Value);
            }

            if (queryParams.MinPrice.HasValue)
            {
                query = query.Where(c => c.CourtPrices.Any(p => p.Price >= queryParams.MinPrice.Value));
            }

            if (queryParams.MaxPrice.HasValue)
            {
                query = query.Where(c => c.CourtPrices.Any(p => p.Price <= queryParams.MaxPrice.Value));
            }

            var totalCount = await query.CountAsync();

            query = queryParams.SortBy?.ToLower() switch
            {
                "name" => query.OrderBy(c => c.Name),
                "name_desc" => query.OrderByDescending(c => c.Name),
                "price_asc" => query.OrderBy(c => c.CourtPrices.Min(p => (decimal?)p.Price) ?? 0),
                "price_desc" => query.OrderByDescending(c => c.CourtPrices.Max(p => (decimal?)p.Price) ?? 0),
                _ => query.OrderByDescending(c => c.Id)
            };

            var items = await query
                .Skip((queryParams.PageNumber - 1) * queryParams.PageSize)
                .Take(queryParams.PageSize)
                .Select(c => new CourtSummaryDto
                {
                    Id = c.Id,
                    Name = c.Name,
                    VenueId = c.VenueId,
                    VenueName = c.Venue != null ? c.Venue.Name : string.Empty,
                    SportId = c.SportId,
                    ImageUrl = c.ImageUrl,
                    IsActive = c.Status != "INACTIVE"
                })
                .ToListAsync();

            var totalPages = (int)Math.Ceiling((double)totalCount / queryParams.PageSize);
            return Ok(new PagedResponse<CourtSummaryDto>
            {
                Items = items,
                TotalItems = totalCount,
                Page = queryParams.PageNumber,
                Size = queryParams.PageSize,
                TotalPages = totalPages
            });
        }

        // GET: /api/courts/{id}
        [AllowAnonymous]
        [HttpGet("{id}")]
        public async Task<ActionResult<CourtDetailDto>> GetCourt(int id)
        {
            var court = await _context.Courts
                .Include(c => c.Venue)
                .Include(c => c.CourtSchedules)
                .Include(c => c.CourtPrices)
                    .ThenInclude(p => p.TimeSlot)
                .FirstOrDefaultAsync(c => c.Id == id && c.Status != "INACTIVE");

            if (court == null)
            {
                return NotFound(new { message = $"Court với ID {id} không tồn tại." });
            }

            var detail = new CourtDetailDto
            {
                Id = court.Id,
                Name = court.Name,
                VenueId = court.VenueId,
                VenueName = court.Venue?.Name,
                SportId = court.SportId,
                ImageUrl = court.ImageUrl,
                IsActive = court.Status != "INACTIVE",
                Description = court.Description,
                VenueAddress = court.Venue?.Address,
                Schedules = court.CourtSchedules.Select(s => new CourtScheduleDto
                {
                    Id = s.Id,
                    CourtId = s.CourtId,
                    DayOfWeek = (DayOfWeek)(s.DayOfWeek % 7),
                    OpenTime = s.OpenTime,
                    CloseTime = s.CloseTime,
                    IsClosed = !s.IsActive
                }).ToList(),
                Prices = court.CourtPrices.Select(p => new CourtPriceDto
                {
                    Id = p.Id,
                    CourtId = p.CourtId,
                    TimeSlotId = p.TimeSlotId,
                    StartTime = p.TimeSlot != null ? p.TimeSlot.StartTime : TimeSpan.Zero,
                    EndTime = p.TimeSlot != null ? p.TimeSlot.EndTime : TimeSpan.Zero,
                    DayOfWeek = p.DayOfWeek.HasValue ? (DayOfWeek?)(p.DayOfWeek.Value % 7) : null,
                    Price = p.Price
                }).ToList()
            };

            return Ok(detail);
        }

        // POST: /api/owner/courts
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [HttpPost("/api/owner/courts")]
        public async Task<ActionResult<CourtSummaryDto>> CreateCourt([FromBody] CreateCourtDto dto)
        {
            var venueExists = await _context.Venues.AnyAsync(v => v.Id == dto.VenueId && v.Status == "ACTIVE");
            if (!venueExists)
            {
                return BadRequest(new { message = "Venue không tồn tại hoặc đã bị khóa." });
            }

            var court = new Court
            {
                VenueId = dto.VenueId,
                SportId = dto.SportId,
                Name = dto.Name,
                Description = dto.Description,
                ImageUrl = dto.ImageUrl,
                Status = "AVAILABLE",
                CreatedAt = DateTime.Now
            };

            _context.Courts.Add(court);
            await _context.SaveChangesAsync();

            return CreatedAtAction(nameof(GetCourt), new { id = court.Id }, new CourtSummaryDto
            {
                Id = court.Id,
                Name = court.Name,
                VenueId = court.VenueId,
                SportId = court.SportId,
                ImageUrl = court.ImageUrl,
                IsActive = true
            });
        }

        // PUT: /api/owner/courts/{id}
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [HttpPut("/api/owner/courts/{id}")]
        public async Task<IActionResult> UpdateCourt(int id, [FromBody] UpdateCourtDto dto)
        {
            var court = await _context.Courts.FirstOrDefaultAsync(c => c.Id == id);
            if (court == null)
            {
                return NotFound(new { message = $"Court với ID {id} không tồn tại." });
            }

            court.Name = dto.Name;
            court.Description = dto.Description;
            court.ImageUrl = dto.ImageUrl;
            court.Status = dto.IsActive ? "AVAILABLE" : "INACTIVE";
            court.UpdatedAt = DateTime.Now;

            await _context.SaveChangesAsync();
            return NoContent();
        }

        // PUT: /api/owner/courts/{id}/schedule
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [HttpPut("/api/owner/courts/{id}/schedule")]
        public async Task<IActionResult> UpdateCourtSchedule(int id, [FromBody] List<SetCourtScheduleDto> schedules)
        {
            var court = await _context.Courts
                .Include(c => c.CourtSchedules)
                .FirstOrDefaultAsync(c => c.Id == id);

            if (court == null)
            {
                return NotFound(new { message = $"Court với ID {id} không tồn tại." });
            }

            _context.CourtSchedules.RemoveRange(court.CourtSchedules);

            foreach (var item in schedules)
            {
                _context.CourtSchedules.Add(new CourtSchedule
                {
                    CourtId = id,
                    DayOfWeek = item.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)item.DayOfWeek,
                    OpenTime = item.OpenTime,
                    CloseTime = item.CloseTime,
                    IsActive = !item.IsClosed,
                    CreatedAt = DateTime.Now
                });
            }

            await _context.SaveChangesAsync();
            return Ok(new { message = "Cập nhật lịch hoạt động thành công." });
        }

        // PUT: /api/owner/courts/{id}/prices
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [HttpPut("/api/owner/courts/{id}/prices")]
        public async Task<IActionResult> UpdateCourtPrices(int id, [FromBody] List<SetCourtPriceDto> prices)
        {
            var court = await _context.Courts
                .Include(c => c.CourtPrices)
                .FirstOrDefaultAsync(c => c.Id == id);

            if (court == null)
            {
                return NotFound(new { message = $"Court với ID {id} không tồn tại." });
            }

            _context.CourtPrices.RemoveRange(court.CourtPrices);

            foreach (var item in prices)
            {
                _context.CourtPrices.Add(new CourtPrice
                {
                    CourtId = id,
                    TimeSlotId = item.TimeSlotId,
                    DayOfWeek = item.DayOfWeek.HasValue ? (item.DayOfWeek.Value == DayOfWeek.Sunday ? 7 : (int)item.DayOfWeek.Value) : null,
                    Price = item.Price,
                    Status = "ACTIVE",
                    CreatedAt = DateTime.Now
                });
            }

            await _context.SaveChangesAsync();
            return Ok(new { message = "Cập nhật bảng giá thành công." });
        }

        // GET: /api/courts/{id}/base-slots?date=YYYY-MM-DD
        // (API nền tảng bàn giao cho Người 3: trả về danh sách slot hoạt động và giá gốc trong ngày)
        [AllowAnonymous]
        [HttpGet("{id}/base-slots")]
        public async Task<ActionResult<IEnumerable<CourtBaseSlotDto>>> GetCourtBaseSlots(int id, [FromQuery] DateTime date)
        {
            var court = await _context.Courts
                .Include(c => c.CourtSchedules)
                .Include(c => c.CourtPrices)
                    .ThenInclude(p => p.TimeSlot)
                .FirstOrDefaultAsync(c => c.Id == id && c.Status != "INACTIVE");

            if (court == null)
            {
                return NotFound(new { message = $"Court với ID {id} không tồn tại hoặc đã ngừng hoạt động." });
            }

            var dayOfWeek = date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;

            // 1. Kiểm tra lịch hoạt động trong ngày này
            var schedule = court.CourtSchedules.FirstOrDefault(s => s.DayOfWeek == dayOfWeek);
            if (schedule == null || schedule.IsActive != true)
            {
                // Sân đóng cửa vào ngày này
                return Ok(new List<CourtBaseSlotDto>());
            }

            // 2. Lấy tất cả TimeSlots nằm trong khung giờ mở - đóng cửa của sân
            var openTime = schedule.OpenTime;
            var closeTime = schedule.CloseTime;
            var activeTimeSlots = await _context.TimeSlots
                .Where(t => t.Status == "ACTIVE" && t.StartTime >= openTime && t.EndTime <= closeTime)
                .OrderBy(t => t.StartTime)
                .ToListAsync();

            // 3. Ghép giá cho từng TimeSlot (ưu tiên giá riêng cho thứ trong tuần, nếu không có thì lấy giá chung)
            var baseSlots = activeTimeSlots.Select(slot =>
            {
                var priceEntry = court.CourtPrices
                    .Where(p => p.TimeSlotId == slot.Id && p.Status == "ACTIVE")
                    .FirstOrDefault(p => p.DayOfWeek == dayOfWeek)
                    ?? court.CourtPrices
                    .Where(p => p.TimeSlotId == slot.Id && p.Status == "ACTIVE")
                    .FirstOrDefault(p => p.DayOfWeek == null);

                return new CourtBaseSlotDto
                {
                    TimeSlotId = slot.Id,
                    StartTime = slot.StartTime,
                    EndTime = slot.EndTime,
                    Price = priceEntry?.Price ?? 0,
                    IsAvailable = true
                };
            }).ToList();

            return Ok(baseSlots);
        }

        // GET: /api/owner/courts/{id}/schedule (Lấy lịch tuần hiện tại của sân để sửa)
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [HttpGet("/api/owner/courts/{id}/schedule")]
        public async Task<ActionResult<IEnumerable<CourtScheduleDto>>> GetCourtSchedule(int id)
        {
            var courtExists = await _context.Courts.AnyAsync(c => c.Id == id);
            if (!courtExists)
            {
                return NotFound(new { message = $"Court với ID {id} không tồn tại." });
            }

            var schedules = await _context.CourtSchedules
                .Where(s => s.CourtId == id)
                .OrderBy(s => s.DayOfWeek)
                .Select(s => new CourtScheduleDto
                {
                    Id = s.Id,
                    CourtId = s.CourtId,
                    DayOfWeek = (DayOfWeek)(s.DayOfWeek % 7),
                    OpenTime = s.OpenTime,
                    CloseTime = s.CloseTime,
                    IsClosed = !s.IsActive
                })
                .ToListAsync();

            return Ok(schedules);
        }

        // GET: /api/owner/courts/{id}/prices (Lấy bảng giá hiện tại của sân để sửa)
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [HttpGet("/api/owner/courts/{id}/prices")]
        public async Task<ActionResult<IEnumerable<CourtPriceDto>>> GetCourtPrices(int id)
        {
            var courtExists = await _context.Courts.AnyAsync(c => c.Id == id);
            if (!courtExists)
            {
                return NotFound(new { message = $"Court với ID {id} không tồn tại." });
            }

            var prices = await _context.CourtPrices
                .Include(p => p.TimeSlot)
                .Where(p => p.CourtId == id && p.Status == "ACTIVE" && p.TimeSlot != null)
                .OrderBy(p => p.TimeSlot!.StartTime)
                .Select(p => new CourtPriceDto
                {
                    Id = p.Id,
                    CourtId = p.CourtId,
                    TimeSlotId = p.TimeSlotId,
                    StartTime = p.TimeSlot!.StartTime,
                    EndTime = p.TimeSlot!.EndTime,
                    DayOfWeek = p.DayOfWeek.HasValue ? (DayOfWeek?)(p.DayOfWeek.Value % 7) : null,
                    Price = p.Price
                })
                .ToListAsync();

            return Ok(prices);
        }

        // PUT: /api/owner/courts/{id}/status (Đổi trạng thái sân AVAILABLE / INACTIVE)
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [HttpPut("/api/owner/courts/{id}/status")]
        public async Task<IActionResult> ToggleCourtStatus(int id, [FromQuery] bool isActive)
        {
            var court = await _context.Courts.FirstOrDefaultAsync(c => c.Id == id);
            if (court == null)
            {
                return NotFound(new { message = $"Court với ID {id} không tồn tại." });
            }

            court.Status = isActive ? "AVAILABLE" : "INACTIVE";
            court.UpdatedAt = DateTime.Now;

            await _context.SaveChangesAsync();
            return Ok(new { message = $"Đã cập nhật trạng thái sân thành {(isActive ? "AVAILABLE" : "INACTIVE")}." });
        }
    }
}
