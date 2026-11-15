using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;
using SportHub.API.DTOs;

namespace SportHub.API.Services;

public class TournamentBracketStore(AppDbContext context)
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

    public async Task EnsureDemoDataAsync()
    {
        await context.Database.OpenConnectionAsync();
        try
        {
            await using var checkCmd = CreateCommand("SELECT COUNT(1) FROM tournaments");
            var count = Convert.ToInt32(await checkCmd.ExecuteScalarAsync());
            if (count > 0) return;

            // Find a sport and owner
            var sport = await context.Sports.FirstOrDefaultAsync(s => s.Status == "ACTIVE") 
                        ?? await context.Sports.FirstOrDefaultAsync();
            var owner = await context.Users.FirstOrDefaultAsync() ?? new Entities.User { Id = 1 };
            var venue = await context.Venues.FirstOrDefaultAsync();

            if (sport == null) return;

            var sportId = sport.Id;
            var ownerId = owner.Id;
            var venueId = venue?.Id;

            // Insert demo tournament
            await using var insertTourney = CreateCommand("""
                INSERT INTO tournaments (sport_id, venue_id, created_by, name, description, start_date, end_date, max_teams, entry_fee, bracket_type, status, match_duration_minutes, created_at)
                VALUES (@sportId, @venueId, @ownerId, 'SportHub Champions Cup 2026', 'Giải đấu bóng đá mini tranh cúp vô địch SportHub toàn thành', CURDATE(), DATE_ADD(CURDATE(), INTERVAL 7 DAY), 8, 500000, 'SINGLE_ELIMINATION', 'ONGOING', 90, UTC_TIMESTAMP())
                """, ("@sportId", sportId), ("@venueId", (object?)venueId ?? DBNull.Value), ("@ownerId", ownerId));
            await insertTourney.ExecuteNonQueryAsync();

            await using var idCmd = CreateCommand("SELECT LAST_INSERT_ID()");
            var tournamentId = Convert.ToInt32(await idCmd.ExecuteScalarAsync());

            // Insert 8 demo teams if not exist
            var demoTeamNames = new[]
            {
                "FC Sài Gòn Xanh", "Thủ Đức United", "Bình Thạnh Warriors", "Gò Vấp Rangers",
                "Phú Nhuận Knights", "Tân Bình Stars", "Quận 1 Dragons", "Bách Khoa FC"
            };

            for (int i = 0; i < demoTeamNames.Length; i++)
            {
                var teamName = demoTeamNames[i];
                await using var checkTeam = CreateCommand("SELECT id FROM teams WHERE name = @name", ("@name", teamName));
                var existingId = await checkTeam.ExecuteScalarAsync();
                int teamId;
                if (existingId != null && existingId != DBNull.Value)
                {
                    teamId = Convert.ToInt32(existingId);
                }
                else
                {
                    await using var insertTeam = CreateCommand("""
                        INSERT INTO teams (owner_user_id, sport_id, name, description, status, created_at)
                        VALUES (@ownerId, @sportId, @name, 'Đội thi đấu thể thao', 'ACTIVE', UTC_TIMESTAMP())
                        """, ("@ownerId", ownerId), ("@sportId", sportId), ("@name", teamName));
                    await insertTeam.ExecuteNonQueryAsync();
                    await using var teamIdCmd = CreateCommand("SELECT LAST_INSERT_ID()");
                    teamId = Convert.ToInt32(await teamIdCmd.ExecuteScalarAsync());
                }

                // Register into tournament_teams
                await using var regCmd = CreateCommand("""
                    INSERT INTO tournament_teams (tournament_id, team_id, registration_status, seed_number, registered_at)
                    VALUES (@tId, @teamId, 'APPROVED', @seed, UTC_TIMESTAMP())
                    """, ("@tId", tournamentId), ("@teamId", teamId), ("@seed", i + 1));
                await regCmd.ExecuteNonQueryAsync();
            }

            // Generate initial bracket
            await GenerateSingleEliminationBracketAsync(tournamentId, ownerId);
        }
        catch
        {
            // Best effort demo seed
        }
    }

    public async Task<IReadOnlyList<TournamentDto>> GetTournamentsAsync()
    {
        await EnsureDemoDataAsync();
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
        await EnsureDemoDataAsync();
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
                       COALESCE(m.team1_score, 0), COALESCE(m.team2_score, 0),
                       m.winner_tournament_team_id, tw.name AS winner_name,
                       m.next_match_id, m.next_match_slot, m.status,
                       m.scheduled_start_at, m.scheduled_end_at, m.actual_start_at, m.actual_end_at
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
                    Team1Score = mReader.GetInt32(10),
                    Team2Score = mReader.GetInt32(11),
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
        await using var checkExist = CreateCommand("SELECT id FROM tournaments WHERE id = @id", ("@id", tournamentId));
        if (await checkExist.ExecuteScalarAsync() == null) return false;

        // Clean previous matches and rounds if not yet completed
        await using var cleanCmd = CreateCommand("""
            DELETE FROM matches WHERE tournament_id = @id AND status != 'COMPLETED';
            DELETE FROM tournament_rounds WHERE tournament_id = @id;
            """, ("@id", tournamentId));
        await cleanCmd.ExecuteNonQueryAsync();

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
            WHERE tournament_id = @id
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
        // QF 1: Seed 1 vs Seed 8 -> into SF1 (TEAM1)
        await InsertQfMatch(tournamentId, r1Id, 1, sf1MatchId, "TEAM1", GetTeam(0), GetTeam(7));

        // QF 2: Seed 4 vs Seed 5 -> into SF1 (TEAM2)
        await InsertQfMatch(tournamentId, r1Id, 2, sf1MatchId, "TEAM2", GetTeam(3), GetTeam(4));

        // QF 3: Seed 2 vs Seed 7 -> into SF2 (TEAM1)
        await InsertQfMatch(tournamentId, r1Id, 3, sf2MatchId, "TEAM1", GetTeam(1), GetTeam(6));

        // QF 4: Seed 3 vs Seed 6 -> into SF2 (TEAM2)
        await InsertQfMatch(tournamentId, r1Id, 4, sf2MatchId, "TEAM2", GetTeam(2), GetTeam(5));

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

    public async Task<(bool Success, string? ErrorMessage)> ScheduleMatchAsync(int matchId, int courtId, DateTime startAt, DateTime endAt)
    {
        if (startAt >= endAt)
        {
            return (false, "Thời gian bắt đầu trận đấu phải trước thời gian kết thúc.");
        }

        // Lock court row for concurrency safety
        await using var lockHandle = await CourtWriteLock.BeginAsync(context, courtId);

        // 1. Check if court exists
        var court = await context.Courts.Include(c => c.CourtSchedules).FirstOrDefaultAsync(c => c.Id == courtId);
        if (court == null || court.Status != "AVAILABLE")
        {
            return (false, "Sân thi đấu không tồn tại hoặc không ở trạng thái sẵn sàng.");
        }

        // 2. Check open hours on that day of week (1: Monday .. 7: Sunday)
        var dow = ((int)startAt.DayOfWeek == 0) ? 7 : (int)startAt.DayOfWeek;
        var schedule = court.CourtSchedules.FirstOrDefault(s => s.DayOfWeek == dow && s.IsActive);
        if (schedule != null)
        {
            var matchStart = startAt.TimeOfDay;
            var matchEnd = endAt.TimeOfDay;
            if (matchStart < schedule.OpenTime || matchEnd > schedule.CloseTime)
            {
                return (false, $"Khung giờ thi đấu ngoài giờ mở cửa của sân ({schedule.OpenTime:hh\\:mm} - {schedule.CloseTime:hh\\:mm}).");
            }
        }

        // 3. Check conflict with bookings (excluding cancelled/rejected)
        await using var checkBooking = CreateCommand("""
            SELECT COUNT(1) FROM booking_details bd
            JOIN bookings b ON bd.booking_id = b.id
            JOIN time_slots ts ON bd.time_slot_id = ts.id
            WHERE bd.court_id = @courtId
              AND bd.booking_date = @date
              AND b.status NOT IN ('CANCELLED', 'CANCELED', 'EXPIRED', 'REJECTED')
              AND ts.start_time < @endText
              AND ts.end_time > @startText
            """, ("@courtId", courtId), ("@date", startAt.Date),
                 ("@startText", startAt.ToString("HH:mm:ss")), ("@endText", endAt.ToString("HH:mm:ss")));

        var bookingConflicts = Convert.ToInt32(await checkBooking.ExecuteScalarAsync());
        if (bookingConflicts > 0)
        {
            return (false, "Sân đã có khách đặt lịch trong khung giờ này. Vui lòng chọn sân hoặc khung giờ khác.");
        }

        // 4. Check conflict with other scheduled matches on this court
        await using var checkMatch = CreateCommand("""
            SELECT COUNT(1) FROM matches
            WHERE court_id = @courtId
              AND id != @matchId
              AND status IN ('SCHEDULED', 'IN_PROGRESS')
              AND scheduled_start_at < @endAt
              AND scheduled_end_at > @startAt
            """, ("@courtId", courtId), ("@matchId", matchId),
                 ("@startAt", startAt), ("@endAt", endAt));

        var matchConflicts = Convert.ToInt32(await checkMatch.ExecuteScalarAsync());
        if (matchConflicts > 0)
        {
            return (false, "Sân đã có trận đấu khác được xếp lịch trong khung giờ này.");
        }

        // 5. Update match schedule
        await using var updateCmd = CreateCommand("""
            UPDATE matches
            SET court_id = @courtId,
                scheduled_start_at = @startAt,
                scheduled_end_at = @endAt,
                status = 'SCHEDULED',
                updated_at = UTC_TIMESTAMP()
            WHERE id = @matchId
            """, ("@courtId", courtId), ("@startAt", startAt), ("@endAt", endAt), ("@matchId", matchId));

        var affected = await updateCmd.ExecuteNonQueryAsync();
        if (affected == 0) return (false, "Không tìm thấy trận đấu.");

        if (lockHandle != null) await lockHandle.CommitAsync();
        return (true, null);
    }

    public async Task<(bool Success, string? ErrorMessage)> RecordResultAsync(int matchId, int team1Score, int team2Score, int? explicitWinnerId, int userId)
    {
        // 1. Fetch match info
        await using var getCmd = CreateCommand("""
            SELECT id, tournament_team1_id, tournament_team2_id, next_match_id, next_match_slot
            FROM matches WHERE id = @id
            """, ("@id", matchId));

        int? team1 = null, team2 = null, nextMatchId = null;
        string? nextSlot = null;

        await using (var reader = await getCmd.ExecuteReaderAsync())
        {
            if (!await reader.ReadAsync()) return (false, "Không tìm thấy trận đấu.");
            team1 = reader.IsDBNull(1) ? null : reader.GetInt32(1);
            team2 = reader.IsDBNull(2) ? null : reader.GetInt32(2);
            nextMatchId = reader.IsDBNull(3) ? null : reader.GetInt32(3);
            nextSlot = reader.IsDBNull(4) ? null : reader.GetString(4);
        }

        // Determine winner
        int? winner = explicitWinnerId;
        if (winner == null)
        {
            if (team1Score > team2Score) winner = team1;
            else if (team2Score > team1Score) winner = team2;
        }

        // Update match result
        await using var updateCmd = CreateCommand("""
            UPDATE matches
            SET team1_score = @s1,
                team2_score = @s2,
                winner_tournament_team_id = @winner,
                status = 'COMPLETED',
                actual_end_at = UTC_TIMESTAMP(),
                result_recorded_by = @userId,
                result_recorded_at = UTC_TIMESTAMP(),
                updated_at = UTC_TIMESTAMP()
            WHERE id = @id
            """, ("@s1", team1Score), ("@s2", team2Score),
                 ("@winner", (object?)winner ?? DBNull.Value),
                 ("@userId", userId), ("@id", matchId));
        await updateCmd.ExecuteNonQueryAsync();

        // Advance winner to next match if bracket exists
        if (winner != null && nextMatchId != null && !string.IsNullOrWhiteSpace(nextSlot))
        {
            string targetColumn = (nextSlot == "TEAM1") ? "tournament_team1_id" : "tournament_team2_id";
            await using var advanceCmd = CreateCommand($"""
                UPDATE matches
                SET {targetColumn} = @winner,
                    updated_at = UTC_TIMESTAMP()
                WHERE id = @nextId
                """, ("@winner", winner), ("@nextId", nextMatchId.Value));
            await advanceCmd.ExecuteNonQueryAsync();
        }

        return (true, null);
    }
}
