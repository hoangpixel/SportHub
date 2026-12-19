using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;

namespace SportHub.RankSeasons.Phase2.Verify;

internal static class ModuleRegression
{
    public static async Task VerifyAsync(string connection, FixtureRegistry registry, string registryPath)
    {
        var group = await registry.CreateAsync("regression", [350, 351, 1000], connection, registryPath);
        await using var context = FixtureRegistry.Context(connection);
        await using var transaction = await context.Database.BeginTransactionAsync();
        var ownerId = group.UserIds[0];
        var inviteeId = group.UserIds[1];
        var user = await context.Users.SingleAsync(u => u.Id == ownerId);
        var hasher = new PasswordHasher<User>();
        const string fixturePassword = "Fixture password!1";
        user.PasswordHash = hasher.HashPassword(user, fixturePassword);
        var profile = new UserProfile { UserId = ownerId, FullName = registry.Prefix + "_Owner" };
        var team = new Team
        {
            OwnerUserId = ownerId, SportId = group.SportId, Name = registry.Prefix + "_Team",
            Members = [new() { UserId = ownerId, TeamRole = "OWNER" }]
        };
        var venue = new Venue { OwnerId = ownerId, Name = registry.Prefix + "_Venue", Address = "Fixture address" };
        context.UserProfiles.Add(profile);
        context.Teams.Add(team);
        context.Venues.Add(venue);
        try
        {
            await context.SaveChangesAsync();
            Record("userprofiles", profile.Id);
            Record("teams", team.Id);
            Record("teammembers", team.Members.Single().Id);
            Record("venues", venue.Id);
            var invitation = new TeamInvitation { TeamId = team.Id, InviterUserId = ownerId, InviteeUserId = inviteeId };
            context.TeamInvitations.Add(invitation);
            await context.SaveChangesAsync();
            Record("teaminvitations", invitation.Id);
            var teamResponse = await new TeamRepository(context).GetDetailsAsync(team.Id, ownerId, false);
            var invitationResponse = await new TeamInvitationRepository(context).GetResponseAsync(invitation.Id);
            FinalizeSuite.Check(teamResponse is { MemberCount: 1, CurrentUserRole: "OWNER", CanManage: true } &&
                teamResponse.SportId == group.SportId && invitationResponse is { Status: "PENDING", CanAccept: true } &&
                invitationResponse.InviteeUserId == inviteeId, "Team/invitation repository regression.");

            var users = new UserRepository(context);
            var roles = new RoleRepository(context);
            // Ephemeral key stays in memory; never read a real JWT key or log the generated token.
            var jwtConfiguration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
                { ["Jwt:Key"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)) }).Build();
            var auth = new AuthService(users, roles, hasher, new JwtHelper(jwtConfiguration));
            var login = await auth.LoginAsync(new() { UsernameOrEmail = user.Email, Password = fixturePassword });
            FinalizeSuite.Check(login.UserId == ownerId && !string.IsNullOrWhiteSpace(login.AccessToken), "Auth login regression.");
            try { await auth.LoginAsync(new() { UsernameOrEmail = user.Email, Password = "wrong fixture password" }); throw new Exception("Invalid login accepted."); }
            catch (UnauthorizedAccessException) { }
            FinalizeSuite.Check((await new UserService(users, roles, hasher).GetCurrentUserAsync(ownerId))?.Id == ownerId &&
                (await new SportService(new SportRepository(context)).GetByIdAsync(group.SportId))?.Id == group.SportId,
                "User/Sport service regression.");
            var rankService = new UserSportRankService(new UserSportRankRepository(context));
            try { await rankService.ApplyEloChangeAsync(ownerId, group.SportId, 32); throw new Exception("Rank writer accepted an ambient transaction."); }
            catch (InvalidOperationException exception) when (exception.Message.Contains("clean unit of work")) { }
            FinalizeSuite.Check((await rankService.GetByUserAndSportAsync(ownerId, group.SportId))?.RatingPoints == 350,
                "UserSportRankService unit-of-work guard regression.");
            // Seed the read fixture in this rollback scope. The creation service owns its own transaction.
            var message = new Message { SenderId = ownerId, Content = registry.Prefix + "_Support" };
            var conversation = new Conversation
            {
                CustomerId = ownerId,
                InitiatedByUserId = ownerId,
                Subject = registry.Prefix + "_Support",
                LastMessageAt = message.SentAt,
                Messages = [message]
            };
            context.Conversations.Add(conversation);
            await context.SaveChangesAsync();
            Record("conversations", conversation.Id);
            Record("messages", message.Id);

            var http = new DefaultHttpContext { User = FixturePrincipal(ownerId) };
            var actors = new SupportActorContext(new HttpContextAccessor { HttpContext = http }, context);
            var ownership = new SupportResourceOwnershipReader(context.Database.GetDbConnection(), transaction.GetDbTransaction());
            var support = new SupportReadService(context, actors, new SupportAccessPolicy(context, ownership));
            var messages = await support.MessagesAsync(conversation.Id, 0, 10);
            FinalizeSuite.Check(messages.TotalElements == 1 && messages.Content.Single().Id == message.Id &&
                await context.Venues.AsNoTracking().AnyAsync(v => v.Id == venue.Id && v.OwnerId == ownerId), "Venue/Support regression.");
            http.User = FixturePrincipal(inviteeId);
            try { await support.MessagesAsync(conversation.Id, 0, 10); throw new Exception("Support scope check was bypassed."); }
            catch (SupportAccessDeniedException) { }
        }
        finally
        {
            // All module writes, including the fixture-only Elo change/password hash, roll back together.
            await transaction.RollbackAsync();
            context.ChangeTracker.Clear();
        }
        await using var read = FixtureRegistry.Context(connection);
        FinalizeSuite.Check(!await read.Teams.AnyAsync(t => t.Name.StartsWith(registry.Prefix)) &&
            !await read.Conversations.AnyAsync(c => c.CustomerId == ownerId) &&
            !await read.Venues.AnyAsync(v => v.Name.StartsWith(registry.Prefix)) &&
            (await read.UserSportRanks.SingleAsync(r => r.UserId == ownerId && r.SportId == group.SportId)).RatingPoints == 350 &&
            (await read.Users.SingleAsync(u => u.Id == ownerId)).PasswordHash == "FIXTURE_NOT_A_LOGIN",
            "Module regression transaction left committed writes.");
        Console.WriteLine("PASS Module smoke data and fixture-only Elo/password changes rolled back; IDs journaled");

        void Record(string table, int id)
        {
            registry.RolledBackRows.Add(new(table, id));
            registry.Save(registryPath);
        }
    }

    private static ClaimsPrincipal FixturePrincipal(int userId) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "RankSeasonsVerifier"));
}
