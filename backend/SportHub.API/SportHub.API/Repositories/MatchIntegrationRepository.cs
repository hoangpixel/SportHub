using System.Data.Common;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;

namespace SportHub.API.Repositories;

public sealed record MatchRecord(int Id, int TournamentId, int SportId, bool Ranked, string TournamentStatus,
    int? Team1, int? Team2, string Status, int? SeasonId, int? StartVersion, int? RosterCount,
    DateTime? StartedAt, int? StartedBy, int Score1, int Score2, int? Winner, DateTime? ProcessedAt,
    string? PolicyId, int? NextMatch, string? NextSlot, DateTime? RecordedAt, DateTime? EndedAt, int? RecordedBy);
public sealed record MatchRosterPlayer(int UserId, int TournamentTeamId, int SnapshotRating, string SnapshotTier);
public sealed record MatchHistory(int Id, int UserId, int TeamId, string Result, int? Before, int Delta,
    int? After, string? BeforeTier, string? AfterTier);

public class MatchIntegrationRepository(AppDbContext context)
{
    public DbCommand Command(string sql, params (string Name, object? Value)[] parameters)
    {
        var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }
        return command;
    }

    public async Task<MatchRecord?> FindAsync(int id, bool locked, CancellationToken token = default)
    {
        if (context.Database.GetDbConnection().State != ConnectionState.Open) await context.Database.OpenConnectionAsync(token);
        await using var command = Command("""
            SELECT m.id,m.tournament_id,t.sport_id,t.is_ranked,t.status,m.tournament_team1_id,m.tournament_team2_id,
                m.status,m.rank_season_id,m.rank_season_version,m.start_roster_count,m.actual_start_at,m.started_by,
                COALESCE(m.team1_score,0),COALESCE(m.team2_score,0),m.winner_tournament_team_id,m.rating_processed_at,
                m.rating_policy,m.next_match_id,m.next_match_slot,m.result_recorded_at,m.actual_end_at,m.result_recorded_by
            FROM matches m JOIN tournaments t ON t.id=m.tournament_id WHERE m.id=@id
            """ + (locked ? " FOR UPDATE" : ""), ("@id", id));
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return null;
        int? Int(int index) => reader.IsDBNull(index) ? null : reader.GetInt32(index);
        DateTime? Date(int index) => reader.IsDBNull(index) ? null : DateTime.SpecifyKind(reader.GetDateTime(index), DateTimeKind.Utc);
        string? String(int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
        return new(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetBoolean(3), String(4) ?? "",
            Int(5), Int(6), reader.GetString(7), Int(8), Int(9), Int(10), Date(11), Int(12), reader.GetInt32(13), reader.GetInt32(14),
            Int(15), Date(16), String(17), Int(18), String(19), Date(20), Date(21), Int(22));
    }

    public async Task<List<MatchRosterPlayer>> RosterAsync(MatchRecord match, CancellationToken token)
    {
        if (context.Database.GetDbConnection().State != ConnectionState.Open) await context.Database.OpenConnectionAsync(token);
        await using var command = Command("""
            SELECT r.user_id,r.tournament_team_id,r.rating_points_snapshot,r.rank_tier_snapshot
            FROM tournament_team_members r JOIN tournament_teams tt ON tt.id=r.tournament_team_id
            JOIN teams team ON team.Id=tt.team_id JOIN Users u ON u.Id=r.user_id
            JOIN tournaments t ON t.id=tt.tournament_id
            WHERE tt.tournament_id=@tournament AND tt.id IN (@team1,@team2)
              AND tt.registration_status='APPROVED' AND team.SportId=@sport AND team.Status='ACTIVE' AND u.Status=0
              AND t.rank_eligibility_rule='ALL_MEMBERS'
              AND (t.min_rating_points IS NULL OR r.rating_points_snapshot>=t.min_rating_points)
              AND (t.max_rating_points IS NULL OR r.rating_points_snapshot<=t.max_rating_points)
            ORDER BY r.user_id
            """, ("@tournament", match.TournamentId), ("@team1", match.Team1), ("@team2", match.Team2), ("@sport", match.SportId));
        var result = new List<MatchRosterPlayer>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) result.Add(new(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetString(3)));
        return result;
    }

    public async Task<List<MatchHistory>> HistoryAsync(int matchId, CancellationToken token = default)
    {
        if (context.Database.GetDbConnection().State != ConnectionState.Open) await context.Database.OpenConnectionAsync(token);
        await using var command = Command("SELECT id,user_id,tournament_team_id,result,rating_before,rating_change,rating_after,rank_tier_before,rank_tier_after FROM match_participants WHERE match_id=@id ORDER BY user_id", ("@id", matchId));
        var history = new List<MatchHistory>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token)) history.Add(new(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetInt32(4), reader.GetInt32(5), reader.IsDBNull(6) ? null : reader.GetInt32(6),
            reader.IsDBNull(7) ? null : reader.GetString(7), reader.IsDBNull(8) ? null : reader.GetString(8)));
        return history;
    }

    public virtual async Task ExecuteAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        if (context.Database.GetDbConnection().State != ConnectionState.Open) await context.Database.OpenConnectionAsync();
        await using var command = Command(sql, parameters);
        if (await command.ExecuteNonQueryAsync() != 1) throw new InvalidOperationException("Match write affected an unexpected row count.");
    }

    public virtual Task CompleteAsync(MatchRecord match, int score1, int score2, int winner, int actor, DateTime now, string? policy) =>
        ExecuteAsync("""
            UPDATE matches SET team1_score=@s1,team2_score=@s2,winner_tournament_team_id=@winner,status='COMPLETED',
                actual_end_at=@now,result_recorded_by=@actor,result_recorded_at=@now,updated_at=@now,
                rating_processed_at=@processed,rating_policy=@policy WHERE id=@id AND status='IN_PROGRESS'
            """, ("@s1", score1), ("@s2", score2), ("@winner", winner), ("@now", now), ("@actor", actor),
            ("@processed", match.Ranked ? now : null), ("@policy", policy), ("@id", match.Id));
}
