using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;

namespace SportHub.API.Data.Seed;

internal sealed partial class DevelopmentQaWorkflowSeeder(AppDbContext db, TimeProvider clock, CancellationToken token)
{
    private readonly DateTime now = clock.GetUtcNow().UtcDateTime;
    private DateTime Today => DateTime.SpecifyKind(now.AddHours(7).Date, DateTimeKind.Unspecified);
    private readonly MatchIntegrationRepository sql = new(db);
    private readonly List<User> players = [];
    private readonly List<Team> teams = [];
    private Dictionary<int, TimeSlot> slots = null!;
    private User admin = null!, owner = null!, otherOwner = null!, staff = null!, otherStaff = null!;
    private Sport football = null!, badminton = null!, pickleball = null!;
    private Venue venue = null!;
    private Court footballCourt = null!, badmintonCourt = null!, pickleballCourt = null!;

    public async Task SeedCatalogueAsync(string password)
    {
        var newRoles = await RoleSeeder.SeedAsync(db);
        await PermissionSeeder.SeedAsync(db, newRoles);
        var roles = await db.Roles.ToDictionaryAsync(role => role.Name, token);
        foreach (var (role, permissions) in new[]
        {
            ("ADMIN", new[] { Permissions.ManageRankSeasons }),
            ("OWNER", new[] { Permissions.ManageBookings, Permissions.ViewOwnerBookings }),
            ("STAFF", new[] { Permissions.OperateCourts, Permissions.ManageSupport })
        })
        {
            foreach (var name in permissions)
            {
                var permission = await db.Permissions.SingleAsync(item => item.Name == name, token);
                if (!await db.RolePermissions.AnyAsync(link => link.RoleId == roles[role].Id && link.PermissionId == permission.Id, token))
                    db.RolePermissions.Add(new RolePermission { Role = roles[role], Permission = permission, CreatedAt = now });
            }
        }

        await DataSeeder.SeedAsync(db); // Empty catalogue: only the shared TimeSlots are created here.
        slots = (await db.TimeSlots.Where(slot => slot.Status == "ACTIVE").ToListAsync(token))
            .Where(slot => slot.StartTime.Minutes == 0 && slot.EndTime - slot.StartTime == TimeSpan.FromHours(1))
            .ToDictionary(slot => slot.StartTime.Hours);

        var hasher = new PasswordHasher<User>();
        User Account(string username, string fullName, string role, UserStatus status = UserStatus.Active)
        {
            var account = new User
            {
                Username = username, Email = $"{username}@example.test", Status = status, CreatedAt = now.AddDays(-30),
                Profile = new UserProfile { FullName = fullName, City = "Hồ Chí Minh", CreatedAt = now.AddDays(-30) },
                UserRoles = [new UserRole { Role = roles[role], CreatedAt = now.AddDays(-30) }]
            };
            account.PasswordHash = hasher.HashPassword(account, password);
            db.Users.Add(account);
            return account;
        }

        admin = Account(DevelopmentQaSeedCommand.AdminUsername, "Quản trị viên QA", "ADMIN");
        owner = Account("qa_owner", "Chủ sân QA Quận 5", "OWNER");
        otherOwner = Account("qa_owner_other", "Chủ sân QA Gò Vấp", "OWNER");
        staff = Account("qa_staff", "Nhân viên QA Quận 5", "STAFF");
        otherStaff = Account("qa_staff_other", "Nhân viên QA Gò Vấp", "STAFF");
        var playerNames = new[] { "Nguyễn An", "Trần Bình", "Lê Chi", "Phạm Dũng", "Võ Hà", "Đỗ Khánh", "Đặng Linh", "Bùi Minh", "Mai Ngọc" };
        for (var index = 0; index < playerNames.Length; index++)
        {
            var player = Account($"qa_player{index + 1:D2}", playerNames[index], "USER");
            player.Profile!.Phone = $"09000000{index + 1:D2}";
            players.Add(player);
        }
        Account("qa_inactive", "Tài khoản QA không hoạt động", "USER", UserStatus.Inactive);

        football = new Sport { Name = "Football", DefaultMatchDurationMinutes = 60, CreatedAt = now.AddDays(-30) };
        badminton = new Sport { Name = "Badminton", CreatedAt = now.AddDays(-30) };
        pickleball = new Sport { Name = "Pickleball", CreatedAt = now.AddDays(-30) };
        db.Sports.AddRange(football, badminton, pickleball);
        await db.SaveChangesAsync(token);

        venue = new Venue
        {
            Name = "[QA] Cơ sở Quận 5", Owner = owner, Address = "273 An Dương Vương", District = "Quận 5",
            City = "Hồ Chí Minh", Latitude = 10.7577300m, Longitude = 106.6827600m,
            Description = "Cơ sở giả lập. Ghim mẫu để kiểm tra hiển thị và chỉnh tọa độ.",
            OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(23), CreatedAt = now.AddDays(-25)
        };
        var otherVenue = new Venue
        {
            Name = "[QA] Cơ sở Gò Vấp", Owner = otherOwner, Address = "206/12/5 Đường số 20", Ward = "Phường 3",
            District = "Gò Vấp", City = "Hồ Chí Minh", Description = "Cơ sở giả lập chưa gắn ghim để thử địa chỉ hẻm.",
            OpenTime = venue.OpenTime, CloseTime = venue.CloseTime, CreatedAt = venue.CreatedAt
        };
        db.Venues.AddRange(venue, otherVenue);
        footballCourt = AddCourt(venue, football, "[QA] Bóng đá A", 10, 250_000m, recurring: true);
        badmintonCourt = AddCourt(venue, badminton, "[QA] Cầu lông B", 4, 120_000m);
        pickleballCourt = AddCourt(otherVenue, pickleball, "[QA] Pickleball C", 4, 160_000m);
        var maintenance = AddCourt(otherVenue, pickleball, "[QA] Pickleball bảo trì", 4, 160_000m);
        maintenance.Status = "MAINTENANCE";

        string[] teamNames = ["Sao Mai", "Hải Âu", "Phượng Đỏ", "Sóng Xanh"];
        for (var index = 0; index < teamNames.Length; index++)
        {
            var captain = players[index * 2];
            var team = new Team
            {
                Name = $"[QA] {teamNames[index]}", Sport = football, Owner = captain, CreatedAt = now.AddDays(-20),
                Members = [new TeamMember { User = captain, TeamRole = "OWNER", JoinedAt = now.AddDays(-20) },
                    new TeamMember { User = players[index * 2 + 1], JoinedAt = now.AddDays(-19) }]
            };
            teams.Add(team);
            db.Teams.Add(team);
        }
        db.TeamInvitations.Add(new TeamInvitation { Team = teams[0], Inviter = players[0], Invitee = players[8], CreatedAt = now.AddDays(-1) });
        await db.SaveChangesAsync(token);
    }

    private Court AddCourt(Venue parent, Sport sport, string name, int capacity, decimal price, bool recurring = false)
    {
        var court = new Court
        {
            Venue = parent, Sport = sport, Name = name, Capacity = capacity, RecurringEnabled = recurring,
            CourtType = sport == football ? "Cỏ nhân tạo" : "Trong nhà", CreatedAt = parent.CreatedAt
        };
        foreach (var day in Enumerable.Range(1, 7))
            court.CourtSchedules.Add(new CourtSchedule { DayOfWeek = day, OpenTime = parent.OpenTime!.Value,
                CloseTime = parent.CloseTime!.Value, IsActive = true, CreatedAt = parent.CreatedAt });
        foreach (var (hour, slot) in slots)
        {
            var peak = hour >= 18;
            court.CourtPrices.Add(new CourtPrice { TimeSlot = slot, Price = peak ? price + 40_000m : price, IsPeak = peak,
                PeakStartTime = peak ? TimeSpan.FromHours(18) : null, PeakEndTime = peak ? parent.CloseTime : null, CreatedAt = parent.CreatedAt });
        }
        db.Courts.Add(court);
        return court;
    }

    public async Task SeedCustomerWorkflowsAsync()
    {
        var voucher = AddVoucher("QA10", DiscountType.Percent, 10, 18, 30);
        AddVoucher("QAFIXED", DiscountType.FixedAmount, 30_000m, 18, 30);
        AddVoucher("QAEXPIRED", DiscountType.Percent, 10, -1, 30);
        AddVoucher("QAFUTURE", DiscountType.Percent, 15, 20, 30).StartDate = now.AddDays(3);
        var limitedVoucher = AddVoucher("QAQUOTA", DiscountType.FixedAmount, 20_000m, 18, 1);

        var publicReview = AddBooking("QA-REVIEW-1", players[0], footballCourt, Today.AddDays(-5), 9, BookingStatus.Completed, voucher);
        var hiddenReview = AddBooking("QA-REVIEW-2", players[1], footballCourt, Today.AddDays(-4), 10, BookingStatus.Completed);
        var eligible = AddBooking("QA-REVIEW-NEW", players[0], badmintonCourt, Today.AddDays(-3), 8, BookingStatus.Completed, limitedVoucher);
        var awaitingCompletion = AddBooking("QA-COMPLETE", players[2], footballCourt, Today.AddDays(-2), 9, BookingStatus.Confirmed);
        AddBooking("QA-CHECKIN", players[3], footballCourt, Today.AddDays(1), 10, BookingStatus.Confirmed);
        AddBooking("QA-CANCEL", players[1], badmintonCourt, Today.AddDays(2), 11, BookingStatus.Confirmed);
        var expired = AddBooking("QA-HOLD-EXPIRED", players[8], badmintonCourt, Today.AddDays(1), 8, BookingStatus.Cancelled);
        expired.CreatedAtUtc = now.AddHours(-2);
        expired.HoldExpiresAtUtc = now.AddHours(-2).AddMinutes(15);
        expired.CancelledAtUtc = expired.HoldExpiresAtUtc;
        expired.CancellationReason = "HOLD_EXPIRED";

        AddOpenPlay("QA-OPEN-SEATS", "[QA] Cầu lông còn chỗ", badmintonCourt, players[4], [players[5]], 4);
        AddOpenPlay("QA-OPEN-FULL", "[QA] Pickleball đã đủ người", pickleballCourt, players[6], [players[7], players[1], players[2]], 4);

        db.Reviews.AddRange(
            ReviewFor(publicReview, 5, "Sân sạch, đủ đèn và nhận sân đúng giờ."),
            ReviewFor(hiddenReview, 2, "Đánh giá mẫu để thử xem lý do ẩn và khôi phục.", hidden: true));
        AddConversation(players[0], "[QA] Hỏi về mã ưu đãi", ConversationStatus.Pending);
        AddConversation(players[2], "[QA] Đã tiếp nhận về lịch sân", ConversationStatus.InProgress, staff, venue.Id);
        AddConversation(players[3], "[QA] Đã xử lý hướng dẫn nhận sân", ConversationStatus.Resolved, staff, venue.Id);
        AddConversation(players[5], "[QA] Hội thoại đã đóng", ConversationStatus.Closed, staff);
        await db.SaveChangesAsync(token);

        foreach (var booking in new[] { publicReview, hiddenReview, eligible, awaitingCompletion })
        {
            var detail = booking.BookingDetails.Single();
            var slot = slots.Values.Single(slot => slot.Id == detail.TimeSlotId);
            var start = DateTime.SpecifyKind(detail.Date + slot.StartTime - TimeSpan.FromHours(7), DateTimeKind.Utc);
            db.BookingAttendances.Add(new BookingAttendance { BookingDetailId = detail.Id, CheckedInBy = staff.Id,
                CheckedOutBy = staff.Id, CheckedInAt = start, CheckedOutAt = start + (slot.EndTime - slot.StartTime) });
        }

        var courts = new[] { footballCourt, badmintonCourt, pickleballCourt }.ToDictionary(court => court.Id);
        foreach (var booking in db.ChangeTracker.Entries<Booking>().Select(entry => entry.Entity))
        {
            if (booking.Payments.SingleOrDefault() is not { } payment) continue;
            var detail = booking.BookingDetails.Single();
            var court = courts[detail.CourtId];
            db.PaymentAllocations.Add(new PaymentAllocation { Payment = payment, BookingDetailId = detail.Id,
                OwnerId = court.Venue!.OwnerId, VenueId = court.VenueId, CourtId = court.Id, Amount = payment.Amount });
        }
        await db.SaveChangesAsync(token);

        var recurring = new RecurringBookingService(db, new CourtUsageReader(db, NullLogger<CourtUsageReader>.Instance),
            new PendingBookingPolicy(clock, new BookingHoldOptions()), clock);
        var selection = new RecurringSelection(footballCourt.Id, Today.AddDays(7), 1, [2, 5], [slots[16].Id]);
        var request = await recurring.SubmitAsync(players[8].Id, selection, "0900000010", "[QA] Yêu cầu đá cố định thứ 3 và thứ 6.", token);
        if (!request.RequestedQuote.CanConfirm)
            throw new InvalidOperationException("The seeded recurring request must have an available, valid quote.");
    }

