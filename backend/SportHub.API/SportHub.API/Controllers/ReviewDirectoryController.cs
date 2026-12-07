using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed record ReviewVisibilityRequest(bool IsHidden, string? Reason);

[ApiController]
[Route("api")]
public sealed class ReviewDirectoryController(ReviewDirectoryService reviews) : ControllerBase
{
    [AllowAnonymous, HttpGet("reviews/public")]
    public Task<IActionResult> LatestPublic(int take = 3) => Execute(async () => await reviews.LatestPublicAsync(take));
    [AllowAnonymous, HttpGet("courts/{courtId:int}/reviews")]
    public Task<IActionResult> Public(
        int courtId,
        int skip = 0,
        int take = 10) =>
        Execute(async () => await reviews.PublicAsync(
        courtId,
        skip,
        take));
    [Authorize(Policy = Permissions.ModerateReviews), HttpGet("admin/reviews")]
    public Task<IActionResult> Managed(
        int skip = 0,
        int take = 20,
        int? venueId = null,
        int? courtId = null,
        int? rating = null,
        string? search = null,
        bool? isHidden = null) =>
        Execute(async () => await reviews.ManagedAsync(skip, take, venueId, courtId, rating, search, isHidden));
    [Authorize(Policy = Permissions.ModerateReviews), HttpGet("owner/reviews")]
    public Task<IActionResult> OwnerManaged(
        int skip = 0,
        int take = 20,
        int? venueId = null,
        int? courtId = null,
        int? rating = null,
        string? search = null,
        bool? isHidden = null) =>
        Execute(async () =>
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue || !VenueAccess.HasRole(User, "OWNER"))
        {
            throw new BookingRequestException(403, "Chi owner moi co the xem review cua venue.");
        }
        return await reviews.OwnerManagedAsync(userId.Value, skip, take, venueId, courtId, rating, search, isHidden);
    });
    [Authorize(Policy = Permissions.ModerateReviews), HttpGet("admin/reviews/filters")]
    public Task<IActionResult> Filters() => Execute(async () => await reviews.FilterOptionsAsync());
    [Authorize(Policy = Permissions.ModerateReviews), HttpGet("owner/reviews/filters")]
    public Task<IActionResult> OwnerFilters() => Execute(async () =>
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue || !VenueAccess.HasRole(User, "OWNER"))
        {
            throw new BookingRequestException(403, "Chi owner moi co the xem bo loc review.");
        }
        return await reviews.OwnerFilterOptionsAsync(userId.Value);
    });
    [Authorize(Policy = Permissions.ModerateReviews), HttpPatch("admin/reviews/{id:int}/visibility")]
    public Task<IActionResult> Visibility(int id, ReviewVisibilityRequest request) => Execute(async () =>
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            throw new BookingRequestException(403, "Khong xac minh duoc nguoi kiem duyet.");
        }
        await reviews.SetVisibilityAsync(userId.Value, id, request.IsHidden, request.Reason);
        return new
        {
            id,
            request.IsHidden
        };
    });
    [Authorize(Policy = Permissions.ModerateReviews), HttpPatch("owner/reviews/{id:int}/visibility")]
    public Task<IActionResult> OwnerVisibility(int id, ReviewVisibilityRequest request) => Execute(async () =>
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue || !VenueAccess.HasRole(User, "OWNER"))
        {
            throw new BookingRequestException(403, "Chi owner moi co the moderation review.");
        }
        await reviews.SetVisibilityAsync(userId.Value, id, request.IsHidden, request.Reason, true);
        return new
        {
            id,
            request.IsHidden
        };
    });
    private async Task<IActionResult> Execute(Func<Task<object>> operation)
    {
        try
        {
            return Ok(await operation());
        }
        catch (BookingRequestException failure)
        {
            return StatusCode(failure.StatusCode, new
            {
                message = failure.Message
            });
        }
    }
}
