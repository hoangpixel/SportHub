using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities;

[Table("venue_staff_assignments")]
public class VenueStaffAssignment
{
    public int VenueId { get; set; }
    public int UserId { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAt { get; set; }
    public Venue Venue { get; set; } = null!;
    public User User { get; set; } = null!;
}
