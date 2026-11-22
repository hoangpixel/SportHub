using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Domain.Ranking;

namespace SportHub.API.Services;

public sealed record TournamentRegistrationState(int Id, int TournamentId, int TeamId, string Status,
    int? RosterCount, string? RosterHash, IReadOnlyList<int>? NominatedUserIds = null,
    IReadOnlyList<TournamentRegistrationPlayer>? FrozenRoster = null, int? ReviewedBy = null,
    DateTime? ReviewedAt = null, DateTime? FrozenAt = null);
public sealed record TournamentRegistrationPlayer(int UserId, int RatingPointsSnapshot, string RankTierSnapshot);
public sealed record TournamentDefinition(int Id, int SportId, string Status, DateTime Start, DateTime End,
    DateTime? RegistrationStart, DateTime? RegistrationEnd, bool Ranked, int MaxTeams, string BracketType);

public sealed class TournamentRegistrationService(AppDbContext context, MatchIntegrationRepository sql, TimeProvider clock)
{
    public const string RegistrationPolicy = "REGISTER_OR_MANAGE_TOURNAMENT";
    private DateTime Now { get { var value = clock.GetUtcNow().UtcDateTime; return new(value.Ticks - value.Ticks % 10, DateTimeKind.Utc); } }
    private DateTime Today => clock.GetUtcNow().UtcDateTime.AddHours(7).Date;

