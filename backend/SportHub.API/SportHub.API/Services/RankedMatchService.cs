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
    public const string AdministrativePolicy = "ADMIN_NO_RATING_V1";

    // Narrow read contract for the existing Start UI; it grants no mutation eligibility.
    public async Task<object> ReadStartRosterAsync(int id,int actor,CancellationToken token=default)
    {
        await using var read=await ReadOnlyInspectionTransaction.BeginAsync(context,token);
        if(!await SeasonFinalizationAuthorization.HasAsync(context,actor,Permissions.ManageMatches,token))throw new SeasonAdminForbiddenException();
        var match=await store.FindAsync(id,false,token)??throw new KeyNotFoundException("Match not found.");
        var roster=await store.RosterAsync(match,token,lockEligibility:false);var selected=await store.HistoryAsync(id,token);
        return new{MatchId=match.Id,match.TournamentId,match.Status,match.TournamentStatus,match.Ranked,match.BracketType,
            Team1Id=match.Team1,Team2Id=match.Team2,match.Kind,match.Outcome,match.Score1,match.Score2,match.Winner,
            SelectedUserIds=selected.Select(p=>p.UserId).ToArray(),
            Players=roster.Select(p=>new{p.UserId,p.TournamentTeamId,p.Eligible}).ToArray()};
    }

    public Task<MatchIntegrationResult> StartAsync(int id, IReadOnlyCollection<int> users, int actor, CancellationToken token = default) =>
        RunAsync(id, actor, true, async (m, season) =>
        {
            if (m.Status != "SCHEDULED" || m.StartedAt is not null || m.SeasonId is not null || m.TournamentStatus != "ONGOING" || m.BracketType != "SINGLE_ELIMINATION") return Fail("MatchNotStartable");
            if (m.Team1 is null || m.Team2 is null || m.Team1 == m.Team2) return Fail("InvalidTeams");
            var now = UtcNow();
            if (m.Ranked && (season is null || season.Status != RankSeasonStatus.ACTIVE || season.EnrollmentActivatedAt is null || now < season.StartAt || now >= season.EndAt)) return Fail("ActiveSeasonRequired");
            var roster = await store.RosterAsync(m, token, lockEligibility:true);
            var selected = roster.Where(p => users.Contains(p.UserId)).ToArray();
            if (users.Count == 0 || users.Count != users.Distinct().Count() || selected.Length != users.Count || selected.Any(p => !p.Eligible) ||
                !selected.Any(p => p.TournamentTeamId == m.Team1) || !selected.Any(p => p.TournamentTeamId == m.Team2)) return Fail("InvalidRoster");
            if (m.Ranked && await context.UserSportRanks.CountAsync(r => r.SportId == m.SportId && users.Contains(r.UserId), token) != users.Count) return Fail("RegisteredRanksRequired");
            if (m.Ranked)
                foreach (var rank in await context.UserSportRanks.AsNoTracking().Where(r => r.SportId == m.SportId && users.Contains(r.UserId)).ToListAsync(token))
                {
                    var enrollment = await context.UserSeasonEnrollments.AsNoTracking().SingleOrDefaultAsync(e => e.SeasonId == season!.Id && e.UserId == rank.UserId, token);
                    if (enrollment is null || !enrollment.Matches(season!, rank) || enrollment.EnrolledAt > now) return Fail("ValidEnrollmentRequired");
                }
            if ((await store.HistoryAsync(id, token)).Count != 0) return Fail("HistoryConflict");
            foreach (var p in selected.OrderBy(p => p.UserId))
                await store.ExecuteAsync("INSERT INTO match_participants(match_id,user_id,tournament_team_id,result,rating_change,created_at) VALUES(@m,@u,@t,'PENDING',0,@now)",
                    ("@m", id), ("@u", p.UserId), ("@t", p.TournamentTeamId), ("@now", now));
            await store.ExecuteAsync("""
                UPDATE matches SET status='IN_PROGRESS',actual_start_at=@now,rank_season_id=@season,
                rank_season_version=@version,start_roster_count=@count,started_by=@actor,updated_at=@now
                WHERE id=@id AND status='SCHEDULED' AND actual_start_at IS NULL
                """, ("@now", now), ("@season", season?.Id), ("@version", season?.Version), ("@count", users.Count), ("@actor", actor), ("@id", id));
            return new(true, "Started", season?.Id);
        }, token);

    public Task<MatchIntegrationResult> RecordResultAsync(int id, int score1, int score2, int? winner, int actor, CancellationToken token = default) =>
        RecordResultAsync(id, new MatchResultCommand(score1, score2, winner), actor, token);

    public Task<MatchIntegrationResult> RecordResultAsync(int id, MatchResultCommand request, int actor, CancellationToken token = default) =>
        RunAsync(id, actor, false, async (m, season) =>
        {
            var (kind, outcome, winner, error) = Classify(m, request);
            if (error is not null) return Fail(error);
            var history = await store.HistoryAsync(id, token);
            if (m.Status == "COMPLETED")
            {
                if (m.Kind != kind || m.Outcome != outcome?.ToString() || m.Score1 != request.Team1Score || m.Score2 != request.Team2Score ||
                    m.Winner != winner || m.ForfeitingTeam != request.ForfeitingTeamId || m.Reason != request.Reason ||
                    m.TieBreakType != request.TieBreakType || m.TieBreakWinner != request.TieBreakWinnerTeamId) return Fail("ResultConflict");
                return await EvidenceValidAsync(m, history, false, token) ? new(true, "AlreadyProcessed", m.SeasonId) : Fail("HistoryConflict");
            }
            if (m.TournamentStatus != "ONGOING") return Fail("TournamentNotOngoing");
            var walkover = kind == "WALKOVER";
            var forfeit = kind == "FORFEIT";
            if (walkover)
            {
                if (m.Status != "SCHEDULED" || m.StartedAt is not null || m.StartedBy is not null || m.SeasonId is not null ||
                    m.StartVersion is not null || m.RosterCount is not null || history.Count != 0) return Fail("WalkoverRequiresUnstartedMatch");
                if ((await store.RosterAsync(m, token)).Count == 0) return Fail("InvalidFrozenRoster");
            }
            else
            {
                if (m.Status != "IN_PROGRESS" || m.StartedAt is null || m.StartedBy is null || m.ProcessedAt is not null || m.AuditedAt is not null) return Fail("MatchNotInProgress");
                if (m.Ranked && !ValidSeason(m, season)) return Fail("InvalidOrClosedSeason");
                if (!m.Ranked && m.SeasonId is not null) return Fail("InvalidProvenance");
                if (!ValidRoster(m, history, await store.RosterAsync(m, token)) || history.Any(p => p.Result != "PENDING" || p.Before is not null ||
                    p.After is not null || p.Delta != 0 || p.BeforeTier is not null || p.AfterTier is not null)) return Fail("HistoryConflict");
            }
            var ranks = new List<UserSportRank>();
            if (m.Ranked && !walkover)
                foreach (var p in history.OrderBy(p => p.UserId))
                {
                    var locked = await context.UserSportRanks.FromSqlInterpolated($"SELECT * FROM UserSportRanks WHERE SportId={m.SportId} AND UserId={p.UserId} FOR UPDATE").AsTracking().ToListAsync(token);
                    if (locked.Count != 1) return Fail("RegisteredRanksRequired");
                    if (locked[0].RankTier != RankTierCalculator.Calculate(locked[0].RatingPoints)) return Fail("InconsistentExistingRank");
                    var enrollment = await context.UserSeasonEnrollments.AsNoTracking().SingleOrDefaultAsync(e => e.SeasonId == m.SeasonId && e.UserId == p.UserId, token);
                    if (enrollment is null || !enrollment.Matches(season!, locked[0]) || enrollment.EnrolledAt > m.StartedAt) return Fail("ValidEnrollmentRequired");
                    ranks.Add(locked[0]);
                }
            IReadOnlyDictionary<int, int>? deltas = null;
            if (m.Ranked && !walkover && !forfeit)
            {
                deltas = await ratingPolicy.CalculateAsync(new(id, m.SportId, m.Team1!.Value, m.Team2!.Value, winner,
                    history.Select(p => { var r = ranks.Single(r => r.UserId == p.UserId); return new MatchRatingPlayer(p.UserId, p.TeamId, r.RatingPoints, r.RankTier); }).ToArray(), outcome), token);
                if (string.IsNullOrWhiteSpace(ratingPolicy.PolicyId) || deltas is null) return Fail("RankedRatingPolicyUnapproved");
                if (deltas.Count != history.Count || history.Any(p => !deltas.ContainsKey(p.UserId))) return Fail("InvalidRatingAllocation");
            }
            var now = UtcNow();
            if (m.StartedAt > now) return Fail("InvalidResultTime");
            foreach (var p in history)
            {
                var result = forfeit ? "FORFEIT" : outcome == EloOutcome.Draw ? "DRAW" : p.TeamId == winner ? "WIN" : "LOSS";
                var r = ranks.SingleOrDefault(r => r.UserId == p.UserId);
                var before = r?.RatingPoints;
                var tier = r?.RankTier.ToString();
                var delta = deltas?[p.UserId] ?? 0;
                if (r is not null && !forfeit)
                {
                    r.RatingPoints = checked(r.RatingPoints + delta);
                    r.RankTier = RankTierCalculator.Calculate(r.RatingPoints);
                    r.RankedMatches = checked(r.RankedMatches + 1);
                    if (result == "WIN") r.Wins = checked(r.Wins + 1);
                    else if (result == "LOSS") r.Losses = checked(r.Losses + 1);
                    else r.Draws = checked(r.Draws + 1);
                    r.UpdatedAt = now;
                }
                await store.ExecuteAsync("""
                    UPDATE match_participants SET result=@result,rating_before=@before,rating_change=@delta,rating_after=@after,
                    rank_tier_before=@tb,rank_tier_after=@ta WHERE id=@id AND result='PENDING'
                    """, ("@result", result), ("@before", before), ("@delta", delta), ("@after", r?.RatingPoints),
                    ("@tb", tier), ("@ta", r?.RankTier.ToString()), ("@id", p.Id));
            }
            var sequence = m.Ranked && !walkover ? season!.AllocateResultSequence() : (long?)null;
            await context.SaveChangesAsync(token);
            await store.CompleteResultAsync(m, request, kind, outcome?.ToString(), winner, actor, now,
                walkover || forfeit ? AdministrativePolicy : m.Ranked ? ratingPolicy.PolicyId : null, sequence);
            await AdvanceAsync(m, winner, now, token);
            return new(true, "Processed", m.SeasonId);
        }, token);

    private static (string Kind, EloOutcome? Outcome, int Winner, string? Error) Classify(MatchRecord m, MatchResultCommand r)
    {
        (string, EloOutcome?, int, string?) Bad(string e) => ("", null, 0, e);
        if (m.Team1 is null || m.Team2 is null || m.Team1 == m.Team2) return Bad("InvalidTeams");
        if (m.BracketType != "SINGLE_ELIMINATION") return Bad("UnsupportedBracket");
        bool Side(int? id) => id == m.Team1 || id == m.Team2;
        if (r.Kind is "WALKOVER" or "FORFEIT")
        {
            if (!Side(r.ForfeitingTeamId) || string.IsNullOrWhiteSpace(r.Reason) || r.Reason.Length > 500 || r.Team1Score is not null ||
                r.Team2Score is not null || r.TieBreakWinnerTeamId is not null || r.TieBreakType is not null) return Bad("AdministrativeResultRequiresTeamAndReasonWithoutScores");
            var winner = r.ForfeitingTeamId == m.Team1 ? m.Team2.Value : m.Team1.Value;
            return r.WinnerTeamId is not null && r.WinnerTeamId != winner ? Bad("WinnerConflict") : (r.Kind, null, winner, null);
        }
        if (r.Kind != "NORMAL" || r.Team1Score is null or < 0 || r.Team2Score is null or < 0 || r.ForfeitingTeamId is not null || r.Reason is not null) return Bad("InvalidScoreOrResultKind");
        if (r.Team1Score == r.Team2Score)
        {
            // Every supported Single Elimination draw needs a decision, including the final.
            if (!Side(r.TieBreakWinnerTeamId) || string.IsNullOrWhiteSpace(r.TieBreakType) || r.TieBreakType.Length > 50) return Bad("TieBreakRequired");
            if (r.WinnerTeamId is not null && r.WinnerTeamId != r.TieBreakWinnerTeamId) return Bad("WinnerConflict");
            return ("DRAW_WITH_TIEBREAK", EloOutcome.Draw, r.TieBreakWinnerTeamId!.Value, null);
        }
        if (r.TieBreakWinnerTeamId is not null || r.TieBreakType is not null) return Bad("UnexpectedTieBreak");
        var outcome = r.Team1Score > r.Team2Score ? EloOutcome.TeamAWin : EloOutcome.TeamBWin;
        var decisive = outcome == EloOutcome.TeamAWin ? m.Team1.Value : m.Team2.Value;
        return r.WinnerTeamId is not null && r.WinnerTeamId != decisive ? Bad("WinnerConflict") : ("NORMAL_WIN_LOSS", outcome, decisive, null);
    }

    private async Task AdvanceAsync(MatchRecord m, int winner, DateTime now, CancellationToken token)
    {
        if (m.NextMatch is null) return;
        if (m.NextMatch == m.Id || m.NextSlot is not ("TEAM1" or "TEAM2")) throw new InvalidOperationException("Invalid bracket linkage.");
        var next = await store.FindAsync(m.NextMatch.Value, true, token);
        if (next is null || next.TournamentId != m.TournamentId || next.Status != "SCHEDULED" || next.StartedAt is not null) throw new InvalidOperationException("Next bracket match cannot accept this winner.");
        var existing = m.NextSlot == "TEAM1" ? next.Team1 : next.Team2;
        if (existing is not null && existing != winner) throw new InvalidOperationException("Next bracket slot is occupied.");
        var column = m.NextSlot == "TEAM1" ? "tournament_team1_id" : "tournament_team2_id";
        await store.ExecuteAsync($"UPDATE matches SET {column}=@winner,updated_at=@now WHERE id=@id AND status='SCHEDULED'", ("@winner", winner), ("@now", now), ("@id", next.Id));
    }

    private async Task<MatchIntegrationResult> RunAsync(int id, int actor, bool start, Func<MatchRecord, RankSeason?, Task<MatchIntegrationResult>> action, CancellationToken token)
    {
        if (context.Database.CurrentTransaction is not null || context.ChangeTracker.HasChanges()) throw new InvalidOperationException("Match processing requires a clean unit of work.");
        context.ChangeTracker.Clear();
        var hint = await store.FindAsync(id, false, token);
        if (hint is null) return Fail("MatchNotFound");
        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, hint.SportId, token);
            if (!await context.Users.AnyAsync(u => u.Id == actor && u.Status == UserStatus.Active && u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(p => p.Permission.Name == Permissions.ManageMatches)), token)) return Fail("Forbidden");
            var fresh = await store.FindAsync(id, false, token);
            if (fresh is null || fresh.SportId != hint.SportId) return Fail("InvalidProvenance");
            int? seasonId = start && fresh.Ranked ? await context.RankSeasons.Where(s => s.SportId == fresh.SportId && s.Status == RankSeasonStatus.ACTIVE).Select(s => (int?)s.Id).SingleOrDefaultAsync(token) : fresh.SeasonId;
            RankSeason? season = null;
            if (seasonId is not null) season = (await context.RankSeasons.FromSqlInterpolated($"SELECT * FROM RankSeasons WHERE Id={seasonId} FOR UPDATE").AsTracking().ToListAsync(token)).SingleOrDefault();
            var m = await store.FindAsync(id, true, token);
            if (m is null || m.SportId != fresh.SportId || m.SeasonId != fresh.SeasonId) return Fail("InvalidProvenance");
            await using (var round = store.Command("SELECT COUNT(*) FROM tournament_rounds WHERE id=(SELECT round_id FROM matches WHERE id=@id) AND tournament_id=@t", ("@id", id), ("@t", m.TournamentId)))
                if (Convert.ToInt32(await round.ExecuteScalarAsync(token)) != 1) return Fail("InvalidTournamentRound");
            var result = await action(m, season);
            if (result.Success) await tx.CommitAsync(token);
            return result;
        }
        catch { await tx.RollbackAsync(CancellationToken.None); throw; }
        finally { context.ChangeTracker.Clear(); }
    }

    internal static bool ValidSeason(MatchRecord m, RankSeason? s, bool includeClosed = false) => s is not null && s.Id == m.SeasonId && s.SportId == m.SportId &&
        (s.Status is RankSeasonStatus.ACTIVE or RankSeasonStatus.CLOSING || includeClosed && s.Status == RankSeasonStatus.CLOSED) && m.StartVersion is > 0 &&
        (s.Status == RankSeasonStatus.ACTIVE ? m.StartVersion == s.Version : m.StartVersion < s.Version) && m.StartedAt >= s.StartAt && m.StartedAt < s.EndAt;

    private static bool ValidRoster(MatchRecord m, List<MatchHistory> h, List<MatchRosterPlayer> roster) =>
        m.RosterCount is > 0 && h.Count == m.RosterCount && h.Select(p => p.UserId).Distinct().Count() == h.Count &&
        h.Any(p => p.TeamId == m.Team1) && h.Any(p => p.TeamId == m.Team2) && h.All(p => roster.Count(r => r.UserId == p.UserId && r.TournamentTeamId == p.TeamId) == 1);

    public Task<bool> EvidenceValidAsync(MatchRecord m,List<MatchHistory> history,bool verifyPolicy,CancellationToken token=default)=>
        EvidenceCoreAsync(m,history,verifyPolicy,()=>store.RosterAsync(m,token),token);
    internal Task<bool> EvidenceCapturedAsync(MatchEvidenceRow row,bool verifyPolicy,CancellationToken token)=>
        EvidenceCoreAsync(row.Match,row.History,verifyPolicy,()=>Task.FromResult(row.Roster),token);
    private async Task<bool> EvidenceCoreAsync(MatchRecord m,List<MatchHistory> history,bool verifyPolicy,Func<Task<List<MatchRosterPlayer>>> roster,CancellationToken token)
    {
        if (m.Status != "COMPLETED" || m.RecordedAt is null || m.EndedAt != m.RecordedAt || m.AuditedAt != m.RecordedAt || m.RecordedBy is null || m.Team1 is null || m.Team2 is null || m.Team1 == m.Team2) return false;
        var admin = m.Kind is "WALKOVER" or "FORFEIT";
        var expected = Classify(m, new(m.Score1, m.Score2, m.Winner, admin ? m.Kind! : "NORMAL", m.TieBreakWinner, m.TieBreakType, m.ForfeitingTeam, m.Reason));
        if (expected.Error is not null || expected.Kind != m.Kind || expected.Outcome?.ToString() != m.Outcome || expected.Winner != m.Winner) return false;
        if (m.Kind == "DRAW_WITH_TIEBREAK") { if (m.TieBreakActor != m.RecordedBy || m.TieBreakAt != m.RecordedAt) return false; }
        else if (m.TieBreakAt is not null || m.TieBreakActor is not null) return false;
        if (m.Kind == "WALKOVER") return m.StartedAt is null && m.StartedBy is null && m.SeasonId is null && m.StartVersion is null && m.RosterCount is null && history.Count == 0 && m.ProcessedAt is null && m.ResultSequence is null && m.PolicyId == AdministrativePolicy;
        if (m.StartedAt is null || m.StartedBy is null || m.EndedAt < m.StartedAt || !ValidRoster(m, history, await roster())) return false;
        if (history.Any(p => p.Result != (m.Kind == "FORFEIT" ? "FORFEIT" : expected.Outcome == EloOutcome.Draw ? "DRAW" : p.TeamId == m.Winner ? "WIN" : "LOSS"))) return false;
        if (admin && (m.PolicyId != AdministrativePolicy || m.ProcessedAt is not null)) return false;
        if (!m.Ranked) return m.SeasonId is null && m.StartVersion is null && m.ProcessedAt is null && (admin || m.PolicyId is null) && history.All(p => p.Before is null && p.After is null && p.Delta == 0 && p.BeforeTier is null && p.AfterTier is null);
        if (m.SeasonId is null || m.StartVersion is not > 0 || m.ResultSequence is not > 0 || (!admin && m.ProcessedAt != m.RecordedAt) || string.IsNullOrWhiteSpace(m.PolicyId) || history.Any(p => p.Before is null || p.After is null ||
            (long)p.Before + p.Delta != p.After || p.BeforeTier != RankTierCalculator.Calculate(p.Before.Value).ToString() || p.AfterTier != RankTierCalculator.Calculate(p.After.Value).ToString())) return false;
        if (admin) return history.All(p => p.Delta == 0 && p.Before == p.After && p.BeforeTier == p.AfterTier);
        if (!verifyPolicy) return true;
        if (m.PolicyId != ratingPolicy.PolicyId) return false;
        var deltas = await ratingPolicy.CalculateAsync(new(m.Id, m.SportId, m.Team1!.Value, m.Team2!.Value, m.Winner!.Value,
            history.Select(p => new MatchRatingPlayer(p.UserId, p.TeamId, p.Before!.Value, RankTierCalculator.Calculate(p.Before.Value))).ToArray(), expected.Outcome), token);
        return deltas is not null && deltas.Count == history.Count && history.All(p => deltas.TryGetValue(p.UserId, out var d) && d == p.Delta);
    }
    private DateTime UtcNow() { var now = clock.GetUtcNow().UtcDateTime; return new(now.Ticks - now.Ticks % 10, DateTimeKind.Utc); }
    private static MatchIntegrationResult Fail(string code) => new(false, code);
}
