using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Booking;
using SportHub.API.DTOs.OpenPlay;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api/open-play")]
public sealed class OpenPlayController(OpenPlayService openPlay, PrivateBookingWriter writer) : ControllerBase
{
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] OpenPlayQuery query, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await openPlay.ListAsync(query, VenueAccess.UserId(User), cancellationToken));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }

    [AllowAnonymous]
    [HttpGet("{bookingId:int}")]
    public async Task<IActionResult> Get(int bookingId, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await openPlay.GetAsync(bookingId, VenueAccess.UserId(User), cancellationToken));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }

    [Authorize(Policy = Permissions.CreateBooking)]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateOpenPlayRequest request, CancellationToken cancellationToken)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue) return Forbid();
        var options = new OpenPlayBookingOptions(request.Title, request.Level, request.MinPlayers, request.MaxPlayers,
            request.JoinDeadline, request.InitialPlayers ?? Math.Max(1, (request.Guests?.Count ?? 0) + 1), request.Guests);
        try
        {
            var result = await writer.CreateAsync(userId.Value, request, openPlay: options);
            return StatusCode(result.Replayed ? 200 : 201, result.Receipt);
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message, currentTotal = exception.CurrentTotal, pendingBookingId = exception.PendingBookingId
            });
        }
    }

    [Authorize(Policy = Permissions.CreateBooking)]
    [HttpPost("{bookingId:int}/join")]
    public async Task<IActionResult> Join(int bookingId, [FromBody] JoinOpenPlayRequest request, CancellationToken cancellationToken)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue) return Forbid();
        try
        {
            await openPlay.JoinAsync(bookingId, userId.Value, request.Quantity, cancellationToken);
            return NoContent();
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }

    [Authorize(Policy = Permissions.CreateBooking)]
    [HttpDelete("{bookingId:int}/leave")]
    public async Task<IActionResult> Leave(int bookingId, CancellationToken cancellationToken)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue) return Forbid();
        try
        {
            await openPlay.LeaveAsync(bookingId, userId.Value, cancellationToken);
            return NoContent();
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }

    [Authorize]
    [HttpGet("{bookingId:int}/participants")]
    public async Task<IActionResult> ManagedParticipants(int bookingId, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await openPlay.GetManagedParticipantsAsync(bookingId, User, cancellationToken));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }

    [Authorize]
    [HttpPost("{bookingId:int}/participants/guests")]
    public async Task<IActionResult> AddGuest(int bookingId, [FromBody] AddOpenPlayGuestRequest request, CancellationToken cancellationToken)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue) return Forbid();
        try
        {
            await openPlay.AddGuestAsync(bookingId, userId.Value, request, User, cancellationToken);
            return StatusCode(StatusCodes.Status201Created);
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }

    [Authorize]
    [HttpPost("{bookingId:int}/participants/users")]
    public async Task<IActionResult> AddRegisteredUser(int bookingId, [FromBody] AddOpenPlayUserRequest request, CancellationToken cancellationToken)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue) return Forbid();
        try
        {
            await openPlay.AddRegisteredUserAsync(bookingId, userId.Value, request, User, cancellationToken);
            return StatusCode(StatusCodes.Status201Created);
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }

    [Authorize]
    [HttpDelete("{bookingId:int}/participants/{participantId:int}")]
    public async Task<IActionResult> RemoveParticipant(int bookingId, int participantId, CancellationToken cancellationToken)
    {
        try
        {
            await openPlay.RemoveParticipantAsync(bookingId, participantId, User, cancellationToken);
            return NoContent();
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }

    [Authorize]
    [HttpGet("{bookingId:int}/users")]
    public async Task<IActionResult> SearchUsers(int bookingId, [FromQuery] string? username, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await openPlay.SearchUsersAsync(bookingId, username, User, cancellationToken));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }
}
