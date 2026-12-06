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
        Assert.Collection(companions,
            guest => Assert.Equal("Bạn đi cùng player-two #1", guest.GuestName),
            guest => Assert.Equal("Bạn đi cùng player-two #2", guest.GuestName));
        Assert.All(companions, guest => Assert.Equal("0912345678", guest.GuestPhone));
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
        Assert.Equal("Bạn đi cùng player-two #1", companion.GuestName);
        Assert.Equal("0912345678", companion.GuestPhone);
        Assert.Equal(2, (await service.GetAsync(10, currentUserId: 2, CancellationToken.None)).CurrentUserGroupSize);

        await service.LeaveAsync(10, 2, CancellationToken.None);
        Assert.Equal("LEFT", participant.Status);
        Assert.Equal("LEFT", companion.Status);
        Assert.Empty(await context.UserSportRanks.ToListAsync());
    }

    [Fact]
    public async Task HostCanUseParticipantManagementOnTheirOwnOpenPlay()
    {
        var fixture = new Fixture();
        await fixture.SeedAsync();
        await using var context = fixture.Context();

        await fixture.Service(context).AddGuestAsync(10, 1, new AddOpenPlayGuestRequest
        {
            GuestName = "Host guest", GuestPhone = "0901234567", Quantity = 2
        }, HostPrincipal(), CancellationToken.None);

        var guests = await context.BookingParticipants.Where(row =>
            row.BookingId == 10 && row.UserId == null && row.AddedByUserId == 1).ToListAsync();
        Assert.Equal(2, guests.Count);
        Assert.Contains(guests, guest => guest.GuestName == "Host guest (1/2)");
        Assert.Contains(guests, guest => guest.GuestName == "Host guest (2/2)");

        await fixture.Service(context).LeaveAsync(10, 1, CancellationToken.None);
        Assert.Equal(0, await JoinedCountAsync(context, 10));
        Assert.All(guests, guest => Assert.Equal("LEFT", guest.Status));
    }

    [Fact]
    public async Task HostCanLeaveAndJoinAfterDeadlineIsRejected()
    {
        var fixture = new Fixture();
        await fixture.SeedAsync();
        await using var context = fixture.Context();
        var service = fixture.Service(context);

        await service.LeaveAsync(10, 1, CancellationToken.None);
        Assert.Equal("LEFT", (await context.BookingParticipants.SingleAsync(row => row.BookingId == 10 && row.UserId == 1)).Status);
        fixture.Clock.Now = fixture.Clock.Now.AddDays(2);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() =>
            service.JoinAsync(10, 2, CancellationToken.None))).StatusCode);
    }
}
