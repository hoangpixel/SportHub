using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories;

namespace SportHub.API.Services;

// No mutation methods or apply mode. All data reads share a server-enforced read-only snapshot.
public sealed class RankSeasonDiagnosticsService(AppDbContext context, TimeProvider clock)
{
    private sealed record MatchEvidence(
        MatchRecord Match,
        List<MatchHistory> History,
        MatchDiagnostic Diagnostic);

    public async Task<RankSeasonDiagnosticReport> InspectAsync(
        IReadOnlyCollection<int>? sportIds = null,
        CancellationToken token = default)
    {
        if (sportIds is not null && (sportIds.Count == 0 || sportIds.Any(id => id <= 0)))
        {
            throw new ArgumentException("Specify positive Sport IDs or scan the entire database.");
        }
        await using var snapshot = await ReadOnlyInspectionTransaction.BeginAsync(context, token);
        var store = new MatchIntegrationRepository(context);
        var validator = new RankedMatchService(context, store, new TeamEloPolicyV1(new EloRatingService()), clock);
        var sports = await context.Sports
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .Select(s => s.Id)
            .ToListAsync(token);
        var seasons = await context.RankSeasons.AsNoTracking().OrderBy(s => s.Id).ToListAsync(token);
        var ranks = await context.UserSportRanks.AsNoTracking().OrderBy(r => r.Id).ToListAsync(token);
        var enrollments = await context.UserSeasonEnrollments
            .AsNoTracking()
            .OrderBy(e => e.Id)
            .ToListAsync(token);
        var archives = await context.UserSeasonRankResults
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .ToListAsync(token);
        var voidAudits = await context.RankSeasonVoidAudits
            .AsNoTracking()
            .OrderBy(a => a.Id)
            .ToListAsync(token);
        var ids = new List<int>();
        await using (var q = store.Command("SELECT id FROM matches ORDER BY id"))
        await using (var r = await q.ExecuteReaderAsync(token))
            while (await r.ReadAsync(token))
            {
                ids.Add(r.GetInt32(0));
            }
        var evidence = new List<MatchEvidence>();
        var graph = await store.EvidenceAsync(ids, token);
        foreach (var id in ids)
        {
            var row = graph[id];
            var m = row.Match;
            var history = row.History;
            var f = new List<DiagnosticFinding>();
            void Add(DiagnosticCode code, string detail) => f.Add(new(code, detail));
            var activeEvidence = EmptySeasonVoidEvidence.HasActivity(m, history.Count);
            if (m.Ranked && m.Kind != "WALKOVER" && activeEvidence)
            {
                if (m.SeasonId is null)
                {
                    Add(DiagnosticCode.MISSING_SEASON_PROVENANCE, "Ranked activity has no Season binding; time alone cannot assign it.");
                }
                else
                {
                    var s = seasons.SingleOrDefault(s => s.Id == m.SeasonId);
                    if (s is null || !RankedMatchService.ValidSeason(m, s, includeClosed: true))
                    {
                        Add(s is not null
                            && s.SportId != m.SportId ? DiagnosticCode.WRONG_SPORT_OR_ROSTER : DiagnosticCode.MISSING_SEASON_PROVENANCE, "Sport/Season/start-version/time provenance is invalid.");
                    }
                }
                if (m.Status == "COMPLETED" && m.ResultSequence is not > 0)
                {
                    Add(DiagnosticCode.MISSING_RESULT_SEQUENCE, "Completed ranked result has no committed sequence.");
                }
                if (m.Status != "COMPLETED" || history.Any(p => p.Result == "PENDING"))
                {
                    Add(DiagnosticCode.PENDING_MATCH, "Ranked activity remains unprocessed; it is not an empty Season.");
                }
            }
            if (m.Status == "COMPLETED")
            {
                if (row.Roster.Count == 0)
                {
                    Add(DiagnosticCode.WRONG_SPORT_OR_ROSTER, "Approved historical frozen roster is missing, mismatched or fails its hash/count.");
                }
                if (!await validator.EvidenceCapturedAsync(row, true, token))
                {
                    Add(DiagnosticCode.UNKNOWN_OR_UNVERIFIABLE, "Result classification, policy or immutable receipt audit cannot be verified.");
                }
            }
            else if (activeEvidence && m.Status != "IN_PROGRESS")
            {
                Add(DiagnosticCode.UNKNOWN_OR_UNVERIFIABLE, "Activity is inconsistent with the Match status.");
            }
            if (f.Count == 0)
            {
                f.Add(new(
                    DiagnosticCode.CLEAN,
                    activeEvidence ? "Match evidence is consistent." : "Scheduled Match has no activity; no Season binding is expected yet.",
                    false));
            }
            evidence.Add(new(
                m,
                history,
                new(
                m.Id,
                m.TournamentId,
                m.SportId,
                m.SeasonId,
                m.Status,
                m.Kind,
                m.ResultSequence,
                m.StartedAt,
                m.RecordedAt,
                f)
                {
                    IsRanked = m.Ranked
                }));
        }
        var results = new List<SportDiagnostic>();
        foreach (var sport in sports.Where(id => sportIds is null || sportIds.Contains(id)))
        {
            var ss = seasons.Where(s => s.SportId == sport).ToArray();
            var rr = ranks.Where(r => r.SportId == sport).ToArray();
            var related = evidence
                .Where(m => m.Match.SportId == sport
                    || ss.Any(s => s.Id == m.Match.SeasonId))
                .ToArray();
            var assessments = new List<SeasonDiagnostic>();
            foreach (var season in ss)
            {
                var f = new List<DiagnosticFinding>();
                void Add(DiagnosticCode code, string detail) => f.Add(new(code, detail));
                var ee = enrollments.Where(e => e.SeasonId == season.Id).ToArray();
                var bound = evidence
                    .Where(m => m.Match.SeasonId == season.Id)
                    .OrderBy(m => m.Match.ResultSequence)
                    .ThenBy(m => m.Match.Id)
                    .ToArray();
                var unbound = related
                    .Where(m => m.Match.Ranked
                        && m.Match.SportId == sport
                        && m.Match.SeasonId is null)
                    .ToArray();
                var startedUnbound = unbound
                    .Where(m => m.Match.Kind != "WALKOVER"
                        && m.Diagnostic.Findings.Any(f => f.BlocksEvidence))
                    .ToArray();
                var observedWalkovers = unbound.Count(m => m.Match.Kind == "WALKOVER"
                    && m.Match.RecordedAt >= season.StartAt
                    && m.Match.RecordedAt < season.EndAt);
                var pending = bound.Count(m => m.Match.Status != "COMPLETED"
                    || m.History.Any(p => p.Result == "PENDING")) +
                    startedUnbound.Count(m => m.Diagnostic.Findings.Any(f => f.Code == DiagnosticCode.PENDING_MATCH));
                var activity = EmptySeasonSafety.Classify(
                    ee.Length,
                    bound.Length,
                    pending,
                    observedWalkovers,
                    bound.Count(m => m.Match.Kind == "FORFEIT"
                    && m.Match.Status == "COMPLETED"));
                if (season.Status == RankSeasonStatus.UPCOMING)
                {
                    Add(DiagnosticCode.NOT_YET_ACTIVATED, "UPCOMING has not established its enrollment baseline.");
                }
                else if (season.EnrollmentActivatedAt is null)
                {
                    Add(DiagnosticCode.MISSING_ACTIVATION_PROOF, "Season lacks the activation completion marker.");
                }
                if (startedUnbound.Length > 0)
                {
                    Add(DiagnosticCode.MISSING_SEASON_PROVENANCE, "Unbound/unverifiable ranked evidence in this Sport prevents Season readiness.");
                }
                if (pending > 0)
                {
                    Add(DiagnosticCode.PENDING_MATCH, "Pending or unbound ranked activity prevents finalization.");
                }
                if (season.Status != RankSeasonStatus.VOIDED
                    && EmptySeasonSafety.RequiresAdministrativePolicy(activity))
                {
                    Add(DiagnosticCode.EMPTY_SEASON, "Approved EMPTY_SEASON_VOID_V1 requires an authorized Admin decision after EndAt; no reset or automatic transition.");
                }
                foreach (var row in bound)
                {
                    foreach (var finding in row.Diagnostic.Findings.Where(x => x.BlocksEvidence))
                    {
                        f.Add(finding);
                    }
                }
                foreach (var row in unbound.Where(m => m.Match.Kind == "WALKOVER"))
                {
                    foreach (var finding in row.Diagnostic.Findings.Where(x => x.BlocksEvidence))
                    {
                        f.Add(finding);
                    }
                }
                var completed = bound.Where(m => m.Match.Status == "COMPLETED").ToArray();
                if (season.ResultSequence != completed.Length
                    || completed
                    .Where((
                    m,
                    i) => m.Match.ResultSequence != i + 1L)
                    .Any())
                {
                    Add(DiagnosticCode.MISSING_RESULT_SEQUENCE, "Committed sequence set is missing, duplicated, discontinuous or differs from the Season allocator.");
                }
                var receipts = bound
                    .Where(m => m.Match.Status == "COMPLETED")
                    .SelectMany(m => m.History.Select(h => new SequencedReceipt(
                    m.Match.ResultSequence ?? 0,
                    m.Match,
                    h)))
                    .ToArray();
                var players = new List<RankDiagnostic>();
                if (season.Status == RankSeasonStatus.VOIDED)
                {
                    var audit = voidAudits.SingleOrDefault(a => a.SeasonId == season.Id);
                    if (audit is null
                        || !audit.Matches(season)
                        || bound.Length != 0
                        || archives.Any(a => a.SeasonId == season.Id))
                    {
                        Add(DiagnosticCode.VOID_AUDIT_MISMATCH, "VOIDED must have one matching immutable decision, zero bound activity and no achievement snapshots.");
                    }
                    foreach (var e in ee)
                    {
                        var retained = new UserSportRank(e.UserId, e.SportId)
                        {
                            Id = e.UserSportRankId,
                            RatingPoints = e.InitialRating,
                            RankTier = e.InitialRankTier,
                            RankedMatches = e.BaselineRankedMatches,
                            Wins = e.BaselineWins,
                            Losses = e.BaselineLosses,
                            Draws = e.BaselineDraws
                        };
                        players.Add(AssessRank(
                            season,
                            retained,
                            e,
                            []) with
                        { ObservationBasis = "VOIDED_RETAINED_ENROLLMENT_BASELINE" });
                    }
                    if (!f.Any(x => x.BlocksEvidence))
                    {
                        f.Add(new(
                            DiagnosticCode.VOIDED_WITHOUT_RESET,
                            "Approved audited VOID retains Elo/counters/enrollment and has no reset snapshot.",
                            false));
                    }
                }
                else if (season.Status == RankSeasonStatus.CLOSED)
                {
                    var saved = archives
                        .Where(a => a.SeasonId == season.Id)
                        .OrderBy(a => a.FinalPosition)
                        .ToArray();
                    if (saved.Length != ee.Length || saved
                        .Where((a, i) => a.FinalPosition != i + 1)
                        .Any()
                        ||
                        !saved.Select(a => a.UserId).SequenceEqual(saved
                            .OrderByDescending(a => a.FinalRating)
                            .ThenBy(a => a.UserId)
                            .Select(a => a.UserId))
                        ||
                        saved.Any(a => a.ArchivedAt != season.ClosedAt
                            || a.NextSeasonInitialRating != SeasonRatingCalculator.Calculate(a.FinalRating)))
                    {
                        Add(DiagnosticCode.SNAPSHOT_MISMATCH, "Closed snapshots/count/order/time/reset contract does not match enrollment.");
                    }
                    foreach (var e in ee)
                    {
                        var live = rr.SingleOrDefault(r => r.Id == e.UserSportRankId);
                        var savedRow = saved.SingleOrDefault(a => a.UserId == e.UserId);
                        if (live is null || savedRow is null)
                        {
                            Add(DiagnosticCode.SNAPSHOT_MISMATCH, "A closed enrollment has no matching rank identity or snapshot.");
                            continue;
                        }
                        try
                        {
                            var historical = new UserSportRank(e.UserId, e.SportId)
                            {
                                Id = e.UserSportRankId,
                                RatingPoints = savedRow.FinalRating,
                                RankTier = savedRow.FinalTier,
                                RankedMatches = checked(e.BaselineRankedMatches + savedRow.RankedMatches),
                                Wins = checked(e.BaselineWins + savedRow.Wins),
                                Losses = checked(e.BaselineLosses + savedRow.Losses),
                                Draws = checked(e.BaselineDraws + savedRow.Draws)
                            };
                            players.Add(AssessRank(
                                season,
                                historical,
                                e,
                                receipts) with
                            { ObservationBasis = "IMMUTABLE_SEASON_SNAPSHOT" });
                        }
                        catch (OverflowException)
                        {
                            Add(DiagnosticCode.COUNTER_BASELINE_MISMATCH, "Snapshot plus baseline counters overflow the rank contract.");
                        }
                    }
                }
                else if (season.Status != RankSeasonStatus.UPCOMING)
                {
                    if (ee.Length != rr.Length)
                    {
                        Add(DiagnosticCode.MISSING_ENROLLMENT, "The current rank set differs from this Season's enrollment set.");
                    }
                    foreach (var rank in rr)
                    {
                        players.Add(AssessRank(
                            season,
                            rank,
                            ee.SingleOrDefault(e => e.UserId == rank.UserId),
                            receipts));
                    }
                }
                if (receipts.Any(r => players.All(p => p.UserId != r.History.UserId)))
                {
                    Add(DiagnosticCode.WRONG_SPORT_OR_ROSTER, "Receipt user has no corresponding Season/rank evidence.");
                }
                var consistent = !f.Any(x => x.BlocksEvidence)
                    && players.All(p => !p.Findings.Any(x => x.BlocksEvidence));
                var eligible = false;
                if (consistent && season.Status == RankSeasonStatus.CLOSING)
                {
                    eligible = await new MatchEvidenceCompletionGate(
                        context,
                        store,
                        validator).IsCompleteAsync(new(
                        season.Id,
                        season.SportId,
                        season.StartAt,
                        season.EndAt,
                        season.Version), token);
                    if (!eligible)
                    {
                        Add(DiagnosticCode.UNKNOWN_OR_UNVERIFIABLE, "Candidate gate disagrees with the inspection; hold for investigation.");
                        consistent = false;
                    }
                }
                if (consistent)
                {
                    f.Add(new(
                        DiagnosticCode.CLEAN,
                        "Season evidence is consistent; lifecycle and operational approval remain separate.",
                        false));
                }
                assessments.Add(new(
                    season.Id,
                    sport,
                    season.Status.ToString(),
                    season.Version,
                    season.EnrollmentActivatedAt,
                    season.ResultSequence,
                    ee.Length,
                    bound.Length,
                    observedWalkovers,
                    activity,
                    consistent,
                    eligible,
                    f.Distinct().ToArray(),
                    players));
            }
            var loose = new List<RankDiagnostic>();
            if (!ss.Any(s => s.Status is RankSeasonStatus.ACTIVE or RankSeasonStatus.CLOSING))
            {
                foreach (var r in rr)
                {
                    var last = ss
                        .Where(s => s.Status is RankSeasonStatus.CLOSED or RankSeasonStatus.VOIDED
                            && enrollments.Any(e => e.SeasonId == s.Id
                        && e.UserSportRankId == r.Id))
                        .OrderByDescending(s => s.SeasonNumber)
                        .FirstOrDefault();
                    var e = last is null ? null : enrollments.SingleOrDefault(e => e.SeasonId == last.Id
                        && e.UserId == r.UserId);
                    var saved = last is null ? null : archives.SingleOrDefault(a => a.SeasonId == last.Id
                        && a.UserId == r.UserId);
                    var facts = new List<DiagnosticFinding>();
                    if (last?.Status == RankSeasonStatus.VOIDED && e is not null)
                    {
                        facts.AddRange(RankReceiptEvidence.Assess(last, r, e, []));
                    }
                    else if (e is null || saved is null)
                    {
                        facts.Add(new(DiagnosticCode.UNKNOWN_OR_UNVERIFIABLE, "Current rank has no activated baseline or latest terminal evidence; inventory cannot assign its history."));
                    }
                    else
                    {
                        if (r.RatingPoints != saved.NextSeasonInitialRating
                            || r.RankTier != RankTierCalculator.Calculate(r.RatingPoints))
                        {
                            facts.Add(new(DiagnosticCode.RECEIPT_CHAIN_MISMATCH, "Live rating after closure differs from the latest reset snapshot."));
                        }
                        if ((long)r.RankedMatches != e.BaselineRankedMatches + (long)saved.RankedMatches
                            || (long)r.Wins != e.BaselineWins + (long)saved.Wins
                            ||
                            (long)r.Losses != e.BaselineLosses + (long)saved.Losses
                            || (long)r.Draws != e.BaselineDraws + (long)saved.Draws)
                        {
                            facts.Add(new(DiagnosticCode.COUNTER_BASELINE_MISMATCH, "Live cumulative counters after closure differ from the latest snapshot plus baseline."));
                        }
                        if (facts.Count == 0)
                        {
                            facts.Add(new(
                                DiagnosticCode.CLEAN,
                                "Live rank retains its latest reset rating and cumulative counters.",
                                false));
                        }
                    }
                    loose.Add(new(
                        r.Id,
                        r.UserId,
                        r.SportId,
                        e?.Id,
                        e?.EnrollmentSource.ToString(),
                        e?.InitialRating,
                        r.RatingPoints,
                        e is null ? null : [e.BaselineRankedMatches, e.BaselineWins, e.BaselineLosses, e.BaselineDraws],
                        [r.RankedMatches, r.Wins, r.Losses, r.Draws],
                        0,
                        facts)
                    {
                        ObservationBasis = "LIVE_OUTSIDE_ACTIVE_SEASON"
                    });
                }
            }
            var sf = new List<DiagnosticFinding>();
            var all = assessments.SelectMany(s => s.Findings.Concat(s.Ranks.SelectMany(r => r.Findings))).Concat(loose.SelectMany(r => r.Findings))
                .Concat(related.SelectMany(m => m.Diagnostic.Findings)).ToArray();
            var noData = ss.Length == 0 && rr.Length == 0 && related.Length == 0;
            var legacy = all.Any(f => IsLegacyProblem(f.Code));
            var readiness = noData ? "NOT_ESTABLISHED_NO_DATA" : legacy ? "BLOCKED_LEGACY_OR_INCONSISTENT" : all.Any(f => f.Code == DiagnosticCode.PENDING_MATCH) ? "BLOCKED_PENDING_MATCH" :
                all.Any(f => f.Code == DiagnosticCode.EMPTY_SEASON) ? "BLOCKED_EMPTY_SEASON_POLICY" : all.Any(f => f.BlocksEvidence) ? "NOT_YET_READY" : "EVIDENCE_CONSISTENT";
            if (noData)
            {
                sf.Add(new(DiagnosticCode.UNKNOWN_OR_UNVERIFIABLE, "No rank/Season/Match evidence has been observed for this Sport."));
            }
            if (legacy)
            {
                sf.Add(new(DiagnosticCode.UNKNOWN_OR_UNVERIFIABLE, "Legacy/inconsistent evidence requires review; no automatic reconciliation is authorized."));
            }
            if (readiness == "EVIDENCE_CONSISTENT")
            {
                sf.Add(new(
                    DiagnosticCode.CLEAN,
                    "Observed evidence is consistent; production promotion remains blocked by operational prerequisites.",
                    false));
            }
            results.Add(new(
                sport,
                noData ? "NO_DATA_OBSERVED" : legacy ? "LEGACY_OR_UNVERIFIABLE" : "FRESH_OR_EXPLAINED_CARRY_FORWARD",
                readiness,
                sf,
                assessments,
                loose,
                related
                .Select(m => m.Diagnostic)
                .ToArray()));
        }
        if (sportIds is not null && results.Count != sportIds.Distinct().Count())
        {
            throw new KeyNotFoundException("One or more requested Sports do not exist.");
        }
        await using var database = store.Command("SELECT DATABASE()");
        var name = Convert.ToString(await database.ExecuteScalarAsync(token)) ?? "UNKNOWN";
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(results))));
        var state = results.Count == 0 ? "NOT_ESTABLISHED_NO_DATA" : results.All(s => s.DataReadiness == "EVIDENCE_CONSISTENT") ? "EVIDENCE_CONSISTENT" :
            results.All(s => s.DataReadiness == "NOT_ESTABLISHED_NO_DATA") ? "NOT_ESTABLISHED_NO_DATA" : "BLOCKED_OR_UNPROVEN";
        return new(
            SeasonEnrollmentService.UtcNow(clock),
            name,
            "MYSQL_REPEATABLE_READ_READ_ONLY",
            sportIds is null,
            state,
            fingerprint,
            true,
            false,
            false,
            ["EMPTY_SEASON_VOID_V1 is approved; each VOID requires current Admin permission and locked evidence after EndAt.", "Clone rehearsal evidence is retained separately; this read-only report cannot certify its execution.", "Legacy classifications require deployment-specific review; local emptiness proves nothing about another installation.", "Runtime finalize remains UnavailableSeasonMatchCompletionGate."],
            results);
    }
    private static bool IsLegacyProblem(DiagnosticCode code) =>
        code is DiagnosticCode.MISSING_ACTIVATION_PROOF or DiagnosticCode.MISSING_ENROLLMENT or
        DiagnosticCode.MISSING_SEASON_PROVENANCE or DiagnosticCode.MISSING_RESULT_SEQUENCE or DiagnosticCode.RECEIPT_CHAIN_MISMATCH or DiagnosticCode.COUNTER_BASELINE_MISMATCH or
        DiagnosticCode.WRONG_SPORT_OR_ROSTER or DiagnosticCode.UNKNOWN_OR_UNVERIFIABLE or DiagnosticCode.SNAPSHOT_MISMATCH or DiagnosticCode.VOID_AUDIT_MISMATCH;
    private static RankDiagnostic AssessRank(
        RankSeason season,
        UserSportRank rank,
        UserSeasonEnrollment? enrollment,
        IReadOnlyList<SequencedReceipt> receipts)
    {
        var player = receipts.Where(r => r.History.UserId == rank.UserId).ToArray();
        return new(
            rank.Id,
            rank.UserId,
            rank.SportId,
            enrollment?.Id,
            enrollment?.EnrollmentSource.ToString(),
            enrollment?.InitialRating,
            rank.RatingPoints,
            enrollment is null ? null : [enrollment.BaselineRankedMatches, enrollment.BaselineWins, enrollment.BaselineLosses, enrollment.BaselineDraws],
            [rank.RankedMatches, rank.Wins, rank.Losses, rank.Draws],
            player.Length,
            RankReceiptEvidence.Assess(
                season,
                rank,
                enrollment,
                player));
    }
}
