using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Team;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed class TeamInvitationService(
    ITeamRepository teams,
    ITeamInvitationRepository invitations,
    ICurrentUserService currentUser,
    IHttpContextAccessor http,
    IImageStorageService storage) : ITeamInvitationService
{
    private int Viewer => currentUser.UserId;
    private bool Administrator => http.HttpContext?.User.HasClaim("permission", Permissions.ManageTeams) == true;
    private void Manage(Team? team, bool active = true)
    {
        if (team == null)
        {
            throw new TeamException(404, "Không tìm thấy đội.");
        }
        if (team.OwnerUserId != Viewer && !Administrator)
        {
            throw new TeamException(403, "Bạn không có quyền quản lý lời mời của đội.");
        }
        if (active && team.Status != "ACTIVE")
        {
            throw new TeamException(409, "Đội đang vô hiệu hóa.");
        }
    }
    private TeamInvitationResponse Display(TeamInvitationResponse invitation)
    {
        invitation.LogoDisplayUrl = storage.GetReadUrl(invitation.LogoUrl, $"teams/{invitation.TeamId}");
        return invitation;
    }
    public async Task<TeamInvitationResponse> SendAsync(int teamId, InviteTeamMemberRequest request)
    {
        RequestValidation.Validate(request);
        TeamInvitation? invitation = null;
        await teams.WithLockedTeamAsync(teamId, async team =>
        {
            Manage(team);
            var user = await teams.GetUserByEmailAsync(request.Email.Trim());
            if (user == null)
            {
                throw new TeamException(404, "Không tìm thấy tài khoản với email này.");
            }
            if (user.Status != UserStatus.Active)
            {
                throw new TeamException(409, "Tài khoản không hoạt động hoặc đã bị khóa.");
            }
            if (user.Id == team!.OwnerUserId || (await teams.GetMemberAsync(teamId, user.Id))?.Status == "ACTIVE")
            {
                throw new TeamException(409, "Người dùng đã là chủ đội hoặc thành viên đang hoạt động.");
            }
            invitation = await invitations.FindAsync(teamId, user.Id);
            if (invitation?.Status == "PENDING")
            {
                throw new TeamException(409, "Lời mời đang chờ phản hồi đã tồn tại.");
            }
            if (invitation == null)
            {
                invitation = new TeamInvitation
                {
                    TeamId = teamId,
                    InviteeUserId = user.Id
                };
                invitations.Add(invitation);
            }
            invitation.InviterUserId = Viewer;
            invitation.Status = "PENDING";
            invitation.CreatedAt = DateTime.UtcNow;
            invitation.RespondedAt = null;
        });
        return Display(await invitations.GetResponseAsync(invitation!.Id));
    }
    public async Task<PagedResponse<TeamInvitationResponse>> MineAsync(int page, int size)
    {
        RequestValidation.Page(page, size);
        var result = await invitations.PendingAsync(page, size, inviteeId: Viewer);
        foreach (var invitation in result.Items)
        {
            Display(invitation);
        }
        return result;
    }
    public async Task<PagedResponse<TeamInvitationResponse>> TeamPendingAsync(int teamId, int page, int size)
    {
        RequestValidation.Page(page, size);
        // Use the same row lock as invite/respond to check ownership against current state.
        await teams.WithLockedTeamAsync(teamId, team =>
        {
            Manage(team, false);
            return Task.CompletedTask;
        });
        var result = await invitations.PendingAsync(page, size, teamId: teamId);
        foreach (var invitation in result.Items)
        {
            Display(invitation);
        }
        return result;
    }
    public async Task<TeamInvitationResponse> RespondAsync(int id, bool accept)
    {
        int teamId = await invitations.GetTeamIdAsync(id) ?? throw new TeamException(404, "Không tìm thấy lời mời.");
        await teams.WithLockedTeamAsync(teamId, async team =>
        {
            var invitation = await invitations.GetAsync(id) ?? throw new TeamException(404, "Không tìm thấy lời mời.");
            if (invitation.InviteeUserId != Viewer)
            {
                throw new TeamException(403, "Chỉ người nhận mới được phản hồi lời mời.");
            }
            if (invitation.Status != "PENDING")
            {
                throw new TeamException(409, "Lời mời đã được xử lý. Vui lòng tải lại.");
            }
            if (accept)
            {
                if (team == null || team.Status != "ACTIVE")
                {
                    throw new TeamException(409, "Đội đang vô hiệu hóa.");
                }
                if (!await invitations.InviterAuthorizedAsync(invitation.InviterUserId, team.OwnerUserId))
                {
                    throw new TeamException(409, "Người gửi không còn quyền mời. Hãy yêu cầu chủ đội gửi lại lời mời.");
                }
                var member = await teams.GetMemberAsync(teamId, Viewer);
                if (member?.Status == "ACTIVE" || Viewer == team.OwnerUserId)
                {
                    throw new TeamException(409, "Bạn đã là thành viên hoặc chủ đội.");
                }
                if (member == null)
                {
                    teams.AddMember(new()
                    {
                        TeamId = teamId,
                        UserId = Viewer
                    });
                }
                else
                {
                    member.Status = "ACTIVE";
                    member.TeamRole = "MEMBER";
                    member.JoinedAt = DateTime.UtcNow;
                }
            }
            invitation.Status = accept ? "ACCEPTED" : "DECLINED";
            invitation.RespondedAt = DateTime.UtcNow;
        });
        return Display(await invitations.GetResponseAsync(id));
    }
    public async Task CancelAsync(int id)
    {
        int teamId = await invitations.GetTeamIdAsync(id) ?? throw new TeamException(404, "Không tìm thấy lời mời.");
        await teams.WithLockedTeamAsync(teamId, async team =>
        {
            Manage(team, false);
            var invitation = await invitations.GetAsync(id) ?? throw new TeamException(404, "Không tìm thấy lời mời.");
            if (invitation.Status != "PENDING")
            {
                throw new TeamException(409, "Lời mời đã được xử lý.");
            }
            invitation.Status = "CANCELLED";
            invitation.RespondedAt = DateTime.UtcNow;
        });
    }
}
