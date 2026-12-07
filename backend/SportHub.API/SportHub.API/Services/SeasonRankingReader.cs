using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed record SeasonPage<T>(int Total, int Page, int Size, IReadOnlyList<T> Items);
public sealed record PublicRankSeason(int Id, int SportId, string SportName, int SeasonNumber, string Name,
    string Status, DateTime StartAt, DateTime EndAt, DateTime? ClosedAt);
public sealed record SeasonStanding(int UserId, int Position, int RatingPoints, string RankTier,
    int RankedMatches, int Wins, int Losses, int Draws, int? NextSeasonInitialRating = null)
{
    public string? PlayerName { get; init; }
}
public sealed record SeasonLeaderboard(PublicRankSeason? Season, string DataStatus, string Sort,
    int Total, int Page, int Size, IReadOnlyList<SeasonStanding> Items);
public sealed record OwnSeasonRank(PublicRankSeason Season, string DataStatus, SeasonStanding? Current,
    SeasonStanding? Final);

// New read contract; the legacy cumulative/top-50 leaderboard is deliberately untouched.
public sealed class SeasonRankingReader(AppDbContext context)
{
    public const string CurrentSort = "RatingPoints DESC, UserId ASC";
    private static PublicRankSeason View(RankSeason s, string sport) => new(s.Id, s.SportId, sport,
        s.SeasonNumber, s.Name, s.Status.ToString(), s.StartAt, s.EndAt, s.ClosedAt);

    public static SeasonStanding Current(
        RankSeason season,
        UserSportRank rank,
        UserSeasonEnrollment? enrollment,
        int position)
    {
        if (season.Status is not (RankSeasonStatus.ACTIVE or RankSeasonStatus.CLOSING) ||
            enrollment is null || !enrollment.Matches(season, rank))
        {
            throw new InvalidOperationException("Season baseline/provenance is unavailable.");
        }
        return new(rank.UserId, position, rank.RatingPoints, rank.RankTier.ToString(),
            rank.RankedMatches - enrollment.BaselineRankedMatches, rank.Wins - enrollment.BaselineWins,
            rank.Losses - enrollment.BaselineLosses, rank.Draws - enrollment.BaselineDraws);
    }
    public static SeasonStanding Final(UserSeasonRankResult r) => new(r.UserId, r.FinalPosition, r.FinalRating,
        r.FinalTier.ToString(), r.RankedMatches, r.Wins, r.Losses, r.Draws, r.NextSeasonInitialRating);

    public const int MaximumSeasonSearchLength = 150;
    public static string? NormalizeSeasonSearch(string? search)
    {
        if (search is null)
        {
            return null;
        }
        if (search.Length > MaximumSeasonSearchLength)
        {
            throw new ArgumentException("Season search must not exceed 150 characters.");
        }
        return string.IsNullOrWhiteSpace(search) ? null : search.Trim();
    }

    public async Task<SeasonPage<PublicRankSeason>> SeasonsAsync(
        int sportId,
        int page,
        int size,
        CancellationToken token,
        string? search = null)
    {
        RankSeasonAdminReader.Page(page, size);
        var term = NormalizeSeasonSearch(search);
        await using var snapshot = await ReadOnlyInspectionTransaction.BeginAsync(context, token);
        var sport = await SportName(sportId, token);
        var query = context.RankSeasons.AsNoTracking().Where(s => s.SportId == sportId);
        if (term is not null)
        {
            // Contains is parameterized by EF and treats %, _ and quotes as literal text.
            // Numeric input additionally matches the exact season number (not a numeric substring).
            var numeric = int.TryParse(term, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var number);
            query = query.Where(s => s.Name.Contains(term) || numeric && s.SeasonNumber == number);
        }
        var total = await query.CountAsync(token);
        var rows = await query
            .OrderByDescending(s => s.SeasonNumber)
            .ThenByDescending(s => s.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(token);
        return new(total, page, size, rows.Select(s => View(s, sport)).ToArray());
    }
    public async Task<SeasonLeaderboard> CurrentAsync(
        int sportId,
        int page,
        int size,
        CancellationToken token)
    {
        RankSeasonAdminReader.Page(page, size);
        await using var snapshot = await ReadOnlyInspectionTransaction.BeginAsync(context, token);
        var sport = await SportName(sportId, token);
        var seasons = await context.RankSeasons
            .AsNoTracking()
            .Where(s => s.SportId == sportId &&
            (s.Status == RankSeasonStatus.ACTIVE || s.Status == RankSeasonStatus.CLOSING))
            .ToListAsync(token);
        // Never choose an arbitrary current Season if legacy data is ambiguous.
        if (seasons.Count != 1)
        {
            return new(
                null,
                seasons.Count == 0 ? "NO_CURRENT_SEASON" : "AMBIGUOUS_CURRENT_SEASON",
                CurrentSort,
                0,
                page,
                size,
                []);
        }
        return await Board(seasons[0], sport, page, size, token);
    }
    public async Task<SeasonLeaderboard> LeaderboardAsync(
        int seasonId,
        int page,
        int size,
        CancellationToken token)
    {
        RankSeasonAdminReader.Page(page, size);
        await using var snapshot = await ReadOnlyInspectionTransaction.BeginAsync(context, token);
        var season = await context.RankSeasons
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == seasonId, token)
            ?? throw new KeyNotFoundException("Season was not found.");
        return await Board(season, await SportName(season.SportId, token), page, size, token);
    }
    private async Task<string> SportName(int id, CancellationToken token)
    {
        if (id <= 0)
        {
            throw new ArgumentException("SportId must be positive.");
        }
        return await context.Sports
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => s.Name)
            .SingleOrDefaultAsync(token)
            ?? throw new KeyNotFoundException("Sport was not found.");
    }
    private async Task<string?> ValidateCurrent(RankSeason season, CancellationToken token)
    {
        if (season.EnrollmentActivatedAt is null)
        {
            return "MISSING_ACTIVATION_PROOF";
        }        // Validate the complete population before assigning positions; page boundaries cannot hide invalid baselines.
        var ranks = await context.UserSportRanks
            .AsNoTracking()
            .Where(r => r.SportId == season.SportId)
            .ToListAsync(token);
        var enrollments = await context.UserSeasonEnrollments
            .AsNoTracking()
            .Where(e => e.SeasonId == season.Id)
            .ToListAsync(token);
        var byUser = enrollments.ToDictionary(e => e.UserId);
        if (ranks.Count != enrollments.Count
            || ranks.Any(r => !byUser.TryGetValue(r.UserId, out var e)
            || !e.Matches(season, r)))
        {
            return "BASELINE_OR_PROVENANCE_UNAVAILABLE";
        }
        return null;
    }
    private async Task<SeasonLeaderboard> Board(
        RankSeason season,
        string sport,
        int page,
        int size,
        CancellationToken token)
    {
        var view = View(season, sport);
        if (season.Status == RankSeasonStatus.CLOSED)
        {
            var query = context.UserSeasonRankResults.AsNoTracking().Where(r => r.SeasonId == season.Id);
            var total = await query.CountAsync(token);
            // (SeasonId, FinalPosition) is unique; the immutable position is already a total order.
            var results = await query
                .OrderBy(r => r.FinalPosition)
                .Skip((page - 1) * size)
                .Take(size)
                .ToListAsync(token);
            return new(view, total == 0 ? "SNAPSHOT_UNAVAILABLE" : "FINAL", "FinalPosition ASC", total, page, size,
                await WithPlayerNames(results.Select(Final).ToArray(), token));
        }
        if (season.Status is not (RankSeasonStatus.ACTIVE or RankSeasonStatus.CLOSING))
        {
            return new(
                view,
                season.Status == RankSeasonStatus.VOIDED ? "VOIDED_NO_ACHIEVEMENT" : "SCHEDULED",
                CurrentSort,
                0,
                page,
                size,
                []);
        }
        if (await ValidateCurrent(season, token) is { } blocker)
        {
            return new(view, blocker, CurrentSort, 0, page, size, []);
        }
        var q = context.UserSportRanks.AsNoTracking().Where(r => r.SportId == season.SportId);
        var count = await q.CountAsync(token);
        var rows = await q
            .OrderByDescending(r => r.RatingPoints)
            .ThenBy(r => r.UserId)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(token);
        var users = rows.Select(r => r.UserId).ToArray();
        var baselines = await context.UserSeasonEnrollments
            .AsNoTracking()
            .Where(e => e.SeasonId == season.Id
                && users.Contains(e.UserId))
            .ToDictionaryAsync(e => e.UserId, token);
        return new(
            view,
            season.Status == RankSeasonStatus.CLOSING ? "PROVISIONAL_CLOSING" : "CURRENT",
            CurrentSort,
            count,
            page,
            size,
            await WithPlayerNames(rows
                .Select((
                r,
                i) => Current(
                season,
                r,
                baselines[r.UserId],
                (page - 1) * size + i + 1))
                .ToArray(), token));
    }
    private async Task<SeasonStanding[]> WithPlayerNames(SeasonStanding[] rows, CancellationToken token)
    {
        if (rows.Length == 0)
        {
            return rows;
        }
        var ids = rows.Select(row => row.UserId).ToArray();
        var names = await context.Users
            .AsNoTracking()
            .Where(user => ids.Contains(user.Id))
            .Select(user => new
            {
                user.Id,
                user.Username,
                FullName = user.Profile == null ? null : user.Profile.FullName
            })
            .ToDictionaryAsync(user => user.Id,
                user => string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName.Trim(), token);
        return rows
            .Select(row => row with { PlayerName = names.GetValueOrDefault(row.UserId) })
            .ToArray();
    }
    public async Task<SeasonPage<OwnSeasonRank>> MineAsync(
        int userId,
        int? sportId,
        int page,
        int size,
        CancellationToken token)
    {
        if (userId <= 0 || sportId is <= 0)
        {
            throw new ArgumentException("A valid current account and SportId are required.");
        }
        RankSeasonAdminReader.Page(page, size);
        await using var snapshot = await ReadOnlyInspectionTransaction.BeginAsync(context, token);
        var query = context.RankSeasons.AsNoTracking().Where(s =>
            context.UserSportRanks.Any(r => r.UserId == userId && r.SportId == s.SportId) ||
            context.UserSeasonRankResults.Any(r => r.UserId == userId && r.SeasonId == s.Id));
        if (sportId is not null)
        {
            query = query.Where(s => s.SportId == sportId);
        }
        var total = await query.CountAsync(token);
        var seasons = await query
            .OrderBy(s => s.SportId)
            .ThenByDescending(s => s.SeasonNumber)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(token);
        if (seasons.Count == 0)
        {
            return new(total, page, size, []);
        }
        var sportIds = seasons.Select(s => s.SportId).Distinct().ToArray();
        var sportNames = await context.Sports
            .AsNoTracking()
            .Where(s => sportIds.Contains(s.Id))
            .ToDictionaryAsync(
            s => s.Id,
            s => s.Name,
            token);
        var closedIds = seasons
            .Where(s => s.Status == RankSeasonStatus.CLOSED)
            .Select(s => s.Id)
            .ToArray();
        var snapshots = closedIds.Length == 0 ? new Dictionary<int, UserSeasonRankResult>() :
            await context.UserSeasonRankResults
                .AsNoTracking()
                .Where(r => r.UserId == userId
                    && closedIds.Contains(r.SeasonId))
                .ToDictionaryAsync(r => r.SeasonId, token);
        var items = new List<OwnSeasonRank>();
        foreach (var season in seasons)
        {
            var view = View(season, sportNames.GetValueOrDefault(season.SportId) ?? throw new KeyNotFoundException("Sport was not found."));
            if (season.Status == RankSeasonStatus.CLOSED)
            {
                var result = snapshots.GetValueOrDefault(season.Id);
                items.Add(new(
                    view,
                    result is null ? "NO_SNAPSHOT_FOR_USER" : "FINAL",
                    null,
                    result is null ? null : Final(result)));
            }
            else if (season.Status is RankSeasonStatus.ACTIVE or RankSeasonStatus.CLOSING)
            {
                var blocker = await ValidateCurrent(season, token);
                var rank = await context.UserSportRanks
                    .AsNoTracking()
                    .SingleOrDefaultAsync(r => r.SportId == season.SportId
                        && r.UserId == userId, token);
                var enrollment = await context.UserSeasonEnrollments
                    .AsNoTracking()
                    .SingleOrDefaultAsync(e => e.SeasonId == season.Id
                        && e.UserId == userId, token);
                if (blocker is not null || rank is null || enrollment is null)
                {
                    items.Add(new(view, blocker ?? "NOT_ENROLLED", null, null));
                }
                else
                {
                    var ahead = await context.UserSportRanks.CountAsync(r => r.SportId == season.SportId
                        && (r.RatingPoints > rank.RatingPoints
                        || r.RatingPoints == rank.RatingPoints
                        && r.UserId < userId), token);
                    items.Add(new(
                        view,
                        season.Status == RankSeasonStatus.CLOSING ? "PROVISIONAL_CLOSING" : "CURRENT",
                        Current(
                        season,
                        rank,
                        enrollment,
                        ahead + 1),
                        null));
                }
            }
            else
            {
                items.Add(new(
                    view,
                    season.Status == RankSeasonStatus.VOIDED ? "VOIDED_NO_ACHIEVEMENT" : "SCHEDULED",
                    null,
                    null));
            }
        }
        return new(total, page, size, items);
    }
}
