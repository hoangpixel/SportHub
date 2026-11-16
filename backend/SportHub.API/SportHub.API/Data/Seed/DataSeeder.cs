using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;

namespace SportHub.API.Data
{
    public static class DataSeeder
    {
        public static async Task SeedAsync(AppDbContext context)
        {
            var defaultSlots = new List<TimeSlot>
            {
                // Khung giờ 1h30 (Phổ biến cho bóng đá 7 người, tennis...)
                new() { StartTime = new TimeSpan(6, 0, 0),   EndTime = new TimeSpan(7, 30, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(7, 30, 0),  EndTime = new TimeSpan(9, 0, 0),   Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(9, 0, 0),   EndTime = new TimeSpan(10, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(10, 30, 0), EndTime = new TimeSpan(12, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(13, 30, 0), EndTime = new TimeSpan(15, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(15, 0, 0),  EndTime = new TimeSpan(16, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(16, 30, 0), EndTime = new TimeSpan(18, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(18, 0, 0),  EndTime = new TimeSpan(19, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(19, 30, 0), EndTime = new TimeSpan(21, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(21, 0, 0),  EndTime = new TimeSpan(22, 30, 0), Status = "ACTIVE" },

                // Khung giờ 1h00 (Phổ biến cho cầu lông, pickleball, bóng rổ...)
                new() { StartTime = new TimeSpan(6, 0, 0),   EndTime = new TimeSpan(7, 0, 0),   Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(7, 0, 0),   EndTime = new TimeSpan(8, 0, 0),   Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(8, 0, 0),   EndTime = new TimeSpan(9, 0, 0),   Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(9, 0, 0),   EndTime = new TimeSpan(10, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(10, 0, 0),  EndTime = new TimeSpan(11, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(11, 0, 0),  EndTime = new TimeSpan(12, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(13, 0, 0),  EndTime = new TimeSpan(14, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(14, 0, 0),  EndTime = new TimeSpan(15, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(15, 0, 0),  EndTime = new TimeSpan(16, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(16, 0, 0),  EndTime = new TimeSpan(17, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(17, 0, 0),  EndTime = new TimeSpan(18, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(18, 0, 0),  EndTime = new TimeSpan(19, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(19, 0, 0),  EndTime = new TimeSpan(20, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(20, 0, 0),  EndTime = new TimeSpan(21, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(21, 0, 0),  EndTime = new TimeSpan(22, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(22, 0, 0),  EndTime = new TimeSpan(23, 0, 0),  Status = "ACTIVE" },

                // Khung giờ 30 phút (Chuẩn linh hoạt cho bóng đá kéo ghép ca 60p, 90p, 120p)
                new() { StartTime = new TimeSpan(6, 0, 0),   EndTime = new TimeSpan(6, 30, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(6, 30, 0),  EndTime = new TimeSpan(7, 0, 0),   Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(7, 0, 0),   EndTime = new TimeSpan(7, 30, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(7, 30, 0),  EndTime = new TimeSpan(8, 0, 0),   Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(8, 0, 0),   EndTime = new TimeSpan(8, 30, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(8, 30, 0),  EndTime = new TimeSpan(9, 0, 0),   Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(9, 0, 0),   EndTime = new TimeSpan(9, 30, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(9, 30, 0),  EndTime = new TimeSpan(10, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(10, 0, 0),  EndTime = new TimeSpan(10, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(10, 30, 0), EndTime = new TimeSpan(11, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(11, 0, 0),  EndTime = new TimeSpan(11, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(11, 30, 0), EndTime = new TimeSpan(12, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(12, 0, 0),  EndTime = new TimeSpan(12, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(12, 30, 0), EndTime = new TimeSpan(13, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(13, 0, 0),  EndTime = new TimeSpan(13, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(13, 30, 0), EndTime = new TimeSpan(14, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(14, 0, 0),  EndTime = new TimeSpan(14, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(14, 30, 0), EndTime = new TimeSpan(15, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(15, 0, 0),  EndTime = new TimeSpan(15, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(15, 30, 0), EndTime = new TimeSpan(16, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(16, 0, 0),  EndTime = new TimeSpan(16, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(16, 30, 0), EndTime = new TimeSpan(17, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(17, 0, 0),  EndTime = new TimeSpan(17, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(17, 30, 0), EndTime = new TimeSpan(18, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(18, 0, 0),  EndTime = new TimeSpan(18, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(18, 30, 0), EndTime = new TimeSpan(19, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(19, 0, 0),  EndTime = new TimeSpan(19, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(19, 30, 0), EndTime = new TimeSpan(20, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(20, 0, 0),  EndTime = new TimeSpan(20, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(20, 30, 0), EndTime = new TimeSpan(21, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(21, 0, 0),  EndTime = new TimeSpan(21, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(21, 30, 0), EndTime = new TimeSpan(22, 0, 0),  Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(22, 0, 0),  EndTime = new TimeSpan(22, 30, 0), Status = "ACTIVE" },
                new() { StartTime = new TimeSpan(22, 30, 0), EndTime = new TimeSpan(23, 0, 0),  Status = "ACTIVE" }
            };

            foreach (var slot in defaultSlots)
            {
                if (!await context.TimeSlots.AnyAsync(s => s.StartTime == slot.StartTime && s.EndTime == slot.EndTime))
                {
                    context.TimeSlots.Add(slot);
                }
            }
            await context.SaveChangesAsync();

            var demoOwner = await context.Users.Where(user => user.Status == SportHub.API.Enums.UserStatus.Active
                && user.UserRoles.Any(link => link.Role.Name == "OWNER")).OrderBy(user => user.Id).FirstOrDefaultAsync();
            var football = await context.Sports.FirstOrDefaultAsync(sport => sport.Name == "Football" && sport.Status == "ACTIVE");
            var badminton = await context.Sports.FirstOrDefaultAsync(sport => sport.Name == "Badminton" && sport.Status == "ACTIVE");
            if (demoOwner == null || football == null || badminton == null)
            {
                return;
            }

            // Seed Venue mẫu nếu chưa có
            if (!await context.Venues.AnyAsync())
            {
                var venue1 = new Venue
                {
                    OwnerId = demoOwner.Id,
                    Name = "CLB Thể Thao Rạng Đông",
                    Address = "123 Đường số 7, Phường Linh Trung",
                    District = "Thủ Đức",
                    City = "Hồ Chí Minh",
                    Description = "Khu phức hợp thể thao hiện đại gồm sân bóng đá mini và sân cầu lông tiêu chuẩn quốc tế.",
                    PhoneNumber = "0901234567",
                    ImageUrl = "https://images.unsplash.com/photo-1574629810360-7efbbe195018?w=800",
                    Status = "ACTIVE",
                    CreatedAt = DateTime.Now
                };

                var venue2 = new Venue
                {
                    OwnerId = demoOwner.Id,
                    Name = "Sân Bóng Chảo Lửa Sài Gòn",
                    Address = "30 Phan Thúc Duyện, Phường 4",
                    District = "Tân Bình",
                    City = "Hồ Chí Minh",
                    Description = "Sân cỏ nhân tạo chất lượng cao, hệ thống chiếu sáng LED hiện đại, phục vụ 24/7.",
                    PhoneNumber = "0987654321",
                    ImageUrl = "https://images.unsplash.com/photo-1529900248061-56429e4757db?w=800",
                    Status = "ACTIVE",
                    CreatedAt = DateTime.Now
                };

                await context.Venues.AddRangeAsync(venue1, venue2);
                await context.SaveChangesAsync();

                // Seed Court mẫu
                var court1 = new Court
                {
                    VenueId = venue1.Id,
                    SportId = football.Id,
                    Name = "Sân Bóng Đá Số 1 (Sân 5)",
                    CourtType = "Cỏ nhân tạo ngoài trời",
                    Description = "Mặt cỏ mềm chống trơn trượt, đèn chiếu sáng chuẩn thi đấu.",
                    ImageUrl = "https://images.unsplash.com/photo-1574629810360-7efbbe195018?w=800",
                    Capacity = 10,
                    Status = "AVAILABLE",
                    CreatedAt = DateTime.Now
                };

                var court2 = new Court
                {
                    VenueId = venue1.Id,
                    SportId = badminton.Id,
                    Name = "Sân Cầu Lông VIP A",
                    CourtType = "Thảm PVC trong nhà",
                    Description = "Sàn thảm tiêu chuẩn BWF, trần cao thoáng mát.",
                    ImageUrl = "https://images.unsplash.com/photo-1626224583764-f87db24ac4ea?w=800",
                    Capacity = 4,
                    Status = "AVAILABLE",
                    CreatedAt = DateTime.Now
                };

                var court3 = new Court
                {
                    VenueId = venue2.Id,
                    SportId = football.Id,
                    Name = "Sân Chảo Lửa 7 Người",
                    CourtType = "Cỏ nhân tạo ngoài trời",
                    Description = "Sân rộng đạt chuẩn thi đấu giải đấu mini.",
                    ImageUrl = "https://images.unsplash.com/photo-1529900248061-56429e4757db?w=800",
                    Capacity = 14,
                    Status = "AVAILABLE",
                    CreatedAt = DateTime.Now
                };

                await context.Courts.AddRangeAsync(court1, court2, court3);
                await context.SaveChangesAsync();

                // Seed Lịch hoạt động 7 ngày trong tuần (Thứ 2 đến Chủ nhật, từ 06:00 đến 22:30)
                var courts = new[] { court1, court2, court3 };
                var schedules = new List<CourtSchedule>();
                foreach (var court in courts)
                {
                    for (int day = 1; day <= 7; day++)
                    {
                        schedules.Add(new CourtSchedule
                        {
                            CourtId = court.Id,
                            DayOfWeek = day,
                            OpenTime = new TimeSpan(6, 0, 0),
                            CloseTime = new TimeSpan(23, 0, 0),
                            IsActive = true,
                            CreatedAt = DateTime.Now
                        });
                    }
                }
                await context.CourtSchedules.AddRangeAsync(schedules);

                // Seed Bảng giá cho từng slot
                var timeSlots = await context.TimeSlots.ToListAsync();
                var prices = new List<CourtPrice>();

                foreach (var court in courts)
                {
                    decimal basePrice = court.SportId == football.Id ? 250000m : 120000m; // Sân bóng 250k, Cầu lông 120k
                    int targetDuration = court.SportId == football.Id ? 90 : 60; // Bóng đá 90 phút, Cầu lông 60 phút
                    var courtSlots = timeSlots.Where(s => Math.Abs((s.EndTime - s.StartTime).TotalMinutes - targetDuration) < 1);
                    foreach (var slot in courtSlots)
                    {
                        // Giờ vàng chiều tối (sau 16:30) phụ thu thêm
                        decimal slotPrice = (slot.StartTime >= new TimeSpan(16, 30, 0)) ? basePrice + 50000m : basePrice;

                        prices.Add(new CourtPrice
                        {
                            CourtId = court.Id,
                            TimeSlotId = slot.Id,
                            DayOfWeek = null, // Giá áp dụng chung mọi ngày
                            Price = slotPrice,
                            Status = "ACTIVE",
                            CreatedAt = DateTime.Now
                        });
                    }
                }
                await context.CourtPrices.AddRangeAsync(prices);
                await context.SaveChangesAsync();
            }
        }
    }
}
