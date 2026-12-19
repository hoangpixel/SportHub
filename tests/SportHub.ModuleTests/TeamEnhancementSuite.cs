using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;

internal sealed class TeamEnhancementSuite(HttpClient http, DbContextOptions<AppDbContext> options, string runPath)
{
    private string owner = "", member = "", outsider = "", manager = "", limited = "";
    private int ownerId, memberId, outsiderId, sportId, teamId, otherTeamId, invitationId;
    private string logo = "";
    private const string Password = "TeamFixturePassword123!";
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=");
    private AppDbContext Db() => new(options);
    private static void Check(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
    private async Task<JsonElement> Send(string method, string path, int expected, string? token = null, object? body = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (token != null) request.Headers.Authorization = new("Bearer", token);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request);
        Check((int)response.StatusCode == expected, $"{method} {path}: expected {expected}, actual {(int)response.StatusCode}");
        var text = await response.Content.ReadAsStringAsync();
        return string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
    }
    private async Task<string> Login(string name) => (await Send("POST", "auth/login", 200, body: new { usernameOrEmail = name, password = Password })).GetProperty("accessToken").GetString()!;
    private async Task<JsonElement> Upload(int id, string token, byte[] bytes, string name = "logo.png", int expected = 200)
    {
        using var form = new MultipartFormDataContent();
        using var content = new ByteArrayContent(bytes); content.Headers.ContentType = new("application/octet-stream");
        form.Add(content, "file", name);
        using var request = new HttpRequestMessage(HttpMethod.Put, $"teams/{id}/logo") { Content = form };
        request.Headers.Authorization = new("Bearer", token);
        using var response = await http.SendAsync(request);
        Check((int)response.StatusCode == expected, $"Logo expected {expected}, actual {(int)response.StatusCode}");
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    }
    private async Task<int> Invite(int id, string email, string? sender = null) => (await Send("POST", $"teams/{id}/invitations", 201, sender ?? owner, new { email })).GetProperty("id").GetInt32();
    private string ImagePath(string url) => Path.Combine(runPath, "wwwroot", new Uri(url).AbsolutePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
    public IEnumerable<(string Name, Func<Task> Test)> Cases()
    {
        yield return ("enhancement: fresh invitation schema and fixtures", async () =>
        {
            await using var db = Db();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            Check(applied.Any(migration => migration.EndsWith("AddTeamInvitations", StringComparison.Ordinal)), "Invitation migration missing.");
            Check(applied.SequenceEqual(db.Database.GetMigrations()), "Integrated migration chain is incomplete.");
            ownerId = (await db.Users.SingleAsync(u => u.Username == "team_owner")).Id;
            memberId = (await db.Users.SingleAsync(u => u.Username == "team_member")).Id;
            outsiderId = (await db.Users.SingleAsync(u => u.Username == "team_outsider")).Id;
            sportId = (await db.Sports.SingleAsync(s => s.Name == "Team Fixture Sport")).Id;
            var role = new Role { Name = "ENHANCEMENT_MANAGER" };
            role.RolePermissions = (await db.Permissions.Where(p => p.Name == Permissions.ManageTeams || p.Name == Permissions.ViewTeams).ToListAsync()).Select(p => new RolePermission { Permission = p }).ToList();
            var user = new User { Username = "enhancement_manager", Email = "enhancement_manager@example.test" };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, Password); user.UserRoles.Add(new() { Role = role }); db.Users.Add(user); await db.SaveChangesAsync();
            owner = await Login("team_owner"); member = await Login("team_member"); outsider = await Login("team_outsider"); limited = await Login("team_limited"); manager = await Login("enhancement_manager");
            teamId = (await Send("POST", "teams", 201, owner, new { name = "Enhanced Team", sportId })).GetProperty("id").GetInt32();
            otherTeamId = (await Send("POST", "teams", 201, outsider, new { name = "Enhanced Other Team", sportId })).GetProperty("id").GetInt32();
        });
        yield return ("enhancement: arbitrary logo URL and direct membership API blocked", async () =>
        {
            await Send("POST", "teams", 400, owner, new { name = "forged", sportId, logoUrl = "/uploads/teams/1/forged.png" });
            await Send("PUT", $"teams/{teamId}", 400, owner, new { name = "forged", logoUrl = "https://other.blob.core.windows.net/logo.png" });
            await Send("POST", $"teams/{teamId}/members", 405, owner, new { email = "team_member@example.test" });
        });
        yield return ("enhancement: Local Storage logo persists and is publicly readable", async () =>
        {
            var result = await Upload(teamId, owner, Png); logo = result.GetProperty("logoUrl").GetString()!;
            Check(logo.Contains($"/uploads/teams/{teamId}/") && File.Exists(ImagePath(logo)), "Logo not persisted in owned folder.");
            using var response = await http.GetAsync(result.GetProperty("logoDisplayUrl").GetString());
            Check(response.IsSuccessStatusCode && response.Content.Headers.ContentType?.MediaType == "image/png", "Logo not displayable with correct server MIME.");
            Check((await response.Content.ReadAsByteArrayAsync()).SequenceEqual(Png), "Logo contents changed.");
        });
        yield return ("enhancement: invalid/truncated/oversize logo rejected without losing current image", async () =>
        {
            await Upload(teamId, owner, Png, "logo.exe", 400); await Upload(teamId, owner, new byte[] { 1,2,3 }, "logo.png", 400);
            await Upload(teamId, owner, new byte[5 * 1024 * 1024 + 1], "logo.png", 400);
            await Upload(teamId, owner, Array.Empty<byte>(), "logo.png", 400);
            Check(File.Exists(ImagePath(logo)), "Failed upload removed old logo.");
        });
        yield return ("enhancement: outsider/member cannot upload logo, global manager can", async () =>
        {
            await Upload(teamId, outsider, Png, expected: 403); await Upload(teamId, member, Png, expected: 403);
            var previous = logo; logo = (await Upload(teamId, manager, Png)).GetProperty("logoUrl").GetString()!;
            Check(!File.Exists(ImagePath(previous)) && File.Exists(ImagePath(logo)), "Replacement did not clean old image.");
        });
        yield return ("enhancement: replacing legacy cross-team URL never deletes other team's logo", async () =>
        {
            var foreign = (await Upload(otherTeamId, outsider, Png)).GetProperty("logoUrl").GetString()!;
            await using (var db = Db()) { (await db.Teams.SingleAsync(t => t.Id == teamId)).LogoUrl = foreign; await db.SaveChangesAsync(); }
            logo = (await Upload(teamId, owner, Png)).GetProperty("logoUrl").GetString()!;
            Check(File.Exists(ImagePath(foreign)), "Other team's logo was deleted.");
        });
        yield return ("enhancement: actual database failure rolls back logo and cleans new Local file", async () =>
        {
            await using var db = Db();
            var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
            accessor.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, ownerId.ToString()) }, "fixture"));
            accessor.HttpContext.Request.Scheme = "http"; accessor.HttpContext.Request.Host = new("localhost");
            var environment = new LogoEnvironment(runPath);
            var adapter = new CorruptingStorage(db, new LocalStorageService(environment, accessor), teamId);
            var service = new TeamService(new TeamRepository(db), new CurrentUserService(accessor), accessor, adapter, NullLogger<TeamService>.Instance);
            await using var stream = new MemoryStream(Png); var file = new FormFile(stream,0,Png.Length,"file","logo.png");
            try { await service.UploadLogoAsync(teamId, file); throw new InvalidOperationException("Expected real MySQL varchar failure."); } catch (DbUpdateException) { }
            Check(adapter.Uploaded != null && !File.Exists(ImagePath(adapter.Uploaded)), "Uncommitted new file leaked.");
            await using var verify = Db(); Check((await verify.Teams.SingleAsync(t => t.Id == teamId)).LogoUrl == logo, "Rollback changed old URL.");
            Check(File.Exists(ImagePath(logo)), "Rollback removed old file.");
        });
        yield return ("enhancement: private Azure logo SAS is read-only, short-lived and folder scoped (no network)", () =>
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["AzureStorage:ConnectionString"] = "UseDevelopmentStorage=true", ["AzureStorage:ContainerName"] = "sporthub-images" }).Build();
            var azure = new AzureBlobStorageService(config);
            var url = $"http://127.0.0.1:10000/devstoreaccount1/sporthub-images/teams/{teamId}/{new string('a',32)}.png";
            var read = azure.GetReadUrl(url, $"teams/{teamId}"); Check(read != null, "Shared key client must generate SAS.");
            var query = QueryHelpers.ParseQuery(new Uri(read!).Query);
            Check(query["sp"] == "r" && query["sr"] == "b" && query.ContainsKey("sig"), "SAS scope/permissions wrong.");
            Check(DateTimeOffset.Parse(query["se"].ToString()) <= DateTimeOffset.UtcNow.AddMinutes(16), "SAS too long-lived.");
            Check(azure.GetReadUrl(url, $"teams/{otherTeamId}") == null && azure.GetReadUrl("https://foreign.example.test/a.png", $"teams/{teamId}") == null, "Foreign blob was signed.");
            return Task.CompletedTask;
        });
        yield return ("enhancement: invite pending does not activate user and lists are JWT scoped", async () =>
        {
            invitationId = await Invite(teamId, "team_member@example.test");
            Check((await Send("GET", $"teams/{teamId}", 200, owner)).GetProperty("memberCount").GetInt32() == 1, "Invite activated membership.");
            var mine = await Send("GET", $"team-invitations/my?userId={outsiderId}", 200, member);
            Check(mine.GetProperty("items").EnumerateArray().Any(i => i.GetProperty("id").GetInt32() == invitationId), "Own invitation missing.");
            Check(!(await Send("GET", "team-invitations/my", 200, outsider)).GetProperty("items").EnumerateArray().Any(i => i.GetProperty("id").GetInt32() == invitationId), "Other user's invitation leaked.");
            await Send("GET", $"teams/{teamId}/invitations", 403, outsider); await Send("GET", "team-invitations/my", 401);
        });
        yield return ("enhancement: invite owner/unknown/banned/inactive/invalid rejected", async () =>
        {
            await Send("POST", $"teams/{teamId}/invitations", 409, owner, new { email = "team_owner@example.test" });
            await Send("POST", $"teams/{teamId}/invitations", 404, owner, new { email = "does_not_exist@example.test" });
            await Send("POST", $"teams/{teamId}/invitations", 409, owner, new { email = "team_banned@example.test" });
            await Send("POST", $"teams/{teamId}/invitations", 400, owner, new { email = "bad-email" });
            await using var db = Db(); var inactive = await db.Users.SingleAsync(u => u.Username == "team_limited"); inactive.Status = UserStatus.Inactive; await db.SaveChangesAsync();
            try { await Send("POST", $"teams/{teamId}/invitations", 409, owner, new { email = "team_limited@example.test" }); }
            finally { inactive.Status = UserStatus.Active; await db.SaveChangesAsync(); }
        });
        yield return ("enhancement: pending invitation uniqueness enforced by service and MySQL", async () =>
        {
            await Send("POST", $"teams/{teamId}/invitations", 409, owner, new { email = "team_member@example.test" });
            await using var db = Db(); db.TeamInvitations.Add(new() { TeamId = teamId, InviteeUserId = memberId, InviterUserId = ownerId });
            try { await db.SaveChangesAsync(); throw new InvalidOperationException("Duplicate invitation accepted by database."); } catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number:1062 }) { }
        });
        yield return ("enhancement: another user cannot accept/decline/cancel invitation", async () =>
        {
            await Send("POST", $"team-invitations/{invitationId}/accept", 403, outsider, new { userId = memberId, teamRole = "OWNER" });
            await Send("POST", $"team-invitations/{invitationId}/decline", 403, outsider);
            await Send("DELETE", $"team-invitations/{invitationId}", 403, outsider);
        });
        yield return ("enhancement: concurrent accept activates exactly one MEMBER", async () =>
        {
            var statuses = await Task.WhenAll(Status("POST", $"team-invitations/{invitationId}/accept", member), Status("POST", $"team-invitations/{invitationId}/accept", member));
            Check(statuses.Order().SequenceEqual(new[] {200,409}), "Concurrent accept must be 200/409.");
            await using var db = Db(); var row = await db.TeamMembers.SingleAsync(m => m.TeamId == teamId && m.UserId == memberId);
            Check(row.Status == "ACTIVE" && row.TeamRole == "MEMBER", "Wrong membership after acceptance.");
            await Send("POST", $"teams/{teamId}/invitations", 409, owner, new { email = "team_member@example.test" });
            await Send("POST", $"teams/{teamId}/invitations", 403, member, new { email = "team_limited@example.test" });
        });
        yield return ("enhancement: remove/re-invite/accept retains membership and invitation rows", async () =>
        {
            await using var db = Db(); var memberRow = await db.TeamMembers.SingleAsync(m => m.TeamId == teamId && m.UserId == memberId);
            await Send("DELETE", $"teams/{teamId}/members/{memberId}", 204, owner);
            Check(await Invite(teamId,"team_member@example.test") == invitationId, "Invitation row should be reused.");
            await Send("POST", $"team-invitations/{invitationId}/accept", 200, member);
            await using var verify = Db(); Check((await verify.TeamMembers.SingleAsync(m => m.TeamId == teamId && m.UserId == memberId)).Id == memberRow.Id, "Membership row duplicated.");
        });
        yield return ("enhancement: decline does not create membership; re-invite works", async () =>
        {
            var id = await Invite(teamId,"team_outsider@example.test");
            await Send("POST", $"team-invitations/{id}/decline", 200, outsider);
            await using var db = Db(); Check(!await db.TeamMembers.AnyAsync(m => m.TeamId == teamId && m.UserId == outsiderId), "Decline created membership.");
            Check((await db.TeamInvitations.SingleAsync(i => i.Id == id)).RespondedAt != null, "Missing response time.");
            Check(await Invite(teamId,"team_outsider@example.test") == id, "Re-invite should reuse row.");
            await Send("POST", $"team-invitations/{id}/accept", 200, outsider);
        });
        yield return ("enhancement: owner cancellation prevents accept and allows new invite", async () =>
        {
            var id = await Invite(teamId,"team_limited@example.test");
            await Send("DELETE", $"team-invitations/{id}", 204, owner);
            await Send("POST", $"team-invitations/{id}/accept", 409, limited);
            Check(await Invite(teamId,"team_limited@example.test") == id, "Cancelled invite could not be reused.");
            await Send("DELETE", $"team-invitations/{id}", 204, owner);
        });
        yield return ("enhancement: concurrent invite creates one pending row", async () =>
        {
            var body = new { email = "team_limited@example.test" };
            var statuses = await Task.WhenAll(Status("POST", $"teams/{teamId}/invitations", owner, body), Status("POST", $"teams/{teamId}/invitations", owner, body));
            Check(statuses.Order().SequenceEqual(new[] {201,409}), "Concurrent invites must be 201/409.");
            await using var db = Db(); var invite = await db.TeamInvitations.SingleAsync(i => i.TeamId == teamId && i.Invitee.Username == "team_limited");
            var responses = await Task.WhenAll(Status("POST", $"team-invitations/{invite.Id}/accept", limited), Status("POST", $"team-invitations/{invite.Id}/decline", limited));
            Check(responses.Order().SequenceEqual(new[] {200,409}), "Accept/decline race must be 200/409.");
            await using var verify = Db(); var state = (await verify.TeamInvitations.SingleAsync(i => i.Id == invite.Id)).Status;
            Check((await verify.TeamMembers.AnyAsync(m => m.TeamId == teamId && m.User.Username == "team_limited" && m.Status == "ACTIVE")) == (state == "ACCEPTED"), "Race produced inconsistent membership.");
        });
        yield return ("enhancement: inactive team blocks new invitation/accept but permits decline/cancel", async () =>
        {
            var id = await Invite(otherTeamId,"team_member@example.test",outsider);
            await Send("PATCH", $"teams/{otherTeamId}/status", 200, outsider, new {status="INACTIVE"});
            await Send("POST", $"team-invitations/{id}/accept", 409, member);
            await Send("POST", $"teams/{otherTeamId}/invitations", 409, outsider, new {email="team_owner@example.test"});
            await Send("POST", $"team-invitations/{id}/decline", 200, member);
            await Send("PATCH", $"teams/{otherTeamId}/status", 200, outsider, new {status="ACTIVE"});
        });
        yield return ("enhancement: revoked inviter permission invalidates pending invitation and stale JWT", async () =>
        {
            var id = await Invite(otherTeamId,"team_member@example.test",manager);
            await using var db = Db(); var grant = await db.RolePermissions.Include(g=>g.Role).Include(g=>g.Permission).SingleAsync(g=>g.Role.Name=="ENHANCEMENT_MANAGER" && g.Permission.Name==Permissions.ManageTeams);
            db.RolePermissions.Remove(grant); await db.SaveChangesAsync();
            await Send("POST", $"team-invitations/{id}/accept", 409, member);
            await Send("POST", $"teams/{otherTeamId}/invitations", 403, manager, new {email="team_owner@example.test"});
            var mine=await Send("GET","team-invitations/my",200,member);
            Check(!mine.GetProperty("items").EnumerateArray().Single(i=>i.GetProperty("id").GetInt32()==id).GetProperty("canAccept").GetBoolean(),"Revoked inviter still authorized in UI response.");
            await Send("DELETE",$"team-invitations/{id}",204,outsider);
        });
        yield return ("enhancement: user can own one team and join another of same sport", async () =>
        {
            var id=await Invite(otherTeamId,"team_owner@example.test",outsider); await Send("POST",$"team-invitations/{id}/accept",200,owner);
            id=await Invite(otherTeamId,"team_member@example.test",outsider); await Send("POST",$"team-invitations/{id}/accept",200,member);
            await using var db=Db(); Check(await db.TeamMembers.CountAsync(m=>m.UserId==memberId && m.Status=="ACTIVE" && (m.TeamId==teamId || m.TeamId==otherTeamId))==2,"Same-sport multiple teams incorrectly blocked.");
            Check(await db.Teams.AnyAsync(t=>t.Id==teamId && t.OwnerUserId==ownerId) && await db.TeamMembers.AnyAsync(m=>m.TeamId==otherTeamId && m.UserId==ownerId && m.TeamRole=="MEMBER"),"Owner/member cross-team case failed.");
            await Send("POST",$"teams/{otherTeamId}/invitations",409,outsider,new {email="team_member@example.test"});
            await Send("DELETE",$"teams/{teamId}/members/{ownerId}",403,owner);
        });
        yield return ("enhancement: invitation-only migration preserves populated Teams schema", UpgradeRehearsal);
    }
    private async Task<int> Status(string method,string path,string token,object? body=null)
    {
        using var request=new HttpRequestMessage(new HttpMethod(method),path); request.Headers.Authorization=new("Bearer",token);
        if(body!=null)request.Content=JsonContent.Create(body); using var response=await http.SendAsync(request); return (int)response.StatusCode;
    }
    private async Task UpgradeRehearsal()
    {
        await using var original=Db(); var connection=new MySqlConnectionStringBuilder(original.Database.GetConnectionString()){Database="sporthub_inv_"+Guid.NewGuid().ToString("N")};
        var upgradeOptions=new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection.ConnectionString).Options;
        try
        {
            await using var db=new AppDbContext(upgradeOptions); await db.GetService<IMigrator>().MigrateAsync("20261110043709_AddTeamsAndMembers");
            var user=new User{Username="invite_upgrade",Email="invite_upgrade@example.test",PasswordHash="fixture"}; var sport=new Sport{Name="Invite Upgrade"};
            var team=new Team{Name="Keep Team",Owner=user,Sport=sport,Members=new List<TeamMember>{new(){User=user,TeamRole="OWNER"}}}; db.Teams.Add(team); await db.SaveChangesAsync();
            await db.Database.MigrateAsync(); Check(await db.Teams.AnyAsync(t=>t.Id==team.Id && t.Name=="Keep Team") && await db.TeamMembers.CountAsync()==1,"Upgrade changed old teams/members.");
            Check(await db.TeamInvitations.CountAsync()==0 && !db.Database.HasPendingModelChanges(),"Invitation upgrade schema mismatch.");
        }
        finally { if(connection.Database.StartsWith("sporthub_inv_",StringComparison.Ordinal) && connection.Database.Length==45) {await using var db=new AppDbContext(upgradeOptions);await db.Database.EnsureDeletedAsync();} }
    }
    private sealed class CorruptingStorage(AppDbContext db,IImageStorageService inner,int teamId):IImageStorageService
    {
        public string? Uploaded;
        public async Task<string> UploadAsync(IFormFile file,string folder) {Uploaded=await inner.UploadAsync(file,folder);db.Teams.Local.Single(t=>t.Id==teamId).Name=new string('x',151);return Uploaded;}
        public Task DeleteAsync(string? url,string folder)=>inner.DeleteAsync(url,folder);
    }
    private sealed class LogoEnvironment(string root):IWebHostEnvironment
    {
        public string ApplicationName{get;set;}="TeamLogoTest";public string EnvironmentName{get;set;}="Testing";
        public string ContentRootPath{get;set;}=root;public string WebRootPath{get;set;}=Path.Combine(root,"wwwroot");
        public IFileProvider ContentRootFileProvider{get;set;}=new NullFileProvider();public IFileProvider WebRootFileProvider{get;set;}=new NullFileProvider();
    }
}
