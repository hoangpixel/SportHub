namespace SportHub.API.Services.Interfaces;

public sealed record SupportVenueOwnership(int VenueId, int OwnerUserId);
public sealed record SupportTournamentOwnership(
    int TournamentId,
    int CreatedByUserId,
    int? VenueId,
    int? VenueOwnerUserId)
{
    // Ownership evidence only, never permission/grant authorization.
    public bool IsOwnedBy(int userId) => userId > 0 && (CreatedByUserId == userId || VenueOwnerUserId == userId);
}

public interface ISupportResourceOwnershipReader
{
    Task<SupportVenueOwnership?> ReadVenueAsync(int venueId, CancellationToken token = default);
    Task<SupportTournamentOwnership?> ReadTournamentAsync(
        int tournamentId,
        CancellationToken token = default);
}
