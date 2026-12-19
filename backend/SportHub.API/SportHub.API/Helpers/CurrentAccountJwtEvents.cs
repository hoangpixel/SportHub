using Microsoft.AspNetCore.Authentication.JwtBearer;
using SportHub.API.Enums;
using SportHub.API.Repositories.Interfaces;
using System.Security.Claims;

namespace SportHub.API.Helpers;

public sealed class CurrentAccountJwtEvents(IUserRepository users, JwtHelper jwt) : JwtBearerEvents
{
    public override async Task TokenValidated(TokenValidatedContext context)
    {
        if (!int.TryParse(context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
        {
            context.Fail("Invalid account.");
            return;
        }
        var user = await users.GetByIdAsync(id);
        if (user == null || user.Status != UserStatus.Active || !jwt.HasCredential(user) ||
            context.Principal?.FindFirstValue("credential_version") != jwt.CredentialVersion(user))
        {
            context.Fail("Account or credentials are no longer valid.");
            return;
        }

        // Never authorize against a stale role/permission snapshot in a JWT.
        var identity = (ClaimsIdentity)context.Principal!.Identity!;
        foreach (var claim in identity.FindAll(identity.RoleClaimType).Concat(identity.FindAll("permission")).ToList())
        {
            identity.RemoveClaim(claim);
        }
        foreach (var role in user.UserRoles.Select(r => r.Role.Name).Distinct())
        {
            identity.AddClaim(new Claim(identity.RoleClaimType, role));
        }
        foreach (var permission in user.UserRoles
            .SelectMany(r => r.Role.RolePermissions)
            .Select(p => p.Permission.Name)
            .Distinct())
        {
            identity.AddClaim(new Claim("permission", permission));
        }
    }
}
