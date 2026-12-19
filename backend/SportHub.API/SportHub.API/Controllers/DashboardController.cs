using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using SportHub.API.Data;
using SportHub.API.Helpers;
using Microsoft.EntityFrameworkCore;

namespace SportHub.API.Controllers;

[ApiController, Authorize, Route("api/dashboard")]
public sealed class DashboardController(DashboardService dashboard) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(string range = "7d", CancellationToken token = default)
    {
        try
        {
            return Ok(await dashboard.ReadAsync(User, range, token));
        }
        catch (BookingRequestException e)
        {
            return StatusCode(e.StatusCode, new { message = e.Message });
        }
    }

    [HttpGet("competition")]
    public async Task<IActionResult> Competition(
        [FromServices] AppDbContext db,
        [FromServices] IImageStorageService storage,
        [FromServices] TimeProvider clock,
        CancellationToken token)
    {
        if (VenueAccess.UserId(User) is not int userId ||
            !(VenueAccess.IsAdmin(User) || VenueAccess.HasRole(User, "OWNER") || VenueAccess.HasRole(User, "STAFF")))
        {
            return Forbid();
        }
        var canViewMatches = User.HasClaim("permission", Permissions.ViewMatches)
            || User.HasClaim("permission", Permissions.ManageMatches);
        var canViewTournaments = User.HasClaim("permission", Permissions.ViewTournaments);
        var canViewTeams = User.HasClaim("permission", Permissions.ViewTeams);
        if (!(canViewMatches || canViewTournaments || canViewTeams))
        {
            return Forbid();
        }
        var now = clock.GetUtcNow().UtcDateTime;
        var today = now.AddHours(7).Date;
        var admin = VenueAccess.IsAdmin(User);
        var ownerEntitled = admin || !VenueAccess.HasRole(User, "OWNER") ||
            await ContractVenueScope.HasOwnerEntitlement(db, userId, now, token);
        var venueIds = VenueAccess.OperationalVenues(db, User)
            .Where(venue => ownerEntitled)
            .Select(venue => venue.Id);
        var tournaments = canViewTournaments
            ? await db.Database.SqlQuery<DashboardTournament>($"""
                SELECT t.id AS Id, t.name AS Name, t.venue_id AS VenueId, t.status AS Status,
                       t.start_date AS StartDate, t.end_date AS EndDate, COALESCE(t.max_teams, 0) AS MaxTeams,
                       (SELECT COUNT(*) FROM tournament_teams tt WHERE tt.tournament_id=t.id AND tt.registration_status='APPROVED') AS ApprovedTeams
                FROM tournaments t
                WHERE t.status IN ('UPCOMING','REGISTRATION_OPEN','REGISTRATION_CLOSED','ONGOING','PAUSED') AND t.end_date >= {today}
                """)
                .Where(row => admin || row.VenueId.HasValue && venueIds.Contains(row.VenueId.Value))
                .OrderBy(row => row.StartDate)
                .ThenBy(row => row.Id)
                .Take(10)
                .ToListAsync(token) : [];
        var matches = canViewMatches
            ? await db.Database.SqlQuery<DashboardLiveMatch>($"""
                SELECT m.id AS Id, m.tournament_id AS TournamentId, t.name AS TournamentName,
                       COALESCE(c.venue_id,t.venue_id) AS VenueId, c.name AS CourtName, m.actual_start_at AS ActualStartAt,
                       m.scheduled_start_at AS ScheduledStartAt, h.Id AS Team1Id, h.Name AS Team1Name, h.LogoUrl AS Team1LogoUrl,
                       a.Id AS Team2Id, a.Name AS Team2Name, a.LogoUrl AS Team2LogoUrl,
                       m.team1_score AS Team1Score, m.team2_score AS Team2Score
                FROM matches m JOIN tournaments t ON t.id=m.tournament_id
                LEFT JOIN courts c ON c.id=m.court_id
                LEFT JOIN tournament_teams hr ON hr.id=m.tournament_team1_id LEFT JOIN teams h ON h.Id=hr.team_id
                LEFT JOIN tournament_teams ar ON ar.id=m.tournament_team2_id LEFT JOIN teams a ON a.Id=ar.team_id
                WHERE m.status='IN_PROGRESS'
                """)
                .Where(row => admin || row.VenueId.HasValue && venueIds.Contains(row.VenueId.Value))
                .OrderByDescending(row => row.ActualStartAt)
                .ThenBy(row => row.Id)
                .ToListAsync(token) : [];
        var teams = canViewTeams
            ? await db.Database.SqlQuery<DashboardCompetitionTeam>($"""
                SELECT team.Id AS Id, team.Name AS Name, team.LogoUrl AS LogoUrl, t.venue_id AS VenueId
                FROM tournament_teams tt JOIN teams team ON team.Id=tt.team_id JOIN tournaments t ON t.id=tt.tournament_id
                WHERE tt.registration_status='APPROVED' AND t.status IN ('REGISTRATION_OPEN','REGISTRATION_CLOSED','ONGOING','PAUSED')
                    AND t.end_date >= {today}
                """)
                .Where(row => admin || row.VenueId.HasValue && venueIds.Contains(row.VenueId.Value))
                .Select(row => new
                {
                    row.Id,
                    row.Name,
                    row.LogoUrl
                })
                .Distinct()
                .OrderBy(row => row.Name)
                .ThenBy(row => row.Id)
                .Take(9)
                .ToListAsync(token) : [];
        return Ok(new
        {
            Tournaments = tournaments,
            Matches = matches.Select(match => new
            {
                match.Id,
                match.TournamentId,
                match.TournamentName,
                match.CourtName,
                match.ScheduledStartAt,
                ActualStartAt = match.ActualStartAt is { } start ? DateTime.SpecifyKind(start, DateTimeKind.Utc) : (DateTime?)null,
                match.Team1Name,
                match.Team2Name,
                match.Team1Score,
                match.Team2Score,
                Team1LogoUrl = match.Team1Id is int home ? storage.GetReadUrl(match.Team1LogoUrl, $"teams/{home}") : null,
                Team2LogoUrl = match.Team2Id is int away ? storage.GetReadUrl(match.Team2LogoUrl, $"teams/{away}") : null
            }),
            Teams = teams.Select(team => new
            {
                team.Id,
                team.Name,
                LogoUrl = storage.GetReadUrl(team.LogoUrl, $"teams/{team.Id}")
            })
        });
    }

    private sealed record DashboardTournament(int Id, string Name, int? VenueId, string Status,
        DateTime StartDate, DateTime EndDate, int MaxTeams, long ApprovedTeams);
    private sealed record DashboardLiveMatch(
        int Id,
        int TournamentId,
        string TournamentName,
        int? VenueId,
        string? CourtName,
        DateTime? ActualStartAt,
        DateTime? ScheduledStartAt,
        int? Team1Id,
        string? Team1Name,
        string? Team1LogoUrl,
        int? Team2Id,
        string? Team2Name,
        string? Team2LogoUrl,
        int? Team1Score,
        int? Team2Score);
    private sealed record DashboardCompetitionTeam(int Id, string Name, string? LogoUrl, int? VenueId);
}
