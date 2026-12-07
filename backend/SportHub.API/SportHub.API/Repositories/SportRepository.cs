using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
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
        public async Task<List<Sport>> GetAllAsync(bool activeOnly = false)
        {
            var query = _context.Sports.AsNoTracking();
            if (activeOnly)
            {
                query = query.Where(sport => sport.Status == "ACTIVE");
            }
            return await query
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

        public async Task<(Sport Sport, RankInitializationResult? RankInitialization)?> UpdateAsync(
            int id, string? status, Func<Sport, Task>? update = null)
        {
            var relational = _context.Database.IsRelational();
            await using var transaction = relational
                ? await _context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted)
                : null;
            await RankInitializationService.AcquireEligibilityBarrierAsync(_context);

            Sport? sport;
            if (relational)
            {
                // A locking read ensures the status is current and holds the same row as sport-dependent writers.
                sport = await RankSeasonWriteLock.FindAsync(_context, id);
                if (sport is not null)
                {
                    var tracked = _context.Sports.Local.SingleOrDefault(item => item.Id == id);
                    if (tracked is null)
                    {
                        _context.Attach(sport);
                    }
                    else
                    {
                        _context.Entry(tracked).CurrentValues.SetValues(sport);
                        _context.Entry(tracked).OriginalValues.SetValues(sport);
                        sport = tracked;
                    }
                }
            }
            else
            {
                sport = await GetByIdAsync(id);
            }

            if (sport is null)
            {
                return null;
            }
            if (sport.Status != status && status == "INACTIVE")
            {
                await EnsureCanDeactivateAsync(id, relational);
            }
            if (update is not null)
            {
                await update(sport);
            }
            if (status is not null && sport.Status != status)
            {
                sport.Status = status;
                sport.UpdatedAt = DateTime.Now;
            }

            var ranks = await SaveChangesAsync();
            if (transaction is not null)
            {
                await transaction.CommitAsync();
            }
            return (sport, ranks);
        }

        private async Task EnsureCanDeactivateAsync(int sportId, bool relational)
        {
            var clock = VenueClock.System;
            var utcNow = clock.UtcNow;
            var localNow = clock.LocalNow;
            var today = localNow.Date;
            var yesterday = today.AddDays(-1);
            var time = localNow.TimeOfDay;

            if (await _context.RankSeasons.AnyAsync(season => season.SportId == sportId &&
                (season.Status == RankSeasonStatus.UPCOMING || season.Status == RankSeasonStatus.ACTIVE ||
                 season.Status == RankSeasonStatus.CLOSING)))
            {
                throw new ConflictException("Môn còn mùa xếp hạng sắp diễn ra, đang diễn ra hoặc đang chốt mùa.");
            }
            if (relational)
            {
                var activeMatches = await _context.Database.SqlQuery<int>($"""
                    SELECT EXISTS(
                        SELECT 1 FROM matches m
                        LEFT JOIN tournaments t ON t.id = m.tournament_id
                        LEFT JOIN courts c ON c.id = m.court_id
                        WHERE (t.sport_id = {sportId} OR c.sport_id = {sportId})
                          AND (m.status = 'IN_PROGRESS' OR
                               (m.status = 'SCHEDULED' AND COALESCE(m.scheduled_end_at, m.scheduled_start_at) > {localNow}))
                        UNION ALL
                        SELECT 1 FROM booking_match_occupancy m
                        JOIN courts c ON c.id = m.court_id
                        WHERE c.sport_id = {sportId} AND (m.status = 'IN_PROGRESS' OR
                            (m.status NOT IN ('CANCELLED', 'CANCELED') AND m.scheduled_end_at > {localNow}))
                    ) AS Value
                    """).ToListAsync();
                if (activeMatches.Single() != 0)
                {
                    throw new ConflictException("Môn còn trận đang diễn ra hoặc lịch thi đấu chưa kết thúc.");
                }
                var activeTournaments = await _context.Database.SqlQuery<int>($"""
                    SELECT EXISTS(
                        SELECT 1 FROM tournaments
                        WHERE sport_id = {sportId} AND status NOT IN ('COMPLETED', 'CANCELLED')
                    ) AS Value
                    """).ToListAsync();
                if (activeTournaments.Single() != 0)
                {
                    throw new ConflictException("Môn còn giải đấu chưa hoàn tất hoặc chưa hủy.");
                }
            }

            if (await (from detail in _context.BookingDetails
                       join court in _context.Courts on detail.CourtId equals court.Id
                       join slot in _context.TimeSlots on detail.TimeSlotId equals slot.Id
                       where court.SportId == sportId
                           && (detail.Booking.Status == BookingStatus.Confirmed
                               || detail.Booking.Status == BookingStatus.Pending
                               && (detail.Booking.HoldExpiresAtUtc == null || detail.Booking.HoldExpiresAtUtc > utcNow
                                   || detail.Booking.Payments.Any(payment => payment.Status == PaymentStatus.Success)))
                           && (detail.Date > today
                               || detail.Date == today && (slot.EndTime > time || slot.EndTime < slot.StartTime)
                               || detail.Date == yesterday && slot.EndTime < slot.StartTime && slot.EndTime > time)
                       select detail.Id).AnyAsync())
            {
                throw new ConflictException("Môn còn lịch đặt sân hoặc Open Play chưa kết thúc.");
            }
            var attended = await (from attendance in _context.BookingAttendances
                                  join detail in _context.BookingDetails on attendance.BookingDetailId equals detail.Id
                                  join court in _context.Courts on detail.CourtId equals court.Id
                                  where court.SportId == sportId
                                      && attendance.CheckedInAt != null
                                      && attendance.CheckedOutAt == null
                                  select attendance.BookingDetailId).AnyAsync();
            if (attended || await _context.CourtUseSessions.AnyAsync(session =>
                session.Court.SportId == sportId && session.EndedAt == null))
            {
                throw new ConflictException("Môn còn phiên sử dụng sân chưa kết thúc.");
            }
            if (await _context.RecurringBookingRequests.AnyAsync(request => request.Court.SportId == sportId
                && (request.Status == "REQUESTED" || request.Status == "OFFERED") && request.ExpiresAt > utcNow
                && (request.Status != "REQUESTED" || request.CreatedAt.AddHours(48) > utcNow)))
            {
                throw new ConflictException("Môn còn yêu cầu đặt sân định kỳ đang chờ xử lý.");
            }
        }

        // Lưu thay đổi xuống database
        public async Task<RankInitializationResult?> SaveChangesAsync()
        {
            var changed = _context.ChangeTracker.Entries<Sport>()
                .Where(e => e.State == EntityState.Added
                    || (e.State == EntityState.Modified
                        && e.Entity.Status == "ACTIVE"
                        && e.Property(s => s.Status).IsModified))
                .Select(e => e.Entity)
                .ToArray();
            if (!_initializeRanks || changed.Length == 0)
            {
                await DatabaseErrors.SaveAsync(_context);
                return null;
            }

            return await new RankInitializationService(_context, TimeProvider.System).PersistSportsAsync(changed);
        }
    }
}
