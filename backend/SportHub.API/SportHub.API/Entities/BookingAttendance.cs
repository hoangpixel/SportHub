using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities;

[Table("booking_attendance")]
public sealed class BookingAttendance
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None), Column("booking_detail_id")]
    public int BookingDetailId { get; set; }
    [Column("checked_in_at", TypeName = "datetime(6)")]
    public DateTime? CheckedInAt { get; set; }
    [Column("checked_in_by")]
    public int? CheckedInBy { get; set; }
    [Column("checked_out_at", TypeName = "datetime(6)")]
    public DateTime? CheckedOutAt { get; set; }
    [Column("checked_out_by")]
    public int? CheckedOutBy { get; set; }
    [Column("no_show_at", TypeName = "datetime(6)")]
    public DateTime? NoShowAt { get; set; }
    [Column("no_show_by")]
    public int? NoShowBy { get; set; }
}
