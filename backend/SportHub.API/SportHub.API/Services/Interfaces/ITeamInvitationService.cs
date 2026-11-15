using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Team;

namespace SportHub.API.Services.Interfaces;

public interface ITeamInvitationService
{
    Task<TeamInvitationResponse> SendAsync(int teamId, InviteTeamMemberRequest request);
    Task<PagedResponse<TeamInvitationResponse>> MineAsync(int page, int size);
    Task<PagedResponse<TeamInvitationResponse>> TeamPendingAsync(int teamId, int page, int size);
    Task<TeamInvitationResponse> RespondAsync(int id, bool accept);
    Task CancelAsync(int id);
}
