using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.Team;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed class TeamService(
    ITeamRepository teams,
    ICurrentUserService currentUser,
    IHttpContextAccessor http,
    IImageStorageService storage,
    ILogger<TeamService> logger) : ITeamService
{
    private int Viewer => currentUser.UserId;
    private bool Administrator => http.HttpContext?.User.HasClaim("permission", Permissions.ManageTeams) == true;
    private void Require(string permission)
    {
        if (http.HttpContext?.User.Identity?.IsAuthenticated != true)
        {
            throw new TeamException(401, "Vui lòng đăng nhập.");
        }
        if (!http.HttpContext.User.HasClaim("permission", permission))
        {
            throw new TeamException(403, "Bạn không có quyền thực hiện thao tác này.");
        }
    }
    private Team Manage(Team? team, bool requireActive = true)
    {
        if (team == null)
        {
            throw new TeamException(404, "Không tìm thấy đội.");
        }
        if (team.OwnerUserId != Viewer && !Administrator)
        {
            throw new TeamException(403, "Chỉ chủ đội hoặc người có quyền quản lý đội được thao tác.");
        }
        if (requireActive && team.Status != "ACTIVE")
        {
            throw new TeamException(409, "Đội đang vô hiệu hóa. Hãy kích hoạt đội trước.");
        }
        return team;
    }
    private static void ValidateFields(TeamFields request)
    {
        RequestValidation.Validate(request);
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new ArgumentException("Tên đội không được để trống.");
        }
    }
    private TeamResponse Display(TeamResponse team)
    {
        team.LogoDisplayUrl = storage.GetReadUrl(team.LogoUrl, $"teams/{team.Id}");
        return team;
    }
    public async Task<PagedResponse<TeamResponse>> GetPagedAsync(TeamQuery query, bool mine = false)
    {
        Require(Permissions.ViewTeams);
        RequestValidation.Validate(query);
        RequestValidation.Page(query.Page, query.Size);
        var result = await teams.GetPagedAsync(query, Viewer, Administrator, mine);
        foreach (var team in result.Items)
        {
            Display(team);
        }
        return result;
    }
    public async Task<TeamResponse> GetDetailsAsync(int id)
    {
        Require(Permissions.ViewTeams);
        var team = await teams.GetDetailsAsync(id, Viewer, Administrator);
        if (team == null || (team.Status != "ACTIVE" && !team.CanManage && team.CurrentUserRole == null))
        {
            throw new TeamException(404, "Không tìm thấy đội.");
        }
        team.Members = await teams.GetMembersAsync(id);
        return Display(team);
    }
    public async Task<List<TeamMemberResponse>> GetMembersAsync(int id) => (await GetDetailsAsync(id)).Members;
    public async Task<TeamResponse> CreateAsync(CreateTeamRequest request)
    {
        Require(Permissions.CreateTeam);
        ValidateFields(request);
        var sport = await teams.GetSportAsync(request.SportId);
        if (sport == null)
        {
            throw new TeamException(404, "Không tìm thấy môn thể thao.");
        }
        if (sport.Status != "ACTIVE")
        {
            throw new TeamException(409, "Môn thể thao đang vô hiệu hóa.");
        }
        var team = new Team
        {
            OwnerUserId = Viewer,
            SportId = sport.Id,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim(),
            Members = new List<TeamMember> { new()
            {
                UserId = Viewer,
                TeamRole = "OWNER"
            } }
        };
        await teams.AddAsync(team);
        // CREATE_TEAM alone can create; no extra VIEW_TEAMS requirement for the response.
        return await Result(team.Id);
    }
    private async Task<TeamResponse> Result(int id)
    {
        var team = await teams.GetDetailsAsync(
            id,
            Viewer,
            Administrator) ?? throw new TeamException(404, "Không tìm thấy đội.");
        team.Members = await teams.GetMembersAsync(id);
        return Display(team);
    }
    public async Task<TeamResponse> UpdateAsync(int id, UpdateTeamRequest request)
    {
        _ = Viewer;
        ValidateFields(request);
        await teams.WithLockedTeamAsync(id, team =>
        {
            var target = Manage(team);
            target.Name = request.Name.Trim();
            target.Description = request.Description?.Trim();
            target.UpdatedAt = DateTime.UtcNow;
            return Task.CompletedTask;
        });
        return await Result(id);
    }
    public async Task<TeamResponse> SetStatusAsync(int id, TeamStatusRequest request)
    {
        _ = Viewer;
        RequestValidation.Validate(request);
        await teams.WithLockedTeamAsync(id, team =>
        {
            var target = Manage(team, false);
            target.Status = request.Status;
            target.UpdatedAt = DateTime.UtcNow;
            return Task.CompletedTask;
        });
        return await Result(id);
    }
    public async Task<TeamResponse> UploadLogoAsync(int id, IFormFile file)
    {
        _ = Viewer;
        string? uploaded = null, previous = null;
        var folder = $"teams/{id}";
        try
        {
            await teams.WithLockedTeamAsync(id, async team =>
            {
                var target = Manage(team);
                previous = target.LogoUrl;
                uploaded = await storage.UploadAsync(file, folder);
                target.LogoUrl = uploaded;
                target.UpdatedAt = DateTime.UtcNow;
            });
        }
        catch
        {
            if (uploaded != null)
            {
                await Cleanup(uploaded, folder);
            }
            throw;
        }
        if (previous != uploaded)
        {
            await Cleanup(previous, folder);
        }
        return await Result(id);
    }
    private async Task Cleanup(string? url, string folder)
    {
        try
        {
            await storage.DeleteAsync(url, folder);
        }
        catch
        {
            logger.LogWarning("Team logo cleanup failed in {Folder}; retry cleanup may be needed.", folder);
        }
    }
    public async Task RemoveMemberAsync(int id, int userId)
    {
        _ = Viewer;
        await teams.WithLockedTeamAsync(id, async team =>
        {
            if (team == null)
            {
                throw new TeamException(404, "Không tìm thấy đội.");
            }
            if (team.OwnerUserId == userId)
            {
                throw new TeamException(403, "Không thể xóa chủ đội. Chưa hỗ trợ chuyển quyền sở hữu.");
            }
            if (userId != Viewer)
            {
                Manage(team);
            }
            else if (team.Status != "ACTIVE")
            {
                throw new TeamException(409, "Đội đang vô hiệu hóa.");
            }
            var member = await teams.GetMemberAsync(id, userId);
            if (member == null || member.Status != "ACTIVE")
            {
                throw new TeamException(404, "Không tìm thấy thành viên trong đội này.");
            }
            member.Status = "INACTIVE";
        });
    }
}
