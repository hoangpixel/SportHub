using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Domain.Ranking;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed record TournamentRegistrationState(int Id, int TournamentId, int TeamId, string Status,
    int? RosterCount, string? RosterHash, IReadOnlyList<int>? NominatedUserIds = null,
    IReadOnlyList<TournamentRegistrationPlayer>? FrozenRoster = null, int? ReviewedBy = null,
    DateTime? ReviewedAt = null, DateTime? FrozenAt = null, string? TeamName = null,
    IReadOnlyList<TournamentNominee>? Nominees = null);
public sealed record TournamentRegistrationPlayer(
    int UserId,
    int RatingPointsSnapshot,
    string RankTierSnapshot);
public sealed record TournamentNominee(int UserId, string Name);
public sealed record TournamentEligibleMember(int UserId, string Name, string TeamRole);
public sealed record TournamentEligibleTeam(
    int Id,
    string Name,
    string RepresentativeRole,
    IReadOnlyList<TournamentEligibleMember> Members);
public sealed record TournamentDefinition(int Id, int SportId, string Status, DateTime Start, DateTime End,
    DateTime? RegistrationStart, DateTime? RegistrationEnd, bool Ranked, int MaxTeams, string BracketType,
    string? CancellationReason = null, int? MatchDurationMinutes = null);

