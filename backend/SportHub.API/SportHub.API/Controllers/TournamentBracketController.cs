using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api")]
public class TournamentBracketController(TournamentBracketStore store) : ControllerBase
{
    private int GetCurrentUserId()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier) ?? User.FindFirst("id");
        return claim != null && int.TryParse(claim.Value, out var id) ? id : 1;
    }

    [HttpGet("tournaments")]
    public async Task<IActionResult> GetTournaments()
    {
        var tournaments = await store.GetTournamentsAsync();
        return Ok(tournaments);
    }

    [HttpGet("tournaments/{id:int}")]
    public async Task<IActionResult> GetTournament(int id)
    {
        var tournament = await store.GetTournamentByIdAsync(id);
        if (tournament == null) return NotFound(new { message = "Không tìm thấy giải đấu." });
        return Ok(tournament);
    }

    [HttpGet("tournaments/{id:int}/bracket")]
    public async Task<IActionResult> GetBracket(int id)
    {
        var rounds = await store.GetBracketAsync(id);
        return Ok(rounds);
    }

    [Authorize]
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
            message = "Sinh nhánh đấu Single Elimination 8 đội thành công.",
            bracket
        });
    }

    [Authorize]
    [HttpPut("matches/{id:int}/schedule")]
    public async Task<IActionResult> ScheduleMatch(int id, [FromBody] ScheduleMatchRequest request)
    {
        var (success, error) = await store.ScheduleMatchAsync(id, request.CourtId, request.ScheduledStartAt, request.ScheduledEndAt);
        if (!success)
        {
            return Conflict(new { message = error });
        }
        return Ok(new { message = "Xếp lịch sân cho trận đấu thành công." });
    }

    [Authorize]
    [HttpPost("matches/{id:int}/result")]
    public async Task<IActionResult> RecordResult(int id, [FromBody] RecordMatchResultRequest request)
    {
        var (success, error) = await store.RecordResultAsync(id, request.Team1Score, request.Team2Score, request.WinnerTeamId, GetCurrentUserId());
        if (!success)
        {
            return BadRequest(new { message = error });
        }
        return Ok(new { message = "Cập nhật kết quả trận đấu và đẩy nhánh đấu thành công." });
    }
}
