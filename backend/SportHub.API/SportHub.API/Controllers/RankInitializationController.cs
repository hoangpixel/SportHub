using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers;

[ApiController, Route("api/admin/user-sport-ranks"), ServiceFilter(typeof(ApiExceptionFilter))]
[Authorize(Policy = Permissions.ManageRankSeasons)]
public sealed class RankInitializationController(
    AppDbContext db,
    RankInitializationService initialization,
    ICurrentUserService actor) : ControllerBase
{
    // Explicit administrative mutation. GET/leaderboard and login of an existing identity stay read-only for ranks.
    [HttpPost("initialize-missing")]
    public async Task<IActionResult> InitializeMissing(
        [FromQuery] int? userId,
        [FromQuery] int? sportId,
        CancellationToken token)
    {
        if (!await db.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == actor.UserId && u.Status == UserStatus.Active
                && u.UserRoles.Any(r => r.Role.RolePermissions.Any(p => p.Permission.Name == Permissions.ManageRankSeasons)), token))
        {
            return Forbid();
        }
        return Ok(await initialization.CatchUpAsync(userId, sportId, token));
    }
}
