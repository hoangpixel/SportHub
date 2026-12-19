using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;

namespace SportHub.API.Data.Seed
{
    public static class RoleSeeder
    {
        public static async Task<List<int>> SeedAsync(AppDbContext context)
        {
            var created = new List<Role>();
            string[] roleNames =
            {
                "USER",
                "OWNER",
                "STAFF",
                "ADMIN"
            };

            // Validate all persisted names before Add/Save; do not rely on provider collation.
            var existingNames = await context.Roles.AsNoTracking().Select(r => r.Name).ToListAsync();
            var canonical = roleNames.ToHashSet(StringComparer.Ordinal);
            var caseInsensitive = roleNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (existingNames.Any(name => caseInsensitive.Contains(name) && !canonical.Contains(name)))
                throw new InvalidOperationException("Role catalog casing drift requires owner review.");
            var names = existingNames.ToHashSet(StringComparer.Ordinal);

            foreach (var roleName in roleNames)
            {
                if (names.Add(roleName))
                {
                    var role = new Role
                    {
                        Name = roleName,
                        Description = roleName switch
                        {
                            "USER" => "Người dùng hệ thống",
                            "OWNER" => "Chủ sân thể thao",
                            "STAFF" => "Nhân viên hỗ trợ và quản lý giải đấu/kết quả trận",
                            "ADMIN" => "Quản trị hệ thống theo quyền được cấp; quyền mùa giải cấp riêng",
                            _ => null
                        },
                        CreatedAt = DateTime.Now
                    };
                    context.Roles.Add(role);
                    created.Add(role);
                }
            }

            await context.SaveChangesAsync();
            return created.Select(r => r.Id).ToList();
        }
    }
}
