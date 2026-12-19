using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[Authorize]
[Route("api/ranked-matches")]
[ServiceFilter(typeof(ApiExceptionFilter))]
public sealed class PersonalMatchHistoryController(PersonalMatchHistoryReader reader) : ControllerBase
{
    [HttpGet("me")]
    public async Task<IActionResult> Mine(
        CancellationToken token,
        int? sportId = null,
        int? rankSeasonId = null,
        string? result = null,
        int page = 1,
        int size = 20)
    {
        if (User.Identity?.IsAuthenticated != true
            || !int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)
            || actor <= 0)
        {
            return Unauthorized();
        }
        return Ok(await reader.MineAsync(actor, sportId, rankSeasonId, result, page, size, token));
    }
}
