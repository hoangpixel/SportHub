using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Team;
using SportHub.API.Entities;

namespace SportHub.API.Repositories.Interfaces;

public interface ITeamInvitationRepository
{
    Task<int?> GetTeamIdAsync(int id);
    Task<TeamInvitation?> GetAsync(int id);
    Task<TeamInvitation?> FindAsync(int teamId, int inviteeId);
    Task<bool> InviterAuthorizedAsync(int inviterId, int ownerId);
    void Add(TeamInvitation invitation);
    Task<TeamInvitationResponse> GetResponseAsync(int id);
    Task<PagedResponse<TeamInvitationResponse>> PendingAsync(
        int page,
        int size,
        int? teamId = null,
        int? inviteeId = null);
}
