using SportHub.API.Domain.Ranking;
using SportHub.API.Enums;

namespace SportHub.API.Entities;

public sealed class RankSeason
{
    private RankSeason() { }

    public RankSeason(
        int sportId,
        int seasonNumber,
        string name,
        DateTime startAt,
        DateTime endAt,
        DateTime createdAt)
    {
        if (sportId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sportId));
        }
        if (seasonNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seasonNumber));
        }
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 150)
        {
            throw new ArgumentException("Season name must contain 1 to 150 characters.", nameof(name));
        }
        RankSeasonRules.RequireUtc(startAt, nameof(startAt));
        RankSeasonRules.RequireUtc(endAt, nameof(endAt));
        RankSeasonRules.RequireUtc(createdAt, nameof(createdAt));
        if (startAt >= endAt)
        {
            throw new ArgumentException("StartAt must precede EndAt.");
        }
        SportId = sportId;
        SeasonNumber = seasonNumber;
        Name = name.Trim();
        StartAt = startAt;
        EndAt = endAt;
        CreatedAt = createdAt;
    }

    public int Id { get; private set; }
    public int SportId { get; private set; }
    public int SeasonNumber { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public DateTime StartAt { get; private set; }
    public DateTime EndAt { get; private set; }
    public RankSeasonStatus Status { get; private set; } = RankSeasonStatus.UPCOMING;
    public decimal ResetRatio { get; private set; } = SeasonRatingCalculator.ResetRatio;
    public DateTime? ClosedAt { get; private set; }
    public DateTime? VoidedAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }
    // Application-managed token: MySQL TIMESTAMP is not SQL Server rowversion.
    public int Version { get; private set; } = 1;
    public long ResultSequence { get; private set; }
    public DateTime? EnrollmentActivatedAt { get; private set; }
    public void ActivateWithEnrollments(DateTime now)
    {
        if (EnrollmentActivatedAt is not null)
        {
            throw new InvalidOperationException("Enrollment activation proof already exists.");
        }
        TransitionTo(RankSeasonStatus.ACTIVE, now);
        EnrollmentActivatedAt = now;
    }
    public long AllocateResultSequence() => ResultSequence = checked(ResultSequence + 1);
    // Read-only completion preview: clone, never track/persist this projection.
    public RankSeason ProjectClosing(DateTime now)
    {
        if (Status != RankSeasonStatus.ACTIVE || now < EndAt || EnrollmentActivatedAt is null)
        {
            throw new InvalidOperationException("Season cannot close yet or has no activation proof.");
        }
        var copy = (RankSeason)MemberwiseClone();
        copy.TransitionTo(RankSeasonStatus.CLOSING, now);
        return copy;
    }
    public Sport? Sport { get; private set; }
    public ICollection<UserSeasonRankResult> Results { get; private set; } = new List<UserSeasonRankResult>();

    // Pure lifecycle rule. Persisting CLOSED belongs to the Phase 2 finalize transaction.
    public void TransitionTo(RankSeasonStatus next, DateTime changedAt)
    {
        RankSeasonRules.RequireUtc(changedAt, nameof(changedAt));
        RankSeasonRules.ValidateTransition(Status, next);
        if (next == RankSeasonStatus.VOIDED && !CanVoidAt(changedAt))
        {
            throw new InvalidOperationException("VOID requires an ended season with consistent activation evidence.");
        }
        var nextVersion = checked(Version + 1);
        Status = next;
        UpdatedAt = changedAt;
        ClosedAt = next == RankSeasonStatus.CLOSED ? changedAt : null;
        VoidedAt = next == RankSeasonStatus.VOIDED ? changedAt : null;
        Version = nextVersion;
    }

    internal bool CanVoidAt(DateTime at) => at >= EndAt && ResultSequence == 0 &&
        (Status == RankSeasonStatus.UPCOMING && EnrollmentActivatedAt is null && Version == 1 ||
         Status == RankSeasonStatus.CLOSING && EnrollmentActivatedAt is not null);
}
