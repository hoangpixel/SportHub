using System.Data.Common;
using SportHub.API.Data;
using SportHub.API.Services;

namespace SportHub.API.Repositories;

public sealed record PersonalMatchRow
{
    public int UserId { get; init; }
    public int MatchId { get; init; }
    public int TournamentId { get; init; }
    public int RankSeasonId { get; init; }
    public int SportId { get; init; }
    public string? RoundName { get; init; }
    public int Team1Id { get; init; }
    public int Team2Id { get; init; }
    public int OwnTeamId { get; init; }
    public string? OwnTeamName { get; init; }
    public string? OpponentTeamName { get; init; }
    public int? Score1 { get; init; }
    public int? Score2 { get; init; }
    public int? WinnerId { get; init; }
    public string? Result { get; init; }
    public string? ResultKind { get; init; }
    public string? TieBreakType { get; init; }
    public int? TieBreakWinnerId { get; init; }
    public DateTime? StartedAt { get; init; }
    public DateTime? EndedAt { get; init; }
    public DateTime? RecordedAt { get; init; }
    public DateTime? AuditedAt { get; init; }
    public DateTime? ProcessedAt { get; init; }
    public long? ResultSequence { get; init; }
    public string? RatingPolicy { get; init; }
    public int? Before { get; init; }
    public int Delta { get; init; }
    public int? After { get; init; }
    public string? AfterTier { get; init; }
}

public interface IPersonalMatchHistoryRepository
{
    Task<SeasonPage<PersonalMatchRow>> ReadAsync(
        int actor,
        int? sport,
        int? season,
        string? result,
        int page,
        int size,
        CancellationToken token);
}

public sealed class PersonalMatchHistoryRepository(
    AppDbContext context,
    MatchIntegrationRepository commands) : IPersonalMatchHistoryRepository
{
    // Both count and data use the same private identity predicate and read-only repeatable-read snapshot.
    public const string ScopeSql = """
        FROM match_participants p JOIN matches m ON m.id=p.match_id
        JOIN tournaments t ON t.id=m.tournament_id
        JOIN RankSeasons s ON s.Id=m.rank_season_id AND s.SportId=t.sport_id
        WHERE p.user_id=@actor AND t.is_ranked=1 AND m.status='COMPLETED'
          AND m.tournament_team1_id IS NOT NULL AND m.tournament_team2_id IS NOT NULL
          AND m.tournament_team1_id<>m.tournament_team2_id
          AND p.tournament_team_id IN (m.tournament_team1_id,m.tournament_team2_id)
          AND (@sport IS NULL OR t.sport_id=@sport) AND (@season IS NULL OR m.rank_season_id=@season)
          AND (@result IS NULL OR p.result=@result)
        """;
    public const string DataSql = """
        SELECT p.user_id,m.id,m.tournament_id,m.rank_season_id,t.sport_id,
          (SELECT r.name FROM tournament_rounds r WHERE r.id=m.round_id AND r.tournament_id=m.tournament_id),
          m.tournament_team1_id,m.tournament_team2_id,p.tournament_team_id,
          (SELECT team.Name FROM tournament_teams tt JOIN teams team ON team.Id=tt.team_id WHERE tt.id=p.tournament_team_id AND tt.tournament_id=m.tournament_id),
          (SELECT team.Name FROM tournament_teams tt JOIN teams team ON team.Id=tt.team_id WHERE tt.id=CASE WHEN p.tournament_team_id=m.tournament_team1_id THEN m.tournament_team2_id ELSE m.tournament_team1_id END AND tt.tournament_id=m.tournament_id),
          m.team1_score,m.team2_score,m.winner_tournament_team_id,p.result,m.result_kind,m.tiebreak_type,m.tiebreak_winner_id,
          m.actual_start_at,m.actual_end_at,m.result_recorded_at,m.result_audited_at,m.rating_processed_at,
          m.result_sequence,m.rating_policy,p.rating_before,p.rating_change,p.rating_after,p.rank_tier_after
        """ + " " + ScopeSql + " ORDER BY m.rank_season_id DESC,m.result_sequence DESC,m.id DESC LIMIT @size OFFSET @skip";

    public async Task<SeasonPage<PersonalMatchRow>> ReadAsync(
        int actor,
        int? sport,
        int? season,
        string? result,
        int page,
        int size,
        CancellationToken token)
    {
        await using var snapshot = await ReadOnlyInspectionTransaction.BeginAsync(context, token);
        (string, object?)[] args = [("@actor", actor), ("@sport", sport), ("@season", season), ("@result", result)];
        int total;
        await using (var count = commands.Command("SELECT COUNT(*) " + ScopeSql, args))
            total = Convert.ToInt32(await count.ExecuteScalarAsync(token));
        await using var query = commands.Command(DataSql, [.. args, ("@size", size), ("@skip", checked((page - 1) * size))]);
        await using var reader = await query.ExecuteReaderAsync(token);
        var items = new List<PersonalMatchRow>();
        while (await reader.ReadAsync(token))
        {
            items.Add(ReadRow(reader));
        }
        return new(total, page, size, items);
    }

    public static PersonalMatchRow ReadRow(DbDataReader r)
    {
        int? Int(int i) => r.IsDBNull(i) ? null : r.GetInt32(i);
        string? Text(int i) => r.IsDBNull(i) ? null : r.GetString(i);
        DateTime? Date(int i) => r.IsDBNull(i) ? null : DateTime.SpecifyKind(r.GetDateTime(i), DateTimeKind.Utc);
        return new()
        {
            UserId = r.GetInt32(0),
            MatchId = r.GetInt32(1),
            TournamentId = r.GetInt32(2),
            RankSeasonId = r.GetInt32(3),
            SportId = r.GetInt32(4),
            RoundName = Text(5),
            Team1Id = r.GetInt32(6),
            Team2Id = r.GetInt32(7),
            OwnTeamId = r.GetInt32(8),
            OwnTeamName = Text(9),
            OpponentTeamName = Text(10),
            Score1 = Int(11),
            Score2 = Int(12),
            WinnerId = Int(13),
            Result = Text(14),
            ResultKind = Text(15),
            TieBreakType = Text(16),
            TieBreakWinnerId = Int(17),
            StartedAt = Date(18),
            EndedAt = Date(19),
            RecordedAt = Date(20),
            AuditedAt = Date(21),
            ProcessedAt = Date(22),
            ResultSequence = r.IsDBNull(23) ? null : r.GetInt64(23),
            RatingPolicy = Text(24),
            Before = Int(25),
            Delta = r.GetInt32(26),
            After = Int(27),
            AfterTier = Text(28)
        };
    }
}
