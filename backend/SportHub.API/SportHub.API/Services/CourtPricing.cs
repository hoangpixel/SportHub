using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;

namespace SportHub.API.Services;

public static class CourtPricing
{
    public static async Task<List<CourtBaseSlotDto>?> GetSlotsAsync(
        AppDbContext context,
        int id,
        DateTime date)
    {
        var court = await context.Courts
            .Include(court => court.Venue)
            .Include(court => court.CourtSchedules)
            .Include(court => court.CourtPrices)
            .ThenInclude(price => price.TimeSlot)
            .FirstOrDefaultAsync(court => court.Id == id
                && court.Sport!.Status == "ACTIVE");
        return GetSlots(court, date);
    }

    public static List<CourtBaseSlotDto>? GetSlots(
        SportHub.API.Entities.Court? court,
        DateTime date,
        DateTime? effectiveDate = null)
    {
        if (court == null || court.Status == "INACTIVE" || court.Venue!.Status != "ACTIVE")
        {
            return null;
        }
        if (court.Status != "AVAILABLE")
        {
            return [];
        }
        var day = date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;
        var schedule = court.CourtSchedules.FirstOrDefault(schedule => schedule.DayOfWeek == day && schedule.IsActive);
        if (schedule == null)
        {
            return [];
        }
        var effective = effectiveDate ?? date;
        return court.CourtPrices
            .Where(price => price.Status == "ACTIVE" && price.TimeSlot?.Status == "ACTIVE"
                && (price.DayOfWeek == null || price.DayOfWeek == day)
                && (!price.EffectiveFrom.HasValue || price.EffectiveFrom <= effective)
                && (!price.EffectiveTo.HasValue || price.EffectiveTo >= effective)
                && price.TimeSlot.StartTime >= schedule.OpenTime && price.TimeSlot.EndTime <= schedule.CloseTime)
            .GroupBy(price => price.TimeSlotId)
            .Select(group => group
                .OrderByDescending(price => price.DayOfWeek.HasValue)
                .ThenByDescending(price => price.EffectiveFrom)
                .ThenByDescending(price => price.Id).First())
            .OrderBy(price => price.TimeSlot!.StartTime)
            .Select(price => new CourtBaseSlotDto
            {
                TimeSlotId = price.TimeSlotId,
                StartTime = price.TimeSlot!.StartTime,
                EndTime = price.TimeSlot.EndTime,
                Price = price.Price,
                IsAvailable = true,
                IsPeak = price.IsPeak,
                PeakStartTime = price.PeakStartTime,
                PeakEndTime = price.PeakEndTime
            })
            .ToList();
    }
}
