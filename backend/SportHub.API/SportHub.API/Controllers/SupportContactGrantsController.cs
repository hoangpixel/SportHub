using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Support;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController, Authorize, ServiceFilter(typeof(SupportExceptionFilter))]
public sealed class SupportContactGrantsController(ISupportContactGrantAdminService grants) : ControllerBase
{
    [HttpPost("api/staff/support/conversations/contact-grants")]
    public async Task<ActionResult<int>> Create(
        [FromBody] SupportContactGrantRequest request,
        CancellationToken token) =>
        StatusCode(StatusCodes.Status201Created, await grants.CreateAsync(request, token));

    [HttpDelete("api/staff/support/conversations/contact-grants/{grantId}")]
    public async Task<IActionResult> Revoke(int grantId, CancellationToken token)
    {
        await grants.RevokeAsync(grantId, token);
        return NoContent();
    }
}
