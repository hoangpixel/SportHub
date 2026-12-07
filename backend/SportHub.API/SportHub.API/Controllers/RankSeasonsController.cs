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
public sealed record CreateRankSeasonRequest(
    [Range(1, int.MaxValue)] int SportId,
    [Range(1, int.MaxValue)] int SeasonNumber,
    [Required, StringLength(150)] string Name,
    DateTime StartAt,
    DateTime EndAt);
public sealed record RankSeasonTransitionRequest([Range(1, int.MaxValue)] int? ExpectedVersion = null);

[ApiController]
[Route("api/rank-seasons")]
[Authorize(Policy = Permissions.ManageRankSeasons)]
[ServiceFilter(typeof(ApiExceptionFilter))]
public sealed class RankSeasonsController(
    RankSeasonVoidService service,
    SeasonLifecycleService lifecycle,
    RankSeasonAdminReader reader,
    SeasonLifecycleMonitor monitor,
    Microsoft.Extensions.Options.IOptions<SeasonLifecycleSchedulerOptions> schedulerOptions,
    RankSeasonRuntimePolicy? runtime = null) : ControllerBase
{
    private int? Actor => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        && id > 0 ? id : null;

    [HttpPost("{seasonId:int}/void")]
    public async Task<IActionResult> Void(
        int seasonId,
        [FromBody] VoidRankSeasonRequest request,
        CancellationToken token)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        var result = await service.VoidAsync(seasonId, actor, request.Reason, token);
        return result.Success ? Ok(result) : result.Code switch
        {
            "Forbidden" => Forbid(),
            "NotFound" => NotFound(result),
            _ => Conflict(result)
        };
    }

    [HttpGet("{seasonId:int}")]
    public async Task<IActionResult> Get(
        int seasonId,
        CancellationToken token,
        [FromQuery] int auditPage = 1,
        [FromQuery] int auditSize = 20)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        if (!await service.CanManageAsync(actor, token))
        {
            return Forbid();
        }
        var result = await reader.GetAsync(seasonId, auditPage, auditSize, token);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet]
    public async Task<IActionResult> List(
        CancellationToken token,
        [FromQuery] int? sportId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? category = null,
        [FromQuery] int page = 1,
        [FromQuery] int size = 20)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        if (!await service.CanManageAsync(actor, token))
        {
            return Forbid();
        }
        return Ok(await reader.ListAsync(sportId, status, category, page, size, token));
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateRankSeasonRequest request,
        CancellationToken token)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        var result = await lifecycle.CreateAsync(
            request.SportId,
            request.SeasonNumber,
            request.Name,
            request.StartAt,
            request.EndAt,
            actor,
            token);
        return result.Changed ? CreatedAtAction(nameof(Get), new
        {
            seasonId = result.SeasonId
        }, result) : Ok(result);
    }

    [HttpPost("{seasonId:int}/activate")]
    public async Task<IActionResult> Activate(
        int seasonId,
        [FromBody] RankSeasonTransitionRequest request,
        CancellationToken token)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        return Ok(await lifecycle.AdvanceAsync(
            seasonId,
            Enums.RankSeasonStatus.ACTIVE,
            SeasonLifecycleActor.Manual(actor),
            request.ExpectedVersion,
            token));
    }

    [HttpPost("{seasonId:int}/close")]
    public async Task<IActionResult> Close(
        int seasonId,
        [FromBody] RankSeasonTransitionRequest request,
        CancellationToken token)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        return Ok(await lifecycle.AdvanceAsync(
            seasonId,
            Enums.RankSeasonStatus.CLOSING,
            SeasonLifecycleActor.Manual(actor),
            request.ExpectedVersion,
            token));
    }

    [HttpGet("{seasonId:int}/readiness")]
    public async Task<IActionResult> Readiness(
        int seasonId,
        CancellationToken token,
        [FromQuery] int page = 1,
        [FromQuery] int size = 20)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        if (!await service.CanManageAsync(actor, token))
        {
            return Forbid();
        }
        var result = await reader.ReadinessAsync(seasonId, null, page, size, token);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("readiness")]
    public async Task<IActionResult> ReadinessSummary(
        CancellationToken token,
        [FromQuery] int? sportId = null,
        [FromQuery] int page = 1,
        [FromQuery] int size = 20)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        if (!await service.CanManageAsync(actor, token))
        {
            return Forbid();
        }
        return Ok(await reader.ReadinessAsync(null, sportId, page, size, token));
    }

    [HttpGet("scheduler")]
    public async Task<IActionResult> Scheduler(CancellationToken token)
    {
        if (Actor is not int actor)
        {
            return Unauthorized();
        }
        if (!await service.CanManageAsync(actor, token))
        {
            return Forbid();
        }
        var settings = schedulerOptions.Value;
        return Ok(new
        {
            settings.Enabled,
            settings.PollIntervalSeconds,
            settings.BatchSize,
            ScopeSeasonIds = settings.SeasonIds,
            monitor.InstanceId,
            monitor.LastTick,
            RuntimeMode = runtime?.Mode ?? "Disabled",
            AutomaticFinalizeEnabled = settings.Enabled && runtime?.GlobalAutomation == true,
            ControlledFinalizeEnabled = runtime is { ControlledEnabled: true, ProductionFinalizeEnabled: false },
            ProductionFinalizeEnabled = runtime?.ProductionFinalizeEnabled == true
        });
    }
}
