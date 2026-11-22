using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public class ReserveCourtDto
{
    public required DateTime Date { get; set; }
    [Required, MinLength(1), MaxLength(24)]
    public List<int> TimeSlotIds { get; set; } = [];
    [StringLength(500)]
    public string? Note { get; set; }
    public required Guid RequestId { get; set; }
    [Range(0, 9999999999d)]
    public required decimal ExpectedTotal { get; set; }
}

[ApiController]
[Route("api/courts/{courtId:int}/reservations")]
public class CourtReservationsController(AppDbContext context, CourtUsageReader usage, CourtBookingStore store) : ControllerBase
{
    [Authorize(Policy = Permissions.CreateBooking)]
    [HttpPost]
    public async Task<IActionResult> Reserve(int courtId, ReserveCourtDto dto)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue || !await context.Users.AnyAsync(user => user.Id == userId && user.Status == UserStatus.Active)) return Forbid();
        if (dto.Date.TimeOfDay != TimeSpan.Zero || dto.Date == DateTime.MaxValue.Date || dto.RequestId == Guid.Empty || dto.TimeSlotIds.Count is < 1 or > 24
            || dto.TimeSlotIds.Any(id => id <= 0))
            return BadRequest(new { message = "Ngay, khung gio hoac ma yeu cau khong hop le." });
        if (dto.TimeSlotIds.Distinct().Count() != dto.TimeSlotIds.Count)
            return BadRequest(new { message = "Không được chọn trùng khung giờ." });
        await using var transaction = await CourtWriteLock.BeginAsync(context, courtId);
        var code = "SH" + dto.RequestId.ToString("N");
        var existing = await store.FindAsync(code);
        if (existing != null)
        {
            if (existing.UserId != userId || existing.CourtId != courtId || existing.Date != dto.Date
                || existing.Note != dto.Note || existing.Receipt.TotalAmount != dto.ExpectedTotal
                || !existing.Slots.Order().SequenceEqual(dto.TimeSlotIds.Order()))
                return Conflict(new { message = "Ma yeu cau da duoc dung cho noi dung khac." });
            return Ok(existing.Receipt);
        }
        var baseSlots = await CourtPricing.GetSlotsAsync(context, courtId, dto.Date);
        if (baseSlots == null) return NotFound();
        var configuredSlots = await context.TimeSlots.Where(slot => dto.TimeSlotIds.Contains(slot.Id))
            .OrderBy(slot => slot.StartTime).ThenBy(slot => slot.EndTime).ToListAsync();
        if (configuredSlots.Count != dto.TimeSlotIds.Count || configuredSlots.Any(slot => slot.Status != "ACTIVE"
            || slot.StartTime < TimeSpan.Zero || slot.StartTime >= slot.EndTime || slot.EndTime > TimeSpan.FromDays(1)))
            return Conflict(new { message = "Khung giờ không hoạt động hoặc có khoảng thời gian không hợp lệ." });
        if (configuredSlots.Skip(1).Where((slot, index) => slot.StartTime < configuredSlots[index].EndTime).Any())
            return Conflict(new { message = "Các khung giờ được chọn không được chồng lấn. Có thể chọn các khung giờ liền nhau." });
        var slots = baseSlots.Where(slot => dto.TimeSlotIds.Contains(slot.TimeSlotId)).OrderBy(slot => slot.StartTime).ToList();
        if (slots.Count != dto.TimeSlotIds.Count || slots.Any(slot => dto.Date + slot.StartTime <= CourtUsageReader.LocalNow))
            return Conflict(new { message = "Khung gio khong con hop le hoac da qua." });
        var occupancy = await usage.ReadAsync(courtId, dto.Date, dto.Date.AddDays(1));
        if (!occupancy.IsKnown) return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
        if (slots.Any(slot => occupancy.Reservations.Any(reservation => dto.Date + slot.StartTime < reservation.End && dto.Date + slot.EndTime > reservation.Start)))
            return Conflict(new { message = "San da co Booking/Match trong khung gio nay." });
        var total = slots.Sum(slot => slot.Price);
        if (total > 9999999999.99m || total != dto.ExpectedTotal)
            return Conflict(new { message = "Gia da thay doi hoac vuot gioi han. Hay tai lai va xac nhan gia moi.", currentTotal = total });
        var receipt = await store.CreateAsync(userId.Value, courtId, dto.Date, code, dto.Note, slots);
        if (transaction != null) await transaction.CommitAsync();
        return StatusCode(201, receipt);
    }
}
