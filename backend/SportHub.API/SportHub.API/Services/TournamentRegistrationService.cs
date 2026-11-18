using System.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed class TournamentRegistrationService(AppDbContext context, IHttpContextAccessor http)
{
    private ClaimsPrincipal User => http.HttpContext?.User ?? new ClaimsPrincipal();
    private int Viewer => VenueAccess.UserId(User) ?? throw new TournamentException(401, "Sign in to continue.");
    private bool Manager => User.Identity?.IsAuthenticated == true &&
        (User.HasClaim("permission", Permissions.ManageTournaments) || VenueAccess.IsAdmin(User));
    private bool CanManage(Tournament tournament) => Manager && (tournament.CreatedBy == VenueAccess.UserId(User) || VenueAccess.IsAdmin(User));
    public static DateTime LocalToday => DateTime.UtcNow.AddHours(7).Date;

    public void RequireManagement(Tournament tournament)
    {
        _ = Viewer;
        if (!CanManage(tournament)) throw new TournamentException(403, "You cannot manage this tournament.");
    }

    public async Task<Tournament> FindAsync(int id) => await context.Tournaments.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id)
        ?? throw new TournamentException(404, "Tournament not found.");

    public async Task<IDbContextTransaction?> BeginWriteAsync(int id)
    {
        if (!context.Database.IsRelational()) return null;
        var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await context.Tournaments.FromSqlInterpolated($"SELECT * FROM tournaments WHERE id = {id} FOR UPDATE").AsNoTracking().ToListAsync();
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public async Task<bool> HasBracketAsync(int id)
    {
        if (!context.Database.IsRelational()) return false;
        var connection = context.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await context.Database.OpenConnectionAsync();
        try
        {
            foreach (var table in new[] { "tournament_rounds", "matches" })
            {
                await using var check = connection.CreateCommand();
                check.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
                check.CommandText = "SELECT COUNT(*) FROM information_schema.columns WHERE table_schema = DATABASE() AND table_name = @table AND column_name = 'tournament_id'";
                var tableParameter = check.CreateParameter();
                tableParameter.ParameterName = "@table";
                tableParameter.Value = table;
                check.Parameters.Add(tableParameter);
                if (Convert.ToInt32(await check.ExecuteScalarAsync()) == 0) continue;
                await using var command = connection.CreateCommand();
                command.Transaction = check.Transaction;
                command.CommandText = $"SELECT COUNT(*) FROM {table} WHERE tournament_id = @id";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "@id";
                parameter.Value = id;
                command.Parameters.Add(parameter);
                if (Convert.ToInt32(await command.ExecuteScalarAsync()) > 0) return true;
            }
            return false;
        }
        finally
        {
            if (opened) await context.Database.CloseConnectionAsync();
        }
    }

    private async Task RequireUnlockedAsync(Tournament tournament)
    {
        if (tournament.Status != "UPCOMING" || await HasBracketAsync(tournament.Id))
            throw new TournamentException(409, "Registration/configuration is locked after bracket creation or tournament start.");
    }

    private async Task ValidateAsync(TournamentWriteRequest request)
    {
        RequestValidation.Validate(request);
        if (string.IsNullOrWhiteSpace(request.Name) || request.StartDate == default || request.EndDate == default ||
            request.RegistrationStart == default || request.RegistrationEnd == default ||
            request.StartDate != request.StartDate.Date || request.EndDate != request.EndDate.Date ||
            request.RegistrationStart != request.RegistrationStart.Date || request.RegistrationEnd != request.RegistrationEnd.Date ||
            request.StartDate > request.EndDate || request.RegistrationStart > request.RegistrationEnd ||
            request.RegistrationEnd > request.StartDate || request.EntryFee != decimal.Round(request.EntryFee, 2) ||
            request.Status is not ("UPCOMING" or "CANCELLED"))
            throw new TournamentException(400, "Invalid tournament dates, fee, name or status. Dates use Asia/Ho_Chi_Minh calendar days.");
        if (!await context.Sports.AnyAsync(s => s.Id == request.SportId && s.Status == "ACTIVE"))
            throw new TournamentException(400, "Choose an active sport.");
        if (request.VenueId.HasValue && !await context.Venues.AnyAsync(v => v.Id == request.VenueId && v.Status == "ACTIVE"))
            throw new TournamentException(400, "Choose an active venue.");
    }

    private static void Apply(Tournament tournament, TournamentWriteRequest request)
    {
        tournament.Name = request.Name.Trim();
        tournament.Description = request.Description?.Trim();
        tournament.SportId = request.SportId;
        tournament.VenueId = request.VenueId;
        tournament.StartDate = request.StartDate.Date;
        tournament.EndDate = request.EndDate.Date;
        tournament.RegistrationStart = request.RegistrationStart.Date;
        tournament.RegistrationEnd = request.RegistrationEnd.Date;
        tournament.MaxTeams = request.MaxTeams;
        tournament.EntryFee = request.EntryFee;
        tournament.Status = request.Status;
        tournament.MatchDurationMinutes = request.MatchDurationMinutes;
    }

    public async Task<TournamentDto> CreateAsync(TournamentWriteRequest request)
    {
        var viewer = Viewer;
        if (!Manager) throw new TournamentException(403, "MANAGE_TOURNAMENTS permission required.");
        await ValidateAsync(request);
        var tournament = new Tournament { CreatedBy = viewer };
        Apply(tournament, request);
        context.Tournaments.Add(tournament);
        await context.SaveChangesAsync();
        return await DetailsAsync(tournament.Id);
    }

    public async Task<TournamentDto> UpdateAsync(int id, TournamentWriteRequest request)
    {
        await using var transaction = await BeginWriteAsync(id);
        var tournament = await FindAsync(id);
        RequireManagement(tournament);
        await RequireUnlockedAsync(tournament);
        await ValidateAsync(request);
        if (request.MaxTeams < await context.TournamentTeams.CountAsync(t => t.TournamentId == id && t.RegistrationStatus == "APPROVED"))
            throw new TournamentException(409, "Capacity cannot be below the approved team count.");
        if (request.SportId != tournament.SportId && await context.TournamentTeams.AnyAsync(t => t.TournamentId == id))
            throw new TournamentException(409, "Sport cannot change after a team has registered.");
        Apply(tournament, request);
        tournament.UpdatedAt = DateTime.UtcNow;
        var tracked = context.Tournaments.Local.SingleOrDefault(t => t.Id == id);
        if (tracked == null) context.Tournaments.Update(tournament);
        else context.Entry(tracked).CurrentValues.SetValues(tournament);
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return await DetailsAsync(id);
    }

    private IQueryable<TournamentDto> Query() => context.Tournaments.AsNoTracking().OrderByDescending(t => t.Id).Select(t => new TournamentDto
    {
        Id = t.Id, Name = t.Name, Description = t.Description, SportId = t.SportId, SportName = t.Sport.Name,
        VenueId = t.VenueId, VenueName = t.Venue == null ? null : t.Venue.Name, CreatedBy = t.CreatedBy,
        StartDate = t.StartDate, EndDate = t.EndDate, RegistrationStart = t.RegistrationStart, RegistrationEnd = t.RegistrationEnd,
        MaxTeams = t.MaxTeams, EntryFee = t.EntryFee, Status = t.Status, BracketType = t.BracketType,
        MatchDurationMinutes = t.MatchDurationMinutes ?? t.Sport.DefaultMatchDurationMinutes,
        RegisteredTeamsCount = t.Teams.Count, ApprovedTeamsCount = t.Teams.Count(tt => tt.RegistrationStatus == "APPROVED"),
        IsRanked = t.IsRanked, MinRatingPoints = t.MinRatingPoints, MaxRatingPoints = t.MaxRatingPoints,
        RankEligibilityRule = t.RankEligibilityRule, BreakDurationMinutes = t.BreakDurationMinutes, AutoGenerateBracket = t.AutoGenerateBracket
    });

    public async Task<List<TournamentDto>> ListAsync()
    {
        var results = await Query().ToListAsync();
        foreach (var result in results) result.CanManage = Manager && (result.CreatedBy == VenueAccess.UserId(User) || VenueAccess.IsAdmin(User));
        return results;
    }

    public async Task<TournamentDto> DetailsAsync(int id)
    {
        var result = await Query().SingleOrDefaultAsync(t => t.Id == id) ?? throw new TournamentException(404, "Tournament not found.");
        result.CanManage = Manager && (result.CreatedBy == VenueAccess.UserId(User) || VenueAccess.IsAdmin(User));
        result.RegistrationLocked = result.Status != "UPCOMING" || await HasBracketAsync(id);
        return result;
    }

    private IQueryable<Team> CaptainTeams(int viewer) => context.Teams.Where(t => t.Status == "ACTIVE" &&
        (t.OwnerUserId == viewer || t.Members.Any(m => m.UserId == viewer && m.Status == "ACTIVE" && m.TeamRole == "CAPTAIN")));

    public async Task<object> EligibleTeamsAsync(int id)
    {
        var viewer = Viewer;
        var tournament = await FindAsync(id);
        return await CaptainTeams(viewer).Where(t => t.SportId == tournament.SportId)
            .Select(t => new { t.Id, t.Name, t.SportId }).ToListAsync();
    }

    public async Task<TournamentRegistrationDto> RegisterAsync(int id, int teamId)
    {
        var viewer = Viewer;
        if (!User.HasClaim("permission", Permissions.RegisterTournament) && !VenueAccess.IsAdmin(User))
            throw new TournamentException(403, "REGISTER_TOURNAMENT permission required.");
        await using var transaction = await BeginWriteAsync(id);
        var tournament = await FindAsync(id);
        await RequireUnlockedAsync(tournament);
        if (!tournament.RegistrationStart.HasValue || !tournament.RegistrationEnd.HasValue ||
            LocalToday < tournament.RegistrationStart.Value.Date || LocalToday > tournament.RegistrationEnd.Value.Date)
            throw new TournamentException(409, "Registration is not open.");
        var team = await CaptainTeams(viewer).SingleOrDefaultAsync(t => t.Id == teamId)
            ?? throw new TournamentException(403, "Only the active team's owner/captain can register it.");
        if (team.SportId != tournament.SportId) throw new TournamentException(400, "Team sport does not match the tournament.");
        if (await context.TournamentTeams.AnyAsync(t => t.TournamentId == id && t.TeamId == teamId))
            throw new TournamentException(409, "This team has already registered.");
        if (await context.TournamentTeams.CountAsync(t => t.TournamentId == id && t.RegistrationStatus == "APPROVED") >= tournament.MaxTeams)
            throw new TournamentException(409, "The tournament is full.");
        var registration = new TournamentTeam { TournamentId = id, TeamId = teamId };
        context.TournamentTeams.Add(registration);
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return new() { Id = registration.Id, TournamentId = id, TeamId = teamId, TeamName = team.Name,
            RegistrationStatus = registration.RegistrationStatus, RegisteredAt = registration.RegisteredAt };
    }

    private IQueryable<TournamentRegistrationDto> Registrations(int id) => context.TournamentTeams.AsNoTracking()
        .Where(t => t.TournamentId == id).OrderBy(t => t.SeedNumber).ThenBy(t => t.Id)
        .Select(t => new TournamentRegistrationDto { Id = t.Id, TournamentId = t.TournamentId, TeamId = t.TeamId,
            TeamName = t.Team.Name, RegistrationStatus = t.RegistrationStatus, SeedNumber = t.SeedNumber, RegisteredAt = t.RegisteredAt });

    public async Task<List<TournamentRegistrationDto>> RegistrationsAsync(int id)
    {
        var viewer = Viewer;
        var tournament = await FindAsync(id);
        if (CanManage(tournament)) return await Registrations(id).ToListAsync();
        var ownTeams = context.Teams.Where(t => t.OwnerUserId == viewer || t.Members.Any(m => m.UserId == viewer && m.Status == "ACTIVE")).Select(t => t.Id);
        return await Registrations(id).Where(t => ownTeams.Contains(t.TeamId)).ToListAsync();
    }

    public async Task<List<TournamentRegistrationDto>> ApprovedTeamsAsync(int id)
    {
        await FindAsync(id);
        return await Registrations(id).Where(t => t.RegistrationStatus == "APPROVED").ToListAsync();
    }

    public async Task<TournamentRegistrationDto> ReviewAsync(int id, int registrationId, string status)
    {
        if (status is not ("APPROVED" or "REJECTED")) throw new TournamentException(400, "Choose APPROVED or REJECTED.");
        await using var transaction = await BeginWriteAsync(id);
        var tournament = await FindAsync(id);
        RequireManagement(tournament);
        await RequireUnlockedAsync(tournament);
        var registration = await context.TournamentTeams.AsNoTracking().SingleOrDefaultAsync(t => t.TournamentId == id && t.Id == registrationId)
            ?? throw new TournamentException(404, "Registration not found in this tournament.");
        if (registration.RegistrationStatus != "PENDING") throw new TournamentException(409, "This registration has already been reviewed.");
        if (status == "APPROVED")
        {
            if (!await context.Teams.AnyAsync(t => t.Id == registration.TeamId && t.SportId == tournament.SportId && t.Status == "ACTIVE"))
                throw new TournamentException(409, "The team is no longer active or has changed sport.");
            if (await context.TournamentTeams.CountAsync(t => t.TournamentId == id && t.RegistrationStatus == "APPROVED") >= tournament.MaxTeams)
                throw new TournamentException(409, "The tournament is full.");
        }
        registration.RegistrationStatus = status;
        var tracked = context.TournamentTeams.Local.SingleOrDefault(t => t.Id == registrationId);
        if (tracked == null) context.TournamentTeams.Update(registration);
        else context.Entry(tracked).CurrentValues.SetValues(registration);
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return await Registrations(id).SingleAsync(t => t.Id == registrationId);
    }
}
