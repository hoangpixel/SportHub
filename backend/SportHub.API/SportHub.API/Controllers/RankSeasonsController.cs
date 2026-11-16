using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed record VoidRankSeasonRequest([Required, StringLength(500, MinimumLength = 1)] string Reason);

[ApiController]
[Route("api/rank-seasons")]
[Authorize(Policy = Permissions.ManageRankSeasons)]
[ServiceFilter(typeof(ApiExceptionFilter))]
public sealed class RankSeasonsController(RankSeasonVoidService service, AppDbContext context) : ControllerBase
{
    private int? Actor => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) && id > 0 ? id : null;

    [HttpPost("{seasonId:int}/void")]
    public async Task<IActionResult> Void(int seasonId, [FromBody] VoidRankSeasonRequest request, CancellationToken token)
    {
        if (Actor is not int actor) return Unauthorized();
        var result = await service.VoidAsync(seasonId, actor, request.Reason, token);
        return result.Success ? Ok(result) : result.Code switch { "Forbidden" => Forbid(), "NotFound" => NotFound(result), _ => Conflict(result) };
    }

    [HttpGet("{seasonId:int}")]
    public async Task<IActionResult> Get(int seasonId, CancellationToken token)
    {
        if (Actor is not int actor) return Unauthorized();
        if (!await service.CanManageAsync(actor, token)) return Forbid();
        var season = await context.RankSeasons.AsNoTracking().Where(s => s.Id == seasonId).Select(s => new {
            s.Id, s.SportId, s.SeasonNumber, Status = s.Status.ToString(), s.StartAt, s.EndAt, s.ClosedAt, s.VoidedAt, s.Version }).SingleOrDefaultAsync(token);
        if (season is null) return NotFound();
        var audit = await context.RankSeasonVoidAudits.AsNoTracking().SingleOrDefaultAsync(a => a.SeasonId == seasonId, token);
        return Ok(new { Season = season, VoidAudit = audit });
    }
}
