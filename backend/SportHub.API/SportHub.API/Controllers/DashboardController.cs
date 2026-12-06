using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController, Authorize, Route("api/dashboard")]
public sealed class DashboardController(DashboardService dashboard) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(string range = "7d", CancellationToken token = default)
    {
        try { return Ok(await dashboard.ReadAsync(User, range, token)); }
        catch (BookingRequestException e) { return StatusCode(e.StatusCode, new { message = e.Message }); }
    }
}
