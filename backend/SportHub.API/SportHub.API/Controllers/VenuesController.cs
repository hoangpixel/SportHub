using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Services;
using System.Linq.Expressions;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api/venues")]
public class VenuesController(AppDbContext context, CourtUsageReader usage) : ControllerBase
{
    internal static readonly Expression<Func<Venue, VenueDto>> Summary = venue => new VenueDto
    {
        Id = venue.Id, OwnerId = venue.OwnerId, Name = venue.Name, Address = venue.Address,
        Latitude = venue.Latitude, Longitude = venue.Longitude,
        City = venue.City, District = venue.District, Ward = venue.Ward, Description = venue.Description,
        ImageUrl = venue.ImageUrl, PhoneNumber = venue.PhoneNumber, OpenTime = venue.OpenTime,
        CloseTime = venue.CloseTime, IsActive = venue.Status == "ACTIVE",
        TotalCourts = venue.Courts.Count(court => court.Status != "INACTIVE")
    };

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> GetVenues([FromQuery] string? city, [FromQuery] string? keyword,
        [FromQuery] string? district, [FromQuery] string? ward)
    {
        var query = context.Venues.Where(venue => venue.Status == "ACTIVE");
        if (!string.IsNullOrWhiteSpace(city)) query = query.Where(venue => venue.City == city);
        if (!string.IsNullOrWhiteSpace(district)) query = query.Where(venue => venue.District == district);
        if (!string.IsNullOrWhiteSpace(ward)) query = query.Where(venue => venue.Ward == ward);
        if (!string.IsNullOrWhiteSpace(keyword)) query = query.Where(venue => venue.Name.Contains(keyword) || venue.Address.Contains(keyword));
        var result = await query.OrderBy(venue => venue.Name).Select(Summary).ToListAsync();
        await PopulatePublicReviewStatsAsync(result);
        return Ok(result);
    }

    [AllowAnonymous]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetVenue(int id)
    {
        var venue = await context.Venues.Where(venue => venue.Id == id && venue.Status == "ACTIVE").Select(Summary).FirstOrDefaultAsync();
        if (venue == null) return NotFound();
        await PopulatePublicReviewStatsAsync([venue]);
        return Ok(venue);
    }

    private async Task PopulatePublicReviewStatsAsync(IReadOnlyList<VenueDto> venues)
    {
        if (venues.Count == 0) return;
        var ids = venues.Select(venue => venue.Id).ToList();
        // Group individual public reviews, never unweighted court averages. One batch for all venues.
        var statistics = await (from review in context.Reviews.AsNoTracking()
            join court in context.Courts on review.CourtId equals court.Id
            where !review.IsHidden && ids.Contains(court.VenueId)
            group review by court.VenueId into reviews
            select new { VenueId = reviews.Key, Count = reviews.Count(), Average = reviews.Average(review => (double)review.Rating) })
            .ToDictionaryAsync(row => row.VenueId);
        foreach (var venue in venues)
        {
            if (!statistics.TryGetValue(venue.Id, out var stats)) continue;
            venue.PublicReviewCount = stats.Count;
            venue.AverageRating = decimal.Round((decimal)stats.Average, 2, MidpointRounding.AwayFromZero);
        }
    }

    [Authorize(Policy = Permissions.ViewVenues)]
    [HttpGet("/api/owner/venues")]
    public async Task<IActionResult> GetOwnerVenues([FromQuery] int? ownerId, [FromQuery] string? ownerSearch = null)
    {
        var currentUserId = VenueAccess.UserId(User);
        if (!currentUserId.HasValue) return Forbid();
        if (!VenueAccess.IsAdmin(User))
        {
            if (!VenueAccess.HasRole(User, "OWNER") || ownerId.HasValue && ownerId != currentUserId) return Forbid();
            ownerId = currentUserId;
        }
        var query = context.Venues.AsQueryable();
        if (ownerId.HasValue) query = query.Where(venue => venue.OwnerId == ownerId);
        if (!string.IsNullOrWhiteSpace(ownerSearch))
            query = query.Where(venue => venue.Owner!.Username.Contains(ownerSearch)
                || venue.Owner.Profile != null && venue.Owner.Profile.FullName != null && venue.Owner.Profile.FullName.Contains(ownerSearch));
        var result = await query.OrderByDescending(venue => venue.Id).Select(Summary).ToListAsync();
        await PopulatePublicReviewStatsAsync(result);
        var ownerIds = result.Select(venue => venue.OwnerId).Distinct().ToList();
        var owners = await context.Users.Where(user => ownerIds.Contains(user.Id))
            .Select(user => new { user.Id, user.Username, Name = user.Profile == null ? null : user.Profile.FullName }).ToDictionaryAsync(user => user.Id);
        foreach (var venue in result)
            if (owners.TryGetValue(venue.OwnerId, out var owner))
            {
                venue.OwnerUsername = owner.Username;
                venue.OwnerName = owner.Name;
            }
        return Ok(result);
    }

