using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Team;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController, Authorize]
[ServiceFilter(typeof(ApiExceptionFilter))]
[ServiceFilter(typeof(TeamExceptionFilter))]
public sealed class TeamInvitationsController(ITeamInvitationService invitations) : ControllerBase
{
    [HttpPost("api/teams/{teamId:int}/invitations")]
    public async Task<IActionResult> Invite(int teamId, InviteTeamMemberRequest request)
    {
        var result = await invitations.SendAsync(teamId, request);
        return StatusCode(201, result);
    }
    [HttpGet("api/teams/{teamId:int}/invitations")]
    public async Task<IActionResult> Pending(
        int teamId,
        int page = 1,
        int size = 10) =>
        Ok(await invitations.TeamPendingAsync(
        teamId,
        page,
        size));
    [HttpGet("api/team-invitations/my")]
    public async Task<IActionResult> Mine(
        int page = 1,
        int size = 10) => Ok(await invitations.MineAsync(page, size));
    [HttpPost("api/team-invitations/{id:int}/accept")]
    public async Task<IActionResult> Accept(int id) => Ok(await invitations.RespondAsync(id, true));
    [HttpPost("api/team-invitations/{id:int}/decline")]
    public async Task<IActionResult> Decline(int id) => Ok(await invitations.RespondAsync(id, false));
    [HttpDelete("api/team-invitations/{id:int}")]
    public async Task<IActionResult> Cancel(int id)
    {
        await invitations.CancelAsync(id);
        return NoContent();
    }
}
