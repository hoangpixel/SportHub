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

        // GET: /api/owner/timeslots
        [Authorize(Roles = "ADMIN")]
        [HttpGet("/api/owner/timeslots")]
        [HttpGet("/api/admin/timeslots")]
        public async Task<ActionResult<IEnumerable<TimeSlotDto>>> GetManagedTimeSlots()
        {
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

        // POST: /api/owner/timeslots
        [Authorize(Roles = "ADMIN")]
        [HttpPost("/api/owner/timeslots")]
        [HttpPost("/api/admin/timeslots")]
        public async Task<ActionResult<TimeSlotDto>> CreateTimeSlot([FromBody] CreateTimeSlotDto dto)
        {
            await using var transaction = _context.Database.IsRelational()
                ? await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;
            var validationError = ValidateRange(dto.StartTime, dto.EndTime);
            if (validationError != null)
            {
                return BadRequest(new { message = validationError });
            }

            var overlaps = await _context.TimeSlots.AnyAsync(slot =>
                (slot.StartTime == dto.StartTime && slot.EndTime == dto.EndTime) ||
                (slot.Status == "ACTIVE" && dto.StartTime < slot.EndTime && dto.EndTime > slot.StartTime));
            if (overlaps)
            {
                return Conflict(new { message = "Khung giờ bị trùng với khung giờ đang hoạt động." });
            }

            var timeSlot = new TimeSlot
            {
                StartTime = dto.StartTime,
                EndTime = dto.EndTime,
                Status = "ACTIVE"
            };

            _context.TimeSlots.Add(timeSlot);
            await _context.SaveChangesAsync();
            if (transaction != null) await transaction.CommitAsync();

            return CreatedAtAction(nameof(GetTimeSlots), null, ToDto(timeSlot));
        }

        // PUT: /api/owner/timeslots/{id}
        [Authorize(Roles = "ADMIN")]
        [HttpPut("/api/owner/timeslots/{id:int}")]
        [HttpPut("/api/admin/timeslots/{id:int}")]
        public async Task<ActionResult<TimeSlotDto>> UpdateTimeSlot(
            int id,
            [FromBody] UpdateTimeSlotDto dto)
        {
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

            if (dto.StartTime != timeSlot.StartTime || dto.EndTime != timeSlot.EndTime || !dto.IsActive && timeSlot.Status == "ACTIVE")
            {
                var error = await CheckUnused(id);
                if (error != null) return error;
            }

            var overlaps = await _context.TimeSlots.AnyAsync(slot => slot.Id != id &&
                ((slot.StartTime == dto.StartTime && slot.EndTime == dto.EndTime) ||
                (dto.IsActive && slot.Status == "ACTIVE" && dto.StartTime < slot.EndTime && dto.EndTime > slot.StartTime)));
            if (overlaps)
            {
                return Conflict(new { message = "Khung giờ bị trùng với khung giờ đang hoạt động." });
            }

            timeSlot.StartTime = dto.StartTime;
            timeSlot.EndTime = dto.EndTime;
            timeSlot.Status = dto.IsActive ? "ACTIVE" : "INACTIVE";
            await _context.SaveChangesAsync();
            if (transaction != null) await transaction.CommitAsync();

            return Ok(ToDto(timeSlot));
        }

        // DELETE: /api/owner/timeslots/{id}
        // Vô hiệu hóa thay vì xóa cứng để giữ các bảng giá đã tham chiếu.
        [Authorize(Roles = "ADMIN")]
        [HttpDelete("/api/owner/timeslots/{id:int}")]
        [HttpDelete("/api/admin/timeslots/{id:int}")]
        public async Task<IActionResult> DeactivateTimeSlot(int id)
        {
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
            if (error != null) return error;
            timeSlot.Status = "INACTIVE";
            await _context.SaveChangesAsync();
            if (transaction != null) await transaction.CommitAsync();
            return NoContent();
        }

        private async Task<ActionResult?> CheckUnused(int id)
        {
            if (await _context.CourtPrices.AnyAsync(price => price.TimeSlotId == id))
                return Conflict(new { message = "Khung giờ đã có bảng giá. Hãy tạo khung giờ mới thay vì thay đổi dữ liệu đang được dùng." });
            var hasHistory = await _usage.HasSlotHistoryAsync(id);
            if (!hasHistory.HasValue) return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
            return hasHistory.Value ? Conflict(new { message = "Khung giờ đã được booking sử dụng, không thể sửa hoặc vô hiệu hóa." }) : null;
        }

        private static string? ValidateRange(TimeSpan startTime, TimeSpan endTime)
        {
            if (startTime < TimeSpan.Zero || endTime > TimeSpan.FromDays(1) ||
                startTime >= endTime)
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
