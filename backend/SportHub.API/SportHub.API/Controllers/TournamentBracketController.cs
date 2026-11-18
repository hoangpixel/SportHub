using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api")]
[ServiceFilter(typeof(ApiExceptionFilter))]
public class TournamentBracketController(TournamentBracketStore store, TournamentRegistrationService tournaments) : ControllerBase
{
    private int GetCurrentUserId()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier) ?? User.FindFirst("id");
        return claim != null && int.TryParse(claim.Value, out var id) ? id : throw new UnauthorizedAccessException();
    }


    [HttpGet("tournaments/{id:int}/bracket")]
    public async Task<IActionResult> GetBracket(int id)
    {
        await tournaments.FindAsync(id);
        if (!await tournaments.HasBracketAsync(id)) return Ok(Array.Empty<TournamentRoundDto>());
        var rounds = await store.GetBracketAsync(id);
        return Ok(rounds);
    }

    [Authorize(Policy = Permissions.ManageTournaments)]
    [HttpPost("tournaments/{id:int}/bracket/generate")]
    public async Task<IActionResult> GenerateBracket(int id)
    {
        await using var transaction = await tournaments.BeginWriteAsync(id);
        var tournament = await tournaments.FindAsync(id);
        tournaments.RequireManagement(tournament);
        if (tournament.Status != "UPCOMING" || await tournaments.HasBracketAsync(id))
            return Conflict(new { message = "The team list is locked; an existing bracket cannot be regenerated." });
        if ((await tournaments.ApprovedTeamsAsync(id)).Count != 8 || tournament.BracketType != "SINGLE_ELIMINATION")
            return Conflict(new { message = "The current bracket implementation requires exactly 8 APPROVED teams and SINGLE_ELIMINATION." });
        var success = await store.GenerateSingleEliminationBracketAsync(id, GetCurrentUserId());
        if (!success)
        {
            return BadRequest(new { message = "Không thể sinh nhánh đấu cho giải đấu này." });
        }

        if (transaction != null) await transaction.CommitAsync();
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
