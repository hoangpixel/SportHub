using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController, Route("api/tournaments")]
[ServiceFilter(typeof(ApiExceptionFilter))]
public sealed class TournamentsController(TournamentRegistrationService tournaments) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List() => Ok(await tournaments.ListAsync());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id) => Ok(await tournaments.DetailsAsync(id));

    [HttpPost, Authorize(Policy = Permissions.ManageTournaments)]
    public async Task<IActionResult> Create(TournamentWriteRequest request)
    {
        var result = await tournaments.CreateAsync(request);
        return CreatedAtAction(nameof(Details), new { id = result.Id }, result);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Permissions.ManageTournaments)]
    public async Task<IActionResult> Update(int id, TournamentWriteRequest request) => Ok(await tournaments.UpdateAsync(id, request));

    [HttpGet("{id:int}/eligible-teams"), Authorize]
    public async Task<IActionResult> EligibleTeams(int id) => Ok(await tournaments.EligibleTeamsAsync(id));

    [HttpGet("{id:int}/registrations"), Authorize]
    public async Task<IActionResult> Registrations(int id) => Ok(await tournaments.RegistrationsAsync(id));

    [HttpPost("{id:int}/registrations"), Authorize(Policy = Permissions.RegisterTournament)]
    public async Task<IActionResult> Register(int id, TournamentRegistrationRequest request)
    {
        var result = await tournaments.RegisterAsync(id, request.TeamId);
        return CreatedAtAction(nameof(Registrations), new { id }, result);
    }

    [HttpPatch("{id:int}/registrations/{registrationId:int}"), Authorize(Policy = Permissions.ManageTournaments)]
    public async Task<IActionResult> Review(int id, int registrationId, TournamentReviewRequest request) =>
        Ok(await tournaments.ReviewAsync(id, registrationId, request.Status));

    [HttpGet("{id:int}/approved-teams")]
    public async Task<IActionResult> ApprovedTeams(int id) => Ok(await tournaments.ApprovedTeamsAsync(id));
}
