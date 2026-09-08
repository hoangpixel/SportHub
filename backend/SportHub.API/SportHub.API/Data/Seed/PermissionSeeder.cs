using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;
using SportHub.API.Helpers;

namespace SportHub.API.Data.Seed
{
    public static class PermissionSeeder
    {
        public static async Task SeedAsync(AppDbContext context)
        {
            // ========================================
            // 1. TẠO PERMISSION NẾU CHƯA CÓ
            // ========================================

            foreach (var permissionName in Permissions.All)
            {
                bool exists = await context.Permissions
                    .AnyAsync(p => p.Name == permissionName);

                if (!exists)
                {
                    context.Permissions.Add(new Permission
                    {
                        Name = permissionName,
                        Description = $"Permission: {permissionName}",
                        CreatedAt = DateTime.Now
                    });
                }
            }

            await context.SaveChangesAsync();


            // ========================================
            // 2. LẤY ROLE
            // ========================================

            var userRole = await context.Roles
                .FirstAsync(r => r.Name == "USER");

            var ownerRole = await context.Roles
                .FirstAsync(r => r.Name == "OWNER");

            var adminRole = await context.Roles
                .FirstAsync(r => r.Name == "ADMIN");


            // ========================================
            // 3. PERMISSION CỦA USER
            // ========================================

            string[] userPermissions =
            {
                Permissions.CreateBooking,
                Permissions.ViewOwnBookings,

                Permissions.CreateTeam,
                Permissions.RegisterTournament,

                Permissions.CreateReview
            };


            // ========================================
            // 4. PERMISSION CỦA OWNER
            // OWNER có quyền USER + quyền OWNER
            // ========================================

            string[] ownerPermissions =
            {
                Permissions.CreateBooking,
                Permissions.ViewOwnBookings,

                Permissions.CreateTeam,
                Permissions.RegisterTournament,

                Permissions.CreateReview,

                Permissions.CreateVenue,
                Permissions.UpdateOwnVenue,
                Permissions.ManageOwnCourts,
                Permissions.ViewOwnerBookings,
                Permissions.ViewOwnerDashboard
            };


            // ========================================
            // 5. ADMIN CÓ TOÀN BỘ PERMISSION
            // ========================================

            string[] adminPermissions = Permissions.All;


            await AssignPermissionsAsync(
                context,
                userRole,
                userPermissions
            );

            await AssignPermissionsAsync(
                context,
                ownerRole,
                ownerPermissions
            );

            await AssignPermissionsAsync(
                context,
                adminRole,
                adminPermissions
            );

            await context.SaveChangesAsync();
        }


        private static async Task AssignPermissionsAsync(
            AppDbContext context,
            Role role,
            IEnumerable<string> permissionNames)
        {
            var permissions = await context.Permissions
                .Where(p => permissionNames.Contains(p.Name))
                .ToListAsync();

            foreach (var permission in permissions)
            {
                bool exists = await context.RolePermissions
                    .AnyAsync(rp =>
                        rp.RoleId == role.Id &&
                        rp.PermissionId == permission.Id
                    );

                if (!exists)
                {
                    context.RolePermissions.Add(
                        new RolePermission
                        {
                            RoleId = role.Id,
                            PermissionId = permission.Id,

                            Role = role,
                            Permission = permission,

                            CreatedAt = DateTime.Now
                        }
                    );
                }
            }
        }
    }
}