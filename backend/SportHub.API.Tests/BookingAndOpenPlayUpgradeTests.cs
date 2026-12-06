using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PayOS.Models.Webhooks;
using SportHub.API.Data;
using SportHub.API.DTOs.Booking;
using SportHub.API.DTOs.OpenPlay;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class BookingAndOpenPlayUpgradeTests
{
    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class InMemoryUsageReader(AppDbContext context, PendingBookingPolicy policy)
        : CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance, policy)
    {
        protected override Task<CourtUsageResult> ReadExternalAsync(int courtId, DateTime from, DateTime? until) =>
            Task.FromResult(new CourtUsageResult(true, []));
    }

    private sealed class FakePayOSGateway(WebhookData verifiedData) : IPayOSGateway
    {
        public Task<PayOSLink> CreateAsync(long orderCode, long amount, DateTime expiresAtUtc, int bookingId) =>
            Task.FromResult(new PayOSLink("link-1", orderCode, amount, "https://pay.local", "qr", expiresAtUtc));

        public Task<PayOSLink> CreateGroupAsync(long orderCode, long amount, DateTime expiresAtUtc, int groupId) =>
            Task.FromResult(new PayOSLink("link-g", orderCode, amount, "https://pay.local", "qr", expiresAtUtc));

        public Task<WebhookData> VerifyAsync(Webhook webhook) => Task.FromResult(verifiedData);

        public Task<JsonElement> LookupAsync(long orderCode) => Task.FromResult(JsonDocument.Parse("{}").RootElement);
    }

    private static ClaimsPrincipal AdminPrincipal(int userId = 99) => new(new ClaimsIdentity(
    [
        new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
        new Claim(ClaimTypes.Role, "ADMIN"),
        new Claim("permission", Permissions.ManageBookings),
        new Claim("permission", Permissions.CreateBooking),
        new Claim("permission", Permissions.RefundPayment),
        new Claim("permission", Permissions.ManageOpenPlayParticipants)
    ], "TestAuth"));

    private static IConfiguration BuildConfig() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Refund:DaysToRefund"] = "3"
        })
        .Build();

    private static async Task<(AppDbContext Context, MutableClock Clock, DateTime PlayDate)> CreateSeededAsync(string dbName)
    {
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero)); // 10:00 UTC+7
        var localNow = VenueClock.ToVenueLocal(clock.GetUtcNow().UtcDateTime);
        var playDate = localNow.Date.AddDays(1); // Tomorrow 00:00

        var options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(dbName).Options;
        var context = new AppDbContext(options);

        context.Users.AddRange(
            new User { Id = 1, Username = "host1", Email = "host1@sporthub.vn", Status = UserStatus.Active, Profile = new UserProfile { UserId = 1, FullName = "Host One", Phone = "0901234567" } },
            new User { Id = 2, Username = "player2", Email = "player2@sporthub.vn", Status = UserStatus.Active, Profile = new UserProfile { UserId = 2, FullName = "Player Two", Phone = "0902222222" } },
            new User { Id = 3, Username = "noemail_user", Email = "", Status = UserStatus.Active, Profile = new UserProfile { UserId = 3, FullName = "No Email" } },
            new User { Id = 99, Username = "admin1", Email = "admin@sporthub.vn", Status = UserStatus.Active, Profile = new UserProfile { UserId = 99, FullName = "Admin One" } }
        );
        context.Sports.Add(new Sport { Id = 1, Name = "Badminton", Status = "ACTIVE" });
        context.Venues.Add(new Venue { Id = 1, OwnerId = 99, Name = "SportHub Q1", Address = "123 Le Loi", City = "Hồ Chí Minh", District = "Quận 1", Status = "ACTIVE" });
        context.Courts.Add(new Court { Id = 1, VenueId = 1, SportId = 1, Name = "Sân 1", Status = "AVAILABLE", OpenPlayEnabled = true, OpenPlayMaxCapacity = 10, Capacity = 10 });
        var dayOfWeek = playDate.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)playDate.DayOfWeek;
        context.CourtSchedules.Add(new CourtSchedule { Id = 1, CourtId = 1, DayOfWeek = dayOfWeek, OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(22), IsActive = true });
        context.TimeSlots.Add(new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(18), EndTime = TimeSpan.FromHours(19), Status = "ACTIVE" });
        context.CourtPrices.Add(new CourtPrice { Id = 1, CourtId = 1, TimeSlotId = 1, DayOfWeek = dayOfWeek, Price = 100000m, Status = "ACTIVE" });
        context.Vouchers.Add(new Voucher
        {
            Id = 1,
            Code = "GUEST20",
            DiscountType = DiscountType.FixedAmount,
            DiscountValue = 20000m,
            MinAmount = 50000m,
            ExpiryDate = playDate.AddDays(30),
            UsageLimit = 10,
            PerUserLimit = 1,
            IsActive = true
        });

        await context.SaveChangesAsync();
        return (context, clock, playDate);
    }

    [Fact]
    public async Task Scenario1_CreateOpenPlay_Confirm_List_And_ReplayAfterJoin_Succeeds()
    {
        var dbName = Guid.NewGuid().ToString();
        var (context, clock, playDate) = await CreateSeededAsync(dbName);
        var policy = new PendingBookingPolicy(clock, new BookingHoldOptions(15, 30));
        var usage = new InMemoryUsageReader(context, policy);
        var store = new CourtBookingStore(context, policy);
        var writer = new PrivateBookingWriter(context, usage, store, policy);
        var openPlayService = new OpenPlayService(context, clock);

        var requestId = Guid.NewGuid();
        var joinDeadline = DateTime.SpecifyKind(playDate.AddHours(16), DateTimeKind.Unspecified); // 2h before 18:00
        var request = new CreateOpenPlayRequest
        {
            CourtId = 1,
            Date = playDate,
            TimeSlotIds = [1],
            RequestId = requestId,
            Title = "Giao lưu cầu lông tối",
            Level = "Mọi trình độ",
            MinPlayers = 3,
            MaxPlayers = 6,
            InitialPlayers = 1,
            JoinDeadline = joinDeadline
        };
        var options = new OpenPlayBookingOptions(request.Title, request.Level, request.MinPlayers, request.MaxPlayers, request.JoinDeadline, 1);

        var created = await writer.CreateAsync(1, request, openPlay: options);
        Assert.False(created.Replayed);

        // Confirm booking (simulate successful payment)
        var booking = await context.Bookings.SingleAsync(b => b.Id == created.Receipt.Id);
        booking.Status = BookingStatus.Confirmed;
        context.Payments.Add(new Payment { BookingId = booking.Id, Amount = booking.TotalAmount, PaymentMethod = PaymentMethod.BankTransfer, Status = PaymentStatus.Success, PaidAt = clock.GetUtcNow().UtcDateTime });
        await context.SaveChangesAsync();

        // Visible in Open Play list
        var list = await openPlayService.ListAsync(new OpenPlayQuery(), currentUserId: 2, CancellationToken.None);
        Assert.Contains(list.Items, s => s.Id == booking.Id && s.MinPlayers == 3);

        // Another user joins
        await openPlayService.JoinAsync(booking.Id, 2, 1, CancellationToken.None);

        // Replay same requestId must NOT throw 409 even after another user joined
        var replayed = await writer.CreateAsync(1, request, openPlay: options);
        Assert.True(replayed.Replayed);
        Assert.Equal(booking.Id, replayed.Receipt.Id);
    }

    [Fact]
    public async Task Scenario2_HostCannotLeave_And_CannotCancelConfirmedOpenPlay_Returns403()
    {
        var dbName = Guid.NewGuid().ToString();
        var (context, clock, playDate) = await CreateSeededAsync(dbName);
        var policy = new PendingBookingPolicy(clock, new BookingHoldOptions(15, 30));
        var openPlayService = new OpenPlayService(context, clock);
        var pendingService = new PendingBookingService(context, policy);
        var cancelService = new BookingCancellationService(context, new BookingLifecycleService(context), clock);

        var confirmedOpenPlay = new Booking
        {
            Id = 50,
            UserId = 1,
            BookingCode = "SH_OP_50",
            BookingDate = playDate,
            BookingType = "OPEN_PLAY",
            Status = BookingStatus.Confirmed,
            OpenPlayTitle = "Kèo tối",
            OpenPlayLevel = "Mọi trình độ",
            MinPlayers = 2,
            MaxPlayers = 4,
            JoinDeadline = DateTime.SpecifyKind(playDate.AddHours(16), DateTimeKind.Unspecified),
            TotalAmount = 100000m,
            BookingDetails = [new BookingDetail { CourtId = 1, TimeSlotId = 1, Date = playDate, Price = 100000m }],
            Participants = [new BookingParticipant { UserId = 1, Status = "JOINED", JoinedAt = VenueClock.ToVenueLocal(clock.GetUtcNow().UtcDateTime) }]
        };
        context.Bookings.Add(confirmedOpenPlay);
        await context.SaveChangesAsync();

        var leaveEx = await Assert.ThrowsAsync<BookingRequestException>(() => openPlayService.LeaveAsync(50, 1, CancellationToken.None));
        Assert.Equal(403, leaveEx.StatusCode);
        Assert.Equal("HOST_CANNOT_LEAVE", leaveEx.Code);

        var pendingCancelEx = await Assert.ThrowsAsync<BookingRequestException>(() => pendingService.CancelAsync(1, 50));
        Assert.Equal(403, pendingCancelEx.StatusCode);
        Assert.Equal("HOST_CANNOT_CANCEL_OPEN_PLAY", pendingCancelEx.Code);

        var quoteCancelEx = await Assert.ThrowsAsync<BookingRequestException>(() => cancelService.QuoteAsync(1, 50));
        Assert.Equal(403, quoteCancelEx.StatusCode);
        Assert.Equal("HOST_CANNOT_CANCEL_OPEN_PLAY", quoteCancelEx.Code);
    }

    [Fact]
    public async Task Scenario3_ParticipantCannotLeaveAfterCutoff_And_DeadlineWithin1HourRejected()
    {
        var dbName = Guid.NewGuid().ToString();
        var (context, clock, playDate) = await CreateSeededAsync(dbName);
        var policy = new PendingBookingPolicy(clock, new BookingHoldOptions(15, 30));
        var openPlayService = new OpenPlayService(context, clock);
        var adminOps = new AdminBookingOperationsService(context, policy, new InMemoryUsageReader(context, policy), BuildConfig());

        var joinDeadline = DateTime.SpecifyKind(playDate.AddHours(16), DateTimeKind.Unspecified); // 16:00 local
        context.Bookings.Add(new Booking
        {
            Id = 60,
            UserId = 1,
            BookingCode = "SH_OP_60",
            BookingDate = playDate,
            BookingType = "OPEN_PLAY",
            Status = BookingStatus.Confirmed,
            OpenPlayTitle = "Kèo chốt 16h",
            OpenPlayLevel = "Mọi trình độ",
            MinPlayers = 2,
            MaxPlayers = 4,
            JoinDeadline = joinDeadline,
            TotalAmount = 100000m,
            BookingDetails = [new BookingDetail { CourtId = 1, TimeSlotId = 1, Date = playDate, Price = 100000m }],
            Participants =
            [
                new BookingParticipant { UserId = 1, Status = "JOINED", JoinedAt = VenueClock.ToVenueLocal(clock.GetUtcNow().UtcDateTime) },
                new BookingParticipant { UserId = 2, Status = "JOINED", JoinedAt = VenueClock.ToVenueLocal(clock.GetUtcNow().UtcDateTime) }
            ]
        });
        await context.SaveChangesAsync();

        // Attempting to set JoinDeadline to 17:30 (only 30 mins before 18:00) -> 400
        var invalidDeadline = DateTime.SpecifyKind(playDate.AddHours(17).AddMinutes(30), DateTimeKind.Unspecified);
        var deadlineEx = await Assert.ThrowsAsync<BookingRequestException>(() =>
            adminOps.UpdateOpenPlayJoinDeadlineAsync(60, AdminPrincipal(), new AdminUpdateJoinDeadlineRequest(invalidDeadline, "test"), CancellationToken.None));
        Assert.Equal(400, deadlineEx.StatusCode);

        // Advance clock past 16:00 local (09:05 UTC = 16:05 UTC+7)
        clock.Now = new DateTimeOffset(VenueClock.ToUtc(playDate.AddHours(16).AddMinutes(5)), TimeSpan.Zero);

        var leaveEx = await Assert.ThrowsAsync<BookingRequestException>(() => openPlayService.LeaveAsync(60, 2, CancellationToken.None));
        Assert.Equal(409, leaveEx.StatusCode);
        Assert.Equal("LEAVE_LOCKED_AFTER_CUTOFF", leaveEx.Code);
    }

    [Fact]
    public async Task Scenario4_OpenPlayCutoffWorker_CancelsWhenBelowMin_SetsRefundPending_AndThrowsOnMissingEmail()
    {
        var dbName = Guid.NewGuid().ToString();
        var (context, clock, playDate) = await CreateSeededAsync(dbName);
        var cutoffService = new OpenPlayCutoffService(context, clock, BuildConfig(), NullLogger<OpenPlayCutoffService>.Instance);

        var pastDeadline = VenueClock.ToVenueLocal(clock.GetUtcNow().UtcDateTime).AddMinutes(-5);
        context.Bookings.Add(new Booking
        {
            Id = 70,
            UserId = 1,
            BookingCode = "SH_OP_70",
            BookingDate = playDate,
            BookingType = "OPEN_PLAY",
            Status = BookingStatus.Confirmed,
            OpenPlayTitle = "Kèo thiếu người",
            OpenPlayLevel = "Mọi trình độ",
            MinPlayers = 4,
            MaxPlayers = 6,
            JoinDeadline = pastDeadline,
            TotalAmount = 100000m,
            BookingDetails = [new BookingDetail { CourtId = 1, TimeSlotId = 1, Date = playDate, Price = 100000m }],
            Payments = [new Payment { Amount = 100000m, PaymentMethod = PaymentMethod.BankTransfer, Status = PaymentStatus.Success, PaidAt = clock.GetUtcNow().UtcDateTime }],
            Participants =
            [
                new BookingParticipant { UserId = 1, Status = "JOINED", JoinedAt = pastDeadline.AddHours(-2) },
                new BookingParticipant { UserId = 2, Status = "JOINED", JoinedAt = pastDeadline.AddHours(-1) },
                new BookingParticipant { UserId = null, GuestName = "Khách đi cùng", GuestPhone = "0909999999", AddedByUserId = 1, Status = "JOINED", JoinedAt = pastDeadline.AddHours(-1) }
            ]
        });
        await context.SaveChangesAsync();

        var processed = await cutoffService.ProcessDueSessionsAsync(CancellationToken.None);
        Assert.Equal(1, processed);

        var updated = await context.Bookings.SingleAsync(b => b.Id == 70);
        Assert.Equal(BookingStatus.Cancelled, updated.Status);
        Assert.Equal("OPEN_PLAY_MIN_NOT_MET", updated.CancellationReason);
        Assert.Equal("REFUND_PENDING", updated.RefundStatus);
        Assert.Equal(100000m, updated.RefundAmount);
        Assert.NotNull(updated.OpenPlayAutoCancelProcessedAt);

        var outboxes = await context.NotificationOutboxes.Where(o => o.BookingId == 70).ToListAsync();
        Assert.Equal(2, outboxes.Count); // Host (1) + registered participant (2); guest skipped
        Assert.Contains(outboxes, o => o.RecipientUserId == 1 && o.RecipientEmail == "host1@sporthub.vn");
        Assert.Contains(outboxes, o => o.RecipientUserId == 2 && o.RecipientEmail == "player2@sporthub.vn");

        // Now test Q4: registered participant with empty Email MUST throw InvalidOperationException
        context.Bookings.Add(new Booking
        {
            Id = 71,
            UserId = 1,
            BookingCode = "SH_OP_71",
            BookingDate = playDate,
            BookingType = "OPEN_PLAY",
            Status = BookingStatus.Confirmed,
            OpenPlayTitle = "Kèo thiếu email",
            OpenPlayLevel = "Mọi trình độ",
            MinPlayers = 4,
            MaxPlayers = 6,
            JoinDeadline = pastDeadline,
            TotalAmount = 100000m,
            BookingDetails = [new BookingDetail { CourtId = 1, TimeSlotId = 1, Date = playDate, Price = 100000m }],
            Participants =
            [
                new BookingParticipant { UserId = 1, Status = "JOINED", JoinedAt = pastDeadline.AddHours(-2) },
                new BookingParticipant { UserId = 3, Status = "JOINED", JoinedAt = pastDeadline.AddHours(-1) } // User 3 has empty email
            ]
        });
        await context.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => cutoffService.ProcessOneAsync(71, CancellationToken.None));
    }

    [Fact]
    public async Task Scenario5_GuestWithVoucher_ConfirmCash_ThenLatePayOSWebhook_MarksPaidAfterCashAndRefundPending()
    {
        var dbName = Guid.NewGuid().ToString();
        var (context, clock, playDate) = await CreateSeededAsync(dbName);
        var policy = new PendingBookingPolicy(clock, new BookingHoldOptions(15, 30));
        var usage = new InMemoryUsageReader(context, policy);
        var store = new CourtBookingStore(context, policy);
        var writer = new PrivateBookingWriter(context, usage, store, policy);
        var adminOps = new AdminBookingOperationsService(context, policy, usage, BuildConfig());

        // 1. Admin creates Guest Private Booking with Voucher GUEST20 (100,000 - 20,000 = 80,000)
        var req = new CreateBookingRequest
        {
            CourtId = 1,
            Date = playDate,
            TimeSlotIds = [1],
            RequestId = Guid.NewGuid(),
            VoucherCode = "GUEST20",
            ExpectedTotal = 80000m
        };
        var guestResult = await writer.CreateForGuestAsync("Nguyen Van Guest", "0908888777", req, createdByUserId: 99);
        Assert.Equal("PENDING", guestResult.Receipt.Status);
        Assert.Equal(80000m, guestResult.Receipt.TotalAmount);

        var bookingId = guestResult.Receipt.Id;

        // Simulate an existing pending PayOS attempt before Admin confirms cash
        context.Payments.Add(new Payment
        {
            BookingId = bookingId,
            Amount = 80000m,
            PaymentMethod = PaymentMethod.BankTransfer,
            Status = PaymentStatus.Pending,
            OrderCode = 123456789012L,
            PaymentLinkId = "payos-link-99",
            PaymentExpiresAtUtc = clock.GetUtcNow().UtcDateTime.AddMinutes(10),
            PriceRevision = 0
        });
        await context.SaveChangesAsync();

        // 2. Admin confirms Cash
        await adminOps.ConfirmCashAsync(bookingId, AdminPrincipal(), new ConfirmCashBookingRequest(Guid.NewGuid(), 80000m, "Thu tiền mặt tại quầy"), CancellationToken.None);

        var afterCash = await context.Bookings.Include(b => b.Payments).SingleAsync(b => b.Id == bookingId);
        Assert.Equal(BookingStatus.Confirmed, afterCash.Status);
        Assert.Contains(afterCash.Payments, p => p.PaymentMethod == PaymentMethod.Cash && p.Status == PaymentStatus.Success);
        Assert.Contains(afterCash.Payments, p => p.OrderCode == 123456789012L && p.Status == PaymentStatus.Failed && p.InvalidationReason == "ADMIN_CASH_CONFIRMED");
        Assert.True(await context.VoucherUsages.AnyAsync(u => u.BookingId == bookingId && u.UserId == null && u.GuestPhone == "0908888777"));

        // 3. Late PayOS webhook arrives for the invalidated attempt
        var webhookData = new WebhookData
        {
            OrderCode = 123456789012L,
            PaymentLinkId = "payos-link-99",
            Reference = "FT2612070001",
            Amount = 80000,
            Code = "00",
            Currency = "VND",
            TransactionDateTime = "2026-12-10 10:05:00"
        };
        var payOSOptions = new PayOSPaymentOptions { Enabled = true };
        var payOSService = new PayOSPaymentService(
            context,
            payOSOptions,
            new FakePayOSGateway(webhookData),
            policy,
            new BookingPaymentReader(context, policy, payOSOptions, usage),
            NullLogger<PayOSPaymentService>.Instance);

        await payOSService.HandleWebhookAsync(new Webhook { Data = webhookData });

        var afterWebhook = await context.Bookings.Include(b => b.Payments).SingleAsync(b => b.Id == bookingId);
        Assert.Equal(BookingStatus.Confirmed, afterWebhook.Status); // Booking remains Confirmed
        Assert.Equal("REFUND_PENDING", afterWebhook.RefundStatus);
        Assert.Equal(80000m, afterWebhook.RefundAmount);
        var payOSAttempt = afterWebhook.Payments.Single(p => p.OrderCode == 123456789012L);
        Assert.Equal("PAID_AFTER_CASH", payOSAttempt.ReconciliationReason);
        Assert.Equal(PaymentStatus.Failed, payOSAttempt.Status); // Not double-confirmed
    }

    [Fact]
    public async Task Scenario6_AdminPaymentQr_WorksForGuestAndUser_AndExpiredHoldBlocked409()
    {
        var dbName = Guid.NewGuid().ToString();
        var (context, clock, playDate) = await CreateSeededAsync(dbName);
        var policy = new PendingBookingPolicy(clock, new BookingHoldOptions(15, 30));
        var usage = new InMemoryUsageReader(context, policy);
        var store = new CourtBookingStore(context, policy);
        var writer = new PrivateBookingWriter(context, usage, store, policy);
        var adminOps = new AdminBookingOperationsService(context, policy, usage, BuildConfig());

        var req = new CreateBookingRequest
        {
            CourtId = 1,
            Date = playDate,
            TimeSlotIds = [1],
            RequestId = Guid.NewGuid(),
            ExpectedTotal = 100000m
        };
        var guestBooking = await writer.CreateForGuestAsync("Khach QR", "0905555666", req, createdByUserId: 99);
        var bookingId = guestBooking.Receipt.Id;

        var payOSOptions = new PayOSPaymentOptions { Enabled = true };
        var payOSService = new PayOSPaymentService(
            context,
            payOSOptions,
            new FakePayOSGateway(new WebhookData()),
            policy,
            new BookingPaymentReader(context, policy, payOSOptions, usage),
            NullLogger<PayOSPaymentService>.Instance);

        // 1. Live pending guest booking -> Admin can generate QR
        var qrReceipt = await adminOps.CreatePaymentQrAsync(bookingId, AdminPrincipal(), payOSService, CancellationToken.None);
        Assert.NotNull(qrReceipt.Payment);
        Assert.Equal("https://pay.local", qrReceipt.Payment!.CheckoutUrl);
        Assert.Equal("qr", qrReceipt.Payment.QrCode);

        // 2. Advance clock past 15 min hold -> EXPIRED -> QR, ConfirmCash, and Cancel must all return 409
        clock.Now = clock.Now.AddMinutes(20);

        var qrEx = await Assert.ThrowsAsync<BookingRequestException>(() =>
            adminOps.CreatePaymentQrAsync(bookingId, AdminPrincipal(), payOSService, CancellationToken.None));
        Assert.Equal(409, qrEx.StatusCode);
        Assert.Equal("BOOKING_HOLD_EXPIRED", qrEx.Code);

        var cashEx = await Assert.ThrowsAsync<BookingRequestException>(() =>
            adminOps.ConfirmCashAsync(bookingId, AdminPrincipal(), new ConfirmCashBookingRequest(Guid.NewGuid(), 100000m, null), CancellationToken.None));
        Assert.Equal(409, cashEx.StatusCode);
        Assert.Equal("BOOKING_HOLD_EXPIRED", cashEx.Code);

        var cancelEx = await Assert.ThrowsAsync<BookingRequestException>(() =>
            adminOps.CancelAsync(bookingId, AdminPrincipal(), new AdminCancelBookingRequest("Hủy thử"), CancellationToken.None));
        Assert.Equal(409, cancelEx.StatusCode);
        Assert.Equal("BOOKING_HOLD_EXPIRED", cancelEx.Code);
    }

    [Fact]
    public async Task Scenario7_OpenPlayJoinWithQuantity_CreatesCompanions_AndLeaveMarksAllLeft()
    {
        var dbName = Guid.NewGuid().ToString();
        var (context, clock, playDate) = await CreateSeededAsync(dbName);
        var openPlayService = new OpenPlayService(context, clock);

        context.Bookings.Add(new Booking
        {
            Id = 80,
            UserId = 1,
            BookingCode = "SH_OP_80",
            BookingDate = playDate,
            BookingType = "OPEN_PLAY",
            Status = BookingStatus.Confirmed,
            OpenPlayTitle = "Kèo nhóm",
            OpenPlayLevel = "Mọi trình độ",
            MinPlayers = 2,
            MaxPlayers = 4,
            JoinDeadline = DateTime.SpecifyKind(playDate.AddHours(16), DateTimeKind.Unspecified),
            TotalAmount = 120000m,
            BookingDetails = [new BookingDetail { CourtId = 1, TimeSlotId = 1, Date = playDate, Price = 120000m }],
            Participants = [new BookingParticipant { UserId = 1, Status = "JOINED", JoinedAt = VenueClock.ToVenueLocal(clock.GetUtcNow().UtcDateTime) }]
        });
        await context.SaveChangesAsync();

        // Exceeds available slots (3 left, asking for 4) -> 409
        var overEx = await Assert.ThrowsAsync<BookingRequestException>(() => openPlayService.JoinAsync(80, 2, 4, CancellationToken.None));
        Assert.Equal(409, overEx.StatusCode);

        // Join with quantity = 3 -> 1 user + 2 companions
        await openPlayService.JoinAsync(80, 2, 3, CancellationToken.None);

        var joinedRows = await context.BookingParticipants.Where(p => p.BookingId == 80 && p.Status == "JOINED").ToListAsync();
        Assert.Equal(4, joinedRows.Count); // 1 host + 3 from user 2
        var companions = joinedRows.Where(p => p.OpenPlayGroupLeaderId == 2).ToList();
        Assert.Equal(2, companions.Count);
        Assert.All(companions, c => Assert.Equal("Player Two (đi cùng)", c.GuestName));

        // Leave before cutoff -> user 2 + both companions become LEFT
        await openPlayService.LeaveAsync(80, 2, CancellationToken.None);
        var leftRows = await context.BookingParticipants.Where(p => p.BookingId == 80 && p.Status == "LEFT").ToListAsync();
        Assert.Equal(3, leftRows.Count);
        Assert.Equal(1, await context.BookingParticipants.CountAsync(p => p.BookingId == 80 && p.Status == "JOINED"));
    }
}
