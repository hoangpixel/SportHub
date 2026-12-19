using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;
using SportHub.API.Helpers;

namespace SportHub.API.Data.Seed;

public static class PermissionSeeder
{
    public static async Task SeedAsync(AppDbContext context,IReadOnlyCollection<int> newRoleIds)
    {
        PermissionCatalog.Validate();
        if(DefaultRolePermissions.Matrix.Values.Any(names=>names.Distinct().Count()!=names.Length||names.Any(name=>!Permissions.All.Contains(name))))
            throw new InvalidOperationException("Role defaults contain duplicate or unknown permissions.");
        // Read persisted names before staging anything. Database collation must not hide a
        // case variant that ordinal authorization would reject. Never normalize existing rows.
        var existingNames=await context.Permissions.AsNoTracking().Select(p=>p.Name).ToListAsync();
        var canonical=Permissions.All.ToHashSet(StringComparer.Ordinal);
        var caseInsensitive=Permissions.All.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(existingNames.Any(name=>caseInsensitive.Contains(name)&&!canonical.Contains(name)))
            throw new InvalidOperationException("Permission catalog casing drift requires owner review.");
        var names=existingNames.ToHashSet(StringComparer.Ordinal);
        foreach(var name in Permissions.All)
            if(names.Add(name))context.Permissions.Add(new Permission {Name=name,Description=PermissionCatalog.Description(name,null),CreatedAt=DateTime.UtcNow});
        await context.SaveChangesAsync();
        // Backfill catalog grants for ADMIN. Apply defaults to other roles only on creation.
        var roles=await context.Roles.Where(r=>r.Name=="ADMIN"||newRoleIds.Contains(r.Id)).ToListAsync();
        var roleIds=roles.Select(r=>r.Id).ToArray();
        var permissions=await context.Permissions.ToListAsync();
        var links=await context.RolePermissions.Where(rp=>roleIds.Contains(rp.RoleId)).ToListAsync();
        foreach(var role in roles)
            if(DefaultRolePermissions.Matrix.TryGetValue(role.Name,out var defaults))
                foreach(var permission in permissions.Where(p=>defaults.Contains(p.Name)))
                    if(!links.Any(rp=>rp.RoleId==role.Id&&rp.PermissionId==permission.Id))
                    {
                        var link=new RolePermission {RoleId=role.Id,PermissionId=permission.Id,Role=role,Permission=permission,CreatedAt=DateTime.UtcNow};
                        context.RolePermissions.Add(link);links.Add(link);
                    }
        await context.SaveChangesAsync();
    }
}
