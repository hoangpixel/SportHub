using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController, Authorize(Policy = Permissions.CreateBooking), Route("api")]
public sealed class RecurringBookingsController(RecurringBookingService recurring) : ControllerBase
{
    [HttpGet("courts/{courtId:int}/recurring-policy")]
    public Task<IActionResult> Policy(int courtId) => OkAsync(() => recurring.PolicyAsync(courtId));

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpGet("owner/courts/{courtId:int}/recurring-policy")]
    public Task<IActionResult> OwnerPolicy(int courtId) => OkAsync(() => recurring.PolicyAsync(courtId));

    [Authorize(Policy = Permissions.ManageOwnCourts)]
    [HttpPut("owner/courts/{courtId:int}/recurring-policy")]
    public Task<IActionResult> SavePolicy(
        int courtId,
        RecurringPolicy request) =>
        Execute(async userId => await recurring.SavePolicyAsync(
        userId,
        courtId,
        request));

    [HttpPost("booking-groups/quote")]
    public Task<IActionResult> Quote(RecurringSelection request, [FromQuery] int? discountPercent = null) =>
        OkAsync(() => recurring.QuoteAsync(request, discountPercent));

    [HttpPost("recurring-booking-requests")]
    public Task<IActionResult> Submit(RecurringSubmitRequest request) =>
        Execute(async userId => await recurring.SubmitAsync(
        userId,
        request.Selection,
        request.Contact,
        request.Note), 201);

    [HttpGet("recurring-booking-requests")]
    public Task<IActionResult> CustomerRequests(
        int skip = 0,
        int take = 20,
        string? status = null,
        string? search = null) =>
        Execute(async userId => await recurring.CustomerRequestsAsync(userId, skip, take, status, search: search));

    [HttpGet("owner/recurring-booking-requests")]
    [Authorize(Policy = Permissions.ManageBookings)]
    public Task<IActionResult> OwnerRequests(int skip = 0, int take = 20, string? status = null) =>
        Execute(async userId => await recurring.OwnerRequestsAsync(userId, skip, take, status));

    [HttpGet("admin/recurring-booking-requests")]
    [Authorize(Policy = Permissions.ManageBookings)]
    public Task<IActionResult> AdminRequests(int skip = 0, int take = 20, string? status = null) =>
        !VenueAccess.IsAdmin(User) ? Task.FromResult<IActionResult>(Forbid())
            : Execute(async _ => await recurring.AdminRequestsAsync(skip, take, status));

    [HttpPost("admin/recurring-booking-requests/{id:int}/approve")]
    [Authorize(Policy = Permissions.ManageBookings)]
    public Task<IActionResult> Approve(int id, RecurringDecisionRequest request) =>
        !VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER") ? Task.FromResult<IActionResult>(Forbid())
            : Execute(async userId => await recurring.ApproveAsync(
                userId,
                id,
                request.Version,
                VenueAccess.IsAdmin(User)));

    [HttpPost("admin/recurring-booking-requests/{id:int}/reject")]
    [Authorize(Policy = Permissions.ManageBookings)]
    public Task<IActionResult> ManagerReject(int id, RecurringDecisionRequest request) =>
        !VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER") ? Task.FromResult<IActionResult>(Forbid())
            : Execute(async userId => await recurring.RejectAsync(
                userId,
                id,
                request.Version,
                request.Reason,
                true,
                isAdmin: VenueAccess.IsAdmin(User)));

    [HttpPost("admin/recurring-booking-requests/{id:int}/quote")]
    [Authorize(Policy = Permissions.ManageBookings)]
    public Task<IActionResult> OfferQuote(int id, RecurringOfferPreviewRequest request) =>
        !VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER") ? Task.FromResult<IActionResult>(Forbid())
            : Execute(async userId => await recurring.OfferQuoteAsync(
                userId,
                id,
                request.Selection,
                request.DiscountPercent,
                request.Version,
                VenueAccess.IsAdmin(User)));

    [HttpPost("admin/recurring-booking-requests/{id:int}/offer")]
    [Authorize(Policy = Permissions.ManageBookings)]
    public Task<IActionResult> ManagerOffer(int id, RecurringOfferRequest request) =>
        !VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER") ? Task.FromResult<IActionResult>(Forbid())
            : Execute(async userId => await recurring.OfferAsync(
                userId,
                id,
                request.Selection,
                request.DiscountPercent,
                request.ExpiresAt,
                request.Note,
                request.Version,
                request.Revision,
                isAdmin: VenueAccess.IsAdmin(User)));

    [HttpGet("recurring-booking-requests/{id:int}")]
    public Task<IActionResult> GetRequest(int id) => Execute(async userId =>
        await recurring.ViewForAsync(id, userId, VenueAccess.IsAdmin(User)));

    [HttpPost("owner/recurring-booking-requests/{id:int}/offer")]
    [Authorize(Policy = Permissions.ManageBookings)]
    public Task<IActionResult> Offer(
        int id,
        RecurringOfferRequest request) =>
        Execute(async userId => await recurring.OfferAsync(
        userId,
        id,
        request.Selection,
        request.DiscountPercent,
        request.ExpiresAt,
        request.Note,
        request.Version,
        request.Revision));

    [HttpPost("recurring-booking-requests/{id:int}/accept")]
    public Task<IActionResult> Accept(
        int id,
        RecurringDecisionRequest request) =>
        Execute(async userId => await recurring.AcceptAsync(
        userId,
        id,
        request.Version));

    [HttpPost("owner/recurring-booking-requests/{id:int}/reject")]
    [Authorize(Policy = Permissions.ManageBookings)]
    public Task<IActionResult> OwnerReject(
        int id,
        RecurringDecisionRequest request) =>
        Execute(async userId => await recurring.RejectAsync(
        userId,
        id,
        request.Version,
        request.Reason,
        true));

    [HttpPost("recurring-booking-requests/{id:int}/reject")]
    public Task<IActionResult> Reject(
        int id,
        RecurringDecisionRequest request) =>
        Execute(async userId => await recurring.RejectAsync(
        userId,
        id,
        request.Version,
        request.Reason,
        false));

    [HttpGet("booking-groups/{id:int}")]
    public Task<IActionResult> Group(int id) => Execute(async userId =>
    {
        var group = await recurring.LoadGroupAsync(id);
        if (group.UserId != userId && group.Court.Venue?.OwnerId != userId && !VenueAccess.IsAdmin(User))
        {
            throw new BookingRequestException(403, "Khong co quyen xem nhom.");
        }
        return await recurring.GroupDetailAsync(id);
    });

    [HttpPost("booking-groups/{id:int}/cancel")]
    public Task<IActionResult> CancelGroup(int id) => Execute(async userId => await recurring.CancelGroupAsync(userId, id));

    private async Task<IActionResult> OkAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return Ok(await action());
        }
        catch (BookingRequestException e)
        {
            return StatusCode(e.StatusCode, new
            {
                message = e.Message
            });
        }
    }
    private async Task<IActionResult> Execute<T>(Func<int, Task<T>> action, int status = 200)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            return Forbid();
        }
        try
        {
            return StatusCode(status, await action(userId.Value));
        }
        catch (BookingRequestException e)
        {
            return StatusCode(e.StatusCode, new
            {
                message = e.Message
            });
        }
    }
}

public sealed record RecurringSubmitRequest(RecurringSelection Selection, string Contact, string? Note);
public sealed record RecurringOfferPreviewRequest(
    RecurringSelection Selection,
    int DiscountPercent,
    int Version);
public sealed record RecurringOfferRequest(
    RecurringSelection Selection,
    int DiscountPercent,
    DateTime? ExpiresAt,
    string? Note,
    int Version,
    string Revision);
public sealed record RecurringDecisionRequest(int Version, string? Reason);
