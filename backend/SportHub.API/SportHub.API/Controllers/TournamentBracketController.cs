using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs;
using SportHub.API.Helpers;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api")]
[ServiceFilter(typeof(ApiExceptionFilter))]
public class TournamentBracketController(TournamentBracketStore store) : ControllerBase
{
    private int GetCurrentUserId()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier) ?? User.FindFirst("id");
        return claim != null && int.TryParse(claim.Value, out var id) ? id : 0;
    }

    [HttpGet("tournaments")]
    public async Task<IActionResult> GetTournaments()
    {
        var tournaments = await store.GetTournamentsAsync();
        return Ok(tournaments);
    }

    [Authorize(Policy = Permissions.ManageTournaments)]
    [HttpPost("tournaments/image")]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> UploadImage(IFormFile file, [FromServices] IImageStorageService storage)
    {
        const string folder = "tournaments";
        var url = await storage.UploadAsync(file, folder);
        return Ok(new
        {
            url,
            displayUrl = storage.GetReadUrl(url, folder) ?? url
        });
    }

    [HttpGet("tournaments/{id:int}")]
    public async Task<IActionResult> GetTournament(int id)
    {
        var tournament = await store.GetTournamentByIdAsync(id);
        if (tournament == null)
        {
            return NotFound(new { message = "Không tìm thấy giải đấu." });
        }
        return Ok(tournament);
    }

    [HttpGet("tournaments/{id:int}/bracket")]
    public async Task<IActionResult> GetBracket(int id)
    {
        var rounds = await store.GetBracketAsync(id);
        return Ok(rounds);
    }

    [Authorize(Policy = Permissions.ManageTournaments)]
    [HttpPost("tournaments/{id:int}/bracket/generate")]
    public async Task<IActionResult> GenerateBracket(int id)
    {
        var success = await store.GenerateSingleEliminationBracketAsync(id, GetCurrentUserId());
        if (!success)
        {
            return BadRequest(new { message = "Không thể sinh nhánh đấu cho giải đấu này." });
        }

        var bracket = await store.GetBracketAsync(id);
        return Ok(new
        {
            message = "Đã sinh lịch thi đấu.",
            bracket
        });
    }

    [HttpGet("tournaments/{id:int}/standings")]
    public async Task<IActionResult> GetStandings(int id)
    {
        var tournament = await store.GetTournamentByIdAsync(id);
        if (tournament is null)
        {
            return NotFound();
        }
        return Ok(await store.GetRoundRobinStandingsAsync(id));
    }

    [Authorize(Policy = Permissions.ManageMatches)]
    [HttpPut("matches/{id:int}/schedule")]
    public async Task<IActionResult> ScheduleMatch(int id, [FromBody] ScheduleMatchRequest request)
    {
        var (status, error) = await store.ScheduleMatchAsync(
            id,
            request.CourtId,
            request.ScheduledStartAt,
            request.ScheduledEndAt,
            GetCurrentUserId());
        return status switch
        {
            200 => Ok(new { message = "Xếp lịch sân cho trận đấu thành công." }),
            400 => BadRequest(new { message = error }),
            403 => Forbid(),
            503 => StatusCode(503, new { message = CourtUsageReader.UnavailableMessage }),
            404 => NotFound(new { message = error }),
            _ => Conflict(new { message = error })
        };
    }

    [Authorize(Policy = Permissions.ManageMatches)]
    [HttpPost("matches/{id:int}/result")]
    public async Task<IActionResult> RecordResult(int id, [FromBody] RecordMatchResultRequest request)
    {
        var (success, error) = await store.RecordResultAsync(
            id,
            request.ToCommand(),
            GetCurrentUserId(),
            HttpContext.RequestAborted);
        if (!success)
        {
            if (error == "Forbidden")
            {
                return Forbid();
            }
            return Conflict(new { message = error });
        }
        return Ok(new { message = "Cập nhật kết quả trận đấu và đẩy nhánh đấu thành công." });
    }

    [Authorize(Policy = Permissions.ManageMatches)]
    [HttpGet("matches/{id:int}/start-roster")]
    public async Task<IActionResult> StartRoster(
        int id,
        CancellationToken token) =>
        Ok(await store.ReadStartRosterAsync(
        id,
        GetCurrentUserId(),
        token));

    [Authorize(Policy = Permissions.ManageMatches)]
    [HttpPost("matches/{id:int}/start")]
    public async Task<IActionResult> StartMatch(int id, [FromBody] StartMatchRequest request)
    {
        var result = await store.StartMatchAsync(id, request.UserIds, GetCurrentUserId(), HttpContext.RequestAborted);
        if (result.Code == "Forbidden")
        {
            return Forbid();
        }
        return result.Success ? Ok(result) : Conflict(result);
    }

    /// <summary>Confirms and saves the additional Fair Play penalties for a live group-stage match.</summary>
    [Authorize(Policy = Permissions.ManageMatches)]
    [HttpPut("matches/{id:int}/sportsmanship")]
    [ProducesResponseType(typeof(MatchSportsmanshipConfirmationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmSportsmanship(
        int id,
        [FromBody] MatchSportsmanshipRequest request,
        CancellationToken token)
    {
        var result = await store.ConfirmSportsmanshipAsync(id, request.Team1Penalty, request.Team2Penalty,
            GetCurrentUserId(), token);
        if (!result.Success)
        {
            if (result.Code == "Forbidden")
            {
                return Forbid();
            }
            if (result.Code == "MatchNotFound")
            {
                return NotFound(new { message = "Không tìm thấy trận đấu." });
            }
            return Conflict(new { message = result.Code });
        }

        return Ok(new MatchSportsmanshipConfirmationResponse(id, request.Team1Penalty, request.Team2Penalty,
            result.Code));
    }
}
