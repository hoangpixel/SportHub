using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Repositories;

namespace SportHub.API.Services;

public static class SeasonFinalizationAuthorization
{
    public static Task<bool> HasAsync(
        AppDbContext context,
        int actor,
        string permission,
        CancellationToken token) =>
        context.Users.AnyAsync(u => u.Id == actor
            && u.Status == UserStatus.Active
            && u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(rp => rp.Permission.Name == permission)), token);

    // Called after the existing Sport -> Season -> ranks barrier. Holds grants until commit.
    public static async Task<bool> LockAsync(
        AppDbContext context,
        int actor,
        string permission,
        CancellationToken token)
    {
        var store = new MatchIntegrationRepository(context);
        await using var user = store.Command("SELECT Id FROM Users WHERE Id=@id AND Status=0 FOR SHARE", ("@id", actor));
        if (await user.ExecuteScalarAsync(token) is null)
        {
            return false;
        }
        await using var grant = store.Command(
            "SELECT p.Id FROM Permissions p JOIN RolePermissions rp ON rp.PermissionId=p.Id JOIN UserRoles ur ON ur.RoleId=rp.RoleId WHERE ur.UserId=@id AND p.Name=@permission FOR SHARE",
            ("@id", actor),
            ("@permission", permission));
        return await grant.ExecuteScalarAsync(token) is not null;
    }
}
