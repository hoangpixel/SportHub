using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed class SupportAuthenticationRequiredException() : Exception("Authentication required.");

public sealed class SupportActorContext(IHttpContextAccessor http, AppDbContext db) : ISupportActorContext
{
    public int RequireActorId()
    {
        var principal = http.HttpContext?.User;
        var ids = principal?.FindAll(ClaimTypes.NameIdentifier).ToArray();
        if (principal?.Identity?.IsAuthenticated != true || ids is not { Length: 1 } ||
            !int.TryParse(ids[0].Value, out var id) || id <= 0)
        {
            throw new SupportAuthenticationRequiredException();
        }
        return id;
    }

    public async Task<int> RequireActiveActorIdAsync(CancellationToken token = default)
    {
        var id = RequireActorId();
        var status = await db.Users.AsNoTracking().Where(u => u.Id == id)
            .Select(u => (UserStatus?)u.Status).SingleOrDefaultAsync(token);
        if (status != UserStatus.Active)
        {
            throw new SupportAccessDeniedException();
        }
        return id;
    }
}
