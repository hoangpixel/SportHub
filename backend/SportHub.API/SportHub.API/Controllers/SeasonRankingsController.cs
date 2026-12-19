using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api/season-rankings")]
[ServiceFilter(typeof(ApiExceptionFilter))]
public sealed class SeasonRankingsController(SeasonRankingReader reader) : ControllerBase
{
    // Public rankings follow the existing UserSportRankController leaderboard policy.
    [HttpGet("sports/{sportId:int}/seasons")]
    public async Task<IActionResult> Seasons(
        int sportId,
        CancellationToken token,
        int page = 1,
        int size = 20,
        string? search = null)
        => Ok(await reader.SeasonsAsync(sportId, page, size, token, search));

    [HttpGet("sports/{sportId:int}/current")]
    public async Task<IActionResult> Current(
        int sportId,
        CancellationToken token,
        int page = 1,
        int size = 20)
        => Ok(await reader.CurrentAsync(sportId, page, size, token));

    [HttpGet("seasons/{seasonId:int}/leaderboard")]
    public async Task<IActionResult> Leaderboard(
        int seasonId,
        CancellationToken token,
        int page = 1,
        int size = 20)
        => Ok(await reader.LeaderboardAsync(seasonId, page, size, token));

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Mine(
        CancellationToken token,
        int? sportId = null,
        int page = 1,
        int size = 20)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor) || actor <= 0)
        {
            return Unauthorized();
        }
        return Ok(await reader.MineAsync(actor, sportId, page, size, token));
    }
}
