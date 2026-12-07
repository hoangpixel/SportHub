using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs.Support;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController, Authorize, ServiceFilter(typeof(SupportExceptionFilter))]
public sealed class SupportCreationController(ISupportCreationService creations) : ControllerBase
{
    [HttpPost("api/support/conversations")]
    public async Task<ActionResult<SupportConversationResponse>> Customer(
        [FromBody] CreateSupportConversationRequest request,
        CancellationToken token) =>
        StatusCode(StatusCodes.Status201Created, await creations.CreateCustomerAsync(request, token));

    [HttpPost("api/staff/support/conversations")]
    public async Task<ActionResult<SupportConversationResponse>> Operator(
        [FromBody] CreateStaffSupportConversationRequest request,
        CancellationToken token) =>
        StatusCode(StatusCodes.Status201Created, await creations.CreateOperatorAsync(request, token));

    [HttpGet("api/staff/support/conversations/customers/{customerId:int}/venues")]
    public async Task<IActionResult> ContactVenues(int customerId, [FromServices] ISupportActorContext actors,
        [FromServices] ISupportAccessPolicy policy, [FromServices] AppDbContext db, CancellationToken token)
    {
        var actor = await actors.RequireActiveActorIdAsync(token);
        await policy.RequireOperatorAsync(actor, token);
        var venues = await policy.ReadEmploymentContactVenuesAsync(actor, customerId, token);
        var options = venues is null ? [] : await db.Venues
            .AsNoTracking()
            .Where(venue => venues.Contains(venue.Id))
            .OrderBy(venue => venue.Name)
            .Select(venue => new
            {
                venue.Id,
                venue.Name
            })
            .ToListAsync(token);
        return Ok(new
        {
            requiresVenue = venues is not null,
            venues = options
        });
    }
}
