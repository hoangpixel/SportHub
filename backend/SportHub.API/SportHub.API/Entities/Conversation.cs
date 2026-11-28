using SportHub.API.Enums;
namespace SportHub.API.Entities
{
    public class Conversation
    {
        public int Id { get; set; }
        public int CustomerId { get; set; }
        public User? Customer { get; set; }
        public int? AssignedStaffId { get; set; }
        public User? AssignedStaff { get; set; }
        public string? Subject { get; set; }
        public int? VenueId { get; set; }
        public int? TournamentId { get; set; }
        public int? InitiatedByUserId { get; set; }
        public DateTime? LastMessageAt { get; set; }
        public DateTime? AssignedAt { get; set; }
        public DateTime? ResolvedAt { get; set; }
        public DateTime? ClosedAt { get; set; }
        // Application increments within the locked workflow in N3.3. Not a MySQL rowversion.
        public long Version { get; set; }
        public ConversationStatus Status { get; set; }
            = ConversationStatus.Pending;
        public DateTime CreatedAt { get; set; } 
            = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; }
            = DateTime.UtcNow;
        public ICollection<Message> Messages { get; set; }
            = new List<Message>();
    }
}
