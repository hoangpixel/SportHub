using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace SportHub.API.Entities;

[Table("match_sportsmanship")]
public sealed class MatchSportsmanshipConfirmation
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None), Column("match_id")]
    public int MatchId { get; set; }

    [Column("team1_penalty")]
    public int Team1Penalty { get; set; }

    [Column("team2_penalty")]
    public int Team2Penalty { get; set; }

    [Column("confirmed_at", TypeName = "datetime(6)")]
    public DateTime ConfirmedAt { get; set; }

    [Column("confirmed_by")]
    public int ConfirmedBy { get; set; }
}
