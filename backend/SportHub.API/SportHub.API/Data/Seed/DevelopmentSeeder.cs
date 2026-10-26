using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Data.Seed
{
    public static class DevelopmentSeeder
    {
        public static async Task SeedAsync(
            AppDbContext context,
            IPasswordHasher<User> passwordHasher)
        {
            // ==========================================
            // 1. TẠO TÀI KHOẢN DUMMY
            // ==========================================

            await SeedUserAsync(
                context,
                passwordHasher,
                username: "user01",
                email: "user01@example.com",
                password: "12345678",
                fullName: "SportHub User",
                roleNames: new[] { "USER" }
            );

            await SeedUserAsync(
                context,
                passwordHasher,
                username: "owner01",
                email: "owner01@example.com",
                password: "12345678",
                fullName: "SportHub Owner",
                roleNames: new[] { "USER", "OWNER" }
            );

            await SeedUserAsync(
                context,
                passwordHasher,
                username: "staff01",
                email: "staff01@example.com",
                password: "12345678",
                fullName: "SportHub Staff",
                roleNames: new[] { "USER", "STAFF" }
            );

            await SeedUserAsync(
                context,
                passwordHasher,
                username: "admin01",
                email: "admin01@example.com",
                password: "12345678",
                fullName: "SportHub Admin",
                roleNames: new[] { "USER", "ADMIN" }
            );


            // ==========================================
            // 2. TẠO SPORT DUMMY
            // ==========================================

            await SeedSportsAsync(context);
        }


        // ==============================================
        // Tạo User dummy nếu username chưa tồn tại
        // và đảm bảo User có đầy đủ Role yêu cầu
        // ==============================================
        private static async Task SeedUserAsync(
            AppDbContext context,
            IPasswordHasher<User> passwordHasher,
            string username,
            string email,
            string password,
            string fullName,
            IEnumerable<string> roleNames)
        {
            var user = await context.Users
                .Include(u => u.UserRoles)
                .FirstOrDefaultAsync(u =>
                    u.Username == username
                );

            // Nếu chưa có User thì tạo mới
            if (user == null)
            {
                user = new User
                {
                    Username = username,
                    Email = email,

                    Status = UserStatus.Active,

                    CreatedAt = DateTime.Now,

                    Profile = new UserProfile
                    {
                        FullName = fullName,
                        CreatedAt = DateTime.Now
                    }
                };

                // Hash password trước khi lưu DB
                user.PasswordHash =
                    passwordHasher.HashPassword(
                        user,
                        password
                    );

                context.Users.Add(user);

                // Save trước để User có Id
                await context.SaveChangesAsync();
            }


            // ==========================================
            // GÁN ROLE CHO USER
            // ==========================================

            var roles = await context.Roles
                .Where(r => roleNames.Contains(r.Name))
                .ToListAsync();

            foreach (var role in roles)
            {
                bool hasRole = await context.UserRoles
                    .AnyAsync(ur =>
                        ur.UserId == user.Id &&
                        ur.RoleId == role.Id
                    );

                if (!hasRole)
                {
                    context.UserRoles.Add(
                        new UserRole
                        {
                            UserId = user.Id,
                            RoleId = role.Id,

                            CreatedAt = DateTime.Now
                        }
                    );
                }
            }

            await context.SaveChangesAsync();
        }


        // ==============================================
        // Tạo danh sách môn thể thao mẫu
        // ==============================================
        private static async Task SeedSportsAsync(
            AppDbContext context)
        {
            var sports = new (string Name, int Duration, string Description)[]
            {
                ("Football", 90, "Bóng đá sân 5 / sân 7 / sân 11"),
                ("Badminton", 60, "Cầu lông đơn và đôi"),
                ("Tennis", 60, "Quần vợt sân cứng / sân đất nện"),
                ("Basketball", 40, "Bóng rổ 3x3 và 5x5"),
                ("Volleyball", 60, "Bóng chuyền trong nhà và bãi biển"),
                ("Pickleball", 60, "Pickleball phong trào và thi đấu")
            };

            foreach (var item in sports)
            {
                var existing = await context.Sports
                    .FirstOrDefaultAsync(s => s.Name == item.Name);

                if (existing == null)
                {
                    context.Sports.Add(
                        new Sport
                        {
                            Name = item.Name,
                            DefaultMatchDurationMinutes = item.Duration,
                            Description = item.Description,
                            Status = "ACTIVE",
                            CreatedAt = DateTime.Now
                        }
                    );
                }
                else if (existing.DefaultMatchDurationMinutes == 0)
                {
                    existing.DefaultMatchDurationMinutes = item.Duration;
                }
            }

            await context.SaveChangesAsync();
        }
    }
}