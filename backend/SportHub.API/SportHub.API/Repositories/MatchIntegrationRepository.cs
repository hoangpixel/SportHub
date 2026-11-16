using System.Data.Common;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.DTOs.Rank;

namespace SportHub.API.Repositories;

public sealed record MatchRecord(int Id, int TournamentId, int SportId, bool Ranked, string TournamentStatus,
    int? Team1, int? Team2, string Status, int? SeasonId, int? StartVersion, int? RosterCount,
    DateTime? StartedAt, int? StartedBy, int? Score1, int? Score2, int? Winner, DateTime? ProcessedAt,
    string? PolicyId, int? NextMatch, string? NextSlot, DateTime? RecordedAt, DateTime? EndedAt, int? RecordedBy,
    string? Kind = null, string? Outcome = null, DateTime? AuditedAt = null, int? ForfeitingTeam = null,
    string? Reason = null, string? TieBreakType = null, int? TieBreakWinner = null, int? TieBreakActor = null,
    DateTime? TieBreakAt = null, string BracketType = "SINGLE_ELIMINATION", long? ResultSequence = null);
public sealed record MatchRosterPlayer(int UserId, int TournamentTeamId, int SnapshotRating, string SnapshotTier, bool Eligible = true);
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
                m.team1_score,m.team2_score,m.winner_tournament_team_id,m.rating_processed_at,
                m.rating_policy,m.next_match_id,m.next_match_slot,m.result_recorded_at,m.actual_end_at,m.result_recorded_by,
                m.result_kind,m.rating_outcome,m.result_audited_at,m.forfeiting_team_id,m.result_reason,
                m.tiebreak_type,m.tiebreak_winner_id,m.tiebreak_recorded_by,m.tiebreak_recorded_at,t.bracket_type,m.result_sequence
            FROM matches m JOIN tournaments t ON t.id=m.tournament_id WHERE m.id=@id
            """ + (locked ? " FOR UPDATE" : ""), ("@id", id));
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) return null;
        int? Int(int index) => reader.IsDBNull(index) ? null : reader.GetInt32(index);
        DateTime? Date(int index) => reader.IsDBNull(index) ? null : DateTime.SpecifyKind(reader.GetDateTime(index), DateTimeKind.Utc);
        string? String(int index) => reader.IsDBNull(index) ? null : reader.GetString(index);
        return new(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2), reader.GetBoolean(3), String(4) ?? "",
            Int(5), Int(6), reader.GetString(7), Int(8), Int(9), Int(10), Date(11), Int(12), Int(13), Int(14),
            Int(15), Date(16), String(17), Int(18), String(19), Date(20), Date(21), Int(22), String(23), String(24),
            Date(25), Int(26), String(27), String(28), Int(29), Int(30), Date(31), String(32) ?? "", reader.IsDBNull(33) ? null : reader.GetInt64(33));
    }

    public async Task<List<MatchRosterPlayer>> RosterAsync(MatchRecord match, CancellationToken token, bool lockEligibility = true)
    {
        if (context.Database.GetDbConnection().State != ConnectionState.Open) await context.Database.OpenConnectionAsync(token);
        if (lockEligibility && match.StartedAt is null && context.Database.CurrentTransaction is not null)
        {
            // Team mutations use this same Team row lock. Shared User locks serialize account status changes.
            foreach (var query in new[] {
                "SELECT team.Id FROM teams team JOIN tournament_teams tt ON tt.team_id=team.Id WHERE tt.tournament_id=@t AND tt.id IN (@a,@b) ORDER BY team.Id FOR UPDATE",
                "SELECT u.Id FROM Users u JOIN tournament_team_members r ON r.user_id=u.Id WHERE r.tournament_id=@t AND r.tournament_team_id IN (@a,@b) ORDER BY u.Id FOR SHARE" })
            {
                await using var guard = Command(query, ("@t", match.TournamentId), ("@a", match.Team1), ("@b", match.Team2));
                await using var locked = await guard.ExecuteReaderAsync(token);
                while (await locked.ReadAsync(token)) { }
            }
        }
        await using var command = Command("""
            SELECT r.user_id,r.tournament_team_id,r.rating_points_snapshot,r.rank_tier_snapshot,
              tt.roster_count,tt.roster_hash,tt.roster_frozen_at,tt.reviewed_by,tt.reviewed_at,
              (team.SportId=@sport AND team.Status='ACTIVE' AND u.Status=0 AND EXISTS(
                SELECT 1 FROM TeamMembers tm WHERE tm.TeamId=tt.team_id AND tm.UserId=r.user_id AND tm.Status='ACTIVE')) eligible
            FROM tournament_team_members r JOIN tournament_teams tt ON tt.id=r.tournament_team_id
            JOIN teams team ON team.Id=tt.team_id JOIN Users u ON u.Id=r.user_id
            JOIN tournaments t ON t.id=tt.tournament_id
            WHERE tt.tournament_id=@tournament AND tt.id IN (@team1,@team2)
              AND r.tournament_id=tt.tournament_id AND tt.registration_status='APPROVED'
              AND t.rank_eligibility_rule='ALL_MEMBERS'
              AND (t.min_rating_points IS NULL OR r.rating_points_snapshot>=t.min_rating_points)
              AND (t.max_rating_points IS NULL OR r.rating_points_snapshot<=t.max_rating_points)
            ORDER BY r.user_id
            """, ("@tournament", match.TournamentId), ("@team1", match.Team1), ("@team2", match.Team2), ("@sport", match.SportId));
        var result = new List<MatchRosterPlayer>();
        var freezes = new Dictionary<int, (int Count, string Hash)>();
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
        {
            var provenanceTime = match.StartedAt ?? (match.Status == "COMPLETED" ? match.RecordedAt : null);
            if (reader.IsDBNull(4) || reader.IsDBNull(5) || reader.IsDBNull(6) || reader.IsDBNull(7) || reader.IsDBNull(8) ||
                reader.GetDateTime(6) != reader.GetDateTime(8) ||
                (provenanceTime is not null && reader.GetDateTime(6) > provenanceTime)) return [];
            var team = reader.GetInt32(1);
            freezes[team] = (reader.GetInt32(4), reader.GetString(5));
            result.Add(new(reader.GetInt32(0), team, reader.GetInt32(2), reader.GetString(3), reader.GetBoolean(9)));
        }
        if (freezes.Count != 2 || result.Select(p => p.UserId).Distinct().Count() != result.Count) return [];
        foreach (var (team, freeze) in freezes)
        {
            var members = result.Where(p => p.TournamentTeamId == team).ToArray();
            if (members.Length != freeze.Count || freeze.Hash != TournamentRosterIntegrity.Hash(members.Select(p => (p.UserId, p.SnapshotRating, p.SnapshotTier)))) return [];
        }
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

    public virtual Task CompleteResultAsync(MatchRecord match, MatchResultCommand result, string kind, string? outcome,
        int winner, int actor, DateTime now, string? policy, long? sequence = null) => ExecuteAsync("""
        UPDATE matches SET team1_score=@s1,team2_score=@s2,winner_tournament_team_id=@winner,status='COMPLETED',
          actual_end_at=@now,result_recorded_by=@actor,result_recorded_at=@now,updated_at=@now,
          rating_processed_at=@processed,rating_policy=@policy,result_kind=@kind,rating_outcome=@outcome,
          result_audited_at=@now,result_sequence=@sequence,forfeiting_team_id=@forfeit,result_reason=@reason,
          tiebreak_type=@tieType,tiebreak_winner_id=@tieWinner,tiebreak_recorded_by=@tieActor,tiebreak_recorded_at=@tieAt
        WHERE id=@id AND status=@previous
        """, ("@s1", result.Team1Score), ("@s2", result.Team2Score), ("@winner", winner), ("@now", now), ("@actor", actor),
        ("@processed", match.Ranked && outcome is not null ? now : null), ("@policy", policy), ("@kind", kind), ("@outcome", outcome), ("@sequence", sequence),
        ("@forfeit", result.ForfeitingTeamId), ("@reason", result.Reason), ("@tieType", result.TieBreakType),
        ("@tieWinner", result.TieBreakWinnerTeamId), ("@tieActor", result.TieBreakWinnerTeamId is null ? null : actor),
        ("@tieAt", result.TieBreakWinnerTeamId is null ? null : now), ("@id", match.Id), ("@previous", match.Status));
}
