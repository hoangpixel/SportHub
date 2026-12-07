using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services;

namespace SportHub.API.Repositories
{
    public class SportRepository : ISportRepository
    {
        private readonly AppDbContext _context;
        private readonly bool _initializeRanks;

        public SportRepository(AppDbContext context, bool initializeRanks = true)
        {
            _context = context;
            _initializeRanks = initializeRanks;
        }

        // Lấy toàn bộ danh sách môn thể thao
        public async Task<List<Sport>> GetAllAsync()
        {
            return await _context.Sports
                .AsNoTracking()
                .OrderBy(s => s.Name)
                .ToListAsync();
        }

        // Phân trang danh sách môn thể thao với tìm kiếm & lọc
        public async Task<(List<Sport> Sports, int TotalCount)> GetPagedAsync(
            int page,
            int size,
            string? keyword = null,
            string? status = null)
        {
            var query = _context.Sports
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                string kw = keyword.Trim().ToLower();
                query = query.Where(s =>
                    s.Name.ToLower().Contains(kw) ||
                    (s.Description != null && s.Description.ToLower().Contains(kw))
                );
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                string st = status.Trim().ToUpperInvariant();
                query = query.Where(s => s.Status.ToUpper() == st);
            }

            int totalCount = await query.CountAsync();

            var sports = await query
                .OrderBy(s => s.Name)
                .ThenBy(s => s.Id)
                .Skip((page - 1) * size)
                .Take(size)
                .ToListAsync();

            return (sports, totalCount);
        }

        // Lấy môn thể thao theo ID
        public async Task<Sport?> GetByIdAsync(int id)
        {
            return await _context.Sports
                .FirstOrDefaultAsync(s => s.Id == id);
        }

        // Kiểm tra tên môn thể thao đã tồn tại hay chưa
        public async Task<bool> ExistsByNameAsync(
            string name,
            int? excludeId = null)
        {
            string normalizedName = name.Trim().ToLower();

            return await _context.Sports
                .AnyAsync(s =>
                    s.Name.ToLower() == normalizedName &&
                    (!excludeId.HasValue || s.Id != excludeId.Value)
                );
        }

        // Thêm môn thể thao mới vào DbContext
        public async Task AddAsync(Sport sport)
        {
            await _context.Sports.AddAsync(sport);
        }

        // Đánh dấu môn thể thao cần xóa
        public void Remove(Sport sport)
        {
            _context.Sports.Remove(sport);
        }

        // Lưu thay đổi xuống database
        public async Task<RankInitializationResult?> SaveChangesAsync()
        {
            var changed = _context.ChangeTracker.Entries<Sport>().Where(e => e.State == EntityState.Added
                || (e.State == EntityState.Modified && e.Property(s => s.Status).IsModified)).Select(e => e.Entity).ToArray();
            if (!_initializeRanks || changed.Length == 0)
            {
                await DatabaseErrors.SaveAsync(_context);
                return null;
            }

            return await new RankInitializationService(_context, TimeProvider.System).PersistSportsAsync(changed);
        }
    }
}