    private Task<bool> Has(int actor, string permission, CancellationToken token) => context.Users.AnyAsync(u =>
        u.Id == actor && u.Status == UserStatus.Active && u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(p => p.Permission.Name == permission)), token);
    private async Task RequireManager(int actor, CancellationToken token)
    {
        if (!await Has(actor, Permissions.ManageTournaments, token)) throw new TeamException(403, "MANAGE_TOURNAMENTS required.");
    }
    private async Task RequireRegistrant(int actor, Team team, CancellationToken token)
    {
        if (await Has(actor, Permissions.ManageTournaments, token)) return;
        if (team.OwnerUserId != actor || !await Has(actor, Permissions.RegisterTournament, token))
            throw new TeamException(403, "Only the current team owner with registration permission may nominate its roster.");
    }

    public async Task<TournamentDefinition?> ReadAsync(int tournamentId, bool locked = false, CancellationToken token = default)
    {
        await context.Database.OpenConnectionAsync(token);
        await using var command = sql.Command("""
            SELECT id,sport_id,status,start_date,end_date,registration_start,registration_end,is_ranked,max_teams,bracket_type
            FROM tournaments WHERE id=@id
            """ + (locked ? " FOR UPDATE" : ""), ("@id", tournamentId));
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return null;
        return new(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2), reader.GetDateTime(3), reader.GetDateTime(4),
            reader.IsDBNull(5) ? null : reader.GetDateTime(5), reader.IsDBNull(6) ? null : reader.GetDateTime(6),
            reader.GetBoolean(7), reader.IsDBNull(8) ? 0 : reader.GetInt32(8), reader.GetString(9));
    }

    private void ValidateDefinition(CreateTournamentRequest request)
    {
        RequestValidation.Validate(request);
        if (string.IsNullOrWhiteSpace(request.Name) || request.BracketType != "SINGLE_ELIMINATION" || request.MaxTeams != 8 ||
            request.StartDate!.Value.Date < Today || request.EndDate!.Value.Date < request.StartDate.Value.Date ||
            request.RegistrationStart!.Value.Date > request.RegistrationEnd!.Value.Date ||
            request.RegistrationEnd.Value.Date > request.StartDate.Value.Date)
            throw new ArgumentException("Use a valid registration window and fixed 8-team Single Elimination dates.");
    }

    public async Task<int> CreateAsync(CreateTournamentRequest request, int actor, CancellationToken token = default)
    {
        ValidateDefinition(request);
        EnsureClean();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, request.SportId, token);
            await RequireManager(actor, token);
            if (!await context.Sports.AnyAsync(s => s.Id == request.SportId && s.Status == "ACTIVE", token)) throw new ConflictException("Sport must be ACTIVE.");
            await sql.ExecuteAsync("""
                INSERT INTO tournaments(sport_id,created_by,name,start_date,end_date,registration_start,registration_end,
                    max_teams,bracket_type,is_ranked,status,auto_generate_bracket,created_at)
                VALUES(@sport,@actor,@name,@start,@end,@regStart,@regEnd,8,'SINGLE_ELIMINATION',@ranked,'DRAFT',0,@now)
                """, ("@sport", request.SportId), ("@actor", actor), ("@name", request.Name.Trim()),
                ("@start", request.StartDate!.Value.Date), ("@end", request.EndDate!.Value.Date),
                ("@regStart", request.RegistrationStart!.Value.Date), ("@regEnd", request.RegistrationEnd!.Value.Date),
                ("@ranked", request.IsRanked), ("@now", Now));
            var id = await LastId(token);
            await transaction.CommitAsync(token);
            return id;
        }
        catch { await transaction.RollbackAsync(CancellationToken.None); throw; }
    }

    public Task<TournamentDefinition> UpdateAsync(int id, CreateTournamentRequest request, int actor, CancellationToken token = default)
    {
        ValidateDefinition(request);
        return WriteAsync(id, async tournament =>
        {
            await RequireManager(actor, token);
            if (tournament.Status != "DRAFT" || tournament.SportId != request.SportId) throw new ConflictException("Only DRAFT fields may change; Sport is fixed.");
            await sql.ExecuteAsync("""
                UPDATE tournaments SET name=@name,start_date=@start,end_date=@end,registration_start=@regStart,
                    registration_end=@regEnd,is_ranked=@ranked,updated_at=@now WHERE id=@id
                """, ("@name", request.Name.Trim()), ("@start", request.StartDate!.Value.Date), ("@end", request.EndDate!.Value.Date),
                ("@regStart", request.RegistrationStart!.Value.Date), ("@regEnd", request.RegistrationEnd!.Value.Date),
                ("@ranked", request.IsRanked), ("@now", Now), ("@id", id));
            return (await ReadAsync(id, token: token))!;
        }, token);
    }

    public Task<TournamentDefinition> SetStatusAsync(int id, string next, int actor, CancellationToken token = default) =>
        WriteAsync(id, async tournament =>
        {
            await RequireManager(actor, token);
            var valid = (tournament.Status, next) is ("DRAFT", "REGISTRATION_OPEN") or ("REGISTRATION_OPEN", "REGISTRATION_CLOSED")
                or ("REGISTRATION_CLOSED", "ONGOING") or ("ONGOING", "COMPLETED");
            if (!valid) throw new ConflictException("Invalid Tournament transition.");
            if (next == "REGISTRATION_OPEN" && (Today < tournament.RegistrationStart || Today > tournament.RegistrationEnd))
                throw new ConflictException("Registration dates are not open.");
            if (next == "ONGOING")
            {
                if (Today < tournament.Start || Today > tournament.End || await Count("SELECT COUNT(*) FROM tournament_teams WHERE tournament_id=@id AND registration_status='APPROVED'", id, token) != 8 ||
                    await Count("SELECT COUNT(*) FROM matches WHERE tournament_id=@id", id, token) != 7)
                    throw new ConflictException("Eight approved teams and a generated seven-match bracket are required.");
            }
            if (next == "COMPLETED" && (await Count("SELECT COUNT(*) FROM matches WHERE tournament_id=@id", id, token) != 7 ||
                await Count("SELECT COUNT(*) FROM matches WHERE tournament_id=@id AND status<>'COMPLETED'", id, token) != 0))
                throw new ConflictException("All seven matches must have completed audited results.");
            if (next == "COMPLETED")
            {
                var ids = new List<int>();
                await using (var command = sql.Command("SELECT id FROM matches WHERE tournament_id=@id ORDER BY id", ("@id", id)))
                await using (var reader = await command.ExecuteReaderAsync(token))
                    while (await reader.ReadAsync(token)) ids.Add(reader.GetInt32(0));
                var evidence = new RankedMatchService(context, sql, new TeamEloPolicyV1(new EloRatingService()), clock);
                foreach (var matchId in ids)
                    if (!await evidence.EvidenceValidAsync((await sql.FindAsync(matchId, false, token))!, await sql.HistoryAsync(matchId, token), true, token))
                        throw new ConflictException("Tournament contains an incomplete or invalid result audit.");
            }
            await sql.ExecuteAsync("UPDATE tournaments SET status=@status,updated_at=@now WHERE id=@id", ("@status", next), ("@now", Now), ("@id", id));
            return (await ReadAsync(id, token: token))!;
        }, token);

    public Task<TournamentRegistrationState> RegisterAsync(int tournamentId, int teamId, IReadOnlyCollection<int> users, int actor, CancellationToken token = default) =>
        WriteAsync(tournamentId, async tournament =>
        {
            RegistrationOpen(tournament);
            var team = await ValidTeam(teamId, tournament.SportId, token);
            await RequireRegistrant(actor, team, token);
            await ValidateNominees(team.Id, users, tournament, token);
            if (await RegistrationForTeam(tournament.Id, teamId, token) is not null) throw new ConflictException("Team already registered.");
            await sql.ExecuteAsync("INSERT INTO tournament_teams(tournament_id,team_id,registration_status,registered_at,nominated_by) VALUES(@t,@team,'PENDING',@now,@actor)",
                ("@t", tournament.Id), ("@team", teamId), ("@now", Now), ("@actor", actor));
            var id = await LastId(token);
            await InsertNominations(id, users, actor);
            return (await Registration(id, token))!;
        }, token);

    public Task<TournamentRegistrationState> NominateAsync(int tournamentId, int registrationId, IReadOnlyCollection<int> users, int actor, CancellationToken token = default) =>
        WriteAsync(tournamentId, async tournament =>
        {
            RegistrationOpen(tournament);
            var registration = await RequiredRegistration(registrationId, tournamentId, token);
            var team = await ValidTeam(registration.TeamId, tournament.SportId, token);
            await RequireRegistrant(actor, team, token);
            if (registration.Status != "PENDING") throw new ConflictException("Approved/rejected nominations cannot be amended in V1.");
            await ValidateNominees(team.Id, users, tournament, token);
            await using (var delete = sql.Command("DELETE FROM tournament_roster_nominations WHERE tournament_team_id=@id", ("@id", registration.Id)))
                await delete.ExecuteNonQueryAsync(token);
            await InsertNominations(registration.Id, users, actor);
            return registration;
        }, token);

    public Task<TournamentRegistrationState> ReviewAsync(int tournamentId, int registrationId, bool approve, int actor, CancellationToken token = default) =>
        WriteAsync(tournamentId, async tournament =>
        {
            await RequireManager(actor, token);
            RegistrationOpen(tournament);
            var registration = await RequiredRegistration(registrationId, tournamentId, token);
            if (registration.Status != "PENDING") throw new ConflictException("Only PENDING registrations can be reviewed.");
            if (!approve)
            {
                await sql.ExecuteAsync("UPDATE tournament_teams SET registration_status='REJECTED',reviewed_by=@actor,reviewed_at=@now WHERE id=@id AND registration_status='PENDING'",
                    ("@actor", actor), ("@now", Now), ("@id", registrationId));
                return (await Registration(registrationId, token))!;
            }
            await ValidTeam(registration.TeamId, tournament.SportId, token);
            var count = await Count("SELECT COUNT(*) FROM tournament_teams WHERE tournament_id=@id AND registration_status='APPROVED'", tournament.Id, token);
            if (count >= tournament.MaxTeams || tournament.MaxTeams != 8) throw new ConflictException("Tournament capacity reached.");
            var users = new List<int>();
            await using (var nominees = sql.Command("SELECT user_id FROM tournament_roster_nominations WHERE tournament_team_id=@id ORDER BY user_id", ("@id", registrationId)))
            await using (var reader = await nominees.ExecuteReaderAsync(token))
                while (await reader.ReadAsync(token)) users.Add(reader.GetInt32(0));
            await ValidateNominees(registration.TeamId, users, tournament, token);
            var snapshots = new List<(int UserId, int Rating, string Tier)>();
            foreach (var user in users)
            {
                await using (var duplicate = sql.Command("SELECT COUNT(*) FROM tournament_team_members WHERE tournament_id=@t AND user_id=@user", ("@t", tournament.Id), ("@user", user)))
                    if (Convert.ToInt32(await duplicate.ExecuteScalarAsync(token)) != 0) throw new ConflictException("Player already represents another team in this Tournament.");
                var ranks = await context.UserSportRanks.FromSqlInterpolated($"SELECT * FROM UserSportRanks WHERE SportId={tournament.SportId} AND UserId={user} FOR UPDATE").AsNoTracking().ToListAsync(token);
                if (tournament.Ranked && ranks.Count != 1) throw new ConflictException("Ranked registration requires an existing Sport rank.");
                var rating = ranks.SingleOrDefault()?.RatingPoints ?? 0;
                var tier = ranks.SingleOrDefault()?.RankTier ?? RankTier.IRON;
                if (tier != RankTierCalculator.Calculate(rating)) throw new ConflictException("Rank tier is inconsistent.");
                snapshots.Add((user, rating, tier.ToString()));
            }
            var now = Now;
            foreach (var snapshot in snapshots)
                await sql.ExecuteAsync("""
                    INSERT INTO tournament_team_members(tournament_team_id,tournament_id,user_id,rating_points_snapshot,rank_tier_snapshot,registered_at)
                    VALUES(@team,@t,@user,@rating,@tier,@now)
                    """, ("@team", registrationId), ("@t", tournament.Id), ("@user", snapshot.UserId), ("@rating", snapshot.Rating), ("@tier", snapshot.Tier), ("@now", now));
            await sql.ExecuteAsync("""
                UPDATE tournament_teams SET registration_status='APPROVED',seed_number=@seed,reviewed_by=@actor,reviewed_at=@now,
                    roster_frozen_at=@now,roster_count=@count,roster_hash=@hash WHERE id=@id AND registration_status='PENDING'
                """, ("@seed", count + 1), ("@actor", actor), ("@now", now), ("@count", snapshots.Count),
                ("@hash", TournamentRosterIntegrity.Hash(snapshots)), ("@id", registrationId));
            return (await Registration(registrationId, token))!;
        }, token);

    public async Task<TournamentRegistrationState> GetRegistrationAsync(int tournamentId, int id, int actor, CancellationToken token = default)
    {
        await context.Database.OpenConnectionAsync(token);
        var registration = await RequiredRegistration(id, tournamentId, token);
        var team = await context.Teams.AsNoTracking().SingleAsync(t => t.Id == registration.TeamId, token);
        await RequireRegistrant(actor, team, token);
        var nominees = new List<int>();
        await using (var query = sql.Command("SELECT user_id FROM tournament_roster_nominations WHERE tournament_team_id=@id ORDER BY user_id", ("@id", id)))
        await using (var reader = await query.ExecuteReaderAsync(token))
            while (await reader.ReadAsync(token)) nominees.Add(reader.GetInt32(0));
        var frozen = new List<TournamentRegistrationPlayer>();
        await using (var query = sql.Command("SELECT user_id,rating_points_snapshot,rank_tier_snapshot FROM tournament_team_members WHERE tournament_team_id=@id ORDER BY user_id", ("@id", id)))
        await using (var reader = await query.ExecuteReaderAsync(token))
            while (await reader.ReadAsync(token)) frozen.Add(new(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2)));
        return registration with { NominatedUserIds = nominees, FrozenRoster = frozen };
    }

    public async Task<IReadOnlyList<TournamentRegistrationState>> ListAsync(int tournamentId, int actor, CancellationToken token = default)
    {
        await RequireManager(actor, token);
        if (await ReadAsync(tournamentId, token: token) is null) throw new TeamException(404, "Tournament not found.");
        var ids = new List<int>();
        await using (var query = sql.Command("SELECT id FROM tournament_teams WHERE tournament_id=@id ORDER BY registered_at,id", ("@id", tournamentId)))
        await using (var reader = await query.ExecuteReaderAsync(token))
            while (await reader.ReadAsync(token)) ids.Add(reader.GetInt32(0));
        var results = new List<TournamentRegistrationState>();
        foreach (var id in ids) results.Add((await Registration(id, token))!);
        return results;
    }

    public async Task<object> EligibleTeamsAsync(int tournamentId, int actor, CancellationToken token)
    {
        var tournament = await ReadAsync(tournamentId, token: token) ?? throw new TeamException(404, "Tournament not found.");
        return await context.Teams.AsNoTracking()
            .Where(team => team.OwnerUserId == actor && team.SportId == tournament.SportId && team.Status == "ACTIVE")
            .OrderBy(team => team.Name).Select(team => new { team.Id, team.Name }).ToListAsync(token);
    }

    public async Task<object> ListMineAsync(int tournamentId, int actor, CancellationToken token)
    {
        if (await ReadAsync(tournamentId, token: token) is null) throw new TeamException(404, "Tournament not found.");
        await using var query = sql.Command("""
            SELECT tt.id,tt.team_id,team.Name,tt.registration_status,tt.registered_at
            FROM tournament_teams tt JOIN Teams team ON team.Id=tt.team_id
            WHERE tt.tournament_id=@id AND team.OwnerUserId=@actor ORDER BY tt.id
            """, ("@id", tournamentId), ("@actor", actor));
        return await ReadRegistrationSummariesAsync(query, token);
    }

    public async Task<object> ApprovedTeamsAsync(int tournamentId, CancellationToken token)
    {
        if (await ReadAsync(tournamentId, token: token) is null) throw new TeamException(404, "Tournament not found.");
        await using var query = sql.Command("""
            SELECT tt.id,tt.team_id,team.Name,tt.registration_status,tt.registered_at
            FROM tournament_teams tt JOIN Teams team ON team.Id=tt.team_id
            WHERE tt.tournament_id=@id AND tt.registration_status='APPROVED' ORDER BY tt.seed_number,tt.id
            """, ("@id", tournamentId));
        return await ReadRegistrationSummariesAsync(query, token);
    }

    private static async Task<List<object>> ReadRegistrationSummariesAsync(System.Data.Common.DbCommand query, CancellationToken token)
    {
        var rows = new List<object>();
        await using var reader = await query.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
            rows.Add(new { Id = reader.GetInt32(0), TeamId = reader.GetInt32(1), TeamName = reader.GetString(2),
                RegistrationStatus = reader.GetString(3), RegisteredAt = reader.IsDBNull(4) ? (DateTime?)null : reader.GetDateTime(4) });
        return rows;
    }

    private async Task ValidateNominees(int teamId, IReadOnlyCollection<int> users, TournamentDefinition tournament, CancellationToken token)
    {
        if (users.Count is < 1 or > 100 || users.Any(id => id <= 0) || users.Distinct().Count() != users.Count) throw new ArgumentException("Nominate 1..100 unique active members.");
        var locked = await context.Teams.FromSqlInterpolated($"SELECT * FROM Teams WHERE Id={teamId} FOR UPDATE").AsNoTracking().ToListAsync(token);
        var team = locked.SingleOrDefault();
        foreach (var user in users.Order())
        {
            await using var guard = sql.Command("SELECT Id FROM Users WHERE Id=@user FOR SHARE", ("@user", user));
            await guard.ExecuteScalarAsync(token);
        }
        if (team is null || team.SportId != tournament.SportId || team.Status != "ACTIVE" || await context.TeamMembers.CountAsync(m => m.TeamId == teamId && users.Contains(m.UserId) && m.Status == "ACTIVE" && m.User.Status == UserStatus.Active, token) != users.Count)
            throw new ConflictException("Every nominee must be an ACTIVE accepted TeamMember and ACTIVE user.");
        if (tournament.Ranked && await context.UserSportRanks.CountAsync(r => r.SportId == tournament.SportId && users.Contains(r.UserId), token) != users.Count)
            throw new ConflictException("Every nominee needs an existing rank for this Sport.");
    }
    private async Task<Team> ValidTeam(int id, int sport, CancellationToken token)
    {
        var team = (await context.Teams.FromSqlInterpolated($"SELECT * FROM Teams WHERE Id={id} FOR UPDATE").AsNoTracking().ToListAsync(token)).SingleOrDefault();
        if (team is null || team.SportId != sport || team.Status != "ACTIVE") throw new ConflictException("Team must be ACTIVE and match the Tournament Sport.");
        return team;
    }
    private void RegistrationOpen(TournamentDefinition tournament)
    {
        if (tournament.Status != "REGISTRATION_OPEN" || Today < tournament.RegistrationStart || Today > tournament.RegistrationEnd)
            throw new ConflictException("Tournament is not accepting registration/reviews.");
    }
    private async Task<TournamentRegistrationState?> Registration(int id, CancellationToken token)
    {
        await using var command = sql.Command("SELECT id,tournament_id,team_id,registration_status,roster_count,roster_hash,reviewed_by,reviewed_at,roster_frozen_at FROM tournament_teams WHERE id=@id" + (context.Database.CurrentTransaction is null ? "" : " FOR UPDATE"), ("@id", id));
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? new(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetInt32(4), reader.IsDBNull(5) ? null : reader.GetString(5),
            ReviewedBy: reader.IsDBNull(6) ? null : reader.GetInt32(6),
            ReviewedAt: reader.IsDBNull(7) ? null : DateTime.SpecifyKind(reader.GetDateTime(7), DateTimeKind.Utc),
            FrozenAt: reader.IsDBNull(8) ? null : DateTime.SpecifyKind(reader.GetDateTime(8), DateTimeKind.Utc)) : null;
    }
    private async Task<int?> RegistrationForTeam(int tournament, int team, CancellationToken token)
    {
        await using var command = sql.Command("SELECT id FROM tournament_teams WHERE tournament_id=@t AND team_id=@team", ("@t", tournament), ("@team", team));
        var value = await command.ExecuteScalarAsync(token);
        return value is null ? null : Convert.ToInt32(value);
    }
    private async Task<TournamentRegistrationState> RequiredRegistration(int id, int tournament, CancellationToken token)
    {
        var registration = await Registration(id, token) ?? throw new TeamException(404, "Registration not found.");
        if (registration.TournamentId != tournament) throw new TeamException(404, "Registration not found in this Tournament.");
        return registration;
    }
    private async Task InsertNominations(int registration, IEnumerable<int> users, int actor)
    {
        foreach (var user in users.Order())
            await sql.ExecuteAsync("INSERT INTO tournament_roster_nominations(tournament_team_id,user_id,nominated_by,nominated_at) VALUES(@team,@user,@actor,@now)",
                ("@team", registration), ("@user", user), ("@actor", actor), ("@now", Now));
    }
    private async Task<int> Count(string query, int id, CancellationToken token)
    { await using var command = sql.Command(query, ("@id", id)); return Convert.ToInt32(await command.ExecuteScalarAsync(token)); }
    private async Task<int> LastId(CancellationToken token)
    { await using var command = sql.Command("SELECT LAST_INSERT_ID()"); return Convert.ToInt32(await command.ExecuteScalarAsync(token)); }
    private void EnsureClean()
    {
        if (context.Database.CurrentTransaction is not null || context.ChangeTracker.HasChanges()) throw new InvalidOperationException("Registration requires a clean unit of work.");
        context.ChangeTracker.Clear();
    }
    private async Task<T> WriteAsync<T>(int id, Func<TournamentDefinition, Task<T>> action, CancellationToken token)
    {
        EnsureClean();
        var hint = await ReadAsync(id, token: token) ?? throw new TeamException(404, "Tournament not found.");
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, hint.SportId, token);
            var current = await ReadAsync(id, true, token) ?? throw new TeamException(404, "Tournament not found.");
            if (hint.SportId != current.SportId) throw new ConflictException("Tournament Sport changed unexpectedly.");
            var result = await action(current);
            await transaction.CommitAsync(token);
            return result;
        }
        catch { await transaction.RollbackAsync(CancellationToken.None); throw; }
        finally { context.ChangeTracker.Clear(); }
    }
}
