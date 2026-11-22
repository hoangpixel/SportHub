using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;
using SportHub.API.DTOs;

namespace SportHub.API.Services;

public class TournamentBracketStore(AppDbContext context, RankedMatchService? matchService = null)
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
        await using var cmd = CreateCommand("""
            SELECT t.id, t.name, t.description, t.sport_id, s.Name AS sport_name, t.venue_id, v.name AS venue_name,
                   t.start_date, t.end_date, t.status, t.bracket_type, COALESCE(t.match_duration_minutes, 90),
                   COALESCE(t.entry_fee, 0), COALESCE(t.max_teams, 8),
                   (SELECT COUNT(1) FROM tournament_teams tt WHERE tt.tournament_id = t.id) AS reg_teams,
                   (SELECT COUNT(1) FROM matches m WHERE m.tournament_id = t.id) AS match_count
            FROM tournaments t
            LEFT JOIN sports s ON t.sport_id = s.Id
            LEFT JOIN venues v ON t.venue_id = v.id
            ORDER BY t.id DESC
            """);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new TournamentDto
            {
                Id = reader.GetInt32(0),
                Name = reader.GetString(1),
                Description = reader.IsDBNull(2) ? null : reader.GetString(2),
                SportId = reader.GetInt32(3),
                SportName = reader.IsDBNull(4) ? "Thể thao" : reader.GetString(4),
                VenueId = reader.IsDBNull(5) ? null : reader.GetInt32(5),
                VenueName = reader.IsDBNull(6) ? null : reader.GetString(6),
                StartDate = reader.GetDateTime(7),
                EndDate = reader.GetDateTime(8),
                Status = reader.IsDBNull(9) ? "UPCOMING" : reader.GetString(9),
                BracketType = reader.IsDBNull(10) ? "SINGLE_ELIMINATION" : reader.GetString(10),
                MatchDurationMinutes = reader.GetInt32(11),
                EntryFee = reader.GetDecimal(12),
                MaxTeams = reader.GetInt32(13),
                RegisteredTeamsCount = reader.GetInt32(14),
                MatchesCount = reader.GetInt32(15)
            });
        }
        return list;
    }

    public async Task<TournamentDto?> GetTournamentByIdAsync(int id)
    {
        await context.Database.OpenConnectionAsync();
        await using var cmd = CreateCommand("""
            SELECT t.id, t.name, t.description, t.sport_id, s.Name AS sport_name, t.venue_id, v.name AS venue_name,
                   t.start_date, t.end_date, t.status, t.bracket_type, COALESCE(t.match_duration_minutes, 90),
                   COALESCE(t.entry_fee, 0), COALESCE(t.max_teams, 8),
                   (SELECT COUNT(1) FROM tournament_teams tt WHERE tt.tournament_id = t.id) AS reg_teams,
                   (SELECT COUNT(1) FROM matches m WHERE m.tournament_id = t.id) AS match_count
            FROM tournaments t
            LEFT JOIN sports s ON t.sport_id = s.Id
            LEFT JOIN venues v ON t.venue_id = v.id
            WHERE t.id = @id
            """, ("@id", id));

        await using var reader = await cmd.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;

        return new TournamentDto
        {
            Id = reader.GetInt32(0),
            Name = reader.GetString(1),
            Description = reader.IsDBNull(2) ? null : reader.GetString(2),
            SportId = reader.GetInt32(3),
            SportName = reader.IsDBNull(4) ? "Thể thao" : reader.GetString(4),
            VenueId = reader.IsDBNull(5) ? null : reader.GetInt32(5),
            VenueName = reader.IsDBNull(6) ? null : reader.GetString(6),
            StartDate = reader.GetDateTime(7),
            EndDate = reader.GetDateTime(8),
            Status = reader.IsDBNull(9) ? "UPCOMING" : reader.GetString(9),
            BracketType = reader.IsDBNull(10) ? "SINGLE_ELIMINATION" : reader.GetString(10),
            MatchDurationMinutes = reader.GetInt32(11),
            EntryFee = reader.GetDecimal(12),
            MaxTeams = reader.GetInt32(13),
            RegisteredTeamsCount = reader.GetInt32(14),
            MatchesCount = reader.GetInt32(15)
        };
    }

    public async Task<IReadOnlyList<TournamentRoundDto>> GetBracketAsync(int tournamentId)
    {
        await context.Database.OpenConnectionAsync();
        var rounds = new List<TournamentRoundDto>();
        await using var roundCmd = CreateCommand("""
            SELECT id, tournament_id, round_number, name, status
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
                       m.rating_policy,m.forfeiting_team_id,m.result_reason,m.tiebreak_type,m.tiebreak_winner_id,m.tiebreak_recorded_by,m.tiebreak_recorded_at,m.result_sequence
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
                    Team2Id = mReader.IsDBNull(8) ? null : mReader.GetInt32(8),
                    Team2Name = mReader.IsDBNull(9) ? null : mReader.GetString(9),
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
        if (value is null || value == DBNull.Value) return false;
        await using var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, Convert.ToInt32(value));
            await using var lifecycle = CreateCommand("SELECT status FROM tournaments WHERE id=@id AND bracket_type='SINGLE_ELIMINATION' AND max_teams=8 FOR UPDATE", ("@id", tournamentId));
            if (Convert.ToString(await lifecycle.ExecuteScalarAsync()) != "REGISTRATION_CLOSED") return false;
            if (!await context.Users.AnyAsync(u => u.Id == userId && u.Status == Enums.UserStatus.Active &&
                u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(p => p.Permission.Name == Helpers.Permissions.ManageTournaments)))) return false;
            await using var existing = CreateCommand("SELECT COUNT(*) FROM matches WHERE tournament_id=@id", ("@id", tournamentId));
            if (Convert.ToInt32(await existing.ExecuteScalarAsync()) != 0) return false;
            await using var teams = CreateCommand("SELECT COUNT(*) FROM tournament_teams WHERE tournament_id=@id AND registration_status='APPROVED'", ("@id", tournamentId));
            if (Convert.ToInt32(await teams.ExecuteScalarAsync()) != 8) return false;
            var success = await GenerateSingleEliminationBracketCoreAsync(tournamentId, userId);
            if (success) await transaction.CommitAsync();
            return success;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    internal static (int Team1Seed, int Team2Seed, int SemiFinalMatch, string SemiFinalSlot)[] SingleEliminationSeedPairs() =>
        [
            (1, 8, 1, "TEAM1"),
            (4, 5, 1, "TEAM2"),
            (2, 7, 2, "TEAM1"),
            (3, 6, 2, "TEAM2")
        ];

    private async Task<bool> GenerateSingleEliminationBracketCoreAsync(int tournamentId, int userId)
    {
        await using var checkExist = CreateCommand("SELECT id FROM tournaments WHERE id = @id", ("@id", tournamentId));
        if (await checkExist.ExecuteScalarAsync() == null) return false;

        // 1. Create 3 Rounds
        await using var r1Cmd = CreateCommand("""
            INSERT INTO tournament_rounds (tournament_id, round_number, name, status, created_at)
            VALUES (@id, 1, 'Tứ kết', 'IN_PROGRESS', UTC_TIMESTAMP())
            """, ("@id", tournamentId));
        await r1Cmd.ExecuteNonQueryAsync();
        await using var r1IdCmd = CreateCommand("SELECT LAST_INSERT_ID()");
        var r1Id = Convert.ToInt32(await r1IdCmd.ExecuteScalarAsync());

        await using var r2Cmd = CreateCommand("""
            INSERT INTO tournament_rounds (tournament_id, round_number, name, status, created_at)
            VALUES (@id, 2, 'Bán kết', 'PENDING', UTC_TIMESTAMP())
            """, ("@id", tournamentId));
        await r2Cmd.ExecuteNonQueryAsync();
        await using var r2IdCmd = CreateCommand("SELECT LAST_INSERT_ID()");
        var r2Id = Convert.ToInt32(await r2IdCmd.ExecuteScalarAsync());

        await using var r3Cmd = CreateCommand("""
            INSERT INTO tournament_rounds (tournament_id, round_number, name, status, created_at)
            VALUES (@id, 3, 'Chung kết', 'PENDING', UTC_TIMESTAMP())
            """, ("@id", tournamentId));
        await r3Cmd.ExecuteNonQueryAsync();
        await using var r3IdCmd = CreateCommand("SELECT LAST_INSERT_ID()");
        var r3Id = Convert.ToInt32(await r3IdCmd.ExecuteScalarAsync());

        // 2. Insert Final Match (Match 7, Round 3)
        await using var finalMatchCmd = CreateCommand("""
            INSERT INTO matches (tournament_id, round_id, match_number, status, created_at)
            VALUES (@tId, @roundId, 1, 'SCHEDULED', UTC_TIMESTAMP())
            """, ("@tId", tournamentId), ("@roundId", r3Id));
        await finalMatchCmd.ExecuteNonQueryAsync();
        await using var finalIdCmd = CreateCommand("SELECT LAST_INSERT_ID()");
        var finalMatchId = Convert.ToInt32(await finalIdCmd.ExecuteScalarAsync());

        // 3. Insert Semi-Final Matches (Matches 5, 6, Round 2)
        await using var sf1Cmd = CreateCommand("""
            INSERT INTO matches (tournament_id, round_id, match_number, next_match_id, next_match_slot, status, created_at)
            VALUES (@tId, @roundId, 1, @nextId, 'TEAM1', 'SCHEDULED', UTC_TIMESTAMP())
            """, ("@tId", tournamentId), ("@roundId", r2Id), ("@nextId", finalMatchId));
        await sf1Cmd.ExecuteNonQueryAsync();
        await using var sf1IdCmd = CreateCommand("SELECT LAST_INSERT_ID()");
        var sf1MatchId = Convert.ToInt32(await sf1IdCmd.ExecuteScalarAsync());

        await using var sf2Cmd = CreateCommand("""
            INSERT INTO matches (tournament_id, round_id, match_number, next_match_id, next_match_slot, status, created_at)
            VALUES (@tId, @roundId, 2, @nextId, 'TEAM2', 'SCHEDULED', UTC_TIMESTAMP())
            """, ("@tId", tournamentId), ("@roundId", r2Id), ("@nextId", finalMatchId));
        await sf2Cmd.ExecuteNonQueryAsync();
        await using var sf2IdCmd = CreateCommand("SELECT LAST_INSERT_ID()");
        var sf2MatchId = Convert.ToInt32(await sf2IdCmd.ExecuteScalarAsync());

        // 4. Fetch registered teams
        var teams = new List<int>();
        await using var teamsCmd = CreateCommand("""
            SELECT id FROM tournament_teams
            WHERE tournament_id = @id AND registration_status='APPROVED'
            ORDER BY seed_number ASC, id ASC
            LIMIT 8
            """, ("@id", tournamentId));
        await using (var reader = await teamsCmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                teams.Add(reader.GetInt32(0));
            }
        }

        int? GetTeam(int seedIndex) => teams.Count > seedIndex ? teams[seedIndex] : null;

        // 5. Insert Quarter-Final Matches (Matches 1..4, Round 1)
        var semiFinalMatches = new[] { sf1MatchId, sf2MatchId };
        var matchNumber = 1;
        foreach (var (team1Seed, team2Seed, semiFinalMatch, semiFinalSlot) in SingleEliminationSeedPairs())
        {
            await InsertQfMatch(
                tournamentId,
                r1Id,
                matchNumber++,
                semiFinalMatches[semiFinalMatch - 1],
                semiFinalSlot,
                GetTeam(team1Seed - 1),
                GetTeam(team2Seed - 1));
        }

        return true;
    }

    private async Task InsertQfMatch(int tournamentId, int roundId, int matchNum, int nextMatchId, string nextSlot, int? team1, int? team2)
    {
        await using var cmd = CreateCommand("""
            INSERT INTO matches (tournament_id, round_id, match_number, tournament_team1_id, tournament_team2_id, next_match_id, next_match_slot, status, created_at)
            VALUES (@tId, @roundId, @num, @team1, @team2, @nextId, @slot, 'SCHEDULED', UTC_TIMESTAMP())
            """, ("@tId", tournamentId), ("@roundId", roundId), ("@num", matchNum),
                 ("@team1", (object?)team1 ?? DBNull.Value), ("@team2", (object?)team2 ?? DBNull.Value),
                 ("@nextId", nextMatchId), ("@slot", nextSlot));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<(bool Success, string? ErrorMessage)> ScheduleMatchAsync(int matchId, int courtId, DateTime startAt, DateTime endAt, int userId = 0)
    {
        var match = await new Repositories.MatchIntegrationRepository(context).FindAsync(matchId, false);
        if (match is null) return (false, "MatchNotFound");
        if (match.Status != "SCHEDULED" || match.StartedAt is not null)
            return (false, "Chỉ có thể xếp hoặc đổi lịch trận đang ở trạng thái SCHEDULED.");

        await using var lockHandle = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, match.SportId);
            if (!await context.Users.AnyAsync(u => u.Id == userId && u.Status == Enums.UserStatus.Active &&
                u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(p => p.Permission.Name == Helpers.Permissions.ManageMatches))))
                return (false, "Forbidden");

            await context.Courts.FromSqlInterpolated($"SELECT * FROM courts WHERE id={courtId} FOR UPDATE").AsNoTracking().ToListAsync();
            var court = await context.Courts.Include(c => c.CourtSchedules).FirstOrDefaultAsync(c => c.Id == courtId);
            if (court == null || court.Status != "AVAILABLE")
                return (false, "Sân thi đấu không tồn tại hoặc không ở trạng thái sẵn sàng.");
            if (court.SportId != match.SportId)
                return (false, "Sân không thuộc môn thể thao của giải đấu.");

            await using var tournamentCommand = CreateCommand("""
                SELECT t.start_date,t.end_date,COALESCE(t.match_duration_minutes,s.DefaultMatchDurationMinutes),COALESCE(t.break_duration_minutes,5)
                FROM matches m JOIN tournaments t ON t.id=m.tournament_id
                JOIN sports s ON s.Id=t.sport_id
                WHERE m.id=@matchId
                """, ("@matchId", matchId));
            await using var tournamentReader = await tournamentCommand.ExecuteReaderAsync();
            if (!await tournamentReader.ReadAsync())
                return (false, "MatchNotFound");
            var tournamentStart = tournamentReader.GetDateTime(0).Date;
            var tournamentEnd = tournamentReader.GetDateTime(1).Date;
            var durationMinutes = tournamentReader.GetInt32(2);
            var breakMinutes = tournamentReader.GetInt32(3);
            await tournamentReader.CloseAsync();

            if (durationMinutes <= 0)
                return (false, "Thời lượng trận đấu chưa hợp lệ.");
            var scheduledEnd = CalculateScheduledEnd(startAt, durationMinutes);
            if (endAt != DateTime.MinValue && endAt != scheduledEnd)
                return (false, $"Thời gian kết thúc phải là {scheduledEnd:HH:mm} theo thời lượng trận của giải.");
            if (startAt.Date < tournamentStart || startAt.Date > tournamentEnd)
                return (false, "Thời gian thi đấu phải nằm trong khoảng ngày diễn ra giải.");

            var dow = ((int)startAt.DayOfWeek == 0) ? 7 : (int)startAt.DayOfWeek;
            var schedule = court.CourtSchedules.FirstOrDefault(s => s.DayOfWeek == dow && s.IsActive);
            if (schedule is null)
                return (false, "Sân chưa có lịch hoạt động cho ngày thi đấu.");
            var matchStart = startAt.TimeOfDay;
            var matchEnd = scheduledEnd.TimeOfDay;
            if (matchStart < schedule.OpenTime || matchEnd > schedule.CloseTime)
                return (false, $"Khung giờ thi đấu ngoài giờ mở cửa của sân ({schedule.OpenTime:hh\\:mm} - {schedule.CloseTime:hh\\:mm}).");

            await using var checkBooking = CreateCommand("""
                SELECT COUNT(1) FROM booking_details bd
                JOIN bookings b ON bd.booking_id=b.id
                JOIN time_slots ts ON bd.time_slot_id=ts.id
                WHERE bd.court_id=@courtId
                  AND b.status NOT IN ('CANCELLED','CANCELED','EXPIRED','REJECTED')
                  AND TIMESTAMP(bd.booking_date,ts.start_time)<@endAt
                  AND TIMESTAMP(bd.booking_date,ts.end_time)>@startAt
                """, ("@courtId", courtId), ("@startAt", startAt), ("@endAt", scheduledEnd));
            if (Convert.ToInt32(await checkBooking.ExecuteScalarAsync()) > 0)
                return (false, "Sân đã có khách đặt lịch trong khung giờ này. Vui lòng chọn sân hoặc khung giờ khác.");

            await using var checkMatch = CreateCommand("""
                SELECT scheduled_start_at,scheduled_end_at FROM matches
                WHERE court_id=@courtId AND id!=@matchId
                  AND status IN ('SCHEDULED','IN_PROGRESS')
                  AND scheduled_start_at IS NOT NULL AND scheduled_end_at IS NOT NULL
                """, ("@courtId", courtId), ("@matchId", matchId));
            await using var matchReader = await checkMatch.ExecuteReaderAsync();
            while (await matchReader.ReadAsync())
            {
                var existingStart = matchReader.GetDateTime(0);
                var existingEnd = matchReader.GetDateTime(1);
                if (CourtUsageReader.Overlaps(startAt, scheduledEnd, existingStart, existingEnd))
                    return (false, "Sân đã có trận đấu khác được xếp lịch trong khung giờ này.");
                if (existingEnd <= startAt && startAt < existingEnd.AddMinutes(breakMinutes))
                    return (false, $"Trận kế tiếp phải bắt đầu sau thời gian nghỉ {breakMinutes} phút.");
            }
            await matchReader.CloseAsync();

            await using var updateCmd = CreateCommand("""
                UPDATE matches SET court_id=@courtId,scheduled_start_at=@startAt,scheduled_end_at=@endAt,status='SCHEDULED',updated_at=UTC_TIMESTAMP()
                WHERE id=@matchId AND status='SCHEDULED' AND actual_start_at IS NULL
                """, ("@courtId", courtId), ("@startAt", startAt), ("@endAt", scheduledEnd), ("@matchId", matchId));
            if (await updateCmd.ExecuteNonQueryAsync() != 1)
                return (false, "Không tìm thấy hoặc không thể cập nhật trận đấu.");

            await lockHandle.CommitAsync();
            return (true, null);
        }
        catch
        {
            await lockHandle.RollbackAsync();
            throw;
        }
    }

    internal static DateTime CalculateScheduledEnd(DateTime startAt, int durationMinutes) =>
        durationMinutes > 0 ? startAt.AddMinutes(durationMinutes) : throw new ArgumentOutOfRangeException(nameof(durationMinutes));

    private RankedMatchService MatchService => matchService ?? new RankedMatchService(context,
        new SportHub.API.Repositories.MatchIntegrationRepository(context), new TeamEloPolicyV1(new EloRatingService()), TimeProvider.System);

    public Task<object> ReadStartRosterAsync(int id,int actor,CancellationToken token=default)=>MatchService.ReadStartRosterAsync(id,actor,token);

    public Task<SportHub.API.DTOs.Rank.MatchIntegrationResult> StartMatchAsync(int matchId, IReadOnlyCollection<int> users, int actor,
        CancellationToken token = default) => MatchService.StartAsync(matchId, users, actor, token);

    public async Task<(bool Success, string? ErrorMessage)> RecordResultAsync(int matchId, int team1Score, int team2Score, int? explicitWinnerId, int userId)
    {
        var result = await MatchService.RecordResultAsync(matchId, team1Score, team2Score, explicitWinnerId, userId);
        return (result.Success, result.Success ? null : result.Code);
    }

    public async Task<(bool Success, string? ErrorMessage)> RecordResultAsync(int id, SportHub.API.DTOs.Rank.MatchResultCommand command, int actor, CancellationToken token = default)
    {
        var result = await MatchService.RecordResultAsync(id, command, actor, token);
        return (result.Success, result.Success ? null : result.Code);
    }
}
