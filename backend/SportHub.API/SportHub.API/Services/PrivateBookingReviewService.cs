using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed record PrivateReviewReceipt(
    int Id,
    int BookingId,
    int CourtId,
    int UserId,
    int Rating,
    string? Comment,
    DateTime CreatedAt,
    string? CourtName,
    string? BookingCode)
{
    public DateTime? UpdatedAtUtc { get; init; }
    public bool IsHidden { get; init; }
}
public sealed record PrivateBookingHistory(
    int Id,
    string? BookingCode,
    string Status,
    DateTime BookingDate,
    decimal Subtotal,
    decimal Discount,
    decimal TotalAmount,
    string? VoucherCode,
    DateTime? EndsAt,
    bool CanReview,
    string? ReviewBlockReason,
    IReadOnlyList<BookingPlayedSlot> Slots,
    PrivateReviewReceipt? Review)
{
    public DateTime? HoldExpiresAtUtc { get; init; }
    public DateTime ServerNowUtc { get; init; }
    public bool CanCancel { get; init; }
    public int PriceRevision { get; init; }
    public string? CancellationReason { get; init; }
    public string? ContactPhone { get; init; }
}

public sealed class PrivateBookingReviewService(
    AppDbContext context,
    BookingLifecycleService lifecycle,
    PendingBookingPolicy? pendingPolicy = null)
{
    private static readonly SemaphoreSlim MemoryGate = new(1, 1);

    public async Task<IReadOnlyList<PrivateBookingHistory>> ListBookingsAsync(int userId, int skip, int take)
    {
        ValidatePage(skip, take);
        var bookings = await context.Bookings
            .AsNoTracking()
            .Include(booking => booking.Review)
            .Where(booking => booking.UserId == userId)
            .OrderByDescending(booking => booking.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync();
        var result = new List<PrivateBookingHistory>();
        foreach (var booking in bookings)
        {
            result.Add(await HistoryAsync(booking));
        }
        return result;
    }

    public async Task<PrivateBookingHistory> GetBookingAsync(int userId, int bookingId)
    {
        var booking = await context.Bookings
            .AsNoTracking()
            .Include(booking => booking.Review)
            .SingleOrDefaultAsync(booking => booking.Id == bookingId);
        RequireOwner(booking, userId);
        return await HistoryAsync(booking!);
    }

    public async Task<IReadOnlyList<PrivateReviewReceipt>> ListReviewsAsync(int userId, int skip, int take)
    {
        ValidatePage(skip, take);
        var reviews = await context.Reviews
            .AsNoTracking()
            .Include(review => review.Booking)
            .Where(review => review.UserId == userId
                && review.Booking.UserId == userId)
            .OrderByDescending(review => review.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync();
        var courtIds = reviews.Select(review => review.CourtId).Distinct().ToList();
        var courts = await context.Courts
            .AsNoTracking()
            .Where(court => courtIds.Contains(court.Id))
            .ToDictionaryAsync(court => court.Id, court => court.Name);
        return reviews
            .Select(review => Receipt(
            review,
            courts.GetValueOrDefault(review.CourtId),
            review.Booking.BookingCode))
            .ToList();
    }

    public async Task<PrivateReviewReceipt> CreateAsync(
        int userId,
        int bookingId,
        int rating,
        string? comment)
    {
        if (rating is < 1 or > 5 || comment?.Length > Review.MaxCommentLength)
        {
            throw new BookingRequestException(400, "Danh gia can 1-5 sao, nhan xet toi da 2000 ky tu.");
        }
        var memory = !context.Database.IsRelational();
        if (memory)
        {
            await MemoryGate.WaitAsync();
        }
        try
        {
            await using var transaction = memory ? null : await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            Booking? booking;
            if (memory)
            {
                booking = await context.Bookings.SingleOrDefaultAsync(booking => booking.Id == bookingId);
            }
            else
            {
                booking = await context.Bookings
                    .FromSqlInterpolated($"SELECT * FROM Bookings WHERE Id = {bookingId} FOR UPDATE")
                    .SingleOrDefaultAsync();
            }
            RequireOwner(booking, userId);
            if (await context.Reviews.AnyAsync(review => review.BookingId == bookingId))
            {
                throw new BookingRequestException(409, "Don nay da duoc danh gia. Moi booking chi co mot Review.");
            }
            var state = await lifecycle.ReadAsync(bookingId);
            if (!state.IsKnown)
            {
                throw new BookingRequestException(409, "Khong xac minh duoc mot san duy nhat va toan bo khung gio cua booking.");
            }
            if (booking!.Status != BookingStatus.Completed)
            {
                throw new BookingRequestException(409, "Chi danh gia booking COMPLETED sau khi choi xong; thanh toan SUCCESS chua du.");
            }
            if (!state.HasEnded)
            {
                throw new BookingRequestException(409, "Chua het gio cua tat ca khung gio trong booking.");
            }
            var createdAt = DateTime.UtcNow;
            var review = new Review
            {
                BookingId = bookingId,
                UserId = userId,
                CourtId = state.Slots[0].CourtId,
                Rating = rating,
                Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
                CreatedAt = new DateTime(createdAt.Ticks - createdAt.Ticks % 10, DateTimeKind.Utc)
            };
            context.Reviews.Add(review);
            await context.SaveChangesAsync();
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
            return Receipt(review, state.Slots[0].CourtName, booking.BookingCode);
        }
        finally
        {
            if (memory)
            {
                MemoryGate.Release();
            }
        }
    }

    public async Task<PrivateReviewReceipt> UpdateAsync(
        int userId,
        int bookingId,
        int rating,
        string? comment,
        DateTime? expectedUpdatedAtUtc = null)
    {
        if (rating is < 1 or > 5 || comment?.Length > Review.MaxCommentLength)
        {
            throw new BookingRequestException(400, "Danh gia can 1-5 sao, nhan xet toi da 2000 ky tu.");
        }
        var memory = !context.Database.IsRelational();
        if (memory)
        {
            await MemoryGate.WaitAsync();
        }
        try
        {
            await using var transaction = memory ? null : await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            var booking = await context.Bookings
                .AsNoTracking()
                .SingleOrDefaultAsync(b => b.Id == bookingId);
            RequireOwner(booking, userId);
            var review = memory ? await context.Reviews.SingleOrDefaultAsync(r => r.BookingId == bookingId)
                : (await context.Reviews
                    .FromSqlInterpolated($"SELECT * FROM Reviews WHERE BookingId = {bookingId} FOR UPDATE")
                    .ToListAsync()).SingleOrDefault();
            if (review == null)
            {
                throw new BookingRequestException(404, "Don chua co danh gia de chinh sua.");
            }
            if (!memory)
            {
                await context.Entry(review).ReloadAsync();
            }
            if (review.UserId != userId)
            {
                throw new BookingRequestException(403, "Ban khong so huu danh gia nay.");
            }
            if (expectedUpdatedAtUtc.HasValue
                && (!review.UpdatedAtUtc.HasValue
                || DateTime.SpecifyKind(expectedUpdatedAtUtc.Value, DateTimeKind.Utc) != DateTime.SpecifyKind(review.UpdatedAtUtc.Value, DateTimeKind.Utc)))
            {
                throw new BookingRequestException(409, "Review da thay doi. Hay tai lai truoc khi sua.");
            }
            var normalized = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
            if (review.Rating != rating || review.Comment != normalized)
            {
                review.Rating = rating;
                review.Comment = normalized;
                var now = DateTime.UtcNow;
                review.UpdatedAtUtc = new DateTime(now.Ticks - now.Ticks % 10, DateTimeKind.Utc);
                // Visibility and moderation metadata remain exclusively controlled by moderation.
                await context.SaveChangesAsync();
            }
            var courtName = await context.Courts
                .Where(c => c.Id == review.CourtId)
                .Select(c => c.Name)
                .SingleOrDefaultAsync();
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
            return Receipt(review, courtName, booking!.BookingCode);
        }
        finally
        {
            if (memory)
            {
                MemoryGate.Release();
            }
        }
    }

    private async Task<PrivateBookingHistory> HistoryAsync(Booking booking)
    {
        var state = await lifecycle.ReadAsync(booking.Id);
        var reason = booking.Review != null ? "Don da duoc danh gia." : !state.IsKnown ? "Chua xac minh duoc san/khung gio."
            : booking.Status != BookingStatus.Completed ? "Chi danh gia sau khi nhan vien hoan tat booking."
            : !state.HasEnded ? "Chua het gio cua tat ca khung gio." : null;
        var policy = pendingPolicy ?? PendingBookingPolicy.Default;
        var success = await context.Payments.AnyAsync(payment => payment.BookingId == booking.Id
            && payment.Status == PaymentStatus.Success);
        return new(
            booking.Id,
            booking.BookingCode,
            policy.Status(booking, success),
            booking.BookingDate,
            booking.Subtotal,
            booking.Discount,
            booking.TotalAmount,
            booking.VoucherCode,
            state.EndsAt,
            reason == null,
            reason,
            state.Slots,
            booking.Review == null ? null : Receipt(
                booking.Review,
                state.Slots.FirstOrDefault()?.CourtName,
                booking.BookingCode))
        {
            HoldExpiresAtUtc = booking.HoldExpiresAtUtc.HasValue ? DateTime.SpecifyKind(booking.HoldExpiresAtUtc.Value, DateTimeKind.Utc) : null,
            ServerNowUtc = policy.UtcNow,
            CanCancel = booking.Status == BookingStatus.Pending && !success && !policy.IsExpired(booking),
            PriceRevision = booking.PriceRevision,
            CancellationReason = booking.CancellationReason,
            ContactPhone = booking.ContactPhone
        };
    }

    private static PrivateReviewReceipt Receipt(Review review, string? courtName, string? bookingCode) =>
        new(review.Id, review.BookingId, review.CourtId, review.UserId, review.Rating, review.Comment,
            DateTime.SpecifyKind(review.CreatedAt, DateTimeKind.Utc), courtName, bookingCode)
        {
            UpdatedAtUtc = review.UpdatedAtUtc.HasValue ? DateTime.SpecifyKind(review.UpdatedAtUtc.Value, DateTimeKind.Utc) : null,
            IsHidden = review.IsHidden
        };

    private static void RequireOwner(Booking? booking, int userId)
    {
        if (booking == null)
        {
            throw new BookingRequestException(404, "Khong tim thay booking.");
        }
        if (booking.UserId != userId)
        {
            throw new BookingRequestException(403, "Ban khong so huu booking nay.");
        }
    }

    private static void ValidatePage(int skip, int take)
    {
        if (skip < 0 || take is < 1 or > 100)
        {
            throw new BookingRequestException(400, "Phan trang khong hop le (take 1-100).");
        }
    }
}

