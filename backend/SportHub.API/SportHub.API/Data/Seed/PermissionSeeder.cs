using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;
using SportHub.API.Helpers;

namespace SportHub.API.Data.Seed
{
    public static class PermissionSeeder
    {
        public static async Task SeedAsync(AppDbContext context, IReadOnlyCollection<int> newRoleIds)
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
                .FirstOrDefaultAsync(r => r.Name == "USER");

            var ownerRole = await context.Roles
                .FirstOrDefaultAsync(r => r.Name == "OWNER");

            var staffRole = await context.Roles
                .FirstOrDefaultAsync(r => r.Name == "STAFF");

            var adminRole = await context.Roles
                .FirstOrDefaultAsync(r => r.Name == "ADMIN");


            // ========================================
            // 3. PERMISSION CỦA USER
            // ========================================

            string[] userPermissions =
            {
                Permissions.ViewSports,
                Permissions.ViewVenues,
                Permissions.ViewCourts,
                Permissions.CreateBooking,
                Permissions.ViewOwnBookings,
                Permissions.ViewTeams,
                Permissions.CreateTeam,
                Permissions.ViewTournaments,
                Permissions.RegisterTournament,
                Permissions.ViewMatches,
                Permissions.CreateReview,
                Permissions.ViewSupport
            };


            // ========================================
            // 4. PERMISSION CỦA OWNER
            // ========================================

            string[] ownerPermissions =
            {
                Permissions.ViewSports,
                Permissions.ViewVenues,
                Permissions.ViewCourts,
                Permissions.CreateBooking,
                Permissions.ViewOwnBookings,
                Permissions.ViewTeams,
                Permissions.CreateTeam,
                Permissions.ViewTournaments,
                Permissions.RegisterTournament,
                Permissions.ViewMatches,
                Permissions.CreateReview,
                Permissions.ViewSupport,

                Permissions.ViewOwnerDashboard,
                Permissions.CreateVenue,
                Permissions.UpdateOwnVenue,
                Permissions.ManageOwnCourts,
                Permissions.OperateCourts,
                Permissions.ViewOwnerBookings
            };


            // ========================================
            // 5. PERMISSION CỦA STAFF
            // ========================================

            string[] staffPermissions =
            {
                Permissions.OperateCourts,
                Permissions.ViewUsers,
                Permissions.ViewSports,
                Permissions.ViewVenues,
                Permissions.ViewCourts,
                Permissions.ManageBookings,
                Permissions.ModerateReviews,
                Permissions.ViewTeams,
                Permissions.ViewTournaments,
                Permissions.ManageTournaments,
                Permissions.ViewMatches,
                Permissions.ManageMatches,
                Permissions.ViewSupport,
                Permissions.ManageSupport
            };


            // ========================================
            // 6. ADMIN CÓ TOÀN BỘ PERMISSION
            // ========================================

            // Season VOID is an explicit operational grant, including for ADMIN; never auto-assign it.
            string[] adminPermissions = Permissions.All.Where(p => p != Permissions.ManageRankSeasons && p != Permissions.FinalizeRankSeasons).ToArray();


            if (userRole != null && newRoleIds.Contains(userRole.Id))
            {
                await AssignPermissionsAsync(context, userRole, userPermissions);
            }

            if (ownerRole != null && newRoleIds.Contains(ownerRole.Id))
            {
                await AssignPermissionsAsync(context, ownerRole, ownerPermissions);
            }

            if (staffRole != null && newRoleIds.Contains(staffRole.Id))
            {
                await AssignPermissionsAsync(context, staffRole, staffPermissions);
            }

            if (adminRole != null && newRoleIds.Contains(adminRole.Id))
            {
                await AssignPermissionsAsync(context, adminRole, adminPermissions);
            }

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
