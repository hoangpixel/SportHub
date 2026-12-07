using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.DTOs.OpenPlay;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public record CourtBookingReceipt(int Id, string BookingCode, string Status, decimal TotalAmount)
{
    public decimal Subtotal { get; init; } = TotalAmount;
    public decimal Discount { get; init; }
    public string? VoucherCode { get; init; }
    public DateTime? HoldExpiresAtUtc { get; init; }
    public int PriceRevision { get; init; }
    public int? CustomerId { get; init; }
    public int? CreatedByUserId { get; init; }
    public string? ContactPhone { get; init; }
}
public record ExistingCourtBooking(
    CourtBookingReceipt Receipt,
    int? UserId,
    DateTime Date,
    string? Note,
    IReadOnlyList<int> Slots,
    int CourtId)
{
    public string? GuestName { get; init; }
    public string? GuestPhone { get; init; }
    public string? RequestVoucherCode { get; init; }
    public decimal? RequestTotalAmount { get; init; }
    public int? CreatedByUserId { get; init; }
    public string BookingType { get; init; } = "PRIVATE";
    public string? OpenPlayTitle { get; init; }
    public string? OpenPlayLevel { get; init; }
    public int? MinPlayers { get; init; }
    public int? MaxPlayers { get; init; }
    public DateTime? JoinDeadline { get; init; }
    public int? InitialPlayers { get; init; }
    public IReadOnlyList<(string Name, string Phone)> OpenPlayGuests { get; init; } = [];
}

