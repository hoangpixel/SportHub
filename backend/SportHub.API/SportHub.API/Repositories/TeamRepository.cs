using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Exceptions;
using SportHub.API.Data;
using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Team;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Repositories.Interfaces;

namespace SportHub.API.Repositories;

public sealed class TeamRepository(AppDbContext db) : ITeamRepository
{
    private IQueryable<TeamResponse> Project(IQueryable<Team> query, int viewerId, bool administrator) =>
        query.Select(t => new TeamResponse
        {
            Id = t.Id,
            Name = t.Name,
            Description = t.Description,
            LogoUrl = t.LogoUrl,
            OwnerUserId = t.OwnerUserId,
            OwnerName = t.Owner.Profile != null ? t.Owner.Profile.FullName ?? t.Owner.Username : t.Owner.Username,
            SportId = t.SportId,
            SportName = t.Sport.Name,
            Status = t.Status,
            CreatedAt = t.CreatedAt,
            UpdatedAt = t.UpdatedAt,
            MemberCount = t.Members.Count(m => m.Status == "ACTIVE"),
            CurrentUserRole = t.OwnerUserId == viewerId ? "OWNER" :
                t.Members
                    .Where(m => m.UserId == viewerId
                        && m.Status == "ACTIVE")
                    .Select(m => m.TeamRole)
                    .FirstOrDefault(),
            CanManage = administrator || t.OwnerUserId == viewerId
        });

    public async Task<PagedResponse<TeamResponse>> GetPagedAsync(
        TeamQuery request,
        int viewerId,
        bool administrator,
        bool mine)
    {
        var query = db.Teams.AsNoTracking();
        if (mine)
        {
            query = query.Where(t => t.OwnerUserId == viewerId
                || t.Members.Any(m => m.UserId == viewerId
                && m.Status == "ACTIVE"));
        }        // Inactive teams are visible only to their owner/current members or a global manager.
        if (!administrator)
        {
            query = query.Where(t => t.Status == "ACTIVE"
                || t.OwnerUserId == viewerId
                || t.Members.Any(m => m.UserId == viewerId
                && m.Status == "ACTIVE"));
        }
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            query = query.Where(t => t.Name.Contains(request.Keyword.Trim()));
        }
        if (request.SportId.HasValue)
        {
            query = query.Where(t => t.SportId == request.SportId);
        }
        if (request.Status != null)
        {
            query = query.Where(t => t.Status == request.Status);
        }
        int total = await query.CountAsync();
        var items = await Project(
            query
            .OrderBy(t => t.Name)
            .ThenBy(t => t.Id)
            .Skip((request.Page - 1) * request.Size)
            .Take(request.Size),
            viewerId,
            administrator).ToListAsync();
        return new()
        {
            Page = request.Page,
            Size = request.Size,
            TotalItems = total,
            TotalPages = (int)Math.Ceiling(total / (double)request.Size),
            Items = items
        };
    }

    public Task<TeamResponse?> GetDetailsAsync(int id, int viewerId, bool administrator) =>
        Project(db.Teams
            .AsNoTracking()
            .Where(t => t.Id == id), viewerId, administrator).SingleOrDefaultAsync();

    public Task<List<TeamMemberResponse>> GetMembersAsync(int id) => db.TeamMembers
        .AsNoTracking()
        .Where(m => m.TeamId == id && m.Status == "ACTIVE")
        .OrderBy(m => m.Id)
        .Select(m => new TeamMemberResponse
        {
            UserId = m.UserId,
            FullName = m.User.Profile != null ? m.User.Profile.FullName ?? m.User.Username : m.User.Username,
            AvatarUrl = m.User.Profile != null ? m.User.Profile.AvatarUrl : null,
            TeamRole = m.TeamRole,
            Status = m.Status,
            JoinedAt = m.JoinedAt
        })
        .ToListAsync();

    public Task<Sport?> GetSportAsync(int id) => db.Sports
        .AsNoTracking()
        .SingleOrDefaultAsync(s => s.Id == id);
    public Task<User?> GetUserByEmailAsync(string email) =>
        db.Users
        .AsNoTracking()
        .SingleOrDefaultAsync(u => u.Email == email);
    public Task<TeamMember?> GetMemberAsync(
        int teamId,
        int userId) =>
        db.TeamMembers.SingleOrDefaultAsync(m => m.TeamId == teamId
        && m.UserId == userId);
    public void AddMember(TeamMember member) => db.TeamMembers.Add(member);
    public async Task AddAsync(Team team)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted) : null;
        var sport = transaction is null
            ? await GetSportAsync(team.SportId)
            : await RankSeasonWriteLock.FindAsync(db, team.SportId);
        if (sport is null)
        {
            throw new TeamException(404, "Không tìm thấy môn thể thao.");
        }
        if (sport.Status != "ACTIVE")
        {
            throw new TeamException(409, "Môn thể thao đang ngừng hoạt động.");
        }
        db.Teams.Add(team);
        await DatabaseErrors.SaveAsync(db);
        if (transaction is not null)
        {
            await transaction.CommitAsync();
        }
    }

    public async Task WithLockedTeamAsync(int id, Func<Team?, Task> action)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        // Serialize membership/status changes, including reactivation of an existing membership.
        // Materialize directly: do not compose an outer query around FOR UPDATE.
        var teams = await db.Teams
            .FromSqlInterpolated($"SELECT * FROM `Teams` WHERE `Id` = {id} FOR UPDATE")
            .ToListAsync();
        await action(teams.SingleOrDefault());
        await DatabaseErrors.SaveAsync(db);
        await transaction.CommitAsync();
    }
}
