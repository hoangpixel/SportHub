using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Rank;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed record FinalizeRankSeasonRequest([Range(1, int.MaxValue)] int ExpectedVersion,
    [Required, RegularExpression("^[0-9A-Fa-f]{64}$")] string ExpectedEvidenceFingerprint,
    [Required, RegularExpression("^FINALIZE_SEASON_V1$")] string Confirmation);

[ApiController]
[Route("api/rank-seasons")]
[Authorize]
[ServiceFilter(typeof(ApiExceptionFilter))]
public sealed class RankSeasonFinalizationController(
    SeasonFinalizationInspector inspector,
    RankSeasonFinalizeService engine) : ControllerBase
{
    private int? Actor => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        && id > 0 ? id : null;
    [HttpGet("{seasonId:int}/finalize-preview")]
    [Authorize(Policy = Permissions.ManageRankSeasons)]
    public async Task<IActionResult> Preview(
        int seasonId,
        CancellationToken token,
        int page = 1,
        int size = 20)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        return Ok(await inspector.PreviewAsync(seasonId, actor, page, size, token));
    }
    [HttpPost("{seasonId:int}/finalize")]
    [Authorize(Policy = Permissions.FinalizeRankSeasons)]
    public async Task<IActionResult> Finalize(
        int seasonId,
        [FromBody] FinalizeRankSeasonRequest request,
        CancellationToken token)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        var result = await engine.FinalizeControlledAsync(
            seasonId,
            new(
            actor,
            request.ExpectedVersion,
            request.ExpectedEvidenceFingerprint,
            request.Confirmation),
            token);
        var response = new
        {
            Code = result.Outcome == SeasonFinalizeOutcome.ProductionUnavailable ? "FINALIZATION_UNAVAILABLE" : result.Outcome.ToString(),
            result.SeasonId,
            result.SportId,
            result.AuditId,
            result.AuditSource,
            result.SnapshotCount,
            result.ClosedAt,
            result.EvidenceFingerprint,
            result.Blockers,
            PolicyId = Entities.RankSeasonFinalizationAudit.Policy
        };
        return result.Outcome switch
        {
            SeasonFinalizeOutcome.Forbidden => Forbid(),
            SeasonFinalizeOutcome.NotFound => NotFound(response),
            SeasonFinalizeOutcome.ProductionUnavailable => StatusCode(StatusCodes.Status503ServiceUnavailable, response),
            SeasonFinalizeOutcome.Finalized or SeasonFinalizeOutcome.AlreadyFinalized => Ok(response),
            _ => Conflict(response)
        };
    }
    [HttpGet("{seasonId:int}/completion-preview")]
    [Authorize(Policy = Permissions.ManageRankSeasons)]
    public async Task<IActionResult> CompletionPreview(
        int seasonId,
        CancellationToken token,
        int page = 1,
        int size = 20)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        return Ok(await inspector.PreviewAsync(seasonId, actor, page, size, token, complete: true));
    }
    [HttpPost("{seasonId:int}/complete")]
    [Authorize(Policy = Permissions.FinalizeRankSeasons)]
    public async Task<IActionResult> Complete(
        int seasonId,
        [FromBody] FinalizeRankSeasonRequest request,
        CancellationToken token)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        var result = await engine.CompleteControlledAsync(
            seasonId,
            new(
            actor,
            request.ExpectedVersion,
            request.ExpectedEvidenceFingerprint,
            request.Confirmation),
            token);
        var response = new
        {
            Code = result.Outcome == SeasonFinalizeOutcome.ProductionUnavailable ? "FINALIZATION_UNAVAILABLE" : result.Outcome.ToString(),
            result.SeasonId,
            result.SportId,
            result.AuditId,
            result.AuditSource,
            result.SnapshotCount,
            result.ClosedAt,
            result.EvidenceFingerprint,
            result.Blockers
        };
        return result.Outcome switch
        {
            SeasonFinalizeOutcome.Forbidden => Forbid(),
            SeasonFinalizeOutcome.NotFound => NotFound(response),
            SeasonFinalizeOutcome.ProductionUnavailable => StatusCode(503, response),
            SeasonFinalizeOutcome.Finalized or SeasonFinalizeOutcome.AlreadyFinalized => Ok(response),
            _ => Conflict(response)
        };
    }
}
