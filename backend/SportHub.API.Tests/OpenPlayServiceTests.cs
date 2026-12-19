using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs.OpenPlay;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class OpenPlayServiceTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Fixture(int maxPlayers = 3)
    {
        private readonly string database = Guid.NewGuid().ToString();
        public DateTimeOffset UtcNow { get; } = DateTimeOffset.UtcNow;
        public Clock Clock { get; } = new(DateTimeOffset.UtcNow);
        public DateTime LocalNow => DateTime.SpecifyKind(Clock.GetUtcNow().UtcDateTime.AddHours(7), DateTimeKind.Unspecified);
        public DateTime PlayDate => LocalNow.Date.AddDays(1);
        public int MaxPlayers { get; } = maxPlayers;

        public AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(database).Options);
        public OpenPlayService Service(AppDbContext context) => new(context, Clock);

        public async Task SeedAsync()
        {
            await using var context = Context();
            context.Users.AddRange(
                new User { Id = 1, Username = "host" },
                new User { Id = 2, Username = "player-two" },
                new User { Id = 3, Username = "player-three" },
                new User { Id = 4, Username = "venue-admin" });
            context.Sports.Add(new Sport { Id = 1, Name = "Badminton", Status = "ACTIVE" });
            context.Venues.Add(new Venue { Id = 1, OwnerId = 4, Name = "Venue", Address = "Address", Status = "ACTIVE" });
            context.Courts.Add(new Court { Id = 1, VenueId = 1, SportId = 1, Name = "Court", Status = "AVAILABLE" });
            context.TimeSlots.Add(new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(18), EndTime = TimeSpan.FromHours(19), Status = "ACTIVE" });
            context.Bookings.AddRange(
                new Booking
                {
                    Id = 10, UserId = 1, BookingCode = "OPEN-10", BookingDate = PlayDate, BookingType = "OPEN_PLAY",
                    Status = BookingStatus.Confirmed, OpenPlayTitle = "Evening game", OpenPlayLevel = "Mọi trình độ",
                    MinPlayers = 2, MaxPlayers = MaxPlayers, JoinDeadline = PlayDate.AddHours(17), TotalAmount = 120000,
                    ContactPhone = "0912345678",
                    BookingDetails = [new BookingDetail { Id = 100, CourtId = 1, TimeSlotId = 1, Date = PlayDate, Price = 120000 }],
                    Participants = [new BookingParticipant { Id = 200, UserId = 1, Status = "JOINED", JoinedAt = LocalNow }]
                },
                new Booking
                {
                    Id = 11, UserId = 1, BookingCode = "PRIVATE-11", BookingDate = PlayDate, BookingType = "PRIVATE",
                    Status = BookingStatus.Confirmed,
                    BookingDetails = [new BookingDetail { Id = 101, CourtId = 1, TimeSlotId = 1, Date = PlayDate, Price = 120000 }]
                },
                new Booking
                {
                    Id = 12, UserId = 1, BookingCode = "PENDING-12", BookingDate = PlayDate, BookingType = "OPEN_PLAY",
                    Status = BookingStatus.Pending, MinPlayers = 2, MaxPlayers = MaxPlayers, JoinDeadline = PlayDate.AddHours(17),
                    BookingDetails = [new BookingDetail { Id = 102, CourtId = 1, TimeSlotId = 1, Date = PlayDate, Price = 120000 }]
                });
            await context.SaveChangesAsync();
        }
    }

    private static ClaimsPrincipal AdminPrincipal() => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.Role, "ADMIN"), new Claim("permission", Permissions.ManageOpenPlayParticipants)], "test"));

    private static ClaimsPrincipal UserPrincipal() => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.Role, "USER")], "test"));

    private static ClaimsPrincipal HostPrincipal() => new(new ClaimsIdentity(
        [new Claim(ClaimTypes.NameIdentifier, "1")], "test"));

    private static async Task<int> JoinedCountAsync(AppDbContext context, int bookingId) =>
        await context.BookingParticipants.CountAsync(row => row.BookingId == bookingId && row.Status == "JOINED");

    [Fact]
    public async Task ManagedFiltersApplyBeforePagingAndRespectVenueScope()
    {
        var fixture = new Fixture();
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var service = fixture.Service(context);
        var filters = new ManagedOpenPlayQuery
        {
            CourtId = 1, SportId = 1, Day = DateOnly.FromDateTime(fixture.PlayDate),
            Keyword = "host", Status = "OPEN", PageSize = 1
        };
        var page = await service.ListManagedAsync(AdminPrincipal(), filters, default);
        Assert.Equal(1, page.TotalItems);
        Assert.Equal(10, Assert.Single(page.Items).Id);
        filters.Status = "UNAVAILABLE";
        Assert.Equal(12, Assert.Single((await service.ListManagedAsync(AdminPrincipal(), filters, default)).Items).Id);
        var outside = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "3"),
            new Claim(ClaimTypes.Role, "OWNER"), new Claim("permission", Permissions.ManageOpenPlayParticipants)], "test"));
        Assert.Empty(await service.GetManagedCourtsAsync(outside, default));
        Assert.Empty((await service.ListManagedAsync(outside, filters, default)).Items);
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() =>
            service.GetManagedAsync(12, outside, default))).StatusCode);
        var owner = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "4"),
            new Claim(ClaimTypes.Role, "OWNER"), new Claim("permission", Permissions.ManageOpenPlayParticipants)], "test"));
        Assert.Equal(1, Assert.Single(await service.GetManagedCourtsAsync(owner, default)).Id);
        Assert.Equal(12, Assert.Single((await service.ListManagedAsync(owner, filters, default)).Items).Id);
        Assert.Equal(12, (await service.GetManagedAsync(12, owner, default)).Id);
    }

    [Fact]
    public async Task PublicListCanFilterByHostAndVenueAddress()
    {
        var fixture = new Fixture();
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var venue = await context.Venues.SingleAsync();
        venue.Latitude = 10.77m;
        venue.Longitude = 106.69m;
        await context.SaveChangesAsync();
        var service = fixture.Service(context);
        var filters = new OpenPlayQuery { OwnedOnly = true, Keyword = venue.Address };

        var owned = Assert.Single((await service.ListAsync(filters, 1, default)).Items);
        Assert.Equal(10, owned.Id);
        Assert.Equal(10.77m, owned.Venue.Latitude);
        Assert.Empty((await service.ListAsync(filters, 2, default)).Items);
        Assert.Empty((await service.ListAsync(filters, null, default)).Items);
    }

    [Fact]
    public async Task PublicListIncludesOnlyConfirmedOpenPlayAndDetailNeverSerializesGuestPhone()
    {
        var fixture = new Fixture();
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var service = fixture.Service(context);

        var page = await service.ListAsync(new OpenPlayQuery(), currentUserId: null, CancellationToken.None);
        Assert.Single(page.Items);
        Assert.Equal(10, page.Items[0].Id);

        await service.AddGuestAsync(10, 4, new AddOpenPlayGuestRequest
        {
            GuestName = "Guest Example", GuestPhone = "090 123 4567"
        }, AdminPrincipal(), CancellationToken.None);
        var detail = await service.GetAsync(10, currentUserId: null, CancellationToken.None);
        Assert.Equal(2, detail.ParticipantCount);
        Assert.Contains(detail.Participants, participant => participant.Type == "GUEST" && participant.Name == "Guest Example");
        Assert.DoesNotContain("0901234567", JsonSerializer.Serialize(detail));
    }

    [Fact]
    public async Task JoinedOnlyFilterUsesCurrentAccountAndReturnsNoSessionsToAnonymousCallers()
    {
        var fixture = new Fixture();
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var service = fixture.Service(context);
        var query = new OpenPlayQuery { JoinedOnly = true };

        Assert.Empty((await service.ListAsync(query, currentUserId: 2, CancellationToken.None)).Items);
        await service.JoinAsync(10, 2, CancellationToken.None);
        Assert.Single((await service.ListAsync(query, currentUserId: 2, CancellationToken.None)).Items);
        Assert.Empty((await service.ListAsync(query, currentUserId: null, CancellationToken.None)).Items);
    }

    [Fact]
    public async Task JoinIsIdempotentlyRejectedWhileLeaveAndRejoinReuseTheSameRegisteredRow()
    {
        var fixture = new Fixture();
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var service = fixture.Service(context);

        await service.JoinAsync(10, 2, CancellationToken.None);
        var participant = await context.BookingParticipants.SingleAsync(row => row.BookingId == 10 && row.UserId == 2);
        Assert.Equal("JOINED", participant.Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() =>
            service.JoinAsync(10, 2, CancellationToken.None))).StatusCode);

        await service.LeaveAsync(10, 2, CancellationToken.None);
        Assert.Equal("LEFT", participant.Status);
        Assert.NotNull(participant.LeftAt);
        await service.JoinAsync(10, 2, CancellationToken.None);

        Assert.Equal(2, await JoinedCountAsync(context, 10));
        Assert.Equal(1, await context.BookingParticipants.CountAsync(row => row.BookingId == 10 && row.UserId == 2));
        Assert.Null(participant.LeftAt);
    }

    [Fact]
    public async Task JoiningAndLeavingWithAGroupCreatesAndReleasesOneRecordPerSlot()
    {
        var fixture = new Fixture(maxPlayers: 4);
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var service = fixture.Service(context);

        await service.JoinAsync(10, 2, quantity: 3, CancellationToken.None);
        Assert.Equal(4, await JoinedCountAsync(context, 10));
        var companions = await context.BookingParticipants.Where(row =>
            row.BookingId == 10 && row.UserId == null && row.AddedByUserId == 2).OrderBy(row => row.Id).ToListAsync();
        // Companions share the representative label. Each reserved slot has its own participant ID.
        Assert.Equal(2, companions.Count);
        Assert.Equal(2, companions.Select(guest => guest.Id).Distinct().Count());
        Assert.All(companions, guest =>
        {
            Assert.Equal("player-two (đi cùng)", guest.GuestName);
            Assert.Equal("0912345678", guest.GuestPhone);
            Assert.Equal(2, guest.OpenPlayGroupLeaderId);
        });
        Assert.Equal(3, (await service.GetAsync(10, currentUserId: 2, CancellationToken.None)).CurrentUserGroupSize);

        await service.LeaveAsync(10, 2, CancellationToken.None);
        Assert.Equal(1, await JoinedCountAsync(context, 10));
        Assert.All(companions, guest => Assert.Equal("LEFT", guest.Status));
        Assert.All(companions, guest => Assert.NotNull(guest.LeftAt));
    }

    [Fact]
    public async Task GroupJoinRejectsMorePlayersThanRemainingSlotsWithoutPartialWrites()
    {
        var fixture = new Fixture(maxPlayers: 3);
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var service = fixture.Service(context);

        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() =>
            service.JoinAsync(10, 2, quantity: 3, CancellationToken.None))).StatusCode);
        Assert.Equal(1, await JoinedCountAsync(context, 10));
        Assert.DoesNotContain(await context.BookingParticipants.ToListAsync(), participant => participant.UserId == 2);
    }

    [Fact]
    public async Task ConcurrentJoinsCannotExceedTheLastAvailableSlot()
    {
        var fixture = new Fixture(maxPlayers: 2);
        await fixture.SeedAsync();

        async Task<BookingRequestException?> TryJoin(int userId)
        {
            await using var context = fixture.Context();
            try
            {
                await fixture.Service(context).JoinAsync(10, userId, CancellationToken.None);
                return null;
            }
            catch (BookingRequestException exception)
            {
                return exception;
            }
        }

        var results = await Task.WhenAll(TryJoin(2), TryJoin(3));
        Assert.Null(Assert.Single(results, result => result == null));
        Assert.Equal(409, Assert.Single(results, result => result != null)!.StatusCode);
        await using var check = fixture.Context();
        Assert.Equal(2, await JoinedCountAsync(check, 10));
    }

    [Fact]
    public async Task GuestDuplicateUsesNormalizedNameAndPhoneButAllowsSharedHouseholdPhone()
    {
        var fixture = new Fixture();
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var service = fixture.Service(context);
        var admin = AdminPrincipal();

        await service.AddGuestAsync(10, 4, new AddOpenPlayGuestRequest
        {
            GuestName = "  Nguyen   Van A ", GuestPhone = "090 123 4567"
        }, admin, CancellationToken.None);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.AddGuestAsync(10, 4,
            new AddOpenPlayGuestRequest { GuestName = "nguyen van a", GuestPhone = "090-123-4567" }, admin,
            CancellationToken.None))).StatusCode);

        await service.AddGuestAsync(10, 4, new AddOpenPlayGuestRequest
        {
            GuestName = "Nguyen Van B", GuestPhone = "0901234567"
        }, admin, CancellationToken.None);
        Assert.Equal(3, await JoinedCountAsync(context, 10));
    }

    [Fact]
    public async Task GuestManagementChecksVenueScopeAndRegisteredParticipantsAreRecordedWithActor()
    {
        var fixture = new Fixture();
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var service = fixture.Service(context);

        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => service.AddGuestAsync(10, 2,
            new AddOpenPlayGuestRequest { GuestName = "Guest", GuestPhone = "0901234567" }, UserPrincipal(),
            CancellationToken.None))).StatusCode);

        await service.AddRegisteredUserAsync(10, 4, new AddOpenPlayUserRequest { UserId = 2, Quantity = 2 },
            AdminPrincipal(), CancellationToken.None);
        var participant = await context.BookingParticipants.SingleAsync(row => row.BookingId == 10 && row.UserId == 2);
        Assert.Equal(4, participant.AddedByUserId);
        Assert.Null(participant.GuestName);
        Assert.Null(participant.GuestPhone);
        var companion = await context.BookingParticipants.SingleAsync(row =>
            row.BookingId == 10 && row.UserId == null && row.AddedByUserId == 2);
        Assert.Equal("player-two (đi cùng)", companion.GuestName);
        Assert.Equal(2, companion.OpenPlayGroupLeaderId);
        Assert.Equal("0912345678", companion.GuestPhone);
        Assert.Equal(2, (await service.GetAsync(10, currentUserId: 2, CancellationToken.None)).CurrentUserGroupSize);

        await service.LeaveAsync(10, 2, CancellationToken.None);
        Assert.Equal("LEFT", participant.Status);
        Assert.Equal("LEFT", companion.Status);
        Assert.Empty(await context.UserSportRanks.ToListAsync());
    }

    [Fact]
    public async Task HostCannotAddParticipantsWithoutManagementPermission()
    {
        var fixture = new Fixture();
        await fixture.SeedAsync();
        await using var context = fixture.Context();

        var service = fixture.Service(context);
        var guest = new AddOpenPlayGuestRequest
        {
            GuestName = "Host guest", GuestPhone = "0901234567", Quantity = 2
        };
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() =>
            service.AddGuestAsync(10, 1, guest, HostPrincipal(), default))).StatusCode);
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() =>
            service.AddRegisteredUserAsync(10, 1, 2, HostPrincipal(), default))).StatusCode);
        Assert.Equal(1, await JoinedCountAsync(context, 10));

        await service.AddGuestAsync(10, 4, guest, AdminPrincipal(), default);
        var guests = await context.BookingParticipants.Where(row =>
            row.BookingId == 10 && row.UserId == null && row.AddedByUserId == 4).ToListAsync();
        Assert.Equal(2, guests.Count);
        Assert.Contains(guests, guest => guest.GuestName == "Host guest (1/2)");
        Assert.Contains(guests, guest => guest.GuestName == "Host guest (2/2)");
    }

    [Fact]
    public async Task OnlyHostCanEditAndExistingRegistrationsKeepTheirSeatsAndFee()
    {
        var fixture = new Fixture(maxPlayers: 4);
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var booking = await context.Bookings.SingleAsync(row => row.Id == 10);
        booking.OpenPlayExistingGroupSize = 2;
        booking.OpenPlayFeePerPersonVnd = 20000;
        await context.SaveChangesAsync();
        var service = fixture.Service(context);
        var original = await service.GetAsync(10, 1, default);
        var update = new UpdateOpenPlayRequest
        {
            Title = "Kèo cầu lông tối", Description = "Mang theo vợt", Level = "BEGINNER",
            Capacity = 3, JoinDeadline = fixture.PlayDate.AddHours(16), FeePerPersonVnd = 25000
        };

        Assert.False(original.EditOptions!.FeeLocked);
        Assert.Null((await service.GetAsync(10, 2, default)).EditOptions);
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => service.UpdateAsync(10, 2, update, default))).StatusCode);
        var saved = await service.UpdateAsync(10, 1, update, default);
        Assert.Equal("Kèo cầu lông tối", saved.Title);
        Assert.Equal("Mang theo vợt", saved.Description);
        Assert.Equal("Mới bắt đầu", saved.Level);
        Assert.Equal(25000L, saved.FeePerPersonVnd);
        Assert.Equal(original.StartsAt, saved.StartsAt);
        Assert.Equal(original.Court, saved.Court);
        Assert.Equal(3, saved.MaxPlayers);

        await service.JoinAsync(10, 2, default);
        Assert.True((await service.GetAsync(10, 1, default)).EditOptions!.FeeLocked);
        update.Capacity = 2;
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.UpdateAsync(10, 1, update, default))).StatusCode);
        update.Capacity = 3;
        update.FeePerPersonVnd = 30000;
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.UpdateAsync(10, 1, update, default))).StatusCode);
        update.FeePerPersonVnd = null;
        update.JoinDeadline = original.StartsAt;
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.UpdateAsync(10, 1, update, default))).StatusCode);
        update.JoinDeadline = fixture.PlayDate.AddHours(16);
        update.Title = "Cầu lông tối nay";
        Assert.Equal("Cầu lông tối nay", (await service.UpdateAsync(10, 1, update, default)).Title);
        booking.OpenPlayClosedAt = fixture.LocalNow;
        await context.SaveChangesAsync();
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.UpdateAsync(10, 1, update, default))).StatusCode);
    }

    [Fact]
    public async Task HostCannotLeaveButParticipantCanLeaveBeforeDeadlineAndCannotRejoinAfterIt()
    {
        var fixture = new Fixture();
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var service = fixture.Service(context);

        var hostDenial = await Assert.ThrowsAsync<BookingRequestException>(() =>
            service.LeaveAsync(10, 1, CancellationToken.None));
        Assert.Equal(403, hostDenial.StatusCode);
        Assert.Equal("HOST_CANNOT_LEAVE", hostDenial.Code);
        Assert.Equal(1, await JoinedCountAsync(context, 10));

        await service.JoinAsync(10, 2, CancellationToken.None);
        await service.LeaveAsync(10, 2, CancellationToken.None);
        var participant = await context.BookingParticipants.SingleAsync(row => row.BookingId == 10 && row.UserId == 2);
        Assert.Equal("LEFT", participant.Status);
        Assert.NotNull(participant.LeftAt);

        var booking = await context.Bookings.SingleAsync(row => row.Id == 10);
        fixture.Clock.Now = new DateTimeOffset(VenueClock.ToUtc(booking.JoinDeadline!.Value.AddMinutes(1)));
        var lateJoin = await Assert.ThrowsAsync<BookingRequestException>(() =>
            service.JoinAsync(10, 2, CancellationToken.None));
        Assert.Equal(409, lateJoin.StatusCode);
        Assert.Equal("LEFT", participant.Status);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Equal(1, await JoinedCountAsync(context, 10));
    }
}
