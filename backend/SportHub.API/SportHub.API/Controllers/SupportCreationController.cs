using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Support;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController, Authorize, ServiceFilter(typeof(SupportExceptionFilter))]
public sealed class SupportCreationController(ISupportCreationService creations) : ControllerBase
{
    [HttpPost("api/support/conversations")]
    public async Task<ActionResult<SupportConversationResponse>> Customer([FromBody] CreateSupportConversationRequest request, CancellationToken token) =>
        StatusCode(StatusCodes.Status201Created, await creations.CreateCustomerAsync(request, token));

    [HttpPost("api/staff/support/conversations")]
    public async Task<ActionResult<SupportConversationResponse>> Operator([FromBody] CreateStaffSupportConversationRequest request, CancellationToken token) =>
        StatusCode(StatusCodes.Status201Created, await creations.CreateOperatorAsync(request, token));
}
