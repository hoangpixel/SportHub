using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

[Collection("MySQL schema migrations")]
public sealed class TournamentRegistrationDemoTests
{
    private sealed class ReadOnlyImageStorage : IImageStorageService
    {
        public Task<string> UploadAsync(IFormFile file, string folder) => throw new NotSupportedException();
        public Task DeleteAsync(string? imageUrl, string folder) => throw new NotSupportedException();
    }

    [MySqlVerificationFact]
    public async Task ManagerCanSaveImageWhileRegistrationIsOpen()
    {
        await using var fixture = await Fixture.CreateAsync();
        var id = fixture.TournamentId;
        var request = new UpdateTournamentImageRequest { ImageUrl = "https://example.test/tournament.png" };
        await Assert.ThrowsAsync<TeamException>(() =>
            fixture.Service.UpdateImageAsync(id, request, fixture.Owner.Id));

        var before = await fixture.Service.ReadAsync(id);
        await fixture.Service.UpdateImageAsync(id, request, fixture.Manager.Id);
        var saved = Assert.IsType<TournamentDto>(await fixture.Store.GetTournamentByIdAsync(id));
        Assert.Equal(request.ImageUrl, saved.ImageUrl);
        Assert.Equal(before, await fixture.Service.ReadAsync(id));
    }