    private Voucher AddVoucher(string code, DiscountType type, decimal discount, int endOffset, int limit)
    {
        var voucher = new Voucher { Code = code, DiscountType = type, DiscountValue = discount, MinAmount = 100_000m,
            StartDate = now.AddDays(-20), ExpiryDate = now.AddDays(endOffset), UsageLimit = limit, PerUserLimit = 1,
            MaxDiscount = type == DiscountType.Percent ? 40_000m : null, Revision = $"qa-{code.ToLowerInvariant()}" };
        db.Vouchers.Add(voucher);
        return voucher;
    }

    private Booking AddBooking(string code, User customer, Court court, DateTime date, int hour, BookingStatus status, Voucher? voucher = null)
    {
        var slot = slots[hour];
        var subtotal = court.CourtPrices.Single(price => price.TimeSlotId == slot.Id).Price;
        var discount = voucher?.DiscountType switch
        {
            DiscountType.Percent => Math.Min(subtotal * voucher.DiscountValue / 100m, voucher.MaxDiscount ?? subtotal),
            DiscountType.FixedAmount => Math.Min(subtotal, voucher.DiscountValue),
            _ => 0m
        };
        var created = (date < Today ? DateTime.SpecifyKind(date.AddDays(-1), DateTimeKind.Utc) : now.AddHours(-1));
        var booking = new Booking { User = customer, CreatedByUser = customer, BookingCode = code, BookingDate = date,
            CreatedAtUtc = created, HoldExpiresAtUtc = created.AddMinutes(15), DeadlineSource = "CREATED", PriceRevision = 1,
            ContactPhone = customer.Profile?.Phone,
            Status = status, Subtotal = subtotal, Discount = discount, TotalAmount = subtotal - discount,
            Voucher = voucher, VoucherCode = voucher?.Code,
            BookingDetails = [new BookingDetail { CourtId = court.Id, TimeSlotId = slot.Id, Date = date, Price = subtotal }] };
        if (status is BookingStatus.Confirmed or BookingStatus.Completed)
            booking.Payments.Add(new Payment { Amount = booking.TotalAmount, ReceivedAmount = booking.TotalAmount,
                PaymentMethod = PaymentMethod.Cash, Status = PaymentStatus.Success, PaidAt = created.AddMinutes(2),
                RequestId = code, PriceRevision = 1, IsDemo = true, IsMock = true });
        if (voucher is not null)
            booking.VoucherUsages.Add(new VoucherUsage { Voucher = voucher, User = customer, UsedAt = created.AddMinutes(2) });
        db.Bookings.Add(booking);
        return booking;
    }

