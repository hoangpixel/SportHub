namespace SportHub.API.Entities;

// Policy B reference permits one grant per operator/customer, not one per resource.
public sealed class SupportContactGrant
{
    public int Id { get; set; }
    public int OperatorId { get; set; }
    public int CustomerId { get; set; }
    public int GrantedByUserId { get; set; }
    public int? VenueId { get; set; }
    public int? TournamentId { get; set; }
    public string Reason { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
