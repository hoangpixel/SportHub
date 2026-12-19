using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TimeSlotsController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly CourtUsageReader _usage;

        public TimeSlotsController(AppDbContext context, CourtUsageReader usage)
        {
            _context = context;
            _usage = usage;
        }

        // GET: /api/timeslots
        [AllowAnonymous]
        [HttpGet]
        public async Task<ActionResult<IEnumerable<TimeSlot>>> GetTimeSlots()
        {
            var slots = await _context.TimeSlots
                .Where(t => t.Status == "ACTIVE")
                .OrderBy(t => t.StartTime)
                .ToListAsync();

            return Ok(slots);
        }

        // GET: /api/owner/timeslots & /api/admin/timeslots
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [HttpGet("/api/owner/timeslots")]
        [HttpGet("/api/admin/timeslots")]
        public async Task<ActionResult<IEnumerable<TimeSlotDto>>> GetManagedTimeSlots()
        {
            if (!VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER"))
            {
                return Forbid();
            }
            var slots = await _context.TimeSlots
                .OrderBy(t => t.StartTime)
                .Select(t => new TimeSlotDto
                {
                    Id = t.Id,
                    StartTime = t.StartTime,
                    EndTime = t.EndTime,
                    IsActive = t.Status == "ACTIVE"
                })
                .ToListAsync();

            return Ok(slots);
        }

        // POST: /api/owner/timeslots & /api/admin/timeslots
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [RequireOwnerEntitlement]
        [HttpPost("/api/owner/timeslots")]
        [HttpPost("/api/admin/timeslots")]
        public async Task<ActionResult<TimeSlotDto>> CreateTimeSlot([FromBody] CreateTimeSlotDto dto)
        {
            if (!VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER"))
            {
                return Forbid();
            }
            await using var transaction = _context.Database.IsRelational()
                ? await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;

            var validationError = ValidateRange(dto.StartTime, dto.EndTime);
            if (validationError != null)
            {
                return BadRequest(new { message = validationError });
            }

            var isDuplicate = await _context.TimeSlots.AnyAsync(slot =>
                slot.StartTime == dto.StartTime && slot.EndTime == dto.EndTime);
            if (isDuplicate)
            {
                return Conflict(new { message = "Khung giờ này đã tồn tại trong hệ thống." });
            }

            var timeSlot = new TimeSlot
            {
                StartTime = dto.StartTime,
                EndTime = dto.EndTime,
                Status = "ACTIVE"
            };

            _context.TimeSlots.Add(timeSlot);
            await _context.SaveChangesAsync();
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
            return CreatedAtAction(nameof(GetTimeSlots), null, ToDto(timeSlot));
        }

        // POST: /api/owner/timeslots/generate-standards
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [RequireOwnerEntitlement]
        [HttpPost("/api/owner/timeslots/generate-standards")]
        [HttpPost("/api/admin/timeslots/generate-standards")]
        public async Task<IActionResult> GenerateStandardSlots()
        {
            if (!VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER"))
            {
                return Forbid();
            }
            var slotsToCreate = new List<(TimeSpan Start, TimeSpan End)>();

            // 1. 30-minute blocks (06:00 to 23:00)
            for (var t = new TimeSpan(6, 0, 0); t < new TimeSpan(23, 0, 0); t = t.Add(TimeSpan.FromMinutes(30)))
            {
                slotsToCreate.Add((t, t.Add(TimeSpan.FromMinutes(30))));
            }

            // 2. 60-minute blocks (06:00 to 23:00)
            for (var t = new TimeSpan(6, 0, 0); t < new TimeSpan(23, 0, 0); t = t.Add(TimeSpan.FromHours(1)))
            {
                slotsToCreate.Add((t, t.Add(TimeSpan.FromHours(1))));
            }

            // 3. 90-minute blocks (06:00 to 22:30)
            for (var t = new TimeSpan(
                6,
                0,
                0); t + TimeSpan.FromMinutes(90) <= new TimeSpan(
                23,
                0,
                0); t = t.Add(TimeSpan.FromMinutes(90)))
            {
                slotsToCreate.Add((t, t.Add(TimeSpan.FromMinutes(90))));
            }

            int addedCount = 0;
            foreach (var (start, end) in slotsToCreate)
            {
                if (!await _context.TimeSlots.AnyAsync(s => s.StartTime == start && s.EndTime == end))
                {
                    _context.TimeSlots.Add(new TimeSlot
                    {
                        StartTime = start,
                        EndTime = end,
                        Status = "ACTIVE"
                    });
                    addedCount++;
                }
            }

            if (addedCount > 0)
            {
                await _context.SaveChangesAsync();
            }

            return Ok(new
            {
                message = $"Đã kiểm tra và bổ sung {addedCount} khung giờ tiêu chuẩn vào hệ thống.",
                added = addedCount
            });
        }

        // PUT: /api/owner/timeslots/{id} & /api/admin/timeslots/{id}
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [RequireOwnerEntitlement]
        [HttpPut("/api/owner/timeslots/{id:int}")]
        [HttpPut("/api/admin/timeslots/{id:int}")]
        public async Task<ActionResult<TimeSlotDto>> UpdateTimeSlot(
            int id,
            [FromBody] UpdateTimeSlotDto dto)
        {
            if (!VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER"))
            {
                return Forbid();
            }
            await using var transaction = _context.Database.IsRelational()
                ? await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;

            var validationError = ValidateRange(dto.StartTime, dto.EndTime);
            if (validationError != null)
            {
                return BadRequest(new { message = validationError });
            }

            var timeSlot = await _context.TimeSlots.FirstOrDefaultAsync(slot => slot.Id == id);
            if (timeSlot == null)
            {
                return NotFound(new { message = $"Khung giờ với ID {id} không tồn tại." });
            }

            if (dto.StartTime != timeSlot.StartTime
                || dto.EndTime != timeSlot.EndTime
                || !dto.IsActive
                && timeSlot.Status == "ACTIVE")
            {
                var error = await CheckUnused(id);
                if (error != null)
                {
                    return error;
                }
            }

            var isDuplicate = await _context.TimeSlots.AnyAsync(slot => slot.Id != id &&
                slot.StartTime == dto.StartTime && slot.EndTime == dto.EndTime);
            if (isDuplicate)
            {
                return Conflict(new { message = "Khung giờ này đã tồn tại trong hệ thống." });
            }

            timeSlot.StartTime = dto.StartTime;
            timeSlot.EndTime = dto.EndTime;
            timeSlot.Status = dto.IsActive ? "ACTIVE" : "INACTIVE";
            await _context.SaveChangesAsync();
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
            return Ok(ToDto(timeSlot));
        }

        // DELETE: /api/owner/timeslots/{id} & /api/admin/timeslots/{id}
        [Authorize(Policy = Permissions.ManageOwnCourts)]
        [RequireOwnerEntitlement]
        [HttpDelete("/api/owner/timeslots/{id:int}")]
        [HttpDelete("/api/admin/timeslots/{id:int}")]
        public async Task<IActionResult> DeactivateTimeSlot(int id)
        {
            if (!VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER"))
            {
                return Forbid();
            }
            await using var transaction = _context.Database.IsRelational()
                ? await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;

            var timeSlot = await _context.TimeSlots.FirstOrDefaultAsync(slot => slot.Id == id);
            if (timeSlot == null)
            {
                return NotFound(new { message = $"Khung giờ với ID {id} không tồn tại." });
            }

            if (timeSlot.Status == "INACTIVE")
            {
                return NoContent();
            }

            var error = await CheckUnused(id);
            if (error != null)
            {
                return error;
            }
            timeSlot.Status = "INACTIVE";
            await _context.SaveChangesAsync();
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
            return NoContent();
        }

        private async Task<ActionResult?> CheckUnused(int id)
        {
            if (await _context.CourtPrices.AnyAsync(price => price.TimeSlotId == id))
            {
                return Conflict(new
                {
                    message = "Khung giờ đã có bảng giá liên kết. Hãy tạo khung giờ mới thay vì thay đổi dữ liệu đang dùng."
                });
            }
            var hasHistory = await _usage.HasSlotHistoryAsync(id);
            if (!hasHistory.HasValue)
            {
                return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
            }
            return hasHistory.Value ? Conflict(new
            {
                message = "Khung giờ đã có lượt đặt sân (booking), không thể sửa hoặc xóa."
            }) : null;
        }

        private static string? ValidateRange(TimeSpan startTime, TimeSpan endTime)
        {
            if (startTime < TimeSpan.Zero || endTime > TimeSpan.FromDays(1) || startTime >= endTime)
            {
                return "Giờ bắt đầu phải trước giờ kết thúc và nằm trong khoảng 00:00 đến 24:00.";
            }

            return null;
        }

        private static TimeSlotDto ToDto(TimeSlot timeSlot) => new()
        {
            Id = timeSlot.Id,
            StartTime = timeSlot.StartTime,
            EndTime = timeSlot.EndTime,
            IsActive = timeSlot.Status == "ACTIVE"
        };
    }
}