public class CourtBookingStore(AppDbContext context, PendingBookingPolicy? pendingPolicy = null)
{
    private readonly PendingBookingPolicy policy = pendingPolicy ?? PendingBookingPolicy.Default;
    private void RequireTransaction()
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction == null)
        {
            throw new InvalidOperationException("Booking operations require an active transaction.");
        }
    }

    public virtual async Task<ExistingCourtBooking?> FindAsync(string code)
    {
        RequireTransaction();
        var booking = await context.Bookings.AsNoTracking().Include(booking => booking.BookingDetails)
            .Include(booking => booking.Participants)
            .SingleOrDefaultAsync(booking => booking.BookingCode == code);
        if (booking == null)
        {
            return null;
        }
        var courts = booking.BookingDetails.Select(detail => detail.CourtId).Distinct().ToList();
        return new(
            Receipt(booking),
            booking.UserId,
            booking.BookingDate,
            booking.Note,
            booking.BookingDetails.Select(detail => detail.TimeSlotId).Order().ToList(),
            courts.Count == 1 ? courts[0] : -1)
        {
            CreatedByUserId = booking.CreatedByUserId,
            RequestVoucherCode = booking.RequestTotalAmount.HasValue ? booking.RequestVoucherCode : booking.VoucherCode,
            RequestTotalAmount = booking.RequestTotalAmount ?? booking.TotalAmount,
            BookingType = booking.BookingType,
            OpenPlayTitle = booking.OpenPlayTitle,
            OpenPlayLevel = booking.OpenPlayLevel,
            MinPlayers = booking.MinPlayers,
            MaxPlayers = booking.MaxPlayers,
            JoinDeadline = booking.JoinDeadline,
            InitialPlayers = booking.InitialPlayersSnapshot ?? booking.Participants.Count(participant => participant.Status == "JOINED"),
            GuestName = booking.GuestName,
            GuestPhone = booking.GuestPhone,
            OpenPlayGuests = booking.Participants
                .Where(participant => participant.UserId == null
                    && participant.GuestName != null
                    && participant.GuestPhone != null
                    && !participant.GuestName.StartsWith("Bạn đi cùng #", StringComparison.Ordinal))
                .Select(participant => (participant.GuestName!, participant.GuestPhone!))
                .ToList()
        };
    }

    public virtual Task<CourtBookingReceipt> CreateAsync(
        int userId,
        int courtId,
        DateTime date,
        string code,
        string? note,
        IReadOnlyList<CourtBaseSlotDto> slots,
        BookingQuote? quote = null,
        string? contactPhone = null) =>
        CreateCoreAsync(userId, userId, courtId, date, code, note, slots, quote, contactPhone, null);

    public Task<CourtBookingReceipt> CreateForCustomerAsync(
        int customerId,
        int createdByUserId,
        int courtId,
        DateTime date,
        string code,
        string? note,
        IReadOnlyList<CourtBaseSlotDto> slots,
        BookingQuote quote,
        string? contactPhone = null) =>
        CreateCoreAsync(
            customerId,
            createdByUserId,
            courtId,
            date,
            code,
            note,
            slots,
            quote,
            contactPhone,
            null,
            null,
            null);

    public Task<CourtBookingReceipt> CreateForGuestAsync(
        string guestName,
        string guestPhone,
        int createdByUserId,
        int courtId,
        DateTime date,
        string code,
        string? note,
        IReadOnlyList<CourtBaseSlotDto> slots,
        BookingQuote quote) =>
        CreateCoreAsync(
            null,
            createdByUserId,
            courtId,
            date,
            code,
            note,
            slots,
            quote,
            guestPhone,
            null,
            guestName,
            guestPhone);

    public Task<CourtBookingReceipt> CreateOpenPlayAsync(
        int userId,
        int courtId,
        DateTime date,
        string code,
        string? note,
        IReadOnlyList<CourtBaseSlotDto> slots,
        BookingQuote quote,
        string? contactPhone,
        OpenPlayBookingOptions openPlay) =>
        CreateCoreAsync(userId, userId, courtId, date, code, note, slots, quote, contactPhone, openPlay, null, null);

    public Task<CourtBookingReceipt> CreateOpenPlayForCustomerAsync(
        int customerId,
        int createdByUserId,
        int courtId,
        DateTime date,
        string code,
        string? note,
        IReadOnlyList<CourtBaseSlotDto> slots,
        BookingQuote quote,
        string? contactPhone,
        OpenPlayBookingOptions openPlay) =>
        CreateCoreAsync(
            customerId,
            createdByUserId,
            courtId,
            date,
            code,
            note,
            slots,
            quote,
            contactPhone,
            openPlay,
            null,
            null);

    private async Task<CourtBookingReceipt> CreateCoreAsync(
        int? userId,
        int createdByUserId,
        int courtId,
        DateTime date,
        string code,
        string? note,
        IReadOnlyList<CourtBaseSlotDto> slots,
        BookingQuote? quote,
        string? contactPhone,
        OpenPlayBookingOptions? openPlay,
        string? guestName = null,
        string? guestPhone = null)
    {
        RequireTransaction();
        var subtotal = slots.Sum(slot => slot.Price);
        quote ??= new(subtotal, 0, subtotal, null, null);
        if (quote.Subtotal != subtotal || quote.Discount < 0 || quote.TotalAmount < 0
            || quote.TotalAmount != subtotal - quote.Discount)
        {
            throw new InvalidOperationException("Invalid booking quote.");
        }
        var created = policy.UtcNow;
        var booking = new Booking
        {
            UserId = userId,
            GuestName = guestName,
            GuestPhone = guestPhone,
            CreatedByUserId = createdByUserId,
            BookingCode = code,
            BookingDate = date,
            Note = note,
            ContactPhone = contactPhone,
            CreatedAtUtc = created,
            HoldExpiresAtUtc = policy.Deadline(created, slots.Min(slot => date + slot.StartTime)),
            DeadlineSource = "CREATED",
            RequestVoucherCode = quote.VoucherCode,
            RequestTotalAmount = quote.TotalAmount,
            Status = BookingStatus.Pending,
            Subtotal = quote.Subtotal,
            Discount = quote.Discount,
            TotalAmount = quote.TotalAmount,
            VoucherId = quote.VoucherId,
            VoucherCode = quote.VoucherCode,
            BookingType = openPlay == null ? "PRIVATE" : "OPEN_PLAY",
            OpenPlayTitle = openPlay?.Title,
            OpenPlayLevel = openPlay?.Level,
            OpenPlayDescription = openPlay == null ? null : note,
            MinPlayers = openPlay?.MinPlayers,
            MaxPlayers = openPlay?.MaxPlayers,
            JoinDeadline = openPlay?.JoinDeadline,
            InitialPlayersSnapshot = openPlay?.InitialPlayers,
            BookingDetails = slots.Select(slot => new BookingDetail
            {
                CourtId = courtId,
                TimeSlotId = slot.TimeSlotId,
                Date = date,
                Price = slot.Price
            }).ToList()
        };
        if (openPlay != null)
        {
            if (!userId.HasValue)
            {
                throw new BookingRequestException(400, "Khách vãng lai không thể tạo buổi Open Play.");
            }
            var localCreated = VenueClock.ToVenueLocal(created);
            booking.Participants.Add(new BookingParticipant
            {
                UserId = userId.Value,
                Status = "JOINED",
                JoinedAt = localCreated
            });
            foreach (var guest in openPlay.Guests ?? [])
            {
                booking.Participants.Add(new BookingParticipant
                {
                    GuestName = guest.GuestName,
                    GuestPhone = guest.GuestPhone,
                    AddedByUserId = userId.Value,
                    Status = "JOINED",
                    JoinedAt = localCreated
                });
            }
            for (var index = (openPlay.Guests?.Count ?? 0) + 1; index < openPlay.InitialPlayers; index++)
            {
                booking.Participants.Add(new BookingParticipant
                {
                    GuestName = $"Bạn đi cùng #{index}",
                    GuestPhone = booking.ContactPhone,
                    AddedByUserId = userId.Value,
                    OpenPlayGroupLeaderId = userId.Value,
                    Status = "JOINED",
                    JoinedAt = localCreated
                });
            }
        }
        if (booking.HoldExpiresAtUtc <= policy.UtcNow)
        {
            throw new BookingRequestException(409, "Da toi gio slot dau, khong the tao hold moi.");
        }
        context.Bookings.Add(booking);
        await context.SaveChangesAsync();
        if (quote.VoucherId.HasValue)
        {
            await BookingVoucherPricing.ReserveAsync(context, booking, policy.UtcNow);
            await context.SaveChangesAsync();
        }
        return Receipt(booking);
    }

    private CourtBookingReceipt Receipt(Booking booking) =>
        new(
        booking.Id, booking.BookingCode!, policy.Status(booking), booking.TotalAmount)
        {
            CustomerId = booking.UserId,
            CreatedByUserId = booking.CreatedByUserId,
            ContactPhone = booking.ContactPhone,
            Subtotal = booking.Subtotal,
            Discount = booking.Discount,
            VoucherCode = booking.VoucherCode,
            HoldExpiresAtUtc = booking.HoldExpiresAtUtc.HasValue ? DateTime.SpecifyKind(booking.HoldExpiresAtUtc.Value, DateTimeKind.Utc) : null,
            PriceRevision = booking.PriceRevision
        };

    public virtual async Task<bool> TransitionAsync(int id, string status)
    {
        RequireTransaction();
        if (status is not ("CONFIRMED" or "REJECTED"))
        {
            return false;
        }
        var next = status == "CONFIRMED" ? BookingStatus.Confirmed : BookingStatus.Rejected;
        Booking? booking;
        if (context.Database.IsRelational())
        {
            booking = await context.Bookings
                .FromSqlInterpolated($"SELECT * FROM Bookings WHERE Id = {id} FOR UPDATE")
                .SingleOrDefaultAsync();
        }
        else
        {
            booking = await context.Bookings.SingleOrDefaultAsync(booking => booking.Id == id);
        }
        if (booking == null || booking.Status != BookingStatus.Pending)
        {
            return false;
        }
        policy.RequireLive(booking);
        if (next == BookingStatus.Confirmed)
        {
            throw new BookingRequestException(409, "Booking PRIVATE chi duoc CONFIRMED khi thanh toan SUCCESS. Hay thanh toan tren don dang cho.");
        }
        if (await context.Payments.AnyAsync(payment => payment.BookingId == id
            && payment.Status == PaymentStatus.Success))
        {
            return false;
        }
        if (next == BookingStatus.Rejected)
        {
            await PendingBookingService.InvalidateAttemptsAsync(context, id, "BOOKING_REJECTED");
            await PendingBookingService.ReleaseVoucherReservationAsync(context, id);
        }
        booking.Status = next;
        await context.SaveChangesAsync();
        return true;
    }
}
