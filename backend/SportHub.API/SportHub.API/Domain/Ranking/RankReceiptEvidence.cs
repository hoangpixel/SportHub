using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories;

namespace SportHub.API.Domain.Ranking;

public sealed record SequencedReceipt(long Sequence, MatchRecord Match, MatchHistory History);
public static class RankReceiptEvidence
{
    public static IReadOnlyList<DiagnosticFinding> Assess(RankSeason season, UserSportRank rank,
        UserSeasonEnrollment? enrollment, IReadOnlyList<SequencedReceipt> source)
    {
        var findings = new List<DiagnosticFinding>();
        void Add(DiagnosticCode code, string detail) => findings.Add(new(code, detail));
        if (enrollment is null)
        {
            Add(DiagnosticCode.MISSING_ENROLLMENT, "No enrollment for this rank and Season.");
            return findings;
        }
        if (enrollment.SeasonId != season.Id
            || enrollment.SportId != season.SportId
            || rank.SportId != season.SportId
            ||
            enrollment.UserSportRankId != rank.Id
            || enrollment.UserId != rank.UserId)
        {
            Add(DiagnosticCode.WRONG_SPORT_OR_ROSTER, "Enrollment/Season/rank identity or Sport differs.");
        }
        if (season.EnrollmentActivatedAt is null)
        {
            Add(DiagnosticCode.MISSING_ACTIVATION_PROOF, "Activation completion proof is absent.");
        }
        if (!UserSeasonEnrollment.ValidCounters(rank.RankedMatches, rank.Wins, rank.Losses, rank.Draws)
            ||
            !UserSeasonEnrollment.ValidCounters(
                enrollment.BaselineRankedMatches,
                enrollment.BaselineWins,
                enrollment.BaselineLosses,
                enrollment.BaselineDraws)
            ||
            rank.RankedMatches < enrollment.BaselineRankedMatches
            || rank.Wins < enrollment.BaselineWins
            || rank.Losses < enrollment.BaselineLosses
            || rank.Draws < enrollment.BaselineDraws)
        {
            Add(DiagnosticCode.COUNTER_BASELINE_MISMATCH, "Observed counters are inconsistent or precede their baseline.");
        }
        if (rank.RankTier != RankTierCalculator.Calculate(rank.RatingPoints))
        {
            Add(DiagnosticCode.RECEIPT_CHAIN_MISMATCH, "Observed rating and tier differ.");
        }
        if (!enrollment.Matches(season, rank) && findings.Count == 0)
        {
            Add(DiagnosticCode.UNKNOWN_OR_UNVERIFIABLE, "Enrollment source, version, tier or time contract is invalid.");
        }
        var receipts = source.OrderBy(r => r.Sequence).ToArray();
        if ((long)rank.RankedMatches - enrollment.BaselineRankedMatches != receipts.Count(p => p.History.Result is "WIN" or "LOSS" or "DRAW")
            ||
            (long)rank.Wins - enrollment.BaselineWins != receipts.Count(p => p.History.Result == "WIN")
            ||
            (long)rank.Losses - enrollment.BaselineLosses != receipts.Count(p => p.History.Result == "LOSS")
            ||
            (long)rank.Draws - enrollment.BaselineDraws != receipts.Count(p => p.History.Result == "DRAW"))
        {
            Add(DiagnosticCode.COUNTER_BASELINE_MISMATCH, "Season-only counter differences do not match rated receipts.");
        }
        var rating = enrollment.InitialRating;
        foreach (var receipt in receipts)
        {
            if (receipt.Match.StartedAt is null
                || receipt.Match.StartedAt < enrollment.EnrolledAt
                || receipt.Match.StartVersion < enrollment.ActivationVersion
                ||
                receipt.History.Before != rating
                || receipt.History.After is null)
            {
                Add(DiagnosticCode.RECEIPT_CHAIN_MISMATCH, "A receipt does not connect to its baseline/previous rating or enrollment provenance.");
            }
            if (receipt.History.After is not null)
            {
                rating = receipt.History.After.Value;
            }
        }
        if (rating != rank.RatingPoints)
        {
            Add(DiagnosticCode.RECEIPT_CHAIN_MISMATCH, "Final receipt or no-match baseline does not equal the observed rating.");
        }
        if (findings.Count == 0)
        {
            findings.Add(new(
                enrollment.EnrollmentSource == SeasonEnrollmentSource.LEGACY_CARRY_FORWARD ? DiagnosticCode.LEGACY_BASELINE_OBSERVED : DiagnosticCode.CLEAN,
                "Enrollment and rating/counter chain are consistent.",
                false));
        }
        return findings.Distinct().ToArray();
    }
}
