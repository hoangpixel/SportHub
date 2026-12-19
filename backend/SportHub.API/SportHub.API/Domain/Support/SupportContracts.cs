using SportHub.API.Enums;

namespace SportHub.API.Domain.Support;

public readonly record struct SupportScope
{
    public int? VenueId { get; }
    public int? TournamentId { get; }
    public bool IsGeneral => VenueId is null && TournamentId is null;
    public SupportScope(int? venueId, int? tournamentId)
    {
        if (venueId is <= 0 || tournamentId is <= 0 || venueId.HasValue && tournamentId.HasValue)
        {
            throw new ArgumentException("Support scope must be GENERAL, one venue or one tournament.");
        }
        VenueId = venueId;
        TournamentId = tournamentId;
    }
}

public static class SupportStatusContract
{
    public const string Open = "OPEN", Resolved = "RESOLVED", Closed = "CLOSED";
    public static string ToApi(ConversationStatus status) => status switch
    {
        ConversationStatus.Pending or ConversationStatus.InProgress => Open,
        ConversationStatus.Resolved => Resolved,
        ConversationStatus.Closed => Closed,
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };
    // Mapping only; this does not authorize a transition or decide its audit/reason.
    public static ConversationStatus ToStored(string status, int? assigneeId)
    {
        if (assigneeId is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(assigneeId));
        }
        return status switch
        {
            Open => assigneeId.HasValue ? ConversationStatus.InProgress : ConversationStatus.Pending,
            Resolved => ConversationStatus.Resolved,
            Closed => ConversationStatus.Closed,
            _ => throw new ArgumentException("Unknown support status.", nameof(status))
        };
    }
}
