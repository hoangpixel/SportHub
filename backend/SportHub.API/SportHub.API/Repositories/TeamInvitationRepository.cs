using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Team;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories.Interfaces;

namespace SportHub.API.Repositories;

public sealed class TeamInvitationRepository(AppDbContext db) : ITeamInvitationRepository
{
    public Task<int?> GetTeamIdAsync(int id) =>
        db.TeamInvitations
        .Where(i => i.Id == id)
        .Select(i => (int?)i.TeamId)
        .SingleOrDefaultAsync();
    public Task<TeamInvitation?> GetAsync(int id) => db.TeamInvitations.SingleOrDefaultAsync(i => i.Id == id);
    public Task<TeamInvitation?> FindAsync(
        int teamId,
        int inviteeId) =>
        db.TeamInvitations.SingleOrDefaultAsync(i => i.TeamId == teamId
        && i.InviteeUserId == inviteeId);
    public Task<bool> InviterAuthorizedAsync(
        int inviterId,
        int ownerId) =>
        db.Users.AnyAsync(u => u.Id == inviterId
        && u.Status == UserStatus.Active
        &&
        (u.Id == ownerId
            || u.UserRoles.Any(r => r.Role.RolePermissions.Any(p => p.Permission.Name == Permissions.ManageTeams))));
    public void Add(TeamInvitation invitation) => db.TeamInvitations.Add(invitation);
    private IQueryable<TeamInvitationResponse> Project(IQueryable<TeamInvitation> query) =>
        query.Select(i => new TeamInvitationResponse
        {
            Id = i.Id,
            TeamId = i.TeamId,
            TeamName = i.Team.Name,
            SportName = i.Team.Sport.Name,
            TeamStatus = i.Team.Status,
            LogoUrl = i.Team.LogoUrl,
            InviterName = i.Inviter.Profile != null ? i.Inviter.Profile.FullName ?? i.Inviter.Username : i.Inviter.Username,
            InviteeUserId = i.InviteeUserId,
            InviteeName = i.Invitee.Profile != null ? i.Invitee.Profile.FullName ?? i.Invitee.Username : i.Invitee.Username,
            Status = i.Status,
            CreatedAt = i.CreatedAt,
            RespondedAt = i.RespondedAt,
            CanAccept = i.Status == "PENDING" && i.Team.Status == "ACTIVE" && i.Inviter.Status == UserStatus.Active
            &&
            (i.InviterUserId == i.Team.OwnerUserId
                || i.Inviter.UserRoles.Any(r => r.Role.RolePermissions.Any(p => p.Permission.Name == Permissions.ManageTeams)))
        });
    public Task<TeamInvitationResponse> GetResponseAsync(int id) =>
        Project(db.TeamInvitations
        .AsNoTracking()
        .Where(i => i.Id == id)).SingleAsync();
    public async Task<PagedResponse<TeamInvitationResponse>> PendingAsync(
        int page,
        int size,
        int? teamId = null,
        int? inviteeId = null)
    {
        var query = db.TeamInvitations.AsNoTracking().Where(i => i.Status == "PENDING");
        if (teamId.HasValue)
        {
            query = query.Where(i => i.TeamId == teamId);
        }
        if (inviteeId.HasValue)
        {
            query = query.Where(i => i.InviteeUserId == inviteeId);
        }
        int count = await query.CountAsync();
        var items = await Project(query
            .OrderByDescending(i => i.CreatedAt)
            .ThenByDescending(i => i.Id)
            .Skip((page - 1) * size)
            .Take(size)).ToListAsync();
        return new()
        {
            Page = page,
            Size = size,
            TotalItems = count,
            TotalPages = (int)Math.Ceiling(count / (double)size),
            Items = items
        };
    }
}
