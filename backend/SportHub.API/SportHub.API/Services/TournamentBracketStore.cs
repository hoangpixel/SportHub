using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Domain.Tournament;
using MatchSportsmanshipConfirmation = SportHub.API.Entities.MatchSportsmanshipConfirmation;

namespace SportHub.API.Services;

public class TournamentBracketStore(
    AppDbContext context,
    RankedMatchService? matchService = null,
    CourtUsageReader? usage = null,
    SportHub.API.Services.Interfaces.IImageStorageService? imageStorage = null)
{
    private DbCommand CreateCommand(string sql, params (string Name, object? Value)[] parameters)
    {
        var command = context.Database.GetDbConnection().CreateCommand();
        if (context.Database.CurrentTransaction != null)
        {
            command.Transaction = context.Database.CurrentTransaction.GetDbTransaction();
        }
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var p = command.CreateParameter();
            p.ParameterName = name;
            p.Value = value ?? DBNull.Value;
            command.Parameters.Add(p);
        }
        return command;
    }

    public async Task<IReadOnlyList<TournamentDto>> GetTournamentsAsync()
    {
        await context.Database.OpenConnectionAsync();
        var list = new List<TournamentDto>();
        await using var cmd = CreateCommand($"""
            SELECT t.id, t.name, t.description, t.sport_id, s.Name AS sport_name, t.venue_id, v.name AS venue_name,
                   t.start_date, t.end_date, t.status, t.bracket_type, t.match_duration_minutes,
                   COALESCE(t.entry_fee, 0), COALESCE(t.max_teams, 8),
                   (SELECT COUNT(1) FROM tournament_teams tt WHERE tt.tournament_id = t.id) AS reg_teams,
                   (SELECT COUNT(1) FROM matches m WHERE m.tournament_id = t.id) AS match_count, t.registration_start, t.registration_end, (SELECT COUNT(*) FROM tournament_teams approved WHERE approved.tournament_id=t.id AND approved.registration_status='APPROVED'),t.format_options,t.is_ranked,t.cancellation_reason,
                   NOT EXISTS ({string.Format(TournamentRegistrationService.MatchDurationLockedSql, "t.id")}), t.image_url
            FROM tournaments t
            LEFT JOIN sports s ON t.sport_id = s.Id
            LEFT JOIN venues v ON t.venue_id = v.id
            ORDER BY t.id DESC
            """);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var imageUrl = reader.IsDBNull(23) ? null : reader.GetString(23);
            list.Add(new TournamentDto
            {
                Id = reader.GetInt32(0),
                Name = reader.GetString(1),
                Description = reader.IsDBNull(2) ? null : reader.GetString(2),
                ImageUrl = imageUrl,
                ImageDisplayUrl = imageStorage?.GetReadUrl(imageUrl, "tournaments") ?? imageUrl,
                SportId = reader.GetInt32(3),
                SportName = reader.IsDBNull(4) ? "Thể thao" : reader.GetString(4),
                VenueId = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                VenueName = reader.IsDBNull(6) ? null : reader.GetString(6),
                StartDate = reader.GetDateTime(7),
                EndDate = reader.GetDateTime(8),
                Status = reader.IsDBNull(9) ? "UPCOMING" : reader.GetString(9),
                BracketType = reader.IsDBNull(10) ? "SINGLE_ELIMINATION" : reader.GetString(10),
                MatchDurationMinutes = reader.IsDBNull(11) ? null : reader.GetInt32(11),
                CanEditMatchDuration = !reader.IsDBNull(9)
                    && TournamentRegistrationService.MayEditMatchDuration(reader.GetString(9))
                    && reader.GetBoolean(22),
                EntryFee = reader.GetDecimal(12),
                MaxTeams = reader.GetInt32(13),
                RegisteredTeamsCount = reader.GetInt32(14),
                MatchesCount = reader.GetInt32(15),
                RegistrationStart = reader.IsDBNull(16) ? null : reader.GetDateTime(16),
                RegistrationEnd = reader.IsDBNull(17) ? null : reader.GetDateTime(17),
                ApprovedTeamsCount = reader.GetInt32(18),
                IsRanked = reader.GetBoolean(20),
                CancellationReason = reader.IsDBNull(21) ? null : reader.GetString(21),
                Options = reader.IsDBNull(19) ? null : System.Text.Json.JsonSerializer.Deserialize<TournamentOptions>(reader.GetString(19))
            });
        }
        return list;
    }

    public async Task<TournamentDto?> GetTournamentByIdAsync(int id)
    {
        await context.Database.OpenConnectionAsync();
        await using var cmd = CreateCommand($"""
            SELECT t.id, t.name, t.description, t.sport_id, s.Name AS sport_name, t.venue_id, v.name AS venue_name,
                   t.start_date, t.end_date, t.status, t.bracket_type, t.match_duration_minutes,
                   COALESCE(t.entry_fee, 0), COALESCE(t.max_teams, 8),
                   (SELECT COUNT(1) FROM tournament_teams tt WHERE tt.tournament_id = t.id) AS reg_teams,
                   (SELECT COUNT(1) FROM matches m WHERE m.tournament_id = t.id) AS match_count, t.registration_start, t.registration_end, (SELECT COUNT(*) FROM tournament_teams approved WHERE approved.tournament_id=t.id AND approved.registration_status='APPROVED'),t.format_options,t.is_ranked,t.cancellation_reason,
                   NOT EXISTS ({string.Format(TournamentRegistrationService.MatchDurationLockedSql, "t.id")}), t.image_url
            FROM tournaments t
            LEFT JOIN sports s ON t.sport_id = s.Id
            LEFT JOIN venues v ON t.venue_id = v.id
            WHERE t.id = @id
            """, ("@id", id));

        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }
        var imageUrl = reader.IsDBNull(23) ? null : reader.GetString(23);
        return new TournamentDto
        {
            Id = reader.GetInt32(0),
            Name = reader.GetString(1),
            Description = reader.IsDBNull(2) ? null : reader.GetString(2),
            ImageUrl = imageUrl,
            ImageDisplayUrl = imageStorage?.GetReadUrl(imageUrl, "tournaments") ?? imageUrl,
            SportId = reader.GetInt32(3),
            SportName = reader.IsDBNull(4) ? "Thể thao" : reader.GetString(4),
            VenueId = reader.IsDBNull(5) ? null : reader.GetInt32(5),
            VenueName = reader.IsDBNull(6) ? null : reader.GetString(6),
            StartDate = reader.GetDateTime(7),
            EndDate = reader.GetDateTime(8),
            Status = reader.IsDBNull(9) ? "UPCOMING" : reader.GetString(9),
            BracketType = reader.IsDBNull(10) ? "SINGLE_ELIMINATION" : reader.GetString(10),
            MatchDurationMinutes = reader.IsDBNull(11) ? null : reader.GetInt32(11),
            CanEditMatchDuration = !reader.IsDBNull(9)
                && TournamentRegistrationService.MayEditMatchDuration(reader.GetString(9))
                && reader.GetBoolean(22),
            EntryFee = reader.GetDecimal(12),
            MaxTeams = reader.GetInt32(13),
            RegisteredTeamsCount = reader.GetInt32(14),
            MatchesCount = reader.GetInt32(15),
            RegistrationStart = reader.IsDBNull(16) ? null : reader.GetDateTime(16),
            RegistrationEnd = reader.IsDBNull(17) ? null : reader.GetDateTime(17),
            ApprovedTeamsCount = reader.GetInt32(18),
            IsRanked = reader.GetBoolean(20),
            CancellationReason = reader.IsDBNull(21) ? null : reader.GetString(21),
            Options = reader.IsDBNull(19) ? null : System.Text.Json.JsonSerializer.Deserialize<TournamentOptions>(reader.GetString(19))
        };
    }

    public async Task<IReadOnlyList<TournamentRoundDto>> GetBracketAsync(int tournamentId)
    {
        await context.Database.OpenConnectionAsync();
        var rounds = new List<TournamentRoundDto>();
        await using var roundCmd = CreateCommand("""
            SELECT id, tournament_id, round_number, name, status, group_name
            FROM tournament_rounds
            WHERE tournament_id = @id
            ORDER BY round_number ASC
            """, ("@id", tournamentId));

        await using (var reader = await roundCmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                rounds.Add(new TournamentRoundDto
                {
                    Id = reader.GetInt32(0),
                    TournamentId = reader.GetInt32(1),
                    RoundNumber = reader.GetInt32(2),
                    Name = reader.IsDBNull(3) ? $"Vòng {reader.GetInt32(2)}" : reader.GetString(3),
                    GroupName = reader.IsDBNull(5) ? null : reader.GetString(5),
                    Status = reader.IsDBNull(4) ? "PENDING" : reader.GetString(4)
                });
            }
        }

        foreach (var r in rounds)
        {
            await using var matchCmd = CreateCommand("""
                SELECT m.id, m.tournament_id, m.round_id, m.match_number, m.court_id, c.name AS court_name,
                       m.tournament_team1_id, t1.name AS team1_name,
                       m.tournament_team2_id, t2.name AS team2_name,
                       m.team1_score, m.team2_score,
                       m.winner_tournament_team_id, tw.name AS winner_name,
                       m.next_match_id, m.next_match_slot, m.status,
                       m.scheduled_start_at, m.scheduled_end_at, m.actual_start_at, m.actual_end_at,
                       m.rank_season_id, m.rating_processed_at,m.result_kind,m.rating_outcome,m.result_audited_at,
                       m.rating_policy,m.forfeiting_team_id,m.result_reason,m.tiebreak_type,m.tiebreak_winner_id,m.tiebreak_recorded_by,m.tiebreak_recorded_at,m.result_sequence,m.competitive_score,m.is_third_place,
                       t1.Id,t1.LogoUrl,t2.Id,t2.LogoUrl
                FROM matches m
                LEFT JOIN courts c ON m.court_id = c.id
                LEFT JOIN tournament_teams tt1 ON m.tournament_team1_id = tt1.id
                LEFT JOIN teams t1 ON tt1.team_id = t1.id
                LEFT JOIN tournament_teams tt2 ON m.tournament_team2_id = tt2.id
                LEFT JOIN teams t2 ON tt2.team_id = t2.id
                LEFT JOIN tournament_teams ttw ON m.winner_tournament_team_id = ttw.id
                LEFT JOIN teams tw ON ttw.team_id = tw.id
                WHERE m.round_id = @roundId
                ORDER BY m.match_number ASC
                """, ("@roundId", r.Id));

            await using var mReader = await matchCmd.ExecuteReaderAsync();
            while (await mReader.ReadAsync())
            {
                r.Matches.Add(new TournamentMatchDto
                {
                    CompetitiveScore = mReader.IsDBNull(34) ? null : System.Text.Json.JsonSerializer.Deserialize<CompetitiveMatchScore>(mReader.GetString(34)),
                    IsThirdPlace = mReader.GetBoolean(35),
                    RankSeasonId = mReader.IsDBNull(21) ? null : mReader.GetInt32(21),
                    RatingProcessedAt = mReader.IsDBNull(22) ? null : DateTime.SpecifyKind(mReader.GetDateTime(22), DateTimeKind.Utc),
                    ResultSequence = mReader.IsDBNull(33) ? null : mReader.GetInt64(33),
                    Id = mReader.GetInt32(0),
                    TournamentId = mReader.GetInt32(1),
                    RoundId = mReader.GetInt32(2),
                    RoundName = r.Name,
                    MatchNumber = mReader.GetInt32(3),
                    CourtId = mReader.IsDBNull(4) ? null : mReader.GetInt32(4),
                    CourtName = mReader.IsDBNull(5) ? null : mReader.GetString(5),
                    Team1Id = mReader.IsDBNull(6) ? null : mReader.GetInt32(6),
                    Team1Name = mReader.IsDBNull(7) ? null : mReader.GetString(7),
                    Team1LogoUrl = mReader.IsDBNull(36) || mReader.IsDBNull(37) ? null
                        : imageStorage?.GetReadUrl(mReader.GetString(37), $"teams/{mReader.GetInt32(36)}"),
                    Team2Id = mReader.IsDBNull(8) ? null : mReader.GetInt32(8),
                    Team2Name = mReader.IsDBNull(9) ? null : mReader.GetString(9),
                    Team2LogoUrl = mReader.IsDBNull(38) || mReader.IsDBNull(39) ? null
                        : imageStorage?.GetReadUrl(mReader.GetString(39), $"teams/{mReader.GetInt32(38)}"),
                    Team1Score = mReader.IsDBNull(10) ? null : mReader.GetInt32(10),
                    Team2Score = mReader.IsDBNull(11) ? null : mReader.GetInt32(11),
                    ResultKind = mReader.IsDBNull(23) ? null : mReader.GetString(23),
                    RatingOutcome = mReader.IsDBNull(24) ? null : mReader.GetString(24),
                    ResultAuditedAt = mReader.IsDBNull(25) ? null : mReader.GetDateTime(25),
                    RatingPolicy = mReader.IsDBNull(26) ? null : mReader.GetString(26),
                    ForfeitingTeamId = mReader.IsDBNull(27) ? null : mReader.GetInt32(27),
                    Reason = mReader.IsDBNull(28) ? null : mReader.GetString(28),
                    TieBreakType = mReader.IsDBNull(29) ? null : mReader.GetString(29),
                    TieBreakWinnerTeamId = mReader.IsDBNull(30) ? null : mReader.GetInt32(30),
                    TieBreakRecordedBy = mReader.IsDBNull(31) ? null : mReader.GetInt32(31),
                    TieBreakRecordedAt = mReader.IsDBNull(32) ? null : mReader.GetDateTime(32),
                    WinnerTeamId = mReader.IsDBNull(12) ? null : mReader.GetInt32(12),
                    WinnerTeamName = mReader.IsDBNull(13) ? null : mReader.GetString(13),
                    NextMatchId = mReader.IsDBNull(14) ? null : mReader.GetInt32(14),
                    NextMatchSlot = mReader.IsDBNull(15) ? null : mReader.GetString(15),
                    Status = mReader.IsDBNull(16) ? "SCHEDULED" : mReader.GetString(16),
                    ScheduledStartAt = mReader.IsDBNull(17) ? null : mReader.GetDateTime(17),
                    ScheduledEndAt = mReader.IsDBNull(18) ? null : mReader.GetDateTime(18),
                    ActualStartAt = mReader.IsDBNull(19) ? null : mReader.GetDateTime(19),
                    ActualEndAt = mReader.IsDBNull(20) ? null : mReader.GetDateTime(20)
                });
            }
        }

        return rounds;
    }

    public async Task<bool> GenerateSingleEliminationBracketAsync(int tournamentId, int userId)
    {
        await context.Database.OpenConnectionAsync();
        await using var routing = CreateCommand("SELECT sport_id FROM tournaments WHERE id=@id", ("@id", tournamentId));
        var value = await routing.ExecuteScalarAsync();
        if (value is null || value == DBNull.Value)
        {
            return false;
        }
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        var sport = await RankSeasonWriteLock.FindAsync(context, Convert.ToInt32(value));
        if (sport?.Status != "ACTIVE")
        {
            return false;
        }
        await using var lifecycle = CreateCommand("SELECT status FROM tournaments WHERE id=@id AND bracket_type='SINGLE_ELIMINATION' FOR UPDATE", ("@id", tournamentId));
        if (Convert.ToString(await lifecycle.ExecuteScalarAsync()) != "REGISTRATION_CLOSED")
        {
            return false;
        }
        if (!await context.Users.AnyAsync(u => u.Id == userId && u.Status == Enums.UserStatus.Active
            &&
            u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(p => p.Permission.Name == Helpers.Permissions.ManageTournaments))))
        {
            return false;
        }
        await using var existing = CreateCommand("SELECT COUNT(*) FROM matches WHERE tournament_id=@id", ("@id", tournamentId));
        if (Convert.ToInt32(await existing.ExecuteScalarAsync()) != 0)
        {
            return false;
        }
        var teams = new List<int>();
        await using var teamsCommand = CreateCommand("""
            SELECT id FROM tournament_teams
            WHERE tournament_id=@id AND registration_status='APPROVED'
            ORDER BY seed_number IS NULL, seed_number, id
            """, ("@id", tournamentId));
        await using (var reader = await teamsCommand.ExecuteReaderAsync())
            while (await reader.ReadAsync())
            {
                teams.Add(reader.GetInt32(0));
            }
        if (!TournamentEngine.Supports(teams.Count))
        {
            return false;
        }
        await using var capacity = CreateCommand("SELECT max_teams FROM tournaments WHERE id=@id", ("@id", tournamentId));
        if (teams.Count > Convert.ToInt32(await capacity.ExecuteScalarAsync()))
        {
            return false;
        }
        var options = await ReadOptionsAsync(tournamentId);
        await using var mark = CreateCommand(
            "UPDATE tournaments SET format_options=@options WHERE id=@id",
            ("@options", System.Text.Json.JsonSerializer.Serialize(options)),
            ("@id", tournamentId));
        await mark.ExecuteNonQueryAsync();
        await InsertTournamentPlanAsync(tournamentId, TournamentEngine.Create(teams.Select((
            id,
            index) => new Team(id, index)), options));
        await transaction.CommitAsync();
        return true;
    }

    internal async Task InsertTournamentPlanAsync(int tournamentId, TournamentPlan plan)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Persisting a tournament plan requires a transaction.");
        }
        foreach (var team in plan.Groups.SelectMany(group => group.Teams))
        {
            await using var lot = CreateCommand("UPDATE tournament_teams SET draw_lot=@lot WHERE id=@id",
                ("@lot", team.DrawLot), ("@id", team.Id));
            await lot.ExecuteNonQueryAsync();
        }
        var number = 0;
        foreach (var group in plan.Groups)
        {
            var round = await InsertRoundAsync(tournamentId, ++number, group.Name, group.Name);
            foreach (var match in group.Matches)
            {
                await InsertMatchAsync(tournamentId, round, match.Id, match.HomeTeamId, match.AwayTeamId);
            }
        }
        await InsertBracketAsync(tournamentId, number, plan.Bracket);
    }

    private async Task<TournamentOptions> ReadOptionsAsync(int id)
    {
        await using var command = CreateCommand("SELECT format_options FROM tournaments WHERE id=@id", ("@id", id));
        return await command.ExecuteScalarAsync() is string json
            ? System.Text.Json.JsonSerializer.Deserialize<TournamentOptions>(json) ?? new()
            : new();
    }

    private async Task<(TournamentPlan Plan, Dictionary<int, MatchScore> Scores, Dictionary<int, string?> Names)> ReadGroupsAsync(int id)
    {
        var rounds = await GetBracketAsync(id);
        var format = await ReadOptionsAsync(id);
        var matchIds = rounds.SelectMany(round => round.Matches).Select(match => match.Id).ToArray();
        var sportsmanship = matchIds.Length == 0
            ? new Dictionary<int, MatchSportsmanshipConfirmation>()
            : await context.MatchSportsmanshipConfirmations.AsNoTracking()
                .Where(row => matchIds.Contains(row.MatchId)).ToDictionaryAsync(row => row.MatchId);
        await using var legacy = CreateCommand("SELECT bracket_type FROM tournaments WHERE id=@id", ("@id", id));
        var legacyRoundRobin = Convert.ToString(await legacy.ExecuteScalarAsync()) == "ROUND_ROBIN";
        await using var lotCommand = CreateCommand("SELECT id,draw_lot FROM tournament_teams WHERE tournament_id=@id", ("@id", id));
        var lots = new Dictionary<int, int?>();
        await using (var reader = await lotCommand.ExecuteReaderAsync())
            while (await reader.ReadAsync())
            {
                lots.Add(reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetInt32(1));
            }
        var groups = new List<TournamentGroup>();
        var names = new Dictionary<int, string?>();
        var scores = new Dictionary<int, MatchScore>();
        foreach (var grouping in rounds.Where(round => round.GroupName is not null || legacyRoundRobin)
            .GroupBy(round => round.GroupName ?? "Group A"))
        {
            var rows = grouping.SelectMany(round => round.Matches).ToArray();
            var teams = new HashSet<int>();
            var matches = new List<Match>();
            foreach (var row in rows)
            {
                var home = row.Team1Id!.Value;
                var away = row.Team2Id!.Value;
                teams.Add(home);
                teams.Add(away);
                names[home] = row.Team1Name;
                names[away] = row.Team2Name;
                matches.Add(new(row.Id, MatchStage.Group, row.MatchNumber, home, away, grouping.Key));
                if (row.Status == "COMPLETED")
                {
                    scores.Add(row.Id, new(row.Team1Score ?? (row.WinnerTeamId == home ? 1 : 0),
                        row.Team2Score ?? (row.WinnerTeamId == away ? 1 : 0),
                        HomeCards: row.CompetitiveScore?.HomeCards, AwayCards: row.CompetitiveScore?.AwayCards,
                        HomeSportsmanshipPenalty: sportsmanship.GetValueOrDefault(row.Id)?.Team1Penalty ?? 0,
                        AwaySportsmanshipPenalty: sportsmanship.GetValueOrDefault(row.Id)?.Team2Penalty ?? 0));
                }
            }
            groups.Add(new(
                grouping.Key,
                teams
                .Select(team => new Team(
                team,
                team,
                lots.GetValueOrDefault(team)))
                .ToArray(),
                matches));
        }
        return (new(groups, [], format), scores, names);
    }

    public async Task<IReadOnlyList<TournamentStandingDto>> GetRoundRobinStandingsAsync(int tournamentId)
    {
        var (plan, scores, names) = await ReadGroupsAsync(tournamentId);
        return plan.Groups
            .SelectMany(group => StandingsCalculator.Rank(group, scores, plan.Options.TieBreaker)
            .Select((
                row,
                index) => new TournamentStandingDto(row.Team.Id, names[row.Team.Id], row.Played, row.Wins,
                row.Draws, row.Losses, row.GoalDifference, row.Points, index + 1, row.GoalsFor, row.GoalsAgainst,
                row.FairPlay, group.Name, row.Team.DrawLot)))
            .ToArray();
    }

    internal async Task AdvanceGroupsAsync(int id)
    {
        await using var existing = CreateCommand("""
            SELECT COUNT(*) FROM tournament_rounds WHERE tournament_id=@id AND group_name IS NULL
            """, ("@id", id));
        if (Convert.ToInt32(await existing.ExecuteScalarAsync()) != 0)
        {
            return;
        }
        var (plan, scores, _) = await ReadGroupsAsync(id);
        if (plan.Groups.Count == 0 || plan.Groups.Sum(group => group.Matches.Count) != scores.Count)
        {
            return;
        }
        await InsertBracketAsync(id, plan.Groups.Count, TournamentEngine.Advance(plan, scores));
    }

    private async Task InsertBracketAsync(
        int tournamentId,
        int previousRounds,
        IReadOnlyList<BracketNode> nodes)
    {
        var ids = new Dictionary<int, int>();
        foreach (var stage in nodes.GroupBy(node => node.Round).OrderByDescending(group => group.Key))
        {
            var remaining = nodes.Max(node => node.Round) - stage.Key;
            var name = remaining switch
            {
                0 => "Chung kết",
                1 => "Bán kết",
                2 => "Tứ kết",
                _ => "Vòng 16"
            };
            var round = await InsertRoundAsync(tournamentId, previousRounds + stage.Key, name);
            var number = 0;
            foreach (var node in stage)
            {
                var winner = Destination(node.Id, false);
                var loser = Destination(node.Id, true);
                ids[node.Id] = await InsertMatchAsync(tournamentId, round, ++number,
                    (node.Home as BracketSlot.Entrant)?.TeamId, (node.Away as BracketSlot.Entrant)?.TeamId,
                    winner.Id, winner.Slot, loser.Id, loser.Slot, node.IsThirdPlace);
            }
        }

        (int? Id, string? Slot) Destination(int source, bool loser)
        {
            foreach (var target in nodes)
            {
                if (Matches(target.Home))
                {
                    return (ids[target.Id], "TEAM1");
                }
                if (Matches(target.Away))
                {
                    return (ids[target.Id], "TEAM2");
                }
            }
            return (null, null);

            bool Matches(BracketSlot slot) => loser ? slot is BracketSlot.Loser loss && loss.MatchId == source
                : slot is BracketSlot.Winner win && win.MatchId == source;
        }
    }

    private async Task<int> InsertRoundAsync(int tournament, int number, string name, string? group = null)
    {
        await using var command = CreateCommand("""
            INSERT INTO tournament_rounds (tournament_id,round_number,name,status,created_at,group_name)
            VALUES (@tournament,@number,@name,'PENDING',UTC_TIMESTAMP(),@group)
            """, ("@tournament", tournament), ("@number", number), ("@name", name), ("@group", group));
        await command.ExecuteNonQueryAsync();
        return await LastGeneratedIdAsync();
    }

    private async Task<int> InsertMatchAsync(
        int tournament,
        int round,
        int number,
        int? home,
        int? away,
        int? next = null,
        string? slot = null,
        int? loserNext = null,
        string? loserSlot = null,
        bool thirdPlace = false)
    {
        await using var command = CreateCommand(
            """
            INSERT INTO matches (tournament_id,round_id,match_number,tournament_team1_id,tournament_team2_id,
                next_match_id,next_match_slot,loser_next_match_id,loser_next_match_slot,is_third_place,status,created_at)
            VALUES (@tournament,@round,@number,@home,@away,@next,@slot,@loserNext,@loserSlot,@third,'SCHEDULED',UTC_TIMESTAMP())
            """,
            ("@tournament", tournament),
            ("@round", round),
            ("@number", number),
            ("@home", home),
            ("@away", away),
            ("@next", next),
            ("@slot", slot),
            ("@loserNext", loserNext),
            ("@loserSlot", loserSlot),
            ("@third", thirdPlace));
        await command.ExecuteNonQueryAsync();
        return await LastGeneratedIdAsync();
    }

    private async Task<int> LastGeneratedIdAsync()
    {
        await using var command = CreateCommand("SELECT LAST_INSERT_ID()");
        return Convert.ToInt32(await command.ExecuteScalarAsync());
    }

    public async Task<(int StatusCode, string? ErrorMessage)> ScheduleMatchAsync(
        int matchId,
        int courtId,
        DateTime startAt,
        DateTime endAt,
        int userId = 0)
    {
        // Unspecified values are Vietnam wall-clock time, as used by booking and match rows.
        startAt = ToCourtLocalTime(startAt);
        endAt = ToCourtLocalTime(endAt);
        if (startAt >= endAt)
        {
            return (400, "Thời gian bắt đầu trận đấu phải trước thời gian kết thúc.");
        }
        if (startAt.Date != endAt.Date)
        {
            return (400, "Lịch thi đấu phải bắt đầu và kết thúc trong cùng một ngày.");
        }
        if (!await context.Users.AnyAsync(u => u.Id == userId && u.Status == Enums.UserStatus.Active
            &&
            u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(p => p.Permission.Name == Helpers.Permissions.ManageMatches))))
        {
            return (403, null);
        }
        var repository = new Repositories.MatchIntegrationRepository(context);
        var match = await repository.FindAsync(matchId, false);
        if (match is null)
        {
            return (404, "Không tìm thấy trận đấu.");
        }
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        var courtSportId = await context.Courts.Where(court => court.Id == courtId)
            .Select(court => (int?)court.SportId).SingleOrDefaultAsync();
        if (courtSportId is null)
        {
            return (404, "Không tìm thấy sân thi đấu.");
        }
        foreach (var sportId in new[] { match.SportId, courtSportId.Value }.Distinct().Order())
        {
            var sport = await RankSeasonWriteLock.FindAsync(context, sportId);
            if (sport?.Status != "ACTIVE")
            {
                return (409, "Môn thể thao đang ngừng hoạt động.");
            }
        }
        if (!await ContractVenueScope.CanOperateMatch(context, userId, matchId, DateTime.UtcNow))
        {
            return (403, null);
        }
        var courts = await context.Courts
            .FromSqlInterpolated($"SELECT * FROM courts WHERE id={courtId} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync();
        var court = courts.SingleOrDefault();
        if (court is null)
        {
            return (404, "Không tìm thấy sân thi đấu.");
        }
        if (!await ContractVenueScope.CanOperateVenue(context, userId, court.VenueId, DateTime.UtcNow))
        {
            return (403, null);
        }
        if (court.SportId != courtSportId)
        {
            return (409, "Môn của sân vừa thay đổi. Vui lòng thử lại.");
        }
        if (court.Status != "AVAILABLE")
        {
            return (409, "Sân thi đấu không ở trạng thái sẵn sàng.");
        }
        await using var tournamentSettings = CreateCommand(
            "SELECT venue_id, match_duration_minutes FROM tournaments WHERE id=@id FOR UPDATE",
            ("@id", match.TournamentId));
        int minutes;
        await using (var settings = await tournamentSettings.ExecuteReaderAsync())
        {
            if (!await settings.ReadAsync() || settings.IsDBNull(0))
            {
                return (409, "Giải đấu chưa chọn cơ sở thi đấu.");
            }
            if (settings.GetInt32(0) != court.VenueId)
            {
                return (400, "Sân thi đấu phải thuộc cơ sở đã chọn của giải đấu.");
            }
            minutes = settings.IsDBNull(1) ? 0 : settings.GetInt32(1);
        }
        if (minutes is < 1 or > 1440)
        {
            return (409, "Giải đấu chưa có thời lượng trận hợp lệ.");
        }
        if (endAt - startAt != TimeSpan.FromMinutes(minutes))
        {
            return (400, $"Thời lượng trận đấu phải đúng {minutes} phút theo cấu hình giải.");
        }
        var day = startAt.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)startAt.DayOfWeek;
        var schedule = await context.CourtSchedules.AsNoTracking()
            .FirstOrDefaultAsync(s => s.CourtId == courtId && s.DayOfWeek == day && s.IsActive);
        if (schedule is null)
        {
            return (409, "Sân không có lịch mở cửa đang hoạt động vào ngày thi đấu.");
        }
        if (startAt.TimeOfDay < schedule.OpenTime || endAt.TimeOfDay > schedule.CloseTime)
        {
            return (409, "Khung giờ thi đấu nằm ngoài giờ mở cửa của sân.");
        }
        // Share pending hold, legacy/ranked match and live-session occupancy with booking.
        var reader = usage ?? new CourtUsageReader(context,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<CourtUsageReader>.Instance);
        var occupancy = await reader.ReadAsync(courtId, startAt, endAt);
        if (!occupancy.IsKnown)
        {
            return (503, "OccupancyUnknown");
        }
        if (occupancy.Reservations.Any(window => window.MatchId != matchId
            && window.Start < endAt
            && window.End > startAt))
        {
            return (409, "Sân đã có lượt đặt, trận đấu hoặc phiên sử dụng trong khung giờ này.");
        }
        // 5. Update match schedule
        await using var updateCmd = CreateCommand("""
            UPDATE matches
            SET court_id = @courtId,
                scheduled_start_at = @startAt,
                scheduled_end_at = @endAt,
                status = 'SCHEDULED',
                updated_at = UTC_TIMESTAMP()
            WHERE id = @matchId AND status='SCHEDULED' AND actual_start_at IS NULL AND rank_season_id IS NULL
            """, ("@courtId", courtId), ("@startAt", startAt), ("@endAt", endAt), ("@matchId", matchId));

        var affected = await updateCmd.ExecuteNonQueryAsync();
        if (affected == 0)
        {
            return (409, "Trận đấu không còn đủ điều kiện để xếp lịch.");
        }
        await transaction.CommitAsync();
        return (200, null);
    }

    private static DateTime ToCourtLocalTime(DateTime time) => time.Kind == DateTimeKind.Unspecified
        ? time
        : DateTime.SpecifyKind(time.ToUniversalTime().AddHours(7), DateTimeKind.Unspecified);

    private RankedMatchService MatchService =>
        matchService ?? new RankedMatchService(
        context,
        new SportHub.API.Repositories.MatchIntegrationRepository(context),
        new TeamEloPolicyV1(new EloRatingService()),
        TimeProvider.System);

    public Task<object> ReadStartRosterAsync(
        int id,
        int actor,
        CancellationToken token = default) =>
        MatchService.ReadStartRosterAsync(
        id,
        actor,
        token);

    public Task<SportHub.API.DTOs.Rank.MatchIntegrationResult> StartMatchAsync(
        int matchId,
        IReadOnlyCollection<int> users,
        int actor,
        CancellationToken token = default) => MatchService.StartAsync(matchId, users, actor, token);

    public Task<SportHub.API.DTOs.Rank.MatchIntegrationResult> ConfirmSportsmanshipAsync(
        int matchId,
        int team1Penalty,
        int team2Penalty,
        int actor,
        CancellationToken token = default) =>
        MatchService.ConfirmSportsmanshipAsync(matchId, team1Penalty, team2Penalty, actor, token);

    public async Task<(bool Success, string? ErrorMessage)> RecordResultAsync(
        int matchId,
        int team1Score,
        int team2Score,
        int? explicitWinnerId,
        int userId)
    {
        var result = await MatchService.RecordResultAsync(matchId, team1Score, team2Score, explicitWinnerId, userId);
        return (result.Success, result.Success ? null : result.Code);
    }

    public async Task<(bool Success, string? ErrorMessage)> RecordResultAsync(
        int id,
        SportHub.API.DTOs.Rank.MatchResultCommand command,
        int actor,
        CancellationToken token = default)
    {
        var result = await MatchService.RecordResultAsync(id, command, actor, token);
        return (result.Success, result.Success ? null : result.Code);
    }
}
