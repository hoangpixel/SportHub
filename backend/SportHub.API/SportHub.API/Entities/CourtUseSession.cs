using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities;

[Table("court_use_sessions")]
public class CourtUseSession
{
    public int Id { get; set; }
    public int CourtId { get; set; }
    public int? ActiveCourtId { get; set; }
    public int BookingDetailId { get; set; }
    public int StartedByUserId { get; set; }
    public int? EndedByUserId { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime ScheduledEndAt { get; set; }
    public DateTime? EndedAt { get; set; }
    public Court Court { get; set; } = null!;
}
