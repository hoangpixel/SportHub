using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Team;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController, Authorize]
[ServiceFilter(typeof(ApiExceptionFilter))]
[ServiceFilter(typeof(TeamExceptionFilter))]
[Route("api/teams")]
public sealed class TeamsController(ITeamService teams) : ControllerBase
{
    [HttpGet, Authorize(Policy = Permissions.ViewTeams)]
    public async Task<IActionResult> List([FromQuery] TeamQuery query) => Ok(await teams.GetPagedAsync(query));

    [HttpGet("my"), Authorize(Policy = Permissions.ViewTeams)]
    public async Task<IActionResult> Mine([FromQuery] TeamQuery query) => Ok(await teams.GetPagedAsync(query, true));

    [HttpGet("{id:int}"), Authorize(Policy = Permissions.ViewTeams)]
    public async Task<IActionResult> Details(int id) => Ok(await teams.GetDetailsAsync(id));

    [HttpPost, Authorize(Policy = Permissions.CreateTeam)]
    public async Task<IActionResult> Create(CreateTeamRequest request)
    {
        var result = await teams.CreateAsync(request);
        return CreatedAtAction(nameof(Details), new { id = result.Id }, result);
    }

    // Ownership OR current database MANAGE_TEAMS is enforced by the service.
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(
        int id,
        UpdateTeamRequest request) => Ok(await teams.UpdateAsync(id, request));

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> Status(
        int id,
        TeamStatusRequest request) =>
        Ok(await teams.SetStatusAsync(id, request));

    [HttpGet("{id:int}/members"), Authorize(Policy = Permissions.ViewTeams)]
    public async Task<IActionResult> Members(int id) => Ok(await teams.GetMembersAsync(id));

    [HttpPut("{id:int}/logo"), Consumes("multipart/form-data")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<IActionResult> Logo(
        int id,
        IFormFile file) => Ok(await teams.UploadLogoAsync(id, file));

    [HttpDelete("{id:int}/members/{userId:int}")]
    public async Task<IActionResult> RemoveMember(int id, int userId)
    {
        await teams.RemoveMemberAsync(id, userId);
        return NoContent();
    }
}
