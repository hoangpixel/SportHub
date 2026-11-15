using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.DTOs.Rank;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed class RankedMatchService(AppDbContext context, MatchIntegrationRepository store,
    IRankedMatchRatingPolicy ratingPolicy, TimeProvider clock)
{
    public Task<MatchIntegrationResult> StartAsync(int matchId, IReadOnlyCollection<int> users, int actor, CancellationToken token = default) =>
        RunAsync(matchId, actor, true, async (match, season) =>
        {
            if (match.Status != "SCHEDULED" || match.StartedAt is not null || match.SeasonId is not null ||
                match.TournamentStatus != "ONGOING") return Fail("MatchNotStartable");
            if (match.Team1 is null || match.Team2 is null || match.Team1 == match.Team2) return Fail("InvalidTeams");
            var now = UtcNow();
            if (match.Ranked && (season is null || season.Status != RankSeasonStatus.ACTIVE ||
                season.SportId != match.SportId || now < season.StartAt || now >= season.EndAt)) return Fail("ActiveSeasonRequired");
            if (!match.Ranked && season is not null) return Fail("InvalidProvenance");
            var roster = await store.RosterAsync(match, token);
            if (users.Count == 0 || users.Count != users.Distinct().Count() ||
                roster.GroupBy(p => p.UserId).Any(g => g.Count() != 1)) return Fail("InvalidRoster");
            var selected = roster.Where(p => users.Contains(p.UserId)).ToList();
            if (selected.Count != users.Count || !selected.Any(p => p.TournamentTeamId == match.Team1) ||
                !selected.Any(p => p.TournamentTeamId == match.Team2)) return Fail("InvalidRoster");
            if (match.Ranked && await context.UserSportRanks.CountAsync(r => r.SportId == match.SportId && users.Contains(r.UserId), token) != users.Count)
                return Fail("RegisteredRanksRequired");
            if ((await store.HistoryAsync(match.Id, token)).Count != 0) return Fail("HistoryConflict");
            foreach (var player in selected.OrderBy(p => p.UserId))
                await store.ExecuteAsync("""
                    INSERT INTO match_participants(match_id,user_id,tournament_team_id,result,rating_change,created_at)
                    VALUES(@match,@user,@team,'PENDING',0,@now)
                    """, ("@match", match.Id), ("@user", player.UserId), ("@team", player.TournamentTeamId), ("@now", now));
            await store.ExecuteAsync("""
                UPDATE matches SET status='IN_PROGRESS',actual_start_at=@now,rank_season_id=@season,
                    rank_season_version=@version,start_roster_count=@count,started_by=@actor,updated_at=@now
                WHERE id=@id AND status='SCHEDULED' AND actual_start_at IS NULL
                """, ("@now", now), ("@season", season?.Id), ("@version", season?.Version), ("@count", users.Count), ("@actor", actor), ("@id", match.Id));
            return new(true, "Started", season?.Id);
        }, token);

    public Task<MatchIntegrationResult> RecordResultAsync(int matchId, int score1, int score2, int? explicitWinner, int actor,
        CancellationToken token = default) => RunAsync(matchId, actor, false, async (match, season) =>
        {
            if (score1 < 0 || score2 < 0 || match.Team1 is null || match.Team2 is null || match.Team1 == match.Team2) return Fail("InvalidScoreOrTeams");
            if (match.Ranked && score1 == score2) return Fail("RankedDrawPolicyUnapproved");
            var winner = score1 > score2 ? match.Team1 : score2 > score1 ? match.Team2 : explicitWinner;
            if (winner is null || (winner != match.Team1 && winner != match.Team2) ||
                (explicitWinner is not null && explicitWinner != winner)) return Fail("WinnerOrDrawPolicyRequired");
            var history = await store.HistoryAsync(match.Id, token);
            if (match.Status == "COMPLETED")
            {
                if (match.Score1 != score1 || match.Score2 != score2 || match.Winner != winner) return Fail("ResultConflict");
                return await EvidenceValidAsync(match, history, false, token)
                    ? new(true, "AlreadyProcessed", match.SeasonId) : Fail("HistoryConflict");
            }
            if (match.Status != "IN_PROGRESS" || match.StartedAt is null || match.StartedBy is null || match.ProcessedAt is not null)
                return Fail("MatchNotInProgress");
            if (match.Ranked && !ValidSeason(match, season)) return Fail("InvalidOrClosedSeason");
            if (!match.Ranked && match.SeasonId is not null) return Fail("InvalidProvenance");
            var roster = await store.RosterAsync(match, token);
            if (!ValidRoster(match, history, roster) || history.Any(p => p.Result != "PENDING" || p.Before is not null || p.After is not null ||
                p.Delta != 0 || p.BeforeTier is not null || p.AfterTier is not null)) return Fail("HistoryConflict");
            var ranks = new List<UserSportRank>();
            if (match.Ranked)
            {
                foreach (var player in history.OrderBy(p => p.UserId))
                {
                    var locked = await context.UserSportRanks.FromSqlInterpolated(
                        $"SELECT * FROM `UserSportRanks` WHERE `SportId`={match.SportId} AND `UserId`={player.UserId} FOR UPDATE")
                        .AsTracking().ToListAsync(token);
                    if (locked.Count != 1) return Fail("RegisteredRanksRequired");
                    if (locked[0].RankTier != RankTierCalculator.Calculate(locked[0].RatingPoints)) return Fail("InconsistentExistingRank");
                    ranks.Add(locked[0]);
                }
            }
            IReadOnlyDictionary<int, int>? deltas = null;
            if (match.Ranked)
            {
                deltas = await ratingPolicy.CalculateAsync(new(match.Id, match.SportId, match.Team1.Value, match.Team2.Value, winner.Value,
                    history.Select(p => { var rank = ranks.Single(r => r.UserId == p.UserId); return new MatchRatingPlayer(p.UserId, p.TeamId, rank.RatingPoints, rank.RankTier); }).ToArray()), token);
                if (string.IsNullOrWhiteSpace(ratingPolicy.PolicyId) || deltas is null) return Fail("RankedRatingPolicyUnapproved");
                if (deltas.Count != history.Count || history.Any(p => !deltas.ContainsKey(p.UserId))) return Fail("InvalidRatingAllocation");
            }
            var now = UtcNow();
            foreach (var player in history)
            {
                var won = player.TeamId == winner;
                var rank = ranks.SingleOrDefault(r => r.UserId == player.UserId);
                var before = rank?.RatingPoints;
                var beforeTier = rank?.RankTier.ToString();
                var delta = deltas?[player.UserId] ?? 0;
                if (rank is not null)
                {
                    rank.RatingPoints = checked(rank.RatingPoints + delta);
                    rank.RankTier = RankTierCalculator.Calculate(rank.RatingPoints);
                    rank.RankedMatches = checked(rank.RankedMatches + 1);
                    if (won) rank.Wins = checked(rank.Wins + 1); else rank.Losses = checked(rank.Losses + 1);
                    rank.UpdatedAt = now;
                }
                await store.ExecuteAsync("""
                    UPDATE match_participants SET result=@result,rating_before=@before,rating_change=@delta,rating_after=@after,
                        rank_tier_before=@tierBefore,rank_tier_after=@tierAfter WHERE id=@id AND result='PENDING'
                    """, ("@result", won ? "WIN" : "LOSS"), ("@before", before), ("@delta", delta), ("@after", rank?.RatingPoints),
                    ("@tierBefore", beforeTier), ("@tierAfter", rank?.RankTier.ToString()), ("@id", player.Id));
            }
            await context.SaveChangesAsync(token);
            await store.CompleteAsync(match, score1, score2, winner.Value, actor, now, match.Ranked ? ratingPolicy.PolicyId : null);
            if (match.NextMatch is not null)
            {
                if (match.NextMatch == match.Id || match.NextSlot is not ("TEAM1" or "TEAM2")) throw new InvalidOperationException("Invalid bracket linkage.");
                var next = await store.FindAsync(match.NextMatch.Value, true, token);
                if (next is null || next.TournamentId != match.TournamentId || next.Status != "SCHEDULED" || next.StartedAt is not null)
                    throw new InvalidOperationException("Next bracket match cannot accept this winner.");
                var existing = match.NextSlot == "TEAM1" ? next.Team1 : next.Team2;
                if (existing is not null && existing != winner) throw new InvalidOperationException("Next bracket slot is occupied.");
                var column = match.NextSlot == "TEAM1" ? "tournament_team1_id" : "tournament_team2_id";
                await store.ExecuteAsync($"UPDATE matches SET {column}=@winner,updated_at=@now WHERE id=@id AND status='SCHEDULED'",
                    ("@winner", winner), ("@now", now), ("@id", next.Id));
            }
            return new(true, "Processed", match.SeasonId);
        }, token);

    private async Task<MatchIntegrationResult> RunAsync(int id, int actor, bool start,
        Func<MatchRecord, RankSeason?, Task<MatchIntegrationResult>> action, CancellationToken token)
    {
        if (context.Database.CurrentTransaction is not null || context.ChangeTracker.HasChanges()) throw new InvalidOperationException("Match processing requires a clean unit of work.");
        context.ChangeTracker.Clear();
        var hint = await store.FindAsync(id, false, token);
        if (hint is null) return Fail("MatchNotFound");
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, hint.SportId, token);
            if (!await context.Users.AnyAsync(u => u.Id == actor && u.Status == UserStatus.Active && u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(p => p.Permission.Name == Permissions.ManageMatches)), token))
                return Fail("Forbidden");
            var fresh = await store.FindAsync(id, false, token);
            if (fresh is null || fresh.SportId != hint.SportId) return Fail("InvalidProvenance");
            int? seasonId = start && fresh.Ranked
                ? await context.RankSeasons.Where(s => s.SportId == fresh.SportId && s.Status == RankSeasonStatus.ACTIVE).Select(s => (int?)s.Id).SingleOrDefaultAsync(token)
                : fresh.SeasonId;
            RankSeason? season = null;
            if (seasonId is not null)
                season = (await context.RankSeasons.FromSqlInterpolated($"SELECT * FROM `RankSeasons` WHERE `Id`={seasonId} FOR UPDATE").AsNoTracking().ToListAsync(token)).SingleOrDefault();
            var match = await store.FindAsync(id, true, token);
            if (match is null || match.SportId != fresh.SportId || match.SeasonId != fresh.SeasonId) return Fail("InvalidProvenance");
            await using (var round = store.Command("SELECT COUNT(*) FROM tournament_rounds WHERE id=(SELECT round_id FROM matches WHERE id=@id) AND tournament_id=@t", ("@id", id), ("@t", match.TournamentId)))
                if (Convert.ToInt32(await round.ExecuteScalarAsync(token)) != 1) return Fail("InvalidTournamentRound");
            var result = await action(match, season);
            if (result.Success) await transaction.CommitAsync(token);
            return result;
        }
        catch { await transaction.RollbackAsync(CancellationToken.None); throw; }
        finally { context.ChangeTracker.Clear(); }
    }

    internal static bool ValidSeason(MatchRecord match, RankSeason? season) => season is not null && season.Id == match.SeasonId &&
        season.SportId == match.SportId && season.Status is RankSeasonStatus.ACTIVE or RankSeasonStatus.CLOSING &&
        match.StartVersion is > 0 &&
        (season.Status == RankSeasonStatus.ACTIVE ? match.StartVersion == season.Version : match.StartVersion < season.Version) &&
        match.StartedAt >= season.StartAt && match.StartedAt < season.EndAt;

    private static bool ValidRoster(MatchRecord match, List<MatchHistory> history, List<MatchRosterPlayer> roster) =>
        match.RosterCount is > 0 && history.Count == match.RosterCount && history.Select(p => p.UserId).Distinct().Count() == history.Count &&
        history.Any(p => p.TeamId == match.Team1) && history.Any(p => p.TeamId == match.Team2) &&
        history.All(p => roster.Count(r => r.UserId == p.UserId && r.TournamentTeamId == p.TeamId) == 1);

    public async Task<bool> EvidenceValidAsync(MatchRecord match, List<MatchHistory> history, bool verifyPolicy, CancellationToken token = default)
    {
        if (match.Status != "COMPLETED" || match.StartedAt is null || match.StartedBy is null || match.RecordedAt is null ||
            match.EndedAt is null || match.RecordedBy is null || match.EndedAt < match.StartedAt || match.EndedAt != match.RecordedAt ||
            match.Score1 < 0 || match.Score2 < 0 || (match.Score1 != match.Score2 && match.Winner != (match.Score1 > match.Score2 ? match.Team1 : match.Team2)) ||
            match.Winner is null || match.Winner != match.Team1 && match.Winner != match.Team2 ||
            !ValidRoster(match, history, await store.RosterAsync(match, token))) return false;
        if (history.Any(p => p.Result != (p.TeamId == match.Winner ? "WIN" : "LOSS"))) return false;
        if (!match.Ranked) return match.SeasonId is null && match.ProcessedAt is null && match.PolicyId is null &&
            history.All(p => p.Before is null && p.After is null && p.Delta == 0 && p.BeforeTier is null && p.AfterTier is null);
        if (match.Score1 == match.Score2 || match.ProcessedAt != match.RecordedAt || string.IsNullOrWhiteSpace(match.PolicyId) || history.Any(p => p.Before is null || p.After is null ||
            (long)p.Before + p.Delta != p.After || p.BeforeTier != RankTierCalculator.Calculate(p.Before.Value).ToString() ||
            p.AfterTier != RankTierCalculator.Calculate(p.After.Value).ToString())) return false;
        if (!verifyPolicy) return true;
        if (match.PolicyId != ratingPolicy.PolicyId) return false;
        var deltas = await ratingPolicy.CalculateAsync(new(match.Id, match.SportId, match.Team1!.Value, match.Team2!.Value, match.Winner.Value,
            history.Select(p => new MatchRatingPlayer(p.UserId, p.TeamId, p.Before!.Value, RankTierCalculator.Calculate(p.Before.Value))).ToArray()), token);
        return deltas is not null && deltas.Count == history.Count && history.All(p => deltas.TryGetValue(p.UserId, out var delta) && delta == p.Delta);
    }

    private DateTime UtcNow() { var now = clock.GetUtcNow().UtcDateTime; return new(now.Ticks - now.Ticks % 10, DateTimeKind.Utc); }
    private static MatchIntegrationResult Fail(string code) => new(false, code);
}
