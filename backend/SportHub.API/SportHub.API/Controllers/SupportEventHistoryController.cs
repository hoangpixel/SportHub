using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Support;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController, Authorize, ServiceFilter(typeof(SupportExceptionFilter))]
public sealed class SupportEventHistoryController(ISupportEventHistoryService history) : ControllerBase
{
    [HttpGet("api/support/conversations/{id}/events")]
    public async Task<ActionResult<SupportReadPage<SupportHistoryEventResponse>>> Events(int id,
        [FromQuery] int page = 0, [FromQuery] int size = 30, CancellationToken token = default) =>
        Ok(await history.ReadAsync(id, page, size, token));
}