    [MySqlVerificationFact]
    public async Task DraftWithPastStartDateCanSaveAnImageWithoutRescheduling()
    {
        await using var fixture = await Fixture.CreateAsync();
        var request = fixture.Configure();
        var id = await fixture.Service.CreateAsync(request, fixture.Manager.Id);
        fixture.Clock.UtcNow = fixture.Clock.UtcNow.AddDays(3);
        request.ImageUrl = "https://example.test/tournament.png";

        await fixture.Service.UpdateAsync(id, request, fixture.Manager.Id);
        var saved = Assert.IsType<TournamentDto>(await fixture.Store.GetTournamentByIdAsync(id));
        Assert.Equal(request.ImageUrl, saved.ImageUrl);
        Assert.Equal(request.StartDate!.Value.Date, saved.StartDate.Date);

        request.StartDate = request.StartDate.Value.AddDays(1);
        await Assert.ThrowsAsync<ArgumentException>(() =>
            fixture.Service.UpdateAsync(id, request, fixture.Manager.Id));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.CreateAsync(request, fixture.Manager.Id));
    }

    [MySqlVerificationFact]
    public async Task OnlyManagerCanDeleteUnusedTournamentAndRegisteredTournamentIsPreserved()
    {
        await using var fixture = await Fixture.CreateAsync();
        var id = await fixture.Service.CreateAsync(fixture.Configure(), fixture.Manager.Id);
        await Assert.ThrowsAsync<TeamException>(() => fixture.Service.DeleteAsync(id, fixture.Owner.Id));
        Assert.NotNull(await fixture.Service.ReadAsync(id));
        await fixture.Service.DeleteAsync(id, fixture.Manager.Id);
        Assert.Null(await fixture.Service.ReadAsync(id));

        var team = await fixture.TeamAsync(fixture.Sport, fixture.Owner);
        await fixture.Register(team, fixture.Owner, fixture.Owner);
        await Assert.ThrowsAsync<ConflictException>(() =>
            fixture.Service.DeleteAsync(fixture.TournamentId, fixture.Manager.Id));
        Assert.NotNull(await fixture.Service.ReadAsync(fixture.TournamentId));
    }

    [MySqlVerificationFact]
    public async Task OwnerAndActiveCaptainCanSubmitAndReadTheSameTeamRegistration()
    {
        await using var fixture = await Fixture.CreateAsync();
        var team = await fixture.TeamAsync(fixture.Sport, fixture.Owner, fixture.Captain, fixture.Member);
        var secondTeam = await fixture.TeamAsync(fixture.Sport, fixture.OtherOwner, fixture.Captain);

        var ownerTeams = await fixture.Service.EligibleTeamsAsync(fixture.TournamentId, fixture.Owner.Id, default);
        Assert.Equal("OWNER", Assert.Single(ownerTeams).RepresentativeRole);
        var captainTeams = await fixture.Service.EligibleTeamsAsync(fixture.TournamentId, fixture.Captain.Id, default);
        var represented = Assert.Single(captainTeams, entry => entry.Id == team.Id);
        Assert.Equal("CAPTAIN", represented.RepresentativeRole);
        Assert.Contains(represented.Members, member => member.UserId == fixture.Owner.Id && member.TeamRole == "OWNER");
        Assert.Contains(represented.Members, member => member.UserId == fixture.Captain.Id && member.TeamRole == "CAPTAIN");

        var ownerEntry = await fixture.Register(team, fixture.Owner, fixture.Owner);
        var captainEntry = await fixture.Register(secondTeam, fixture.Captain, fixture.Captain);
        Assert.Equal("PENDING", captainEntry.Status);
        Assert.Equal("PENDING", ownerEntry.Status);
        Assert.Equal(team.Id, (await fixture.Service.GetRegistrationAsync(fixture.TournamentId, ownerEntry.Id, fixture.Captain.Id)).TeamId);
        Assert.Equal(2, Assert.IsAssignableFrom<System.Collections.IList>(await fixture.Service.ListMineAsync(fixture.TournamentId, fixture.Captain.Id, default)).Count);
        await Assert.ThrowsAsync<ConflictException>(() => fixture.Register(team, fixture.Captain, fixture.Captain));
    }

    [MySqlVerificationFact]
    public async Task EnforcesRepresentationPermissionTeamEligibilityAndRegistrationDates()
    {
        await using var fixture = await Fixture.CreateAsync();
        var team = await fixture.TeamAsync(fixture.Sport, fixture.NoPermission, fixture.Captain, fixture.Member);
        var inactiveTeam = await fixture.TeamAsync(fixture.Sport, fixture.Owner, status: "INACTIVE");
        var wrongSport = await fixture.TeamAsync(fixture.OtherSport, fixture.Owner);
        var inactiveUserTeam = await fixture.TeamAsync(fixture.Sport, fixture.InactiveUser);
        var inactiveCaptainTeam = await fixture.TeamAsync(fixture.Sport, fixture.OtherOwner, fixture.Captain, captainStatus: "INACTIVE");
        Assert.DoesNotContain((await fixture.Service.EligibleTeamsAsync(fixture.TournamentId, fixture.Captain.Id, default)),
            entry => entry.Id == inactiveCaptainTeam.Id);
        Assert.Empty(await fixture.Service.EligibleTeamsAsync(fixture.TournamentId, fixture.Member.Id, default));
        Assert.Empty(await fixture.Service.EligibleTeamsAsync(fixture.TournamentId, fixture.Owner.Id, default));
        await Assert.ThrowsAsync<TeamException>(() => fixture.Register(team, fixture.Member, fixture.Member));
        await Assert.ThrowsAsync<TeamException>(() => fixture.Register(team, fixture.NoPermission, fixture.NoPermission));
        await Assert.ThrowsAsync<TeamException>(() => fixture.Register(team, fixture.Manager, fixture.Member));
        await Assert.ThrowsAsync<TeamException>(() => fixture.Register(inactiveUserTeam, fixture.InactiveUser, fixture.InactiveUser));
        await Assert.ThrowsAsync<TeamException>(() => fixture.Register(inactiveCaptainTeam, fixture.Captain, fixture.OtherOwner));
        await Assert.ThrowsAsync<TeamException>(() => fixture.Service.EligibleTeamsAsync(fixture.TournamentId, fixture.NoPermission.Id, default));
        await Assert.ThrowsAsync<ConflictException>(() => fixture.Register(inactiveTeam, fixture.Owner, fixture.Owner));
        await Assert.ThrowsAsync<ConflictException>(() => fixture.Register(wrongSport, fixture.Owner, fixture.Owner));
        await Assert.ThrowsAsync<ConflictException>(() => fixture.Register(team, fixture.Captain, fixture.Owner));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.RegisterAsync(fixture.TournamentId, team.Id,
            [fixture.Captain.Id, fixture.Captain.Id], fixture.Captain.Id));

        fixture.Clock.UtcNow += TimeSpan.FromDays(1);
        Assert.Empty(await fixture.Service.EligibleTeamsAsync(fixture.TournamentId, fixture.Captain.Id, default));
        await Assert.ThrowsAsync<ConflictException>(() => fixture.Register(team, fixture.Captain, fixture.Captain));
    }

    [MySqlVerificationFact]
    public async Task PendingRosterCanBeEditedAndReviewedUntilCapacityIsReached()
    {
        await using var fixture = await Fixture.CreateAsync();
        var first = await fixture.TeamAsync(fixture.Sport, fixture.Owner, fixture.Captain);
        var second = await fixture.TeamAsync(fixture.Sport, fixture.OtherOwner);
        var third = await fixture.TeamAsync(fixture.Sport, fixture.Member);
        var fourth = await fixture.TeamAsync(fixture.Sport, fixture.PlusOne);
        var firstEntry = await fixture.Register(first, fixture.Owner, fixture.Owner);
        var secondEntry = await fixture.Register(second, fixture.OtherOwner, fixture.OtherOwner);
        var thirdEntry = await fixture.Register(third, fixture.Member, fixture.Member);
        var fourthEntry = await fixture.Register(fourth, fixture.PlusOne, fixture.PlusOne);

        var amended = await fixture.Service.NominateAsync(fixture.TournamentId, firstEntry.Id, [fixture.Captain.Id], fixture.Captain.Id);
        Assert.Equal(new[] { fixture.Captain.Id }, amended.NominatedUserIds);
        await Assert.ThrowsAsync<TeamException>(() => fixture.Review(firstEntry.Id, true, fixture.Captain));
        Assert.Equal("APPROVED", (await fixture.Review(firstEntry.Id, true)).Status);
        Assert.Equal("APPROVED", (await fixture.Review(secondEntry.Id, true)).Status);
        Assert.Equal("APPROVED", (await fixture.Review(thirdEntry.Id, true)).Status);
        await Assert.ThrowsAsync<ConflictException>(() => fixture.Review(fourthEntry.Id, true));
        Assert.Equal("REJECTED", (await fixture.Review(fourthEntry.Id, false)).Status);

        foreach (var entry in new[] { firstEntry, fourthEntry })
        {
            var actor = entry.Id == firstEntry.Id ? fixture.Captain : fixture.PlusOne;
            await Assert.ThrowsAsync<ConflictException>(() => fixture.Review(entry.Id, false));
            await Assert.ThrowsAsync<ConflictException>(() => fixture.Service.NominateAsync(fixture.TournamentId, entry.Id, [actor.Id], actor.Id));
        }
        var approved = await fixture.Service.GetRegistrationAsync(fixture.TournamentId, firstEntry.Id, fixture.Owner.Id);
        Assert.Equal(fixture.Captain.Id, Assert.Single(approved.FrozenRoster!).UserId);
        Assert.NotNull(approved.FrozenAt);
        await Assert.ThrowsAsync<ConflictException>(() => fixture.Register(fourth, fixture.PlusOne, fixture.PlusOne));
        var tournament = await fixture.Store.GetTournamentByIdAsync(fixture.TournamentId);
        Assert.Equal(4, tournament!.RegisteredTeamsCount);
        Assert.Equal(3, tournament.ApprovedTeamsCount);
    }

    [MySqlVerificationFact]
    public async Task CreateAndUpdatePersistDemoConfiguration()
    {
        await using var fixture = await Fixture.CreateAsync();
        var sport = (await fixture.Database.Sports.FindAsync(fixture.Sport.Id))!;
        sport.DefaultMatchDurationMinutes = 5;
        await fixture.Database.SaveChangesAsync();
        var request = fixture.Configure();
        request.Description = "Mô tả demo";
        request.VenueId = fixture.Venue.Id;
        request.EntryFee = 125000.25m;
        request.MatchDurationMinutes = 42;
        var id = await fixture.Service.CreateAsync(request, fixture.Manager.Id);
        await AssertConfiguration(5);
        Assert.Equal(fixture.Venue.Name, (await fixture.Store.GetTournamentByIdAsync(id))!.VenueName);

        request.Name = "Demo đã sửa";
        request.Description = "Mô tả đã sửa";
        request.VenueId = null;
        request.EntryFee = 0;
        request.MatchDurationMinutes = 30;
        request.MaxTeams = 5;
        request.IsRanked = true;
        await fixture.Service.UpdateAsync(id, request, fixture.Manager.Id);
        await AssertConfiguration(30);

        request.MatchDurationMinutes = null;
        await fixture.Service.UpdateAsync(id, request, fixture.Manager.Id);
        await AssertConfiguration(30);

        async Task AssertConfiguration(int expectedDuration)
        {
            var saved = Assert.IsType<TournamentDto>(await fixture.Store.GetTournamentByIdAsync(id));
            Assert.Equal(request.Name, saved.Name);
            Assert.Equal(request.Description, saved.Description);
            Assert.Equal(request.SportId, saved.SportId);
            Assert.Equal(request.VenueId, saved.VenueId);
            Assert.Equal(request.EntryFee, saved.EntryFee);
            Assert.Equal(expectedDuration, saved.MatchDurationMinutes);
            Assert.Equal(request.StartDate!.Value, saved.StartDate);
            Assert.Equal(request.EndDate!.Value, saved.EndDate);
            Assert.Equal(request.RegistrationStart, saved.RegistrationStart);
            Assert.Equal(request.RegistrationEnd, saved.RegistrationEnd);
            Assert.Equal(request.MaxTeams, saved.MaxTeams);
            Assert.Equal(request.IsRanked, saved.IsRanked);
        }
    }

    [MySqlVerificationFact]
    public async Task RankedThreeTeamTournamentCanBeCreatedBeforeAnySeasonForItsSport()
    {
        await using var fixture = await Fixture.CreateAsync();
        var request = fixture.Configure();
        request.IsRanked = true;
        var id = await fixture.Service.CreateAsync(request, fixture.Manager.Id);
        var saved = Assert.IsType<TournamentDto>(await fixture.Store.GetTournamentByIdAsync(id));
        Assert.True(saved.IsRanked);
        Assert.Equal(3, saved.MaxTeams);
        Assert.Equal("DRAFT", saved.Status);
    }

    [MySqlVerificationFact]
    public async Task NewPlayersCanRegisterAndEarnEloInTheirFirstRankedMatch()
    {
        await using var fixture = await Fixture.CreateAsync();
        var db = fixture.Database;
        var request = fixture.Configure();
        request.IsRanked = true;
        await db.Database.ExecuteSqlRawAsync("INSERT INTO Roles(Name,CreatedAt) VALUES('ADMIN',UTC_TIMESTAMP()) ON DUPLICATE KEY UPDATE Name='ADMIN'");
        var adminRole = await db.Roles.SingleAsync(role => role.Name == "ADMIN");
        db.UserRoles.Add(new UserRole { UserId = fixture.Manager.Id, RoleId = adminRole.Id });
        await db.SaveChangesAsync();
        var actor = fixture.Manager.Id;
        var tournamentId = await fixture.Service.CreateAsync(request, actor);
        await fixture.Service.SetStatusAsync(tournamentId, "REGISTRATION_OPEN", actor);
        var players = new Dictionary<int, int>();
        foreach (var owner in new[] { fixture.Owner, fixture.OtherOwner, fixture.Member })
        {
            var team = await fixture.TeamAsync(fixture.Sport, owner);
            var registration = await fixture.Service.RegisterAsync(tournamentId, team.Id, [owner.Id], owner.Id);
            await fixture.Service.ReviewAsync(tournamentId, registration.Id, true, actor);
            players.Add(registration.Id, owner.Id);
        }
        Assert.False(await db.UserSportRanks.AnyAsync(rank => rank.SportId == fixture.Sport.Id));
        await fixture.Service.SetStatusAsync(tournamentId, "REGISTRATION_CLOSED", actor);
        Assert.True(await fixture.Store.GenerateSingleEliminationBracketAsync(tournamentId, actor));
        fixture.Clock.UtcNow += TimeSpan.FromDays(1);
        await fixture.Service.SetStatusAsync(tournamentId, "ONGOING", actor);
        var match = (await fixture.Store.GetBracketAsync(tournamentId)).SelectMany(round => round.Matches).First();
        int[] selected = [players[match.Team1Id!.Value], players[match.Team2Id!.Value]];
        var matches = new RankedMatchService(db, new MatchIntegrationRepository(db), new TeamEloPolicyV1(new EloRatingService()), fixture.Clock);
        Assert.Equal("ActiveSeasonRequired", (await matches.StartAsync(match.Id, selected, actor)).Code);
        Assert.False(await db.UserSportRanks.AnyAsync(rank => rank.SportId == fixture.Sport.Id));

        var now = fixture.Clock.GetUtcNow().UtcDateTime;
        var season = new RankSeason(fixture.Sport.Id, 1, "Demo", now.AddHours(-1), now.AddDays(1), now);
        db.RankSeasons.Add(season);
        var waitingPlayer = players.Values.Single(userId => !selected.Contains(userId));
        db.UserSportRanks.Add(new UserSportRank(waitingPlayer, fixture.Sport.Id));
        await db.SaveChangesAsync();
        await new SeasonEnrollmentService(db, fixture.Clock).ActivateAsync(season.Id);
        await fixture.Service.SetStatusAsync(tournamentId, "PAUSED", actor);
        Assert.Equal("MatchNotStartable", (await matches.StartAsync(match.Id, selected, actor)).Code);
        await fixture.Service.SetStatusAsync(tournamentId, "ONGOING", actor);
        var started = await matches.StartAsync(match.Id, selected, actor);
        Assert.True(started.Success, started.Code);
        var enrollments = await db.UserSeasonEnrollments.Where(entry => entry.SeasonId == season.Id).ToListAsync();
        Assert.Equal(3, enrollments.Count);
        Assert.Equal(selected.Order(), enrollments.Where(entry => entry.EnrollmentSource == SeasonEnrollmentSource.NEW_RANK)
            .Select(entry => entry.UserId).Order());
        await fixture.Service.SetStatusAsync(tournamentId, "PAUSED", actor);
        var sportsmanship = await matches.ConfirmSportsmanshipAsync(match.Id, 0, 0, actor);
        Assert.True(sportsmanship.Success, sportsmanship.Code);
        var result = await matches.RecordResultAsync(match.Id, 2, 1, match.Team1Id, actor);
        Assert.True(result.Success, result.Code);
        var ranks = await db.UserSportRanks.AsNoTracking().Where(rank => rank.SportId == fixture.Sport.Id).ToListAsync();
        Assert.Equal(3, ranks.Count);
        Assert.All(ranks.Where(rank => selected.Contains(rank.UserId)), rank => Assert.Equal(1, rank.RankedMatches));
        Assert.True(ranks.Single(rank => rank.UserId == selected[0]).RatingPoints > 0);
        var inspector = new SeasonFinalizationInspector(db,
            new MatchEvidenceCompletionGate(db, new MatchIntegrationRepository(db), matches), fixture.Clock);
        var preview = await inspector.PreviewAsync(season.Id, actor, 1, 10);
        Assert.Equal(3, preview.PlayerCount);
        Assert.Equal(2, preview.MatchParticipantCount);
    }

    [MySqlVerificationFact]
    public async Task ExpiredUnactivatedSeasonCanBeVoidedWithAnAudit()
    {
        await using var fixture = await Fixture.CreateAsync();
        var db = fixture.Database;
        var now = fixture.Clock.GetUtcNow().UtcDateTime;
        var season = new RankSeason(fixture.Sport.Id, 1, "Unused season", now.AddDays(-1), now.AddHours(1), now.AddDays(-2));
        db.RankSeasons.Add(season);
        await db.SaveChangesAsync();
        var service = new RankSeasonVoidService(db, fixture.Clock);
        var early = await service.VoidAsync(season.Id, fixture.Manager.Id, "Unused");
        Assert.Equal("SeasonNotEnded", early.Code);

        fixture.Clock.UtcNow += TimeSpan.FromHours(1);
        var result = await service.VoidAsync(season.Id, fixture.Manager.Id, "Unused");
        Assert.True(result.Success, result.Code);
        var saved = await db.RankSeasons.SingleAsync(row => row.Id == season.Id);
        var audit = await db.RankSeasonVoidAudits.SingleAsync(row => row.SeasonId == season.Id);
        Assert.Equal(RankSeasonStatus.VOIDED, saved.Status);
        Assert.Null(saved.EnrollmentActivatedAt);
        Assert.Equal("UPCOMING", audit.PreviousStatus);
        Assert.True(audit.Matches(saved));
        db.ChangeTracker.Clear();
        Assert.Equal("AlreadyVoided", (await service.VoidAsync(season.Id, fixture.Manager.Id, "Unused")).Code);
    }

    [MySqlVerificationFact]
    public async Task CancelBeforePlayPreservesRegistrationsAndCancelsScheduledMatches()
    {
        await using var fixture = await Fixture.CreateAsync();
        var id = fixture.TournamentId;
        var actor = fixture.Manager.Id;
        foreach (var owner in new[] { fixture.Owner, fixture.OtherOwner, fixture.Member })
        {
            var team = await fixture.TeamAsync(fixture.Sport, owner);
            var entry = await fixture.Register(team, owner, owner);
            await fixture.Review(entry.Id, true);
        }
        await fixture.Service.SetStatusAsync(id, "REGISTRATION_CLOSED", actor);
        Assert.True(await fixture.Store.GenerateSingleEliminationBracketAsync(id, actor));
        await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.SetStatusAsync(id, "CANCELLED", actor));
        var cancelled = await fixture.Service.SetStatusAsync(id, "CANCELLED", actor, reason: "Đổi kế hoạch");
        Assert.Equal("CANCELLED", cancelled.Status);
        Assert.Equal("Đổi kế hoạch", cancelled.CancellationReason);
        Assert.Equal(3, (await fixture.Service.ListAsync(id, actor)).Count);
        var matches = (await fixture.Store.GetBracketAsync(id)).SelectMany(round => round.Matches).ToArray();
        Assert.Equal(3, matches.Length);
        Assert.All(matches, match => Assert.Equal("CANCELLED", match.Status));
        await Assert.ThrowsAsync<ConflictException>(() => fixture.Service.SetStatusAsync(id, "ONGOING", actor));
    }

    [MySqlVerificationFact]
    public async Task TournamentCanBeExtendedOnlyWhileRunningAndWithinItsRankSeason()
    {
        await using var fixture = await Fixture.CreateAsync();
        var db = fixture.Database;
        var id = fixture.TournamentId;
        var actor = fixture.Manager.Id;
        var end = fixture.Clock.GetUtcNow().UtcDateTime.Date.AddDays(2);
        await Assert.ThrowsAsync<ConflictException>(() => fixture.Service.ExtendAsync(id, end.AddDays(1), actor));

        var now = fixture.Clock.GetUtcNow().UtcDateTime;
        var season = new RankSeason(fixture.Sport.Id, 1, "Extension season", now.AddDays(-1), now.AddDays(14), now);
        season.ActivateWithEnrollments(now);
        db.RankSeasons.Add(season);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE tournaments SET status='ONGOING',is_ranked=1 WHERE id={id}");
        await fixture.Service.SetStatusAsync(id, "PAUSED", actor);

        var maximum = season.EndAt.AddHours(7).Date.AddDays(-1);
        var extended = await fixture.Service.ExtendAsync(id, maximum, actor);
        Assert.Equal(maximum, extended.End.Date);
        await Assert.ThrowsAsync<ConflictException>(() => fixture.Service.ExtendAsync(id, maximum.AddDays(1), actor));
    }

    private sealed class DemoClock : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = new(2030, 6, 6, 6, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    private sealed class Fixture(AppDbContext db) : IAsyncDisposable
    {
        public AppDbContext Database => db;
        public DemoClock Clock { get; } = new();
        public TournamentRegistrationService Service => new(db, new MatchIntegrationRepository(db), Clock, new ReadOnlyImageStorage());
        public TournamentBracketStore Store => new(db);
        public int TournamentId { get; private set; }
        public User Owner { get; private set; } = null!;
        public User OtherOwner { get; private set; } = null!;
        public User Captain { get; private set; } = null!;
        public User Member { get; private set; } = null!;
        public User PlusOne { get; private set; } = null!;
        public User NoPermission { get; private set; } = null!;
        public User InactiveUser { get; private set; } = null!;
        public User Manager { get; private set; } = null!;
        public Sport Sport { get; private set; } = null!;
        public Sport OtherSport { get; private set; } = null!;
        public Venue Venue { get; private set; } = null!;

        public static async Task<Fixture> CreateAsync()
        {
            var connection = Environment.GetEnvironmentVariable("SPORTHUB_TEST_MYSQL")!;
            Assert.StartsWith("sporthub_module2_verify_", new MySqlConnectionStringBuilder(connection).Database);
            var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection).Options);
            try
            {
                var fixture = new Fixture(db);
                await fixture.SeedAsync(db);
                return fixture;
            }
            catch
            {
                await db.DisposeAsync();
                throw;
            }
        }

        private async Task SeedAsync(AppDbContext db)
        {
            var suffix = Guid.NewGuid().ToString("N")[..12];
            async Task<Role> RoleWithPermission(string prefix, string name)
            {
                var permission = await db.Permissions.SingleOrDefaultAsync(entry => entry.Name == name) ?? new Permission { Name = name };
                return new Role { Name = prefix + suffix, RolePermissions = [new RolePermission { Permission = permission }] };
            }
            User UserWithRole(string prefix, Role? role = null, UserStatus status = UserStatus.Active)
            {
                var user = new User { Username = prefix + suffix, Email = prefix + suffix + "@example.test", Status = status };
                if (role is not null) user.UserRoles.Add(new UserRole { Role = role });
                return user;
            }
            var register = await RoleWithPermission("demo_user_", Permissions.RegisterTournament);
            var manage = await RoleWithPermission("demo_admin_", Permissions.ManageTournaments);
            var deletePermission = await db.Permissions.SingleOrDefaultAsync(entry => entry.Name == Permissions.DeleteTournaments)
                ?? new Permission { Name = Permissions.DeleteTournaments };
            manage.RolePermissions.Add(new RolePermission { Permission = deletePermission });
            var matchPermission = await db.Permissions.SingleOrDefaultAsync(entry => entry.Name == Permissions.ManageMatches)
                ?? new Permission { Name = Permissions.ManageMatches };
            manage.RolePermissions.Add(new RolePermission { Permission = matchPermission });
            var seasonPermission = await db.Permissions.SingleOrDefaultAsync(entry => entry.Name == Permissions.ManageRankSeasons)
                ?? new Permission { Name = Permissions.ManageRankSeasons };
            manage.RolePermissions.Add(new RolePermission { Permission = seasonPermission });
            Owner = UserWithRole("demo_owner_", register);
            OtherOwner = UserWithRole("demo_other_", register);
            Captain = UserWithRole("demo_captain_", register);
            Member = UserWithRole("demo_member_", register);
            PlusOne = UserWithRole("demo_plus_", register);
            NoPermission = UserWithRole("demo_guest_");
            InactiveUser = UserWithRole("demo_inactive_", register, UserStatus.Inactive);
            Manager = UserWithRole("demo_manager_", manage);
            Sport = new Sport { Name = "Demo sport " + suffix };
            OtherSport = new Sport { Name = "Demo other sport " + suffix };
            Venue = new Venue { Owner = Owner, Name = "Demo venue " + suffix, Address = "Địa chỉ demo" };
            db.Users.AddRange(Owner, OtherOwner, Captain, Member, PlusOne, NoPermission, InactiveUser, Manager);
            db.Sports.AddRange(Sport, OtherSport);
            db.Venues.Add(Venue);
            await db.SaveChangesAsync();
            TournamentId = await Service.CreateAsync(Configure(), Manager.Id);
            await Service.SetStatusAsync(TournamentId, "REGISTRATION_OPEN", Manager.Id);
        }

        public CreateTournamentRequest Configure()
        {
            var date = Clock.UtcNow.UtcDateTime.Date;
            return new CreateTournamentRequest
            {
                Name = "Demo đăng ký", SportId = Sport.Id, StartDate = date.AddDays(1), EndDate = date.AddDays(2),
                RegistrationStart = date, RegistrationEnd = date, MaxTeams = 3, IsRanked = false
            };
        }

        public async Task<Team> TeamAsync(Sport sport, User owner, User? captain = null, User? member = null,
            string status = "ACTIVE", string captainStatus = "ACTIVE")
        {
            var team = new Team { SportId = sport.Id, OwnerUserId = owner.Id, Name = "Demo " + Guid.NewGuid().ToString("N"), Status = status };
            team.Members.Add(new TeamMember { UserId = owner.Id, TeamRole = "OWNER" });
            if (captain is not null) team.Members.Add(new TeamMember { UserId = captain.Id, TeamRole = "CAPTAIN", Status = captainStatus });
            if (member is not null) team.Members.Add(new TeamMember { UserId = member.Id });
            db.Teams.Add(team);
            await db.SaveChangesAsync();
            return team;
        }

        public Task<TournamentRegistrationState> Register(Team team, User actor, User nominee) =>
            Service.RegisterAsync(TournamentId, team.Id, [nominee.Id], actor.Id);

        public Task<TournamentRegistrationState> Review(int registrationId, bool approve, User? actor = null) =>
            Service.ReviewAsync(TournamentId, registrationId, approve, (actor ?? Manager).Id);

        public ValueTask DisposeAsync() => db.DisposeAsync();
    }
}