    private void AddOpenPlay(string code, string title, Court court, User host, User[] joined, int capacity)
    {
        var date = Today.AddDays(3);
        var booking = AddBooking(code, host, court, date, 18, BookingStatus.Confirmed);
        booking.BookingType = "OPEN_PLAY";
        booking.OpenPlayTitle = title;
        booking.OpenPlayLevel = court == badmintonCourt ? "Mới bắt đầu" : "Mọi trình độ";
        booking.MinPlayers = 2;
        booking.MaxPlayers = capacity;
        booking.JoinDeadline = date.AddHours(17);
        foreach (var player in joined.Prepend(host))
            booking.Participants.Add(new BookingParticipant { User = player,
                JoinedAt = DateTime.SpecifyKind(now.AddHours(7).AddMinutes(-25), DateTimeKind.Unspecified) });
    }

    private Review ReviewFor(Booking booking, int rating, string comment, bool hidden = false)
    {
        var reviewed = DateTime.SpecifyKind(booking.BookingDate.AddDays(1), DateTimeKind.Utc);
        return new Review { Booking = booking, User = booking.User, CourtId = booking.BookingDetails.Single().CourtId,
            Rating = rating, Comment = comment, CreatedAt = reviewed, IsHidden = hidden, ModeratedByUserId = hidden ? admin.Id : null,
            ModerationReason = hidden ? "Dữ liệu QA cho thao tác khôi phục" : null, ModeratedAtUtc = hidden ? reviewed.AddHours(1) : null };
    }

    private void AddConversation(User customer, string subject, ConversationStatus status, User? assignee = null, int? venueId = null)
    {
        var created = now.AddDays(-1);
        var conversation = new Conversation { Customer = customer, AssignedStaff = assignee, VenueId = venueId,
            Subject = subject, Status = status, InitiatedByUserId = customer.Id, CreatedAt = created, UpdatedAt = created,
            LastMessageAt = created, Version = 1,
            Messages = [new Message { Sender = customer, Content = "Chào SportHub, vui lòng hỗ trợ mình kiểm tra trường hợp này.", SentAt = created }] };
        if (assignee is not null)
        {
            conversation.AssignedAt = created.AddMinutes(5);
            conversation.LastMessageAt = conversation.UpdatedAt = created.AddMinutes(10);
            conversation.Messages.Add(new Message { Sender = assignee, Content = "SportHub đã tiếp nhận và phản hồi yêu cầu QA.", SentAt = conversation.UpdatedAt });
            conversation.Version = 3;
        }
        if (status is ConversationStatus.Resolved or ConversationStatus.Closed)
        {
            conversation.UpdatedAt = created.AddMinutes(15);
            if (status == ConversationStatus.Resolved) conversation.ResolvedAt = conversation.UpdatedAt;
            else conversation.ClosedAt = conversation.UpdatedAt;
            conversation.Version++;
        }
        db.Conversations.Add(conversation);
    }
}
