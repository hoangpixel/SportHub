using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController, Authorize(Policy = Permissions.CreateBooking), Route("api/booking-groups/{groupId:int}/payment")]
public sealed class BookingGroupPaymentController(PayOSPaymentService payments) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Get(int groupId) => Execute(userId => payments.GetGroupPaymentAsync(userId, groupId));
    [HttpPost("payos")]
    public Task<IActionResult> Start(int groupId) => Execute(userId => payments.StartGroupAsync(userId, groupId));
    private async Task<IActionResult> Execute<T>(Func<int, Task<T>> operation)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            return Forbid();
        }
        try
        {
            return Ok(await operation(userId.Value));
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
