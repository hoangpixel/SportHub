using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Support;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController, Authorize, ServiceFilter(typeof(SupportExceptionFilter))]
public sealed class SupportAdministrationController(ISupportConversationAdminService administration) : ControllerBase
{
    [HttpPut("api/staff/support/conversations/{id}/assign")]
    public async Task<ActionResult<SupportConversationResponse>> Assign(
        int id,
        [FromBody] AssignSupportConversationRequest request,
        CancellationToken token) =>
        Ok(await administration.AssignAsync(id, request, token));

    [HttpPut("api/staff/support/conversations/{id}/status")]
    public async Task<ActionResult<SupportConversationResponse>> Status(
        int id,
        [FromBody] UpdateSupportConversationStatusRequest request,
        CancellationToken token) =>
        Ok(await administration.ChangeStatusAsync(id, request, token));
}