    [Authorize(Policy = Permissions.CreateVenue)]
    [HttpPost("/api/owner/venues")]
    public async Task<IActionResult> CreateVenue(CreateVenueDto dto)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue || (!VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER"))) return Forbid();
        if (!VenueAccess.IsAdmin(User) && dto.OwnerId > 0 && dto.OwnerId != userId) return Forbid();
        var ownerId = VenueAccess.IsAdmin(User) && dto.OwnerId > 0 ? dto.OwnerId : userId.Value;
        if (!await context.Users.AnyAsync(user => user.Id == ownerId && user.UserRoles.Any(role => role.Role.Name.ToUpper() == "OWNER" || role.Role.Name.ToUpper() == "ROLE_OWNER" || role.Role.Name.ToUpper() == "ADMIN" || role.Role.Name.ToUpper() == "ROLE_ADMIN")))
            return BadRequest(new { message = "Chủ cơ sở phải là tài khoản có vai trò OWNER." });
        if (!ValidHours(dto.OpenTime, dto.CloseTime)) return BadRequest(new { message = "Giờ mở/đóng cửa không hợp lệ." });
        var venue = new Venue
        {
            OwnerId = ownerId, Name = dto.Name.Trim(), Address = dto.Address.Trim(), City = dto.City,
            District = dto.District, Ward = dto.Ward, Description = dto.Description, ImageUrl = string.IsNullOrWhiteSpace(dto.ImageUrl) ? DefaultVenueImage(dto.Name) : dto.ImageUrl.Trim(),
            PhoneNumber = dto.PhoneNumber, OpenTime = dto.OpenTime, CloseTime = dto.CloseTime, Status = "ACTIVE",
            Latitude = dto.Latitude, Longitude = dto.Longitude
        };
        context.Venues.Add(venue);
        await context.SaveChangesAsync();
        return CreatedAtAction(nameof(GetVenue), new { id = venue.Id }, await context.Venues.Where(item => item.Id == venue.Id).Select(Summary).SingleAsync());
    }

    [Authorize(Policy = Permissions.UpdateOwnVenue)]
    [HttpPut("/api/owner/venues/{id:int}")]
    public async Task<IActionResult> UpdateVenue(int id, UpdateVenueDto dto)
    {
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;
        var venue = await context.Venues.FindAsync(id);
        if (venue == null) return NotFound();
        if (!VenueAccess.CanManage(User, venue.OwnerId)) return Forbid();
        if (!ValidHours(dto.OpenTime, dto.CloseTime)) return BadRequest(new { message = "Giờ mở/đóng cửa không hợp lệ." });
        if (!dto.IsActive && venue.Status == "ACTIVE")
        {
            var error = await CheckUnused(id);
            if (error != null) return error;
        }
        venue.Name = dto.Name.Trim(); venue.Address = dto.Address.Trim(); venue.City = dto.City;
        venue.District = dto.District; venue.Ward = dto.Ward; venue.Description = dto.Description;
        venue.ImageUrl = string.IsNullOrWhiteSpace(dto.ImageUrl) ? DefaultVenueImage(dto.Name) : dto.ImageUrl.Trim(); venue.PhoneNumber = dto.PhoneNumber;
        venue.OpenTime = dto.OpenTime; venue.CloseTime = dto.CloseTime;
        if (dto.Latitude.HasValue && dto.Longitude.HasValue)
        {
            venue.Latitude = dto.Latitude;
            venue.Longitude = dto.Longitude;
        }
        venue.Status = dto.IsActive ? "ACTIVE" : "INACTIVE"; venue.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return NoContent();
    }

    [Authorize(Policy = Permissions.UpdateOwnVenue)]
    [HttpPut("/api/owner/venues/{id:int}/status")]
    public async Task<IActionResult> ToggleVenueStatus(int id, [FromQuery] bool isActive)
    {
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;
        var venue = await context.Venues.FindAsync(id);
        if (venue == null) return NotFound();
        if (!VenueAccess.CanManage(User, venue.OwnerId)) return Forbid();
        if (!isActive && venue.Status == "ACTIVE")
        {
            var error = await CheckUnused(id);
            if (error != null) return error;
        }
        venue.Status = isActive ? "ACTIVE" : "INACTIVE"; venue.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return NoContent();
    }

    private async Task<IActionResult?> CheckUnused(int venueId)
    {
        var courtIds = await context.Courts.Where(court => court.VenueId == venueId).Select(court => court.Id).ToListAsync();
        foreach (var courtId in courtIds)
        {
            var reservations = await usage.ReadAsync(courtId, CourtUsageReader.LocalNow);
            if (!reservations.IsKnown) return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
            if (reservations.Reservations.Count > 0) return Conflict(new { message = "Cơ sở còn booking hoặc trận đấu chưa kết thúc." });
        }
        return null;
    }

    private static string DefaultVenueImage(string? name)
    {
        var s = (name ?? string.Empty).ToLowerInvariant();
        if (s.Contains("cầu lông") || s.Contains("cau long") || s.Contains("badminton")) return "/images/venue-badminton.png";
        if (s.Contains("tennis") || s.Contains("quần vợt") || s.Contains("quan vot")) return "/images/venue-tennis.png";
        if (s.Contains("bóng rổ") || s.Contains("bong ro") || s.Contains("basketball")) return "/images/venue-basketball.png";
        if (s.Contains("pickleball")) return "/images/venue-pickleball.png";
        return "/images/venue-football.png";
    }

    private static bool ValidHours(TimeSpan? open, TimeSpan? close) =>
        !open.HasValue && !close.HasValue || open.HasValue && close.HasValue && open >= TimeSpan.Zero && open < close && close <= TimeSpan.FromDays(1);
}
