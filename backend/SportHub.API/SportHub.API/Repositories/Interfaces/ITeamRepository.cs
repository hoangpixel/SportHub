using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Team;
using SportHub.API.Entities;

namespace SportHub.API.Repositories.Interfaces;

public interface ITeamRepository
{
    Task<PagedResponse<TeamResponse>> GetPagedAsync(
        TeamQuery query,
        int viewerId,
        bool administrator,
        bool mine);
    Task<TeamResponse?> GetDetailsAsync(int id, int viewerId, bool administrator);
    Task<List<TeamMemberResponse>> GetMembersAsync(int id);
    Task<Sport?> GetSportAsync(int id);
    Task<User?> GetUserByEmailAsync(string email);
    Task<TeamMember?> GetMemberAsync(int teamId, int userId);
    Task AddAsync(Team team);
    void AddMember(TeamMember member);
    Task WithLockedTeamAsync(int id, Func<Team?, Task> action);
}
