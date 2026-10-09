using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;

namespace SportHub.API.Data.Seed
{
    public static class RoleSeeder
    {
        public static async Task SeedAsync(AppDbContext context)
        {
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
                    context.Roles.Add(new Role
                    {
                        Name = roleName,
                        Description = roleName switch
                        {
                            "USER" => "Người dùng hệ thống",
                            "OWNER" => "Chủ sân thể thao",
                            "STAFF" => "Nhân viên hỗ trợ và quản lý giải đấu/kết quả trận",
                            "ADMIN" => "Quản trị viên toàn hệ thống",
                            _ => null
                        },
                        CreatedAt = DateTime.Now
                    });
                }
            }

            await context.SaveChangesAsync();
        }
    }
}