using SportHub.API.Domain.Ranking;
using SportHub.API.Enums;

namespace SportHub.API.Entities;

public sealed class UserSeasonEnrollment
{
    private UserSeasonEnrollment() { }
    public UserSeasonEnrollment(int seasonId, int activationVersion, UserSportRank rank,
        SeasonEnrollmentSource source, DateTime enrolledAt)
    {
        RankSeasonRules.RequireUtc(enrolledAt, nameof(enrolledAt));
        if (seasonId <= 0 || activationVersion <= 0 || rank.Id <= 0 || rank.UserId <= 0 || rank.SportId <= 0 ||
            !ValidCounters(rank.RankedMatches, rank.Wins, rank.Losses, rank.Draws) ||
            rank.RankTier != RankTierCalculator.Calculate(rank.RatingPoints) || !Enum.IsDefined(source) ||
            (source == SeasonEnrollmentSource.LEGACY_CARRY_FORWARD ? rank.RankedMatches == 0 : rank.RankedMatches != 0))
        {
            throw new ArgumentException("Enrollment requires a consistent rank, counters and explicit source.");
        }
        SeasonId = seasonId;
        ActivationVersion = activationVersion;
        SportId = rank.SportId;
        UserId = rank.UserId;
        UserSportRankId = rank.Id;
        InitialRating = rank.RatingPoints;
        InitialRankTier = rank.RankTier;
        BaselineRankedMatches = rank.RankedMatches;
        BaselineWins = rank.Wins;
        BaselineLosses = rank.Losses;
        BaselineDraws = rank.Draws;
        EnrollmentSource = source;
        EnrolledAt = CreatedAt = enrolledAt;
    }
    public int Id { get; private set; }
    public int SeasonId { get; private set; }
    public int SportId { get; private set; }
    public int UserId { get; private set; }
    public int UserSportRankId { get; private set; }
    public int ActivationVersion { get; private set; }
    public int InitialRating { get; private set; }
    public RankTier InitialRankTier { get; private set; }
    public int BaselineRankedMatches { get; private set; }
    public int BaselineWins { get; private set; }
    public int BaselineLosses { get; private set; }
    public int BaselineDraws { get; private set; }
    public SeasonEnrollmentSource EnrollmentSource { get; private set; }
    public DateTime EnrolledAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public RankSeason? Season { get; private set; }
    public UserSportRank? Rank { get; private set; }
    public User? User { get; private set; }

    public static bool ValidCounters(int matches, int wins, int losses, int draws) =>
        matches >= 0 && wins >= 0 && losses >= 0 && draws >= 0 && (long)wins + losses + draws == matches;

    public bool Matches(
        RankSeason season,
        UserSportRank rank) =>
        SeasonId == season.Id && SportId == season.SportId &&
        season.EnrollmentActivatedAt is not null && EnrolledAt >= season.EnrollmentActivatedAt &&
        UserId == rank.UserId && UserSportRankId == rank.Id && SportId == rank.SportId && ActivationVersion > 0
        &&
        (season.Status == RankSeasonStatus.ACTIVE ? ActivationVersion == season.Version : ActivationVersion < season.Version)
        && EnrolledAt >= season.StartAt
        && EnrolledAt < season.EndAt
        &&
        CreatedAt == EnrolledAt
        && InitialRankTier == RankTierCalculator.Calculate(InitialRating)
        && Enum.IsDefined(EnrollmentSource)
        &&
        ValidCounters(BaselineRankedMatches, BaselineWins, BaselineLosses, BaselineDraws)
        &&
        (EnrollmentSource == SeasonEnrollmentSource.LEGACY_CARRY_FORWARD ? BaselineRankedMatches > 0 : BaselineRankedMatches == 0)
        &&
        rank.RankTier == RankTierCalculator.Calculate(rank.RatingPoints)
        &&
        ValidCounters(rank.RankedMatches, rank.Wins, rank.Losses, rank.Draws)
        &&
        rank.RankedMatches >= BaselineRankedMatches
        && rank.Wins >= BaselineWins
        && rank.Losses >= BaselineLosses
        && rank.Draws >= BaselineDraws;
}
