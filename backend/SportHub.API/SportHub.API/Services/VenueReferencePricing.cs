using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;

namespace SportHub.API.Services;

public static class VenueReferencePricing
{
    public static async Task PopulateAsync(
        AppDbContext context,
        IReadOnlyList<VenueDto> venues,
        DateTime referenceDate)
    {
        if (venues.Count == 0)
        {
            return;
        }
        var ids = venues.Select(venue => venue.Id).ToList();
        var courts = await context.Courts
            .AsNoTracking()
            .Where(court => ids.Contains(court.VenueId)
                && court.Status == "AVAILABLE" && court.Venue!.Status == "ACTIVE" && court.Sport!.Status == "ACTIVE")
            .Include(court => court.Venue)
            .Include(court => court.CourtSchedules)
            .Include(court => court.CourtPrices)
            .ThenInclude(price => price.TimeSlot)
            .AsSplitQuery()
            .ToListAsync();
        foreach (var venue in venues)
        {
            // Today's effective tariff across configured weekdays. Use booking's slot
            // override precedence and opening hours rather than aggregating raw rows.
            var slots = courts.Where(court => court.VenueId == venue.Id)
                .SelectMany(court => Enumerable.Range(0, 7).SelectMany(offset =>
                    CourtPricing.GetSlots(court, referenceDate.AddDays(offset), referenceDate) ?? []))
                .Where(slot => slot.Price >= 0 && slot.EndTime > slot.StartTime);
            venue.PriceRanges = slots
                .GroupBy(slot => (decimal)(slot.EndTime - slot.StartTime).TotalMinutes)
                .OrderBy(group => group.Key)
                .Select(group => new VenuePriceRange(
                    group.Key,
                    group.Min(slot => slot.Price),
                    group.Max(slot => slot.Price)))
                .ToList();
        }
    }
}
