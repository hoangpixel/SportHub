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

            foreach (var roleName in roleNames)
            {
                bool exists = await context.Roles
                    .AnyAsync(r => r.Name == roleName);

                if (!exists)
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
