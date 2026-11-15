using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Repositories.Interfaces;

namespace SportHub.API.Repositories;

public class UserSportRankRepository : IUserSportRankRepository
{
    public async Task WithSeasonBarrierAsync(int sportId, bool manualElo, Func<Task> action)
    {
        async Task Validate()
        {
            if (await _context.RankSeasons.AnyAsync(s => s.SportId == sportId) &&
                (manualElo || !await _context.RankSeasons.AnyAsync(s => s.SportId == sportId && s.Status == Enums.RankSeasonStatus.ACTIVE)))
                throw new Exceptions.ConflictException("Rank changes require an ACTIVE season and ranked Elo must originate from Match processing.");
        }
        if (!_context.Database.IsRelational()) { await Validate(); await action(); return; }
        if (_context.Database.CurrentTransaction is not null || _context.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Rank writes require a clean unit of work.");
        _context.ChangeTracker.Clear();
        await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        try
        {
            await Data.RankSeasonWriteLock.AcquireAsync(_context, sportId);
            await Validate();
            await action();
            await transaction.CommitAsync();
        }
        catch { await transaction.RollbackAsync(); throw; }
        finally { _context.ChangeTracker.Clear(); }
    }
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