public sealed class TournamentRegistrationService(
    AppDbContext context,
    MatchIntegrationRepository sql,
    TimeProvider clock,
    IImageStorageService imageStorage)
{
    public const string RegistrationPolicy = "REGISTER_OR_MANAGE_TOURNAMENT";
    internal const string MatchDurationLockedSql = """
        SELECT 1 FROM matches WHERE tournament_id={0} AND (
            court_id IS NOT NULL OR scheduled_start_at IS NOT NULL OR scheduled_end_at IS NOT NULL
            OR actual_start_at IS NOT NULL OR actual_end_at IS NOT NULL OR status <> 'SCHEDULED')
        """;

    internal static bool MayEditMatchDuration(string status) =>
        status is "DRAFT" or "UPCOMING" or "REGISTRATION_OPEN" or "REGISTRATION_CLOSED" or "ONGOING" or "PAUSED";
    private DateTime Now
    {
        get
        {
            var value = clock.GetUtcNow().UtcDateTime;
            return new(value.Ticks - value.Ticks % 10, DateTimeKind.Utc);
        }
    }
    private DateTime Today => clock.GetUtcNow().UtcDateTime.AddHours(7).Date;

    private Task<bool> Has(
        int actor,
        string permission,
        CancellationToken token) =>
        context.Users.AnyAsync(u =>
        u.Id == actor
            && u.Status == UserStatus.Active
            && u.UserRoles.Any(ur => ur.Role.RolePermissions.Any(p => p.Permission.Name == permission)), token);
    private async Task RequireManager(int actor, CancellationToken token)
    {
        if (!await Has(actor, Permissions.ManageTournaments, token))
        {
            throw new TeamException(403, "MANAGE_TOURNAMENTS required.");
        }
    }
    private async Task RequireRegistrant(int actor, Team team, CancellationToken token)
    {
        if (!await Has(actor, Permissions.RegisterTournament, token) ||
            (!await RepresentedTeams(actor).AnyAsync(candidate => candidate.Id == team.Id, token) &&
             !await Has(actor, Permissions.ManageTournaments, token)))
        {
            throw new TeamException(403, "Chỉ chủ đội hoặc đội trưởng đang hoạt động có quyền đăng ký giải mới được đề cử đội hình.");
        }
    }

    private IQueryable<Team> RepresentedTeams(int actor) => context.Teams.AsNoTracking().Where(team =>
        team.OwnerUserId == actor || team.Members.Any(member =>
            member.UserId == actor && member.Status == "ACTIVE" && member.TeamRole == "CAPTAIN"));

    public async Task<TournamentDefinition?> ReadAsync(
        int tournamentId,
        bool locked = false,
        CancellationToken token = default)
    {
        await context.Database.OpenConnectionAsync(token);
        await using var command = sql.Command("""
            SELECT id,sport_id,status,start_date,end_date,registration_start,registration_end,is_ranked,max_teams,bracket_type,cancellation_reason,match_duration_minutes
            FROM tournaments WHERE id=@id
            """ + (locked ? " FOR UPDATE" : ""), ("@id", tournamentId));
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token))
        {
            return null;
        }
        return new(
            reader.GetInt32(0),
            reader.GetInt32(1),
            reader.GetString(2),
            reader.GetDateTime(3),
            reader.GetDateTime(4),
            reader.IsDBNull(5) ? null : reader.GetDateTime(5),
            reader.IsDBNull(6) ? null : reader.GetDateTime(6),
            reader.GetBoolean(7),
            reader.IsDBNull(8) ? 0 : reader.GetInt32(8),
            reader.GetString(9),
            reader.IsDBNull(10) ? null : reader.GetString(10),
            reader.IsDBNull(11) ? null : reader.GetInt32(11));
    }

    private void ValidateDefinition(CreateTournamentRequest request)
    {
        RequestValidation.Validate(request);
        ValidateImageUrl(request.ImageUrl);
        if (string.IsNullOrWhiteSpace(request.Name) || decimal.Round(request.EntryFee, 2) != request.EntryFee
            ||
            request.BracketType != "SINGLE_ELIMINATION"
            || !SportHub.API.Domain.Tournament.TournamentEngine.Supports(request.MaxTeams)
            || request.Options is null
            || !Enum.IsDefined(request.Options.FourTeams)
            || !Enum.IsDefined(request.Options.TwelveTeams)
            || !Enum.IsDefined(request.Options.TieBreaker)
            ||
            request.EndDate!.Value.Date < request.StartDate!.Value.Date
            ||
            request.RegistrationStart!.Value.Date > request.RegistrationEnd!.Value.Date
            ||
            request.RegistrationEnd.Value.Date > request.StartDate.Value.Date)
        {
            throw new ArgumentException("Use a supported team capacity, format options, and valid registration dates.");
        }
    }

    private async Task ValidateVenue(int? venueId, CancellationToken token)
    {
        if (venueId.HasValue && !await context.Venues.AnyAsync(venue => venue.Id == venueId.Value, token))
        {
            throw new ArgumentException("Địa điểm thi đấu không tồn tại.");
        }
    }

    public async Task<int> CreateAsync(
        CreateTournamentRequest request,
        int actor,
        CancellationToken token = default)
    {
        ValidateDefinition(request);
        ValidateStartDate(request.StartDate!.Value);
        EnsureClean();
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, request.SportId, token);
            await RequireManager(actor, token);
            var duration = await context.Sports.AsNoTracking()
                .Where(s => s.Id == request.SportId && s.Status == "ACTIVE")
                .Select(s => (int?)s.DefaultMatchDurationMinutes).SingleOrDefaultAsync(token);
            if (duration is null)
            {
                throw new ConflictException("Sport must be ACTIVE.");
            }
            if (duration is < 1 or > 1440)
            {
                throw new ConflictException("Thời lượng trận của môn thể thao phải từ 1 đến 1440 phút.");
            }
            await ValidateVenue(request.VenueId, token);
            await sql.ExecuteAsync(
                """
                INSERT INTO tournaments(sport_id,created_by,name,description,venue_id,start_date,end_date,registration_start,registration_end,
                    max_teams,entry_fee,match_duration_minutes,bracket_type,is_ranked,status,auto_generate_bracket,created_at,format_options,image_url)
                VALUES(@sport,@actor,@name,@description,@venue,@start,@end,@regStart,@regEnd,@max,@fee,@duration,'SINGLE_ELIMINATION',@ranked,'DRAFT',0,@now,@options,NULLIF(@image,''))
                """,
                ("@sport", request.SportId),
                ("@actor", actor),
                ("@name", request.Name.Trim()),
                ("@description", request.Description),
                ("@image", request.ImageUrl),
                ("@venue", request.VenueId),
                ("@fee", request.EntryFee),
                ("@duration", duration),
                ("@start", request.StartDate!.Value.Date),
                ("@end", request.EndDate!.Value.Date),
                ("@regStart", request.RegistrationStart!.Value.Date),
                ("@regEnd", request.RegistrationEnd!.Value.Date),
                ("@max", request.MaxTeams),
                ("@options", System.Text.Json.JsonSerializer.Serialize(request.Options)),
                ("@ranked", request.IsRanked),
                ("@now", Now));
            var id = await LastId(token);
            await transaction.CommitAsync(token);
            return id;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public Task<TournamentDefinition> UpdateAsync(
        int id,
        CreateTournamentRequest request,
        int actor,
        CancellationToken token = default)
    {
        ValidateDefinition(request);
        return WriteAsync(
            id,
            async tournament =>
        {
            await RequireManager(actor, token);
            if (tournament.Status != "DRAFT" || tournament.SportId != request.SportId)
            {
                throw new ConflictException("Only DRAFT fields may change; Sport is fixed.");
            }
            if (request.StartDate!.Value.Date != tournament.Start.Date)
            {
                ValidateStartDate(request.StartDate.Value);
            }
            if (request.MatchDurationMinutes is int duration && duration != tournament.MatchDurationMinutes)
            {
                await RequireEditableMatchDuration(tournament, token);
            }
            await ValidateVenue(request.VenueId, token);
            await sql.ExecuteAsync(
                """
                UPDATE tournaments SET name=@name,description=@description,venue_id=@venue,entry_fee=@fee,match_duration_minutes=COALESCE(@duration,match_duration_minutes),
                    start_date=@start,end_date=@end,registration_start=@regStart,
                    registration_end=@regEnd,max_teams=@max,format_options=@options,is_ranked=@ranked,
                    image_url=CASE WHEN @image IS NULL THEN image_url ELSE NULLIF(@image,'') END,updated_at=@now WHERE id=@id
                """,
                ("@name", request.Name.Trim()),
                ("@start", request.StartDate!.Value.Date),
                ("@end", request.EndDate!.Value.Date),
                ("@description", request.Description),
                ("@image", request.ImageUrl),
                ("@venue", request.VenueId),
                ("@fee", request.EntryFee),
                ("@duration", request.MatchDurationMinutes),
                ("@regStart", request.RegistrationStart!.Value.Date),
                ("@regEnd", request.RegistrationEnd!.Value.Date),
                ("@max", request.MaxTeams),
                ("@options", System.Text.Json.JsonSerializer.Serialize(request.Options)),
                ("@ranked", request.IsRanked),
                ("@now", Now),
                ("@id", id));
            return (await ReadAsync(id, token: token))!;
        },
            token);
    }

    public Task UpdateImageAsync(
        int id,
        UpdateTournamentImageRequest request,
        int actor,
        CancellationToken token = default)
    {
        RequestValidation.Validate(request);
        ValidateImageUrl(request.ImageUrl);
        return WriteAsync(id, async tournament =>
        {
            await RequireManager(actor, token);
            await sql.ExecuteAsync("UPDATE tournaments SET image_url=NULLIF(@image,''),updated_at=@now WHERE id=@id",
                ("@image", request.ImageUrl), ("@now", Now), ("@id", tournament.Id));
            return true;
        }, token);
    }

    private static void ValidateImageUrl(string? imageUrl)
    {
        if (!string.IsNullOrEmpty(imageUrl) &&
            (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) ||
             uri.Scheme is not ("http" or "https") || string.IsNullOrEmpty(uri.Host)))
        {
            throw new ArgumentException("URL ảnh phải bắt đầu bằng http:// hoặc https://.");
        }
    }

    private void ValidateStartDate(DateTime startDate)
    {
        if (startDate.Date < Today)
        {
            throw new ArgumentException("Ngày bắt đầu giải không được ở trong quá khứ.");
        }
    }

    public Task UpdateMatchDurationAsync(
        int id,
        UpdateTournamentMatchDurationRequest request,
        int actor,
        CancellationToken token = default)
    {
        RequestValidation.Validate(request);
        return WriteAsync(
            id,
            async tournament =>
        {
            await RequireManager(actor, token);
            if (request.MatchDurationMinutes != tournament.MatchDurationMinutes)
            {
                await RequireEditableMatchDuration(tournament, token);
                await sql.ExecuteAsync(
                    "UPDATE tournaments SET match_duration_minutes=@duration,updated_at=@now WHERE id=@id",
                    ("@duration", request.MatchDurationMinutes),
                    ("@now", Now),
                    ("@id", id));
            }
            return true;
        },
            token);
    }

    private async Task RequireEditableMatchDuration(TournamentDefinition tournament, CancellationToken token)
    {
        if (!MayEditMatchDuration(tournament.Status))
        {
            throw new ConflictException("Trạng thái hiện tại của giải không cho phép đổi thời lượng trận.");
        }
        // WriteAsync holds the Sport lock also used by match scheduling and results.
        await using var command = sql.Command(string.Format(MatchDurationLockedSql, "@id") + " LIMIT 1", ("@id", tournament.Id));
        if (await command.ExecuteScalarAsync(token) is not null)
        {
            throw new ConflictException("Không thể đổi thời lượng vì giải đã có trận được xếp sân, xếp giờ hoặc xử lý kết quả.");
        }
    }

    public Task<TournamentDefinition> ExtendAsync(
        int id,
        DateTime? requestedEndDate,
        int actor,
        CancellationToken token = default)
    {
        if (!requestedEndDate.HasValue)
        {
            throw new ArgumentException("Nhập ngày kết thúc mới.");
        }
        var endDate = requestedEndDate.Value.Date;
        return WriteAsync(
            id,
            async tournament =>
        {
            await RequireManager(actor, token);
            if (tournament.Status is not ("ONGOING" or "PAUSED"))
            {
                throw new ConflictException("Chỉ có thể gia hạn giải đang thi đấu hoặc tạm dừng.");
            }
            if (endDate <= tournament.End.Date || endDate < Today)
            {
                throw new ArgumentException("Ngày kết thúc mới phải sau ngày kết thúc hiện tại và không được ở quá khứ.");
            }
            if (tournament.Ranked)
            {
                await using var boundSeasonCommand = sql.Command("""
                    SELECT rank_season_id FROM matches
                    WHERE tournament_id=@id AND rank_season_id IS NOT NULL
                    ORDER BY id LIMIT 1
                    """, ("@id", id));
                var boundSeasonId = await boundSeasonCommand.ExecuteScalarAsync(token);
                SportHub.API.Entities.RankSeason? season = null;
                if (boundSeasonId is not null and not DBNull)
                {
                    var seasonId = Convert.ToInt32(boundSeasonId);
                    season = await context.RankSeasons
                        .AsNoTracking()
                        .SingleOrDefaultAsync(s => s.Id == seasonId && s.SportId == tournament.SportId, token);
                }
                else
                {
                    var currentSeasons = await context.RankSeasons
                        .AsNoTracking()
                        .Where(s => s.SportId == tournament.SportId && s.Status == RankSeasonStatus.ACTIVE)
                        .ToListAsync(token);
                    if (currentSeasons.Count == 1)
                    {
                        season = currentSeasons[0];
                    }
                }

                if (season is null)
                {
                    throw new ConflictException("Không tìm thấy mùa xếp hạng duy nhất để xác định ngày gia hạn tối đa.");
                }
                var maxEndDate = season.EndAt.AddHours(7).Date.AddDays(-1);
                if (endDate > maxEndDate)
                {
                    throw new ConflictException($"Ngày kết thúc giải không được vượt quá {maxEndDate:dd/MM/yyyy}.");
                }
            }

            await sql.ExecuteAsync("UPDATE tournaments SET end_date=@end,updated_at=@now WHERE id=@id",
                ("@end", endDate), ("@now", Now), ("@id", id));
            return (await ReadAsync(id, token: token))!;
        },
            token);
    }

    public Task DeleteAsync(int id, int actor, CancellationToken token = default) =>
        WriteAsync(
            id,
            async tournament =>
        {
            if (!await Has(actor, Permissions.DeleteTournaments, token))
            {
                throw new TeamException(403, "Bạn chưa có quyền xóa giải đấu.");
            }
            if (tournament.Status is not ("DRAFT" or "UPCOMING" or "REGISTRATION_OPEN" or "REGISTRATION_CLOSED" or "CANCELLED"))
            {
                throw new ConflictException("Không thể xóa giải đã bắt đầu thi đấu.");
            }
            var hasDependencies = await Count("""
                SELECT EXISTS(SELECT 1 FROM tournament_teams WHERE tournament_id=@id)
                    OR EXISTS(SELECT 1 FROM tournament_rounds WHERE tournament_id=@id)
                    OR EXISTS(SELECT 1 FROM matches WHERE tournament_id=@id)
                """, id, token);
            if (hasDependencies != 0)
            {
                throw new ConflictException("Không thể xóa giải đã có hồ sơ đăng ký hoặc lịch thi đấu.");
            }
            await using var delete = sql.Command("DELETE FROM tournaments WHERE id=@id", ("@id", id));
            return await delete.ExecuteNonQueryAsync(token);
        },
            token);

    public Task<TournamentDefinition> SetStatusAsync(
        int id,
        string next,
        int actor,
        CancellationToken token = default,
        string? reason = null) =>
        WriteAsync(
            id,
            async tournament =>
        {
            await RequireManager(actor, token);
            var valid = (tournament.Status, next) is ("DRAFT", "REGISTRATION_OPEN") or ("REGISTRATION_OPEN", "REGISTRATION_CLOSED")
                or ("REGISTRATION_CLOSED", "ONGOING") or ("ONGOING", "COMPLETED" or "PAUSED") or ("PAUSED", "ONGOING")
                or ("DRAFT" or "UPCOMING" or "REGISTRATION_OPEN" or "REGISTRATION_CLOSED", "CANCELLED");
            if (!valid)
            {
                throw new ConflictException("Invalid Tournament transition.");
            }
            if (next == "CANCELLED")
            {
                if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
                {
                    throw new ArgumentException("Nhập lý do hủy giải từ 1 đến 500 ký tự.");
                }
                if (await Count("""
                    SELECT COUNT(*) FROM matches m WHERE m.tournament_id=@id
                    AND (m.status<>'SCHEDULED' OR m.actual_start_at IS NOT NULL OR m.rank_season_id IS NOT NULL
                        OR EXISTS(SELECT 1 FROM match_participants p WHERE p.match_id=m.id))
                    """, id, token) != 0)
                {
                    throw new ConflictException("Giải đã có hoạt động thi đấu và không thể hủy.");
                }
                await using var cancelMatches = sql.Command(
                    "UPDATE matches SET status='CANCELLED',updated_at=@now WHERE tournament_id=@id",
                    ("@id", id), ("@now", Now));
                await cancelMatches.ExecuteNonQueryAsync(token);
            }
            if (next == "REGISTRATION_OPEN"
                && !await context.Sports.AnyAsync(sport => sport.Id == tournament.SportId
                    && sport.Status == "ACTIVE", token))
            {
                throw new ConflictException("Môn thể thao đang ngừng hoạt động.");
            }
            if (next == "REGISTRATION_OPEN" && !WithinRegistrationDates(tournament))
            {
                throw new ConflictException("Registration dates are not open.");
            }
            if (next is "ONGOING" or "COMPLETED")
            {
                var approved = await Count(
                    "SELECT COUNT(*) FROM tournament_teams WHERE tournament_id=@id AND registration_status='APPROVED'",
                    id,
                    token);
                if (!SportHub.API.Domain.Tournament.TournamentEngine.Supports(approved) ||
                    await Count("SELECT COUNT(*) FROM matches WHERE tournament_id=@id", id, token) == 0)
                {
                    throw new ConflictException("Cần đủ đội đã duyệt và lịch thi đấu đã được tạo.");
                }
            }
            if (next == "ONGOING"
                && tournament.Status != "PAUSED"
                && (Today < tournament.Start
                || Today > tournament.End))
            {
                throw new ConflictException("Ngày hiện tại nằm ngoài thời gian thi đấu của giải.");
            }
            if (next == "COMPLETED"
                && await Count(
                "SELECT COUNT(*) FROM matches WHERE tournament_id=@id AND status<>'COMPLETED'",
                id,
                token) != 0)
            {
                throw new ConflictException("Tất cả trận đấu phải hoàn tất và có kết quả được ghi nhận.");
            }
            if (next == "COMPLETED")
            {
                var ids = new List<int>();
                await using (var command = sql.Command("SELECT id FROM matches WHERE tournament_id=@id ORDER BY id", ("@id", id)))
                await using (var reader = await command.ExecuteReaderAsync(token))
                    while (await reader.ReadAsync(token))
                    {
                        ids.Add(reader.GetInt32(0));
                    }
                var evidence = new RankedMatchService(context, sql, new TeamEloPolicyV1(new EloRatingService()), clock);
                foreach (var matchId in ids)
                {
                    if (!await evidence.EvidenceValidAsync(
                        (await sql.FindAsync(
                        matchId,
                        false,
                        token))!,
                        await sql.HistoryAsync(matchId, token),
                        true,
                        token))
                    {
                        throw new ConflictException("Tournament contains an incomplete or invalid result audit.");
                    }
                }
            }
            await sql.ExecuteAsync(
                "UPDATE tournaments SET status=@status,cancellation_reason=@reason,updated_at=@now WHERE id=@id",
                ("@status", next),
                ("@reason", next == "CANCELLED" ? reason!.Trim() : null),
                ("@now", Now),
                ("@id", id));
            return (await ReadAsync(id, token: token))!;
        },
            token);

    public Task<TournamentRegistrationState> RegisterAsync(
        int tournamentId,
        int teamId,
        IReadOnlyCollection<int> users,
        int actor,
        CancellationToken token = default) =>
        WriteAsync(
            tournamentId,
            async tournament =>
        {
            RegistrationOpen(tournament);
            if (!await context.Sports.AnyAsync(sport => sport.Id == tournament.SportId
                && sport.Status == "ACTIVE", token))
            {
                throw new ConflictException("Môn thể thao đang ngừng hoạt động.");
            }
            var team = await ValidTeam(teamId, tournament.SportId, token);
            await RequireRegistrant(actor, team, token);
            await ValidateNominees(team.Id, users, tournament, token);
            if (await RegistrationForTeam(tournament.Id, teamId, token) is not null)
            {
                throw new ConflictException("Team already registered.");
            }
            await sql.ExecuteAsync(
                "INSERT INTO tournament_teams(tournament_id,team_id,registration_status,registered_at,nominated_by) VALUES(@t,@team,'PENDING',@now,@actor)",
                ("@t", tournament.Id),
                ("@team", teamId),
                ("@now", Now),
                ("@actor", actor));
            var id = await LastId(token);
            await InsertNominations(id, users, actor);
            return (await Registration(id, token))! with { NominatedUserIds = users.Order().ToArray() };
        },
            token);

    public Task<TournamentRegistrationState> NominateAsync(
        int tournamentId,
        int registrationId,
        IReadOnlyCollection<int> users,
        int actor,
        CancellationToken token = default) =>
        WriteAsync(
            tournamentId,
            async tournament =>
        {
            RegistrationOpen(tournament);
            var registration = await RequiredRegistration(registrationId, tournamentId, token);
            var team = await ValidTeam(registration.TeamId, tournament.SportId, token);
            await RequireRegistrant(actor, team, token);
            if (registration.Status != "PENDING")
            {
                throw new ConflictException("Approved/rejected nominations cannot be amended in V1.");
            }
            await ValidateNominees(team.Id, users, tournament, token);
            await using (var delete = sql.Command("DELETE FROM tournament_roster_nominations WHERE tournament_team_id=@id", ("@id", registration.Id)))
                await delete.ExecuteNonQueryAsync(token);
            await InsertNominations(registration.Id, users, actor);
            return registration with { NominatedUserIds = users.Order().ToArray() };
        },
            token);

    public Task WithdrawAsync(int tournamentId, int registrationId, int actor, CancellationToken token = default) =>
        WriteAsync(tournamentId, async tournament =>
        {
            RegistrationOpen(tournament);
            var registration = await RequiredRegistration(registrationId, tournamentId, token);
            var team = await ValidTeam(registration.TeamId, tournament.SportId, token);
            await RequireRegistrant(actor, team, token);
            if (registration.Status != "PENDING")
            {
                throw new ConflictException("Chỉ có thể hủy hồ sơ đang chờ duyệt.");
            }

            await using (var nominations = sql.Command(
                "DELETE FROM tournament_roster_nominations WHERE tournament_team_id=@id", ("@id", registrationId)))
            {
                await nominations.ExecuteNonQueryAsync(token);
            }
            await using var registrationDelete = sql.Command(
                "DELETE FROM tournament_teams WHERE id=@id AND tournament_id=@t AND registration_status='PENDING'",
                ("@id", registrationId), ("@t", tournamentId));
            if (await registrationDelete.ExecuteNonQueryAsync(token) != 1)
            {
                throw new ConflictException("Hồ sơ đã thay đổi. Vui lòng tải lại.");
            }
            return true;
        }, token);

    public Task<TournamentRegistrationState> ReviewAsync(
        int tournamentId,
        int registrationId,
        bool approve,
        int actor,
        CancellationToken token = default) =>
        WriteAsync(
            tournamentId,
            async tournament =>
        {
            await RequireManager(actor, token);
            RegistrationOpen(tournament);
            var registration = await RequiredRegistration(registrationId, tournamentId, token);
            if (registration.Status != "PENDING")
            {
                throw new ConflictException("Only PENDING registrations can be reviewed.");
            }
            if (!approve)
            {
                await sql.ExecuteAsync(
                    "UPDATE tournament_teams SET registration_status='REJECTED',reviewed_by=@actor,reviewed_at=@now WHERE id=@id AND registration_status='PENDING'",
                    ("@actor", actor),
                    ("@now", Now),
                    ("@id", registrationId));
                return (await Registration(registrationId, token))!;
            }
            await ValidTeam(registration.TeamId, tournament.SportId, token);
            var count = await Count(
                "SELECT COUNT(*) FROM tournament_teams WHERE tournament_id=@id AND registration_status='APPROVED'",
                tournament.Id,
                token);
            if (count >= tournament.MaxTeams)
            {
                throw new ConflictException("Tournament capacity reached.");
            }
            var users = new List<int>();
            await using (var nominees = sql.Command("SELECT user_id FROM tournament_roster_nominations WHERE tournament_team_id=@id ORDER BY user_id", ("@id", registrationId)))
            await using (var reader = await nominees.ExecuteReaderAsync(token))
                while (await reader.ReadAsync(token))
                {
                    users.Add(reader.GetInt32(0));
                }
            await ValidateNominees(registration.TeamId, users, tournament, token);
            await EnsurePlayersAvailableAsync(tournament.Id, registration.Id, token);
            var snapshots = new List<(int UserId, int Rating, string Tier)>();
            foreach (var user in users)
            {
                var ranks = await context.UserSportRanks
                    .FromSqlInterpolated($"SELECT * FROM UserSportRanks WHERE SportId={tournament.SportId} AND UserId={user} FOR UPDATE")
                    .AsNoTracking()
                    .ToListAsync(token);
                var rating = ranks.SingleOrDefault()?.RatingPoints ?? 0;
                var tier = ranks.SingleOrDefault()?.RankTier ?? RankTier.IRON;
                if (tier != RankTierCalculator.Calculate(rating))
                {
                    throw new ConflictException("Rank tier is inconsistent.");
                }
                snapshots.Add((user, rating, tier.ToString()));
            }
            var now = Now;
            foreach (var snapshot in snapshots)
            {
                await sql.ExecuteAsync(
                    """
                    INSERT INTO tournament_team_members(tournament_team_id,tournament_id,user_id,rating_points_snapshot,rank_tier_snapshot,registered_at)
                    VALUES(@team,@t,@user,@rating,@tier,@now)
                    """,
                    ("@team", registrationId),
                    ("@t", tournament.Id),
                    ("@user", snapshot.UserId),
                    ("@rating", snapshot.Rating),
                    ("@tier", snapshot.Tier),
                    ("@now", now));
            }
            await sql.ExecuteAsync(
                """
                UPDATE tournament_teams SET registration_status='APPROVED',seed_number=@seed,reviewed_by=@actor,reviewed_at=@now,
                    roster_frozen_at=@now,roster_count=@count,roster_hash=@hash WHERE id=@id AND registration_status='PENDING'
                """,
                ("@seed", count + 1),
                ("@actor", actor),
                ("@now", now),
                ("@count", snapshots.Count),
                ("@hash", TournamentRosterIntegrity.Hash(snapshots)),
                ("@id", registrationId));
            return (await Registration(registrationId, token))!;
        },
            token);

    public async Task<TournamentRegistrationState> GetRegistrationAsync(
        int tournamentId,
        int id,
        int actor,
        CancellationToken token = default)
    {
        await context.Database.OpenConnectionAsync(token);
        var registration = await RequiredRegistration(id, tournamentId, token);
        var team = await context.Teams
            .AsNoTracking()
            .SingleAsync(t => t.Id == registration.TeamId, token);
        if (!await Has(actor, Permissions.ManageTournaments, token))
        {
            await RequireRegistrant(actor, team, token);
        }
        var nominees = new List<int>();
        await using (var query = sql.Command("SELECT user_id FROM tournament_roster_nominations WHERE tournament_team_id=@id ORDER BY user_id", ("@id", id)))
        await using (var reader = await query.ExecuteReaderAsync(token))
            while (await reader.ReadAsync(token))
            {
                nominees.Add(reader.GetInt32(0));
            }
        var frozen = new List<TournamentRegistrationPlayer>();
        await using (var query = sql.Command("SELECT user_id,rating_points_snapshot,rank_tier_snapshot FROM tournament_team_members WHERE tournament_team_id=@id ORDER BY user_id", ("@id", id)))
        await using (var reader = await query.ExecuteReaderAsync(token))
            while (await reader.ReadAsync(token))
            {
                frozen.Add(new(reader.GetInt32(0), reader.GetInt32(1), reader.GetString(2)));
            }
        var rosterIds = registration.Status == "APPROVED" ? frozen
            .Select(player => player.UserId)
            .ToArray() : nominees.ToArray();
        var names = await context.Users.AsNoTracking().Where(user => rosterIds.Contains(user.Id))
            .OrderBy(user => user.Id)
            .Select(user => new TournamentNominee(user.Id, user.Profile!.FullName ?? user.Username))
            .ToListAsync(token);
        return registration with { TeamName = team.Name, NominatedUserIds = nominees, Nominees = names, FrozenRoster = frozen };
    }

    public async Task<IReadOnlyList<TournamentRegistrationState>> ListAsync(
        int tournamentId,
        int actor,
        CancellationToken token = default)
    {
        await RequireManager(actor, token);
        if (await ReadAsync(tournamentId, token: token) is null)
        {
            throw new TeamException(404, "Tournament not found.");
        }
        var ids = new List<int>();
        await using (var query = sql.Command("SELECT id FROM tournament_teams WHERE tournament_id=@id ORDER BY registered_at,id", ("@id", tournamentId)))
        await using (var reader = await query.ExecuteReaderAsync(token))
            while (await reader.ReadAsync(token))
            {
                ids.Add(reader.GetInt32(0));
            }
        var results = new List<TournamentRegistrationState>();
        foreach (var id in ids)
        {
            results.Add((await Registration(id, token))!);
        }
        return results;
    }

    public async Task<IReadOnlyList<TournamentEligibleTeam>> EligibleTeamsAsync(
        int tournamentId,
        int actor,
        CancellationToken token)
    {
        if (!await Has(actor, Permissions.RegisterTournament, token))
        {
            throw new TeamException(403, "Bạn không có quyền đăng ký giải đấu.");
        }
        var tournament = await ReadAsync(tournamentId, token: token) ?? throw new TeamException(404, "Tournament not found.");
        if (!IsRegistrationOpen(tournament))
        {
            return [];
        }
        return await RepresentedTeams(actor)
            .Where(team => team.SportId == tournament.SportId && team.Status == "ACTIVE")
            .OrderBy(team => team.Name)
            .Select(team => new TournamentEligibleTeam(
                team.Id,
                team.Name,
                team.OwnerUserId == actor ? "OWNER" : "CAPTAIN",
                team.Members
                    .Where(member => member.Status == "ACTIVE" && member.User.Status == UserStatus.Active)
                    .OrderBy(member => member.User.Username)
                    .ThenBy(member => member.UserId)
                    .Select(member => new TournamentEligibleMember(
                        member.UserId,
                        member.User.Profile!.FullName ?? member.User.Username,
                        member.UserId == team.OwnerUserId ? "OWNER" : member.TeamRole))
                    .ToList()))
            .ToListAsync(token);
    }

    public async Task<object> ListMineAsync(int tournamentId, int actor, CancellationToken token)
    {
        if (!await Has(actor, Permissions.RegisterTournament, token))
        {
            throw new TeamException(403, "Bạn không có quyền đăng ký giải đấu.");
        }
        if (await ReadAsync(tournamentId, token: token) is null)
        {
            throw new TeamException(404, "Tournament not found.");
        }
        await using var query = sql.Command("""
            SELECT tt.id,tt.team_id,team.Name,tt.registration_status,tt.registered_at
            FROM tournament_teams tt JOIN Teams team ON team.Id=tt.team_id
            WHERE tt.tournament_id=@id AND (team.OwnerUserId=@actor OR EXISTS
                (SELECT 1 FROM TeamMembers member WHERE member.TeamId=team.Id AND member.UserId=@actor
                 AND member.Status='ACTIVE' AND member.TeamRole='CAPTAIN')) ORDER BY tt.id
            """, ("@id", tournamentId), ("@actor", actor));
        return await ReadRegistrationSummariesAsync(query, token);
    }

    public async Task<object> ApprovedTeamsAsync(int tournamentId, CancellationToken token)
    {
        if (await ReadAsync(tournamentId, token: token) is null)
        {
            throw new TeamException(404, "Tournament not found.");
        }
        await using var query = sql.Command("""
            SELECT tt.id,tt.team_id,team.Name,tt.registration_status,tt.registered_at,team.LogoUrl
            FROM tournament_teams tt JOIN Teams team ON team.Id=tt.team_id
            WHERE tt.tournament_id=@id AND tt.registration_status='APPROVED' ORDER BY tt.seed_number,tt.id
            """, ("@id", tournamentId));
        var rows = new List<object>();
        await using var reader = await query.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
        {
            var teamId = reader.GetInt32(1);
            var logoUrl = reader.IsDBNull(5) ? null : reader.GetString(5);
            rows.Add(new
            {
                Id = reader.GetInt32(0),
                TeamId = teamId,
                TeamName = reader.GetString(2),
                LogoDisplayUrl = imageStorage.GetReadUrl(logoUrl, $"teams/{teamId}"),
                Status = reader.GetString(3),
                RegistrationStatus = reader.GetString(3),
                RegisteredAt = reader.IsDBNull(4) ? (DateTime?)null : reader.GetDateTime(4)
            });
        }
        return rows;
    }

    private static async Task<List<object>> ReadRegistrationSummariesAsync(
        System.Data.Common.DbCommand query,
        CancellationToken token)
    {
        var rows = new List<object>();
        await using var reader = await query.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
        {
            rows.Add(new
            {
                Id = reader.GetInt32(0),
                TeamId = reader.GetInt32(1),
                TeamName = reader.GetString(2),
                Status = reader.GetString(3),
                RegistrationStatus = reader.GetString(3),
                RegisteredAt = reader.IsDBNull(4) ? (DateTime?)null : reader.GetDateTime(4)
            });
        }
        return rows;
    }

    private async Task ValidateNominees(
        int teamId,
        IReadOnlyCollection<int> users,
        TournamentDefinition tournament,
        CancellationToken token)
    {
        if (users.Count is < 1 or > 100 || users.Any(id => id <= 0) || users
            .Distinct()
            .Count() != users.Count)
        {
            throw new ArgumentException("Nominate 1..100 unique active members.");
        }
        var locked = await context.Teams
            .FromSqlInterpolated($"SELECT * FROM Teams WHERE Id={teamId} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(token);
        var team = locked.SingleOrDefault();
        foreach (var user in users.Order())
        {
            await using var guard = sql.Command("SELECT Id FROM Users WHERE Id=@user FOR SHARE", ("@user", user));
            await guard.ExecuteScalarAsync(token);
        }
        if (team is null
            || team.SportId != tournament.SportId
            || team.Status != "ACTIVE"
            || await context.TeamMembers.CountAsync(m => m.TeamId == teamId
            && users.Contains(m.UserId)
            && m.Status == "ACTIVE"
            && m.User.Status == UserStatus.Active, token) != users.Count)
        {
            throw new ConflictException("Every nominee must be an ACTIVE accepted TeamMember and ACTIVE user.");
        }
    }
    private async Task<Team> ValidTeam(int id, int sport, CancellationToken token)
    {
        var team = (await context.Teams
            .FromSqlInterpolated($"SELECT * FROM Teams WHERE Id={id} FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(token)).SingleOrDefault();
        if (team is null || team.SportId != sport || team.Status != "ACTIVE")
        {
            throw new ConflictException("Team must be ACTIVE and match the Tournament Sport.");
        }
        return team;
    }
    private bool WithinRegistrationDates(TournamentDefinition tournament) =>
        tournament.RegistrationStart is { } start && tournament.RegistrationEnd is { } end &&
        Today >= start && Today <= end;

    private bool IsRegistrationOpen(TournamentDefinition tournament) =>
        tournament.Status == "REGISTRATION_OPEN" && WithinRegistrationDates(tournament);

    private void RegistrationOpen(TournamentDefinition tournament)
    {
        if (!IsRegistrationOpen(tournament))
        {
            throw new ConflictException("Tournament is not accepting registration/reviews.");
        }
    }
    private async Task<TournamentRegistrationState?> Registration(int id, CancellationToken token)
    {
        await using var command = sql.Command("SELECT id,tournament_id,team_id,registration_status,roster_count,roster_hash,reviewed_by,reviewed_at,roster_frozen_at FROM tournament_teams WHERE id=@id" + (context.Database.CurrentTransaction is null ? "" : " FOR UPDATE"), ("@id", id));
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? new(
            reader.GetInt32(0),
            reader.GetInt32(1),
            reader.GetInt32(2),
            reader.GetString(3),
            reader.IsDBNull(4) ? null : reader.GetInt32(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            ReviewedBy: reader.IsDBNull(6) ? null : reader.GetInt32(6),
            ReviewedAt: reader.IsDBNull(7) ? null : DateTime.SpecifyKind(reader.GetDateTime(7), DateTimeKind.Utc),
            FrozenAt: reader.IsDBNull(8) ? null : DateTime.SpecifyKind(reader.GetDateTime(8), DateTimeKind.Utc)) : null;
    }
    private async Task<int?> RegistrationForTeam(int tournament, int team, CancellationToken token)
    {
        await using var command = sql.Command(
            "SELECT id FROM tournament_teams WHERE tournament_id=@t AND team_id=@team",
            ("@t", tournament),
            ("@team", team));
        var value = await command.ExecuteScalarAsync(token);
        return value is null ? null : Convert.ToInt32(value);
    }
    private async Task<TournamentRegistrationState> RequiredRegistration(
        int id,
        int tournament,
        CancellationToken token)
    {
        var registration = await Registration(id, token) ?? throw new TeamException(404, "Registration not found.");
        if (registration.TournamentId != tournament)
        {
            throw new TeamException(404, "Registration not found in this Tournament.");
        }
        return registration;
    }
    private async Task InsertNominations(int registration, IEnumerable<int> users, int actor)
    {
        foreach (var user in users.Order())
        {
            await sql.ExecuteAsync(
                "INSERT INTO tournament_roster_nominations(tournament_team_id,user_id,nominated_by,nominated_at) VALUES(@team,@user,@actor,@now)",
                ("@team", registration),
                ("@user", user),
                ("@actor", actor),
                ("@now", Now));
        }
    }
    private async Task<int> Count(string query, int id, CancellationToken token)
    {
        await using var command = sql.Command(query, ("@id", id));
        return Convert.ToInt32(await command.ExecuteScalarAsync(token));
    }
    private async Task<int> LastId(CancellationToken token)
    {
        await using var command = sql.Command("SELECT LAST_INSERT_ID()");
        return Convert.ToInt32(await command.ExecuteScalarAsync(token));
    }
    private void EnsureClean()
    {
        if (context.Database.CurrentTransaction is not null || context.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Registration requires a clean unit of work.");
        }
        context.ChangeTracker.Clear();
    }
    private async Task EnsurePlayersAvailableAsync(int tournamentId, int registrationId, CancellationToken token)
    {
        var duplicates = new List<(int UserId, int TeamId)>();
        await using (var command = sql.Command(
            """
            SELECT member.user_id, entry.team_id
            FROM tournament_roster_nominations AS nomination
            JOIN tournament_team_members AS member ON member.user_id = nomination.user_id
            JOIN tournament_teams AS entry ON entry.id = member.tournament_team_id
            WHERE nomination.tournament_team_id = @registration AND member.tournament_id = @tournament
            ORDER BY member.user_id
            """,
            ("@registration", registrationId), ("@tournament", tournamentId)))
        await using (var reader = await command.ExecuteReaderAsync(token))
        {
            while (await reader.ReadAsync(token))
            {
                duplicates.Add((reader.GetInt32(0), reader.GetInt32(1)));
            }
        }
        if (duplicates.Count == 0) return;

        var userIds = duplicates.Select(row => row.UserId).ToArray();
        var teamIds = duplicates.Select(row => row.TeamId).ToArray();
        var names = await context.Users.AsNoTracking().Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.Profile!.FullName ?? user.Username, token);
        var teams = await context.Teams.AsNoTracking().Where(team => teamIds.Contains(team.Id))
            .ToDictionaryAsync(team => team.Id, team => team.Name, token);
        var details = duplicates.Select(row => $"{names[row.UserId]} ({teams[row.TeamId]})");
        throw new ConflictException($"Trùng cầu thủ đã chốt ở đội khác: {string.Join(", ", details)}. Hãy sửa đề cử trước khi duyệt.");
    }

    private async Task<T> WriteAsync<T>(
        int id,
        Func<TournamentDefinition, Task<T>> action,
        CancellationToken token)
    {
        EnsureClean();
        var hint = await ReadAsync(id, token: token) ?? throw new TeamException(404, "Tournament not found.");
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, hint.SportId, token);
            var current = await ReadAsync(id, true, token) ?? throw new TeamException(404, "Tournament not found.");
            if (hint.SportId != current.SportId)
            {
                throw new ConflictException("Tournament Sport changed unexpectedly.");
            }
            var result = await action(current);
            await transaction.CommitAsync(token);
            return result;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }
}
