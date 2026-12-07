using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api/tournaments")]
[ServiceFilter(typeof(ApiExceptionFilter))]
[ServiceFilter(typeof(TeamExceptionFilter))]
public sealed class TournamentRegistrationController(TournamentRegistrationService tournaments) : ControllerBase
{
    private int Actor => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    [Authorize(Policy = Permissions.ManageTournaments)]
    [HttpPost]
    public async Task<IActionResult> Create(CreateTournamentRequest request, CancellationToken token) =>
        StatusCode(201, new { id = await tournaments.CreateAsync(request, Actor, token) });

    [Authorize(Policy = Permissions.ManageTournaments)]
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(
        int id,
        CreateTournamentRequest request,
        CancellationToken token) =>
        Ok(await tournaments.UpdateAsync(id, request, Actor, token));

    [Authorize(Policy = Permissions.ManageTournaments)]
    [HttpPut("{id:int}/image")]
    public async Task<IActionResult> UpdateImage(
        int id,
        UpdateTournamentImageRequest request,
        CancellationToken token)
    {
        await tournaments.UpdateImageAsync(id, request, Actor, token);
        return NoContent();
    }

    [Authorize(Policy = Permissions.ManageTournaments)]
    [HttpPut("{id:int}/match-duration")]
    public async Task<IActionResult> UpdateMatchDuration(
        int id,
        UpdateTournamentMatchDurationRequest request,
        CancellationToken token)
    {
        await tournaments.UpdateMatchDurationAsync(id, request, Actor, token);
        return NoContent();
    }

    [Authorize(Policy = Permissions.DeleteTournaments)]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken token)
    {
        await tournaments.DeleteAsync(id, Actor, token);
        return NoContent();
    }

    [Authorize(Policy = Permissions.ManageTournaments)]
    [HttpPost("{id:int}/status")]
    public async Task<IActionResult> ChangeStatus(
        int id,
        TournamentStatusRequest request,
        CancellationToken token) =>
        Ok(await tournaments.SetStatusAsync(id, request.Status, Actor, token, request.Reason));

    [Authorize(Policy = Permissions.ManageTournaments)]
    [HttpPost("{id:int}/extend")]
    public async Task<IActionResult> Extend(
        int id,
        ExtendTournamentRequest request,
        CancellationToken token) =>
        Ok(await tournaments.ExtendAsync(id, request.EndDate, Actor, token));

    [Authorize(Policy = TournamentRegistrationService.RegistrationPolicy)]
    [HttpPost("{id:int}/registrations")]
    public async Task<IActionResult> Register(
        int id,
        TournamentRegistrationRequest request,
        CancellationToken token) =>
        StatusCode(201, await tournaments.RegisterAsync(id, request.TeamId, request.UserIds, Actor, token));

    [Authorize(Policy = TournamentRegistrationService.RegistrationPolicy)]
    [HttpPut("{id:int}/registrations/{registrationId:int}/roster")]
    public async Task<IActionResult> Nominate(
        int id,
        int registrationId,
        TournamentRosterRequest request,
        CancellationToken token) =>
        Ok(await tournaments.NominateAsync(id, registrationId, request.UserIds, Actor, token));

    [Authorize(Policy = TournamentRegistrationService.RegistrationPolicy)]
    [HttpDelete("{id:int}/registrations/{registrationId:int}")]
    public async Task<IActionResult> Withdraw(int id, int registrationId, CancellationToken token)
    {
        await tournaments.WithdrawAsync(id, registrationId, Actor, token);
        return NoContent();
    }

    [Authorize(Policy = Permissions.ManageTournaments)]
    [HttpPost("{id:int}/registrations/{registrationId:int}/review")]
    public async Task<IActionResult> Review(
        int id,
        int registrationId,
        TournamentReviewRequest request,
        CancellationToken token) =>
        Ok(await tournaments.ReviewAsync(id, registrationId, request.Approve, Actor, token));

    [Authorize(Policy = TournamentRegistrationService.RegistrationPolicy)]
    [HttpGet("{id:int}/registrations/{registrationId:int}")]
    public async Task<IActionResult> Read(int id, int registrationId, CancellationToken token) =>
        Ok(await tournaments.GetRegistrationAsync(id, registrationId, Actor, token));

    [Authorize(Policy = Permissions.ManageTournaments)]
    [HttpGet("{id:int}/registrations")]
    public async Task<IActionResult> List(int id, CancellationToken token) =>
        Ok(await tournaments.ListAsync(id, Actor, token));

    [Authorize(Policy = TournamentRegistrationService.RegistrationPolicy)]
    [HttpGet("{id:int}/registrations/my")]
    public async Task<IActionResult> Mine(int id, CancellationToken token) =>
        Ok(await tournaments.ListMineAsync(id, Actor, token));

    [Authorize(Policy = TournamentRegistrationService.RegistrationPolicy)]
    [HttpGet("{id:int}/eligible-teams")]
    public async Task<IActionResult> EligibleTeams(int id, CancellationToken token) =>
        Ok(await tournaments.EligibleTeamsAsync(id, Actor, token));

    [HttpGet("{id:int}/approved-teams")]
    public async Task<IActionResult> ApprovedTeams(int id, CancellationToken token) =>
        Ok(await tournaments.ApprovedTeamsAsync(id, token));
}
