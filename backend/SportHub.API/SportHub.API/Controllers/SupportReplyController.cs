using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Support;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController, Authorize, ServiceFilter(typeof(SupportExceptionFilter))]
public sealed class SupportReplyController(ISupportReplyService replies) : ControllerBase
{
    // Both aliases use the actual customer relationship, never the URL, as authority.
    [HttpPost("api/support/conversations/{id}/messages")]
    [HttpPost("api/staff/support/conversations/{id}/messages")]
    public async Task<ActionResult<SupportReplyResponse>> Reply(
        int id,
        [FromBody] SendSupportMessageRequest request,
        CancellationToken token) =>
        StatusCode(StatusCodes.Status201Created, await replies.ReplyAsync(id, request, token));

    [HttpPut("api/support/conversations/{id}/reopen")]
    public async Task<ActionResult<SupportConversationResponse>> Reopen(
        int id,
        [FromBody] ReopenSupportConversationRequest request,
        CancellationToken token) =>
        Ok(await replies.ReopenAsync(id, request, token));
}
