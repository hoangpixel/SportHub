using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Team;

namespace SportHub.API.Services.Interfaces;

public interface ITeamService
{
    Task<PagedResponse<TeamResponse>> GetPagedAsync(TeamQuery query, bool mine = false);
    Task<TeamResponse> GetDetailsAsync(int id);
    Task<List<TeamMemberResponse>> GetMembersAsync(int id);
    Task<TeamResponse> CreateAsync(CreateTeamRequest request);
    Task<TeamResponse> UpdateAsync(int id, UpdateTeamRequest request);
    Task<TeamResponse> SetStatusAsync(int id, TeamStatusRequest request);
    Task<TeamResponse> UploadLogoAsync(int id, IFormFile file);
    Task RemoveMemberAsync(int id, int userId);
}
