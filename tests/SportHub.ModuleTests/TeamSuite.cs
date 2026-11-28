using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;

internal sealed class TeamSuite(HttpClient http, DbContextOptions<AppDbContext> options)
{
    private int ownerId, memberId, outsiderId, sportId, inactiveSportId, teamId, secondTeamId;
    private string owner = "", member = "", outsider = "", manager = "", limited = "";
    private const string Password = "TeamFixturePassword123!";
    private AppDbContext Db() => new(options);
    private static void Check(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
    private async Task<JsonElement> Send(string method, string path, int expected, string? token = null, object? body = null)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (token != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body != null) request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request);
        Check((int)response.StatusCode == expected, $"{method} {path}: expected {expected}, actual {(int)response.StatusCode}");
        var text = await response.Content.ReadAsStringAsync();
        return string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
    }
    private async Task<string> Login(string username) => (await Send("POST", "auth/login", 200, body: new { usernameOrEmail = username, password = Password })).GetProperty("accessToken").GetString()!;
    private async Task<User> AddUser(AppDbContext db, string name, Role role, UserStatus status = UserStatus.Active)
    {
        var user = new User { Username = name, Email = name + "@example.test", Status = status, Profile = new() { FullName = name } };
        user.PasswordHash = new PasswordHasher<User>().HashPassword(user, Password);
        user.UserRoles.Add(new() { Role = role }); db.Users.Add(user); await db.SaveChangesAsync(); return user;
    }
    private object Create(string name = "Team Fixture") => new { name, sportId, description = "A long-lived team", ownerUserId = outsiderId };
    private object Update(string name = "Updated Team") => new { name, description = "updated", ownerUserId = outsiderId, sportId = inactiveSportId };
    private async Task InviteAndAccept(int id, string email, string recipient)
    {
        var invitation = await Send("POST", $"teams/{id}/invitations", 201, owner, new { email });
        await Send("POST", $"team-invitations/{invitation.GetProperty("id").GetInt32()}/accept", 200, recipient);
    }

    public IEnumerable<(string Name, Func<Task> Test)> Cases()
    {
        yield return ("team: fresh migration and fixtures", async () =>
        {
            await using var db = Db();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            Check(applied.Any(migration => migration.EndsWith("AddTeamInvitations", StringComparison.Ordinal)), "Team invitation migration missing.");
            Check(applied.SequenceEqual(db.Database.GetMigrations()), "Integrated migration chain is incomplete.");
            Check(!db.Database.HasPendingModelChanges(), "Pending model changes.");
            var userRole = new Role { Name = "TEAM_FIXTURE_USER" };
            var managerRole = new Role { Name = "TEAM_FIXTURE_MANAGER" };
            var limitedRole = new Role { Name = "TEAM_FIXTURE_LIMITED" };
            foreach (var role in new[] { userRole, managerRole, limitedRole })
            {
                var names = role == managerRole ? new[] { Permissions.ViewTeams, Permissions.CreateTeam, Permissions.ManageTeams }
                    : role == limitedRole ? new[] { Permissions.ViewTeams } : new[] { Permissions.ViewTeams, Permissions.CreateTeam };
                role.RolePermissions = (await db.Permissions.Where(p => names.Contains(p.Name)).ToListAsync()).Select(p => new RolePermission { Permission = p }).ToList();
            }
            ownerId = (await AddUser(db, "team_owner", userRole)).Id;
            memberId = (await AddUser(db, "team_member", userRole)).Id;
            outsiderId = (await AddUser(db, "team_outsider", userRole)).Id;
            await AddUser(db, "team_manager", managerRole); await AddUser(db, "team_limited", limitedRole);
            await AddUser(db, "team_banned", userRole, UserStatus.Banned);
            var sport = new Sport { Name = "Team Fixture Sport" }; var inactive = new Sport { Name = "Team Fixture Inactive", Status = "INACTIVE" };
            db.Sports.AddRange(sport, inactive); await db.SaveChangesAsync(); sportId = sport.Id; inactiveSportId = inactive.Id;
            owner = await Login("team_owner"); member = await Login("team_member"); outsider = await Login("team_outsider"); manager = await Login("team_manager"); limited = await Login("team_limited");
        });
        yield return ("team: create missing JWT 401", async () => { await Send("POST", "teams", 401, body: Create()); });
        yield return ("team: create missing CREATE_TEAM 403", async () => { await Send("POST", "teams", 403, limited, Create()); });
        yield return ("team: invalid name/id/logo and null request 400", async () =>
        {
            foreach (var body in new object[] { new { name = "   ", sportId }, new { name = new string('x',151), sportId }, new { name = "x", sportId = 0 }, new { name = "x", sportId, logoUrl = "javascript:alert(1)" }, new { sportId } })
                await Send("POST", "teams", 400, owner, body);
            await Send("POST", "teams", 400, owner, JsonSerializer.Deserialize<JsonElement>("null"));
        });
        yield return ("team: nonexistent/inactive sport 404/409", async () =>
        {
            await Send("POST", "teams", 404, owner, new { name = "bad sport", sportId = int.MaxValue });
            await Send("POST", "teams", 409, owner, new { name = "inactive sport", sportId = inactiveSportId });
        });
        yield return ("team: create atomic OWNER membership and ignore forged owner", async () =>
        {
            var created = await Send("POST", "teams", 201, owner, Create()); teamId = created.GetProperty("id").GetInt32();
            Check(created.GetProperty("ownerUserId").GetInt32() == ownerId && created.GetProperty("memberCount").GetInt32() == 1, "Owner spoof or membership missing.");
            await using var db = Db();
            var memberships = await db.TeamMembers.Where(m => m.TeamId == teamId).ToListAsync();
            Check(memberships.Count == 1 && memberships[0].UserId == ownerId && memberships[0].TeamRole == "OWNER", "Owner membership mismatch.");
            secondTeamId = (await Send("POST", "teams", 201, outsider, Create("Other Fixture Team"))).GetProperty("id").GetInt32();
        });
        yield return ("team: database rejects failed create atomically", async () =>
        {
            await using var db = Db();
            db.Teams.Add(new Team { Name = "Must Roll Back", OwnerUserId = ownerId, SportId = sportId, Members = new List<TeamMember> { new() { UserId = int.MaxValue } } });
            try { await db.SaveChangesAsync(); throw new InvalidOperationException("Invalid FK accepted."); } catch (DbUpdateException) { }
            await using var verify = Db(); Check(!await verify.Teams.AnyAsync(t => t.Name == "Must Roll Back"), "Orphan team after failed insert.");
        });
        yield return ("team: SQL filtering stable pagination and validation", async () =>
        {
            var query = await Send("GET", $"teams?keyword=Fixture&sportId={sportId}&status=ACTIVE&page=1&size=1", 200, owner);
            Check(query.GetProperty("items").GetArrayLength() == 1 && query.GetProperty("totalItems").GetInt32() == 2 && query.GetProperty("totalPages").GetInt32() == 2, "Pagination/filter mismatch.");
            var next = await Send("GET", $"teams?keyword=Fixture&sportId={sportId}&page=2&size=1", 200, owner);
            Check(next.GetProperty("items")[0].GetProperty("id").GetInt32() != query.GetProperty("items")[0].GetProperty("id").GetInt32(), "Unstable page.");
            foreach (var invalid in new[] { "page=0", "size=101", "page=2147483647&size=100", "sportId=0", "status=DELETED" }) await Send("GET", "teams?" + invalid, 400, owner);
        });
        yield return ("team: my teams scoped to JWT, arbitrary userId ignored", async () =>
        {
            var mine = await Send("GET", $"teams/my?userId={outsiderId}", 200, owner);
            Check(mine.GetProperty("items").EnumerateArray().All(t => t.GetProperty("ownerUserId").GetInt32() == ownerId), "Forged my-teams scope.");
            Check((await Send("GET", "teams/my", 200, member)).GetProperty("totalItems").GetInt32() == 0, "Nonmember sees private my list.");
        });
        yield return ("team: details/members safe DTO and nonexistent 404", async () =>
        {
            var details = await Send("GET", $"teams/{teamId}", 200, outsider);
            Check(!details.GetRawText().Contains("password", StringComparison.OrdinalIgnoreCase) && !details.GetRawText().Contains("@example.test"), "Sensitive data exposed.");
            Check(details.GetProperty("members").GetArrayLength() == 1 && !details.GetProperty("canManage").GetBoolean(), "Details contract incorrect.");
            Check((await Send("GET", $"teams/{teamId}/members", 200, owner)).GetArrayLength() == 1, "Members incorrect.");
            await Send("GET", "teams/2147483647", 404, owner);
        });
        yield return ("team: owner update, immutable sport/owner and outsider 403", async () =>
        {
            var updated = await Send("PUT", $"teams/{teamId}", 200, owner, Update());
            Check(updated.GetProperty("name").GetString() == "Updated Team" && updated.GetProperty("ownerUserId").GetInt32() == ownerId && updated.GetProperty("sportId").GetInt32() == sportId, "Immutable fields changed.");
            await Send("PUT", $"teams/{teamId}", 403, outsider, Update("stolen"));
        });
        yield return ("team: global manager update, no role-name bypass", async () => { await Send("PUT", $"teams/{teamId}", 200, manager, Update()); });
        yield return ("team: add existing email, no account creation or TeamRole escalation", async () =>
        {
            var invitation = await Send("POST", $"teams/{teamId}/invitations", 201, owner, new { email = " TEAM_MEMBER@example.test ".Trim(), teamRole = "OWNER" });
            Check((await Send("GET", $"teams/{teamId}", 200, owner)).GetProperty("memberCount").GetInt32() == 1, "Invitation must not activate membership.");
            await Send("POST", $"team-invitations/{invitation.GetProperty("id").GetInt32()}/accept", 200, member, new { userId = outsiderId, teamRole = "OWNER" });
            var updated = await Send("GET", $"teams/{teamId}", 200, owner);
            Check(updated.GetProperty("memberCount").GetInt32() == 2, "Member count mismatch.");
            await using var db = Db(); Check((await db.TeamMembers.SingleAsync(m => m.TeamId == teamId && m.UserId == memberId)).TeamRole == "MEMBER", "Role escalation.");
            Check((await Send("GET", "teams/my", 200, member)).GetProperty("items").EnumerateArray().Any(t => t.GetProperty("id").GetInt32() == teamId), "Member team not listed.");
        });
        yield return ("team: inviting active member 409", async () => { await Send("POST", $"teams/{teamId}/invitations", 409, owner, new { email = "team_member@example.test" }); });
        yield return ("team: unknown/banned/invalid member 404/409/400", async () =>
        {
            await Send("POST", $"teams/{teamId}/invitations", 404, owner, new { email = "missing@example.test" });
            await Send("POST", $"teams/{teamId}/invitations", 409, owner, new { email = "team_banned@example.test" });
            await Send("POST", $"teams/{teamId}/invitations", 400, owner, new { email = "invalid" });
            await Send("POST", "teams/2147483647/invitations", 404, owner, new { email = "team_member@example.test" });
        });
        yield return ("team: member/outsider cannot manage or change status", async () =>
        {
            await Send("POST", $"teams/{teamId}/invitations", 403, outsider, new { email = "team_outsider@example.test" });
            await Send("DELETE", $"teams/{teamId}/members/{memberId}", 403, outsider);
            await Send("PUT", $"teams/{teamId}", 403, member, Update());
            await Send("PATCH", $"teams/{teamId}/status", 403, member, new { status = "INACTIVE" });
        });
        yield return ("team: nobody may remove owner including owner/global manager", async () =>
        {
            foreach (var token in new[] { owner, member, outsider, manager }) await Send("DELETE", $"teams/{teamId}/members/{ownerId}", 403, token);
        });
        yield return ("team: removing member from a different team 404", async () => { await Send("DELETE", $"teams/{secondTeamId}/members/{memberId}", 404, outsider); });
        yield return ("team: owner removes, re-add retains unique row", async () =>
        {
            await Send("DELETE", $"teams/{teamId}/members/{memberId}", 204, owner);
            await using var db = Db(); var id = (await db.TeamMembers.SingleAsync(m => m.TeamId == teamId && m.UserId == memberId)).Id;
            Check((await Send("GET", $"teams/{teamId}", 200, owner)).GetProperty("memberCount").GetInt32() == 1, "Inactive row counted.");
            await InviteAndAccept(teamId, "team_member@example.test", member);
            await using var verify = Db(); Check((await verify.TeamMembers.SingleAsync(m => m.TeamId == teamId && m.UserId == memberId)).Id == id, "Re-add inserts another membership.");
        });
        yield return ("team: member self-leave and my list updates", async () =>
        {
            await Send("DELETE", $"teams/{teamId}/members/{memberId}", 204, member);
            Check((await Send("GET", "teams/my", 200, member)).GetProperty("totalItems").GetInt32() == 0, "Left member still has my team.");
        });
        yield return ("team: concurrent re-invite gives one success and one 409", async () =>
        {
            async Task<int> Add() { using var request = new HttpRequestMessage(HttpMethod.Post, $"teams/{teamId}/invitations") { Content = JsonContent.Create(new { email = "team_member@example.test" }) }; request.Headers.Authorization = new("Bearer", owner); using var response = await http.SendAsync(request); return (int)response.StatusCode; }
            var statuses = await Task.WhenAll(Add(), Add()); Check(statuses.Order().SequenceEqual(new[] { 201, 409 }), "Concurrent re-invite must be 201/409.");
            await using var db = Db(); var invitation = await db.TeamInvitations.SingleAsync(i => i.TeamId == teamId && i.InviteeUserId == memberId);
            await Send("POST", $"team-invitations/{invitation.Id}/accept", 200, member);
        });
        yield return ("team: concurrent first invite gives one success and one 409", async () =>
        {
            async Task<int> Add() { using var request = new HttpRequestMessage(HttpMethod.Post, $"teams/{teamId}/invitations") { Content = JsonContent.Create(new { email = "team_outsider@example.test" }) }; request.Headers.Authorization = new("Bearer", owner); using var response = await http.SendAsync(request); return (int)response.StatusCode; }
            var statuses = await Task.WhenAll(Add(), Add()); Check(statuses.Order().SequenceEqual(new[] { 201, 409 }), "Concurrent invite must be 201/409.");
            await using var db = Db(); var invitation = await db.TeamInvitations.SingleAsync(i => i.TeamId == teamId && i.InviteeUserId == outsiderId);
            await Send("POST", $"team-invitations/{invitation.Id}/accept", 200, outsider);
        });
        yield return ("team: inactive blocks edits/member changes, preserves members", async () =>
        {
            await Send("PATCH", $"teams/{teamId}/status", 400, owner, new { status = "DELETED" });
            await Send("PATCH", $"teams/{teamId}/status", 200, owner, new { status = "INACTIVE" });
            await Send("PUT", $"teams/{teamId}", 409, owner, Update());
            await Send("POST", $"teams/{teamId}/invitations", 409, owner, new { email = "team_member@example.test" });
            await Send("DELETE", $"teams/{teamId}/members/{memberId}", 409, owner);
            await Send("DELETE", $"teams/{teamId}/members/{memberId}", 409, member);
            Check((await Send("GET", $"teams/{teamId}", 200, owner)).GetProperty("memberCount").GetInt32() == 3, "Deactivate deleted membership.");
            await Send("GET", $"teams/{teamId}", 404, limited);
            Check((await Send("GET", $"teams?status=INACTIVE&keyword=Updated", 200, limited)).GetProperty("totalItems").GetInt32() == 0, "Private inactive team leaked.");
            await Send("GET", $"teams/{teamId}", 200, manager);
            await Send("PATCH", $"teams/{teamId}/status", 200, owner, new { status = "ACTIVE" });
        });
        yield return ("team: current database permission overrides old manager JWT", async () =>
        {
            await using var db = Db();
            var grant = await db.RolePermissions.Include(r => r.Role).Include(r => r.Permission).SingleAsync(r => r.Role.Name == "TEAM_FIXTURE_MANAGER" && r.Permission.Name == Permissions.ManageTeams);
            db.RolePermissions.Remove(grant); await db.SaveChangesAsync();
            await Send("PUT", $"teams/{teamId}", 403, manager, Update());
        });
        yield return ("team: MySQL unique constraint and four restrict FKs exist", async () =>
        {
            await using var db = Db(); await db.Database.OpenConnectionAsync();
            using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='TeamMembers' AND INDEX_NAME='IX_TeamMembers_TeamId_UserId' AND NON_UNIQUE=0";
            Check(Convert.ToInt32(await command.ExecuteScalarAsync()) == 2, "Unique composite index missing in MySQL.");
            command.CommandText = "SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME IN ('Teams','TeamMembers') AND DELETE_RULE='RESTRICT'";
            Check(Convert.ToInt32(await command.ExecuteScalarAsync()) == 4, "Restrict FKs missing in MySQL.");
            db.TeamMembers.Add(new() { TeamId = teamId, UserId = ownerId });
            try { await db.SaveChangesAsync(); throw new InvalidOperationException("Duplicate accepted."); } catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 }) { }
        });
        yield return ("team: physical User/Sport/Team deletion restricted", async () =>
        {
            foreach (var sql in new[] { $"DELETE FROM `Users` WHERE `Id`={ownerId}", $"DELETE FROM `Sports` WHERE `Id`={sportId}", $"DELETE FROM `Teams` WHERE `Id`={teamId}" })
            {
                await using var db = Db();
                try { await db.Database.ExecuteSqlRawAsync(sql); throw new InvalidOperationException("Referenced row deleted."); }
                catch (MySqlException ex) when (ex.Number == 1451) { }
            }
        });
        yield return ("team: populated previous-schema upgrade rehearsal preserves data", UpgradeRehearsal);
    }

    private async Task UpgradeRehearsal()
    {
        await using var original = Db();
        var connection = new MySqlConnectionStringBuilder(original.Database.GetConnectionString()) { Database = "sporthub_team_" + Guid.NewGuid().ToString("N") };
        var upgradeOptions = new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection.ConnectionString).Options;
        try
        {
            await using var db = new AppDbContext(upgradeOptions);
            await db.GetService<IMigrator>().MigrateAsync("20261110033455_AlignAuthStringLengths");
            var sentinel = new User { Username = "upgrade_sentinel", Email = "upgrade@example.test", PasswordHash = "fixture" };
            var sport = new Sport { Name = "Upgrade Sentinel Sport" }; db.Users.Add(sentinel); db.Sports.Add(sport); await db.SaveChangesAsync();
            await db.Database.MigrateAsync();
            Check(await db.Users.AnyAsync(u => u.Id == sentinel.Id && u.Username == "upgrade_sentinel") && await db.Sports.AnyAsync(s => s.Id == sport.Id), "Upgrade changed old data.");
            Check(await db.Teams.CountAsync() == 0 && !db.Database.HasPendingModelChanges(), "Upgrade model/schema mismatch.");
        }
        finally
        {
            if (connection.Database.StartsWith("sporthub_team_", StringComparison.Ordinal) && connection.Database.Length == 46)
            { await using var cleanup = new AppDbContext(upgradeOptions); await cleanup.Database.EnsureDeletedAsync(); }
        }
    }
}
