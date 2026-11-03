using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Repositories.Interfaces;

namespace SportHub.API.Repositories;

public class UserSportRankRepository : IUserSportRankRepository
{
    private readonly AppDbContext _context;

    public UserSportRankRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<UserSportRank?> GetByIdAsync(int id)
    {
        return await _context.UserSportRanks
            .AsNoTracking()
            .Include(r => r.User)
            .Include(r => r.Sport)
            .FirstOrDefaultAsync(r => r.Id == id);
    }

    public async Task<UserSportRank?> GetByUserAndSportAsync(int userId, int sportId)
    {
        return await _context.UserSportRanks
            .Include(r => r.User)
            .Include(r => r.Sport)
            .FirstOrDefaultAsync(r => r.UserId == userId && r.SportId == sportId);
    }

    public async Task<List<UserSportRank>> GetByUserIdAsync(int userId)
    {
        return await _context.UserSportRanks
            .AsNoTracking()
            .Include(r => r.Sport) 
            .Where(r => r.UserId == userId)
            .ToListAsync();
    }

    public async Task<List<UserSportRank>> GetBySportIdAsync(int sportId, int limit = 50)
    {
        return await _context.UserSportRanks
            .AsNoTracking()
            .Include(r => r.User) 
            .Where(r => r.SportId == sportId)
            .OrderByDescending(r => r.RatingPoints) // Sắp xếp theo điểm từ cao đến thấp
            .ThenByDescending(r => r.Wins)          // Phụ: Nếu bằng điểm thì xét số trận thắng nhiều hơn
            .Take(limit)                            // Giới hạn số lượng trả về (ví dụ top 50)
            .ToListAsync();
    }

    public async Task AddAsync(UserSportRank userSportRank)
    {
        await _context.UserSportRanks.AddAsync(userSportRank);
    }

    public Task SaveChangesAsync()
    {
        return _context.SaveChangesAsync();
    }
}