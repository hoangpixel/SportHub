using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;

namespace SportHub.API.Services;

public sealed record PublicReviewReceipt(
    int Id,
    int Rating,
    string? Comment,
    DateTime CreatedAt,
    string Author)
{
    public DateTime? UpdatedAtUtc { get; init; }
}
public sealed record PublicCourtReviews(
    int CourtId,
    decimal AverageRating,
    int Total,
    int Skip,
    int Take,
    IReadOnlyList<PublicReviewReceipt> Items);
public sealed record LatestPublicReview(
    int Id,
    int Rating,
    string? Comment,
    DateTime CreatedAt,
    string Author,
    string? AvatarUrl,
    string CourtName,
    string VenueName);
public sealed record ManagedReviewReceipt(
    int Id,
    int BookingId,
    int CourtId,
    string CourtName,
    string VenueName,
    int Rating,
    string? Comment,
    bool IsHidden,
    string? ModerationReason,
    DateTime? ModeratedAtUtc)
{
    public string Author { get; init; } = "Người chơi SportHub";
    public DateTime CreatedAt { get; init; }
    public string? BookingCode { get; init; }
    public DateTime? UpdatedAtUtc { get; init; }
}
public sealed record ReviewVenueOption(int Id, string Name);
public sealed record ReviewCourtOption(int Id, int VenueId, string Name);
public sealed record ReviewFilterOptions(
    IReadOnlyList<ReviewVenueOption> Venues,
    IReadOnlyList<ReviewCourtOption> Courts);

public sealed class ReviewDirectoryService(AppDbContext context, TimeProvider clock)
{
    private static readonly SemaphoreSlim MemoryGate = new(1, 1);
    public async Task<IReadOnlyList<LatestPublicReview>> LatestPublicAsync(int take = 3)
    {
        if (take is < 1 or > 10)
        {
            throw new BookingRequestException(400, "Số đánh giá cần lấy phải từ 1 đến 10.");
        }
        var query = from review in context.Reviews.AsNoTracking()
                    join court in context.Courts on review.CourtId equals court.Id
                    join venue in context.Venues on court.VenueId equals venue.Id
                    where !review.IsHidden && court.Status != "INACTIVE" && venue.Status == "ACTIVE"
                    orderby review.CreatedAt descending, review.Id descending
                    select new LatestPublicReview(
                        review.Id,
                        review.Rating,
                        review.Comment,
                        review.CreatedAt,
                        review.User.Profile != null ? review.User.Profile.FullName ?? "Người chơi SportHub" : "Người chơi SportHub",
                        review.User.Profile != null ? review.User.Profile.AvatarUrl : null,
                        court.Name,
                        venue.Name);
        return await query.Take(take).ToListAsync();
    }
    public async Task<PublicCourtReviews> PublicAsync(int courtId, int skip, int take)
    {
        VoucherAdminService.ValidatePage(skip, take);
        if (!await context.Courts.AnyAsync(court => court.Id == courtId))
        {
            throw new BookingRequestException(404, "Khong tim thay san.");
        }
        await using var snapshot = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var query = context.Reviews
            .AsNoTracking()
            .Where(review => review.CourtId == courtId && !review.IsHidden);
        var total = await query.CountAsync();
        var average = total == 0 ? 0 : decimal.Round(
            (decimal)await query.AverageAsync(review => (double)review.Rating),
            2,
            MidpointRounding.AwayFromZero);
        var items = await query
            .OrderByDescending(review => review.Id)
            .Skip(skip)
            .Take(take)
            .Select(review => new PublicReviewReceipt(
            review.Id,
            review.Rating,
            review.Comment,
            review.CreatedAt,
            review.User.Profile != null ? review.User.Profile.FullName ?? "Khach da choi" : "Khach da choi")
            {
                UpdatedAtUtc = review.UpdatedAtUtc.HasValue ? DateTime.SpecifyKind(review.UpdatedAtUtc.Value, DateTimeKind.Utc) : null
            })
            .ToListAsync();
        if (snapshot != null)
        {
            await snapshot.CommitAsync();
        }
        return new(courtId, average, total, skip, take, items);
    }

    public async Task<ReviewFilterOptions> FilterOptionsAsync()
    {
        // Include inactive facilities too: historical/hidden reviews still need moderation.
        var venues = await context.Venues
            .AsNoTracking()
            .OrderBy(venue => venue.Name)
            .ThenBy(venue => venue.Id)
            .Select(venue => new ReviewVenueOption(venue.Id, venue.Name))
            .ToListAsync();
        var courts = await context.Courts
            .AsNoTracking()
            .OrderBy(court => court.Name)
            .ThenBy(court => court.Id)
            .Select(court => new ReviewCourtOption(court.Id, court.VenueId, court.Name))
            .ToListAsync();
        return new(venues, courts);
    }

    public async Task<ReviewFilterOptions> OwnerFilterOptionsAsync(int ownerId)
    {
        var venues = await context.Venues.AsNoTracking().Where(venue => venue.OwnerId == ownerId)
            .OrderBy(venue => venue.Name).ThenBy(venue => venue.Id)
            .Select(venue => new ReviewVenueOption(venue.Id, venue.Name)).ToListAsync();
        var courts = await context.Courts
            .AsNoTracking()
            .Where(court => context.Venues.Any(venue => venue.Id == court.VenueId
            && venue.OwnerId == ownerId))
            .OrderBy(court => court.Name)
            .ThenBy(court => court.Id)
            .Select(court => new ReviewCourtOption(court.Id, court.VenueId, court.Name))
            .ToListAsync();
        return new(venues, courts);
    }

    public Task<ResultPage<ManagedReviewReceipt>> ManagedAsync(
        int skip,
        int take,
        int? venueId = null,
        int? courtId = null,
        int? rating = null,
        string? search = null,
        bool? isHidden = null)
        => ManagedScopedAsync(null, skip, take, venueId, courtId, rating, search, isHidden);

    public Task<ResultPage<ManagedReviewReceipt>> OwnerManagedAsync(
        int ownerId,
        int skip,
        int take,
        int? venueId = null,
        int? courtId = null,
        int? rating = null,
        string? search = null,
        bool? isHidden = null)
        => ManagedScopedAsync(ownerId, skip, take, venueId, courtId, rating, search, isHidden);

    private async Task<ResultPage<ManagedReviewReceipt>> ManagedScopedAsync(int? ownerId, int skip, int take,
        int? venueId, int? courtId, int? rating, string? search, bool? isHidden)
    {
        VoucherAdminService.ValidatePage(skip, take);
        if (venueId is <= 0 || courtId is <= 0 || rating is < 1 or > 5)
        {
            throw new BookingRequestException(400, "Bo loc co so/san phai la ID duong; so sao tu 1 den 5.");
        }
        var term = search?.Trim();
        if (term?.Length > 200)
        {
            throw new BookingRequestException(400, "Từ khóa tìm kiếm tối đa 200 ký tự.");
        }
        var normalized = term?.ToLowerInvariant();
        var bookingId = int.TryParse(term?.TrimStart('#'), out var parsedId) ? parsedId : 0;
        var query = from review in context.Reviews.AsNoTracking()
                    join court in context.Courts on review.CourtId equals court.Id
                    join venue in context.Venues on court.VenueId equals venue.Id
                    join user in context.Users on review.UserId equals user.Id into users
                    from user in users.DefaultIfEmpty()
                    join profile in context.UserProfiles on review.UserId equals profile.UserId into profiles
                    from profile in profiles.DefaultIfEmpty()
                    join booking in context.Bookings on review.BookingId equals booking.Id into bookings
                    from booking in bookings.DefaultIfEmpty()
                    select new
                    {
                        Review = review,
                        Court = court,
                        Venue = venue,
                        Author = profile != null && profile.FullName != null && profile.FullName.Trim() != ""
                            ? profile.FullName.Trim()
                            : user != null && user.Username.Trim() != "" ? user.Username : "Người chơi SportHub",
                        BookingCode = booking != null ? booking.BookingCode : null
                    };
        if (ownerId.HasValue)
        {
            query = query.Where(row => row.Venue.OwnerId == ownerId.Value);
        }
        if (venueId.HasValue)
        {
            query = query.Where(row => row.Venue.Id == venueId.Value);
        }
        if (courtId.HasValue)
        {
            query = query.Where(row => row.Court.Id == courtId.Value);
        }
        if (rating.HasValue)
        {
            query = query.Where(row => row.Review.Rating == rating.Value);
        }
        if (isHidden.HasValue)
        {
            query = query.Where(row => row.Review.IsHidden == isHidden.Value);
        }
        if (!string.IsNullOrEmpty(normalized))
        {
            query = query.Where(row => row.Author.ToLower().Contains(normalized)
                || (row.Review.Comment != null && row.Review.Comment.ToLower().Contains(normalized))
                || (row.BookingCode != null && row.BookingCode.ToLower().Contains(normalized))
                || (bookingId > 0 && row.Review.BookingId == bookingId));
        }
        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(row => row.Review.Id)
            .Skip(skip)
            .Take(take)
            .Select(row => new ManagedReviewReceipt(row.Review.Id, row.Review.BookingId, row.Court.Id,
                row.Court.Name, row.Venue.Name, row.Review.Rating, row.Review.Comment, row.Review.IsHidden,
                row.Review.ModerationReason, row.Review.ModeratedAtUtc)
            {
                Author = row.Author,
                BookingCode = row.BookingCode,
                CreatedAt = DateTime.SpecifyKind(row.Review.CreatedAt, DateTimeKind.Utc),
                ModeratedAtUtc = row.Review.ModeratedAtUtc.HasValue ? DateTime.SpecifyKind(row.Review.ModeratedAtUtc.Value, DateTimeKind.Utc) : null,
                UpdatedAtUtc = row.Review.UpdatedAtUtc.HasValue ? DateTime.SpecifyKind(row.Review.UpdatedAtUtc.Value, DateTimeKind.Utc) : null
            })
            .ToListAsync();
        return new(items, total, skip, take);
    }

    public async Task SetVisibilityAsync(
        int userId,
        int reviewId,
        bool isHidden,
        string? reason,
        bool ownerOnly = false)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
        {
            throw new BookingRequestException(400, "Can ly do kiem duyet 1-500 ky tu.");
        }
        var memory = !context.Database.IsRelational();
        if (memory)
        {
            await MemoryGate.WaitAsync();
        }
        try
        {
            await using var transaction = memory ? null : await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            var review = memory ? await context.Reviews.SingleOrDefaultAsync(review => review.Id == reviewId)
                : (await context.Reviews
                    .FromSqlInterpolated($"SELECT * FROM Reviews WHERE Id = {reviewId} FOR UPDATE")
                    .ToListAsync()).SingleOrDefault();
            if (review == null)
            {
                throw new BookingRequestException(404, "Khong tim thay danh gia.");
            }
            if (ownerOnly
                && !await context.Courts
                .Where(court => court.Id == review.CourtId)
                .Join(
                context.Venues,
                court => court.VenueId,
                venue => venue.Id,
                (
                _,
                venue) => venue.OwnerId)
                .AnyAsync(owner => owner == userId))
            {
                throw new BookingRequestException(403, "Review khong thuoc venue cua ban.");
            }
            if (review.IsHidden != isHidden)
            {
                review.IsHidden = isHidden;
                review.ModerationReason = reason.Trim();
                review.ModeratedByUserId = userId;
                review.ModeratedAtUtc = clock.GetUtcNow().UtcDateTime;
                await context.SaveChangesAsync();
            }
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
        }
        finally
        {
            if (memory)
            {
                MemoryGate.Release();
            }
        }
    }
}
