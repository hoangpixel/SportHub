namespace SportHub.API.Data.ReadModels;

// Query-only projection of the existing supplemental table; not a Tournament domain entity.
public sealed class SupportTournamentOwnershipRow
{
    public int Id { get; set; }
    public int CreatedByUserId { get; set; }
    public int? VenueId { get; set; }
}
