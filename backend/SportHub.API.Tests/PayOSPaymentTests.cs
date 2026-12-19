using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using PayOS;
using PayOS.Models.Webhooks;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class PayOSPaymentTests
{
    [Fact]
    public async Task GroupPaymentCreationAndReloadExposeUtcServerClockAndBothPaymentDeadlines()
    {
        await using var f = new Fixture(); await f.Seed();
        await using var db = f.Db();
        var deadline = DateTime.SpecifyKind(f.Clock.Now.AddMinutes(15).UtcDateTime, DateTimeKind.Unspecified);
        db.BookingGroups.Add(new BookingGroup { Id = 9, UserId = 1, CourtId = 1, Status = "PENDING",
            StartDate = CourtUsageReader.LocalNow.Date, EndDate = CourtUsageReader.LocalNow.Date.AddMonths(1),
            Subtotal = 195000, TotalAmount = 195000, ExpiresAt = deadline, RequestId = "group-clock-test", RequestFingerprint = "test" });
        (await db.Bookings.SingleAsync()).BookingGroupId = 9;
        await db.SaveChangesAsync();
        var service = f.Service(db);
        Assert.Null(await service.GetGroupPaymentAsync(1, 9));
        var created = await service.StartGroupAsync(1, 9);
        Assert.Equal(DateTimeKind.Utc, created.ServerNowUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, created.HoldExpiresAtUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, created.ExpiresAtUtc!.Value.Kind);
        Assert.Equal(f.Clock.Now.UtcDateTime, created.ServerNowUtc);
        Assert.Equal(deadline.Ticks, created.HoldExpiresAtUtc.Ticks);
        Assert.True(created.ExpiresAtUtc <= created.HoldExpiresAtUtc);
        f.Clock.Now = f.Clock.Now.AddSeconds(30);
        var loaded = Assert.IsType<GroupPaymentReceipt>(await service.GetGroupPaymentAsync(1, 9));
        Assert.Equal(f.Clock.Now.UtcDateTime, loaded.ServerNowUtc);
        Assert.Equal(created.ExpiresAtUtc, loaded.ExpiresAtUtc);
        Assert.Equal(created.HoldExpiresAtUtc, loaded.HoldExpiresAtUtc);
        Assert.Equal(created.OrderCode, loaded.OrderCode);
        Assert.Equal(1, f.Gateway.Calls);
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class Gateway : IPayOSGateway
    {
        public int Calls;
        public bool FailOnce;
        public long? LastOrder;
        public long? LastAmount;
        public bool BadSignature;
        public System.Text.Json.JsonElement? LookupResult;
        public Task<PayOSLink> CreateAsync(long order, long amount, DateTime deadline, int id)
        {
            Calls++; LastOrder = order; LastAmount = amount;
            if (FailOnce) { FailOnce = false; throw new IOException("lost response"); }
            return Task.FromResult(new PayOSLink("link-" + order, order, amount, "https://pay.payos.vn/web/test", "QR", deadline));
        }
        public Task<WebhookData> VerifyAsync(Webhook webhook) => BadSignature
            ? throw new InvalidOperationException("bad signature") : Task.FromResult(webhook.Data);
        public Task<System.Text.Json.JsonElement> LookupAsync(long orderCode) =>
            Task.FromResult(LookupResult ?? throw new NotSupportedException());
    }
    private sealed class Fixture : IAsyncDisposable
    {
        private readonly string name = Guid.NewGuid().ToString();
        public readonly Clock Clock = new();
        public readonly Gateway Gateway = new();
        public AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(name).Options);
        public PayOSPaymentOptions Options(bool demo = false) => PayOSPaymentOptions.Load(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
                ["Payment:PayOS:Enabled"] = "true", ["Payment:PayOS:DemoEnabled"] = demo.ToString(),
                ["Payment:PayOS:ClientId"] = "fixture-client", ["Payment:PayOS:ApiKey"] = "fixture-api",
                ["Payment:PayOS:ChecksumKey"] = "fixture-checksum",
                ["ConnectionStrings:DefaultConnection"] = "Server=127.0.0.1;Database=sporthub_dotnet"
            }).Build(), new EnvironmentStub("Development"));
        public PayOSPaymentService Service(AppDbContext db, bool demo = false) => new(db, Options(demo), Gateway,
            new(Clock, new()), new(db, new(Clock, new()), Options(demo)), NullLogger<PayOSPaymentService>.Instance);
        public async Task Seed(bool voucher = false, int quota = 10)
        {
            await using var db = Db();
            db.Users.Add(new User { Id = 1, Username = "payos-test" });
            db.Users.Add(new User {Id=10,Username="owner"});
            db.Venues.Add(new Venue {Id=1,OwnerId=10});
            db.Courts.Add(new Court {Id=1,VenueId=1});
            db.TimeSlots.Add(new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) });
            if (voucher) db.Vouchers.Add(new Voucher { Id = 1, Code = "PAY", UsageLimit = quota });
            db.Bookings.Add(new Booking { Id = 1, UserId = 1, BookingCode = "SH-PAYOS", Status = BookingStatus.Pending,
                CreatedAtUtc = Clock.Now.UtcDateTime, HoldExpiresAtUtc = Clock.Now.AddMinutes(15).UtcDateTime,
                Subtotal = 200000, Discount = 5000, TotalAmount = 195000, VoucherId = voucher ? 1 : null,
                BookingDate = CourtUsageReader.LocalNow.AddDays(5).Date,
                BookingDetails = new List<BookingDetail> { new() { CourtId = 1, TimeSlotId = 1, Date = CourtUsageReader.LocalNow.AddDays(5).Date, Price = 200000 } } });
            await db.SaveChangesAsync();
        }
        public async Task<BookingPaymentReceipt> Start(bool demo = false)
        {
            await using var db = Db(); return await Service(db, demo).StartAsync(1, 1, 0, 195000);
        }
        public static Webhook Event(PaymentAttemptReceipt p, long? amount = null, string? link = null, string code = "00", string reference = "bank-ref") => new()
        {
            Code = "00", Success = true, Signature = "fixture-signature",
            Data = new WebhookData { OrderCode = p.OrderCode!.Value, PaymentLinkId = link ?? p.PaymentLinkId!,
                Amount = amount ?? (long)p.Amount, Code = code, Currency = "VND", Reference = reference, TransactionDateTime = "2026-11-27 12:00:00" }
        };
        public void SetLookup(PaymentAttemptReceipt receipt, string? link = null, decimal? received = null)
        {
            var amount = received ?? receipt.Amount;
            Gateway.LookupResult = System.Text.Json.JsonSerializer.SerializeToElement(new
            {
                orderCode = receipt.OrderCode, id = link ?? receipt.PaymentLinkId, amount = receipt.Amount,
                status = amount == receipt.Amount ? "PAID" : "UNDERPAID",
                transactions = new[] { new { amount, reference = "bank-ref" } }
            });
        }
        public async Task Send(Webhook e) { await using var db = Db(); await Service(db).HandleWebhookAsync(e); }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(false, 195000)]
    [InlineData(true, 195000)]
    public async Task SuccessKeepsBookingPriceAndConsumesVoucherOnce(bool demo, int amount)
    {
        await using var f = new Fixture(); await f.Seed(true);
        var r = await f.Start(demo); Assert.Equal(amount, r.Payment!.Amount); Assert.Equal(195000, r.TotalAmount);
        Assert.Equal((long)amount, f.Gateway.LastAmount);
        await f.Send(Fixture.Event(r.Payment));
        await using var db = f.Db(); var p = await db.Payments.SingleAsync();
        Assert.Equal(PaymentStatus.Success, p.Status); Assert.Equal(amount, p.ReceivedAmount); Assert.False(p.IsDemo);
        Assert.Equal(BookingStatus.Confirmed, (await db.Bookings.SingleAsync()).Status);
        Assert.Single(await db.VoucherUsages.ToListAsync());
        Assert.Equal(amount, await db.Payments.RealRevenueAmountAsync());
    }

    [Theory]
    [InlineData(true, 1000, 1000)]
    [InlineData(true, 199999, 199999)]
    [InlineData(true, 200000, 200000)]
    [InlineData(true, 200100, 200100)]
    [InlineData(true, 300099, 300099)]
    [InlineData(false, 1500, 1500)]
    public async Task NewLinksUseFullTotalEvenWithLegacyDemoFlag(bool demo, int total, int expected)
    {
        await using var f = new Fixture(); await f.Seed();
        await using var db = f.Db();
        var booking = await db.Bookings.SingleAsync();
        booking.Subtotal = booking.TotalAmount = total; booking.Discount = 0;
        await db.SaveChangesAsync();
        var receipt = await f.Service(db, demo).StartAsync(1, 1, 0, total);
        Assert.Equal(total, receipt.TotalAmount);
        Assert.Equal(expected, receipt.Payment!.Amount);
        Assert.Equal((long)expected, f.Gateway.LastAmount);
        Assert.Equal(expected, (await db.Payments.SingleAsync()).Amount);
        Assert.False(receipt.Payment.IsDemo);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FreeBookingsAreNotRaisedToDemoMinimum(bool demo)
    {
        await using var f = new Fixture(); await f.Seed();
        await using var db = f.Db(); var booking = await db.Bookings.SingleAsync();
        booking.Discount = booking.Subtotal; booking.TotalAmount = 0;
        await db.SaveChangesAsync();
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => f.Service(db, demo).StartAsync(1, 1, 0, 0))).StatusCode);
        Assert.Equal(0, f.Gateway.Calls); Assert.Empty(await db.Payments.ToListAsync());
    }

    [Fact]
    public async Task ReloadAndConcurrentClicksReuseLinkAndDeadline()
    {
        await using var f = new Fixture(); await f.Seed();
        var results = await Task.WhenAll(f.Start(), f.Start());
        Assert.Equal(results[0].Payment!.OrderCode, results[1].Payment!.OrderCode); Assert.Equal(1, f.Gateway.Calls);
        await using var db = f.Db(); var loaded = await new BookingPaymentReader(db, new(f.Clock, new()), f.Options()).GetAsync(1, 1);
        Assert.Equal(results[0].Payment!.QrCode, loaded.Payment!.QrCode);
        Assert.True(loaded.Payment.ExpiresAtUtc <= loaded.HoldExpiresAtUtc);
    }

    [Fact]
    public async Task LostResponseRetriesPersistedOrder()
    {
        await using var f = new Fixture(); await f.Seed(); f.Gateway.FailOnce = true;
        Assert.Equal(502, (await Assert.ThrowsAsync<BookingRequestException>(() => f.Start())).StatusCode);
        var order = f.Gateway.LastOrder; var result = await f.Start();
        Assert.Equal(order, result.Payment!.OrderCode);
        await using var db = f.Db(); Assert.Single(await db.Payments.ToListAsync());
    }

    [Fact]
    public async Task DuplicateConcurrentWebhooksNeverDoubleCollectOrConsumeVoucher()
    {
        await using var f = new Fixture(); await f.Seed(true); var p = (await f.Start()).Payment!;
        await Task.WhenAll(f.Send(Fixture.Event(p)), f.Send(Fixture.Event(p)));
        await using var db = f.Db(); Assert.Single(await db.PayOSWebhookEvents.ToListAsync());
        Assert.Single(await db.VoucherUsages.ToListAsync()); Assert.Equal(p.Amount, (await db.Payments.SingleAsync()).ReceivedAmount);
    }

    [Theory]
    [InlineData(false, false, "CONFIRMED")]
    [InlineData(false, true, "AMOUNT_MISMATCH")]
    [InlineData(true, false, "LATE_PAYMENT")]
    public async Task ReconciliationRecordsTransfersWithoutWebhook(bool expired, bool wrongAmount, string outcome)
    {
        await using var fixture = new Fixture();
        await fixture.Seed();
        var receipt = (await fixture.Start()).Payment!;
        var received = wrongAmount ? receipt.Amount - 1000 : receipt.Amount;
        fixture.SetLookup(receipt, received: received);
        if (expired)
        {
            fixture.Clock.Now += TimeSpan.FromMinutes(16);
            await using var sweepDb = fixture.Db();
            var sweeper = new PendingBookingService(sweepDb, new(fixture.Clock, new()));
            Assert.Equal(1, await sweeper.SweepAsync());
            Assert.Equal(PaymentStatus.Failed, (await sweepDb.Payments.SingleAsync()).Status);
        }

        var confirmed = outcome == "CONFIRMED";
        await using (var pollingDb = fixture.Db())
            Assert.Equal(confirmed ? 1 : 0, await fixture.Service(pollingDb).ReconcilePendingAsync());
        await using (var pollingDb = fixture.Db())
            Assert.Equal(0, await fixture.Service(pollingDb).ReconcilePendingAsync());

        await using var check = fixture.Db();
        var payment = await check.Payments.SingleAsync();
        var booking = await check.Bookings.SingleAsync();
        Assert.Equal(received, payment.ReceivedAmount);
        Assert.Equal(confirmed ? PaymentStatus.Success : expired ? PaymentStatus.Failed : PaymentStatus.Pending, payment.Status);
        Assert.Equal(confirmed ? BookingStatus.Confirmed : expired ? BookingStatus.Cancelled : BookingStatus.Pending, booking.Status);
        Assert.Equal(confirmed ? null : outcome, payment.ReconciliationReason);
        Assert.Equal(outcome, (await check.PayOSWebhookEvents.SingleAsync()).Outcome);
    }

    [Fact]
    public async Task SharedChannelLinkMismatchCannotConfirmOrBlockLocalPayment()
    {
        await using var fixture = new Fixture();
        await fixture.Seed();
        var receipt = (await fixture.Start()).Payment!;

        await fixture.Send(Fixture.Event(receipt, link: "another-database-link"));
        fixture.SetLookup(receipt, link: "another-database-link");
        await using (var check = fixture.Db())
        {
            Assert.Equal(0, await fixture.Service(check).ReconcilePendingAsync());
            var foreign = await check.PayOSWebhookEvents.SingleAsync();
            Assert.Equal("LINK_MISMATCH", foreign.Outcome);
            Assert.Null(foreign.PaymentId);
            var payment = await check.Payments.SingleAsync();
            Assert.Equal(PaymentStatus.Pending, payment.Status);
            Assert.Equal(0, payment.ReceivedAmount);
            Assert.Null(payment.ReconciliationReason);
        }

        fixture.SetLookup(receipt);
        await using (var check = fixture.Db())
            Assert.Equal(1, await fixture.Service(check).ReconcilePendingAsync());
        await using var final = fixture.Db();
        Assert.Equal(BookingStatus.Confirmed, (await final.Bookings.SingleAsync()).Status);
        Assert.Equal(receipt.Amount, (await final.Payments.SingleAsync()).ReceivedAmount);
        Assert.Equal("CONFIRMED", (await final.PayOSWebhookEvents.SingleAsync(item => item.PaymentId == receipt.Id)).Outcome);
    }

    [Theory]
    [InlineData("amount", "AMOUNT_MISMATCH")]
    [InlineData("result", "PROVIDER_NOT_SUCCESS")]
    [InlineData("expired", "LATE_PAYMENT")]
    [InlineData("revision", "ATTEMPT_INVALIDATED")]
    [InlineData("voucher", "VOUCHER_UNAVAILABLE")]
    [InlineData("cancelled", "BOOKING_NOT_PAYABLE")]
    public async Task InvalidPaymentsAreRetainedForReconciliation(string scenario, string outcome)
    {
        await using var f = new Fixture(); await f.Seed(scenario == "voucher", 0); var p = (await f.Start()).Payment!;
        if (scenario == "expired") f.Clock.Now = new DateTimeOffset(p.ExpiresAtUtc!.Value, TimeSpan.Zero);
        await using (var db = f.Db())
        {
            var b = await db.Bookings.SingleAsync();
            if (scenario == "revision") b.PriceRevision++;
            if (scenario == "cancelled") b.Status = BookingStatus.Cancelled;
            await db.SaveChangesAsync();
        }
        await f.Send(Fixture.Event(p, scenario == "amount" ? 1950 : null, code: scenario == "result" ? "01" : "00"));
        await using var check = f.Db(); Assert.NotEqual(PaymentStatus.Success, (await check.Payments.SingleAsync()).Status);
        Assert.Equal(outcome, (await check.PayOSWebhookEvents.SingleAsync()).Outcome);
        Assert.Equal(outcome, (await check.Payments.SingleAsync()).ReconciliationReason);
        Assert.Empty(await check.VoucherUsages.ToListAsync());
    }

    [Fact]
    public async Task InvalidSignatureDoesNotWriteAnything()
    {
        await using var f = new Fixture(); await f.Seed(); var p = (await f.Start()).Payment!; f.Gateway.BadSignature = true;
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => f.Send(Fixture.Event(p)))).StatusCode);
        await using var db = f.Db(); Assert.Empty(await db.PayOSWebhookEvents.ToListAsync()); Assert.Equal(0, (await db.Payments.SingleAsync()).ReceivedAmount);
    }

    [Fact]
    public async Task OwnershipPriceAndDeadlineAreCheckedBeforeProviderCall()
    {
        await using var f = new Fixture(); await f.Seed(); await using var db = f.Db(); var svc = f.Service(db);
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => svc.StartAsync(2, 1, 0, 195000))).StatusCode);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => svc.StartAsync(1, 1, 1, 195000))).StatusCode);
        f.Clock.Now = f.Clock.Now.AddHours(1);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => svc.StartAsync(1, 1, 0, 195000))).StatusCode);
        Assert.Equal(0, f.Gateway.Calls);
    }

    [Fact]
    public async Task PaymentJustBeforeDeadlineAndSweeperSerializeSafely()
    {
        await using var f = new Fixture(); await f.Seed(); var p = (await f.Start()).Payment!;
        f.Clock.Now = new DateTimeOffset(p.ExpiresAtUtc!.Value, TimeSpan.Zero).AddMilliseconds(-1);
        await f.Send(Fixture.Event(p)); f.Clock.Now = f.Clock.Now.AddSeconds(1);
        await using var db = f.Db(); await new PendingBookingService(db, new(f.Clock, new())).SweepAsync();
        Assert.Equal(BookingStatus.Confirmed, (await db.Bookings.SingleAsync()).Status);
    }

    [Fact]
    public async Task UnknownOrderIsRecordedWithoutConfirmingAnything()
    {
        await using var f = new Fixture(); await f.Seed(); var p = (await f.Start()).Payment!;
        var e = Fixture.Event(p); e.Data.OrderCode++; await f.Send(e);
        await using var db = f.Db(); Assert.Equal("UNKNOWN_ORDER", (await db.PayOSWebhookEvents.SingleAsync()).Outcome);
        Assert.Equal(PaymentStatus.Pending, (await db.Payments.SingleAsync()).Status);
    }

    [Fact]
    public async Task OfficialSdkVerifiesSignatureAndRejectsTampering()
    {
        const string key = "fixture-checksum-key";
        using var sdk = new PayOSClient("fixture-client", "fixture-api", key);
        using var gateway = new PayOSGateway(new() { ClientId = "fixture-client", ApiKey = "fixture-api", ChecksumKey = key });
        var data = new WebhookData { OrderCode = 123, Amount = 1950, Description = "SH123", AccountNumber = "123456",
            Reference = "BANK123", TransactionDateTime = "2026-11-27 12:00:00", Currency = "VND", PaymentLinkId = "link123", Code = "00", Description2 = "success" };
        var signature = sdk.Crypto.CreateSignatureFromObject(data, key);
        var webhook = new Webhook { Code = "00", Success = true, Data = data, Signature = signature! };
        Assert.Equal(1950, (await gateway.VerifyAsync(webhook)).Amount);
        data.Amount++;
        await Assert.ThrowsAnyAsync<Exception>(() => gateway.VerifyAsync(webhook));
        data.Amount--; webhook.Signature = "bad-signature";
        await Assert.ThrowsAnyAsync<Exception>(() => gateway.VerifyAsync(webhook));
    }

    [Theory]
    [InlineData(2000, true)]
    [InlineData(195000, false)]
    public async Task LegacyLinksStillMatchPersistedAmountRatherThanCurrentBookingTotal(int received, bool success)
    {
        await using var f = new Fixture(); await f.Seed(); var p = (await f.Start(true)).Payment!;
        // A historical discounted link; never recalculate its amount when the new code handles a webhook.
        await using (var historical = f.Db())
        {
            var old = await historical.Payments.SingleAsync(); old.Amount = 2000; old.IsDemo = true;
            await historical.SaveChangesAsync();
        }
        var reused = await f.Start();
        Assert.Equal(p.OrderCode, reused.Payment!.OrderCode); Assert.Equal(2000, reused.Payment.Amount);
        Assert.True(reused.Payment.IsDemo); Assert.Equal(1, f.Gateway.Calls);
        await f.Send(Fixture.Event(p, received));
        await using var db = f.Db(); var payment = await db.Payments.SingleAsync();
        Assert.True(payment.IsDemo); Assert.Equal(2000, payment.Amount); Assert.Equal(received, payment.ReceivedAmount);
        Assert.Equal(success ? null : "AMOUNT_MISMATCH", payment.ReconciliationReason);
        Assert.Equal(success ? PaymentStatus.Success : PaymentStatus.Pending, payment.Status);
        Assert.Equal(success ? BookingStatus.Confirmed : BookingStatus.Pending, (await db.Bookings.SingleAsync()).Status);
        Assert.Equal(0, await db.Payments.RealRevenueAmountAsync());
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => f.Start())).StatusCode);
        Assert.Equal(1, f.Gateway.Calls);
    }

    [Theory]
    [InlineData(false, 0, 200000)]
    [InlineData(true, 0, 200000)]
    [InlineData(false, 20000, 180000)]
    [InlineData(true, 20000, 180000)]
    public async Task GatewayAndReceiptUseBookingSnapshotAfterVoucher(bool oldDemoFlag, int discount, int expected)
    {
        await using var f = new Fixture(); await f.Seed(discount > 0);
        await using var db = f.Db(); var booking = await db.Bookings.SingleAsync();
        booking.Subtotal = 200000; booking.Discount = discount; booking.TotalAmount = expected;
        await db.SaveChangesAsync();
        var receipt = await f.Service(db, oldDemoFlag).StartAsync(1, 1, 0, expected);
        Assert.Equal(expected, f.Gateway.LastAmount);
        Assert.Equal(receipt.TotalAmount, receipt.Payment!.Amount);
        Assert.Equal(expected, receipt.Payment.Amount); Assert.False(receipt.Payment.IsDemo);
        await f.Send(Fixture.Event(receipt.Payment));
        await using var check = f.Db();
        Assert.Equal(PaymentStatus.Success, (await check.Payments.SingleAsync()).Status);
        Assert.Equal(discount > 0 ? 1 : 0, await check.VoucherUsages.CountAsync());
    }

    [Fact]
    public async Task ExpiryAndWebhookRaceCannotResurrectReleasedBooking()
    {
        await using var f = new Fixture(); await f.Seed(); var p = (await f.Start()).Payment!;
        f.Clock.Now = f.Clock.Now.AddMinutes(16);
        async Task Sweep()
        {
            await using var db = f.Db(); await new PendingBookingService(db, new(f.Clock, new())).SweepAsync();
        }
        await Task.WhenAll(f.Send(Fixture.Event(p)), Sweep());
        await using var check = f.Db();
        Assert.Equal(BookingStatus.Cancelled, (await check.Bookings.SingleAsync()).Status);
        Assert.Equal("LATE_PAYMENT", (await check.Payments.SingleAsync()).ReconciliationReason);
        Assert.Equal(p.Amount, (await check.Payments.SingleAsync()).ReceivedAmount);
    }

    [Fact]
    public async Task ReplayedReferenceCannotDoubleCollectButExtraTransferRequiresReconciliation()
    {
        await using var f = new Fixture(); await f.Seed(); var p = (await f.Start()).Payment!;
        await f.Send(Fixture.Event(p)); await f.Send(Fixture.Event(p, 1000));
        await using (var db = f.Db()) Assert.Equal(p.Amount, (await db.Payments.SingleAsync()).ReceivedAmount);
        await f.Send(Fixture.Event(p, reference: "second-bank-transfer"));
        await using var check = f.Db(); var payment = await check.Payments.SingleAsync();
        Assert.Equal(p.Amount * 2, payment.ReceivedAmount); Assert.NotNull(payment.ReconciliationReason);
        Assert.Equal(PaymentStatus.Success, payment.Status); Assert.Equal(0, await check.Payments.RealRevenueAmountAsync());
    }

    private sealed class EnvironmentStub(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Theory]
    [InlineData("ClientId")]
    [InlineData("ApiKey")]
    [InlineData("ChecksumKey")]
    public void MissingCredentialsDisableOnlyOnlinePayment(string missing)
    {
        var values = new Dictionary<string,string?> {
            ["Payment:PayOS:Enabled"]="true", ["Payment:PayOS:ClientId"]="fixture-client",
            ["Payment:PayOS:ApiKey"]="fixture-api", ["Payment:PayOS:ChecksumKey"]="fixture-checksum" };
        values["Payment:PayOS:"+missing]="";
        var config=new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        Assert.False(PayOSPaymentOptions.Load(config,new EnvironmentStub("Development")).Enabled);
    }

    [Theory]
    [InlineData("Development", "sporthub_dotnet")]
    [InlineData("Development", "sporthub_development")]
    [InlineData("Production", "sporthub_production")]
    public void LegacyDemoSettingIsIgnoredWithoutChangingDatabase(string environment, string database)
    {
        var c = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Payment:PayOS:DemoEnabled"] = "true", ["ConnectionStrings:DefaultConnection"] = "Server=localhost;Database=" + database }).Build();
        var options = PayOSPaymentOptions.Load(c, new EnvironmentStub(environment));
        Assert.False(options.Enabled);
        Assert.Equal("Server=localhost;Database=" + database, c.GetConnectionString("DefaultConnection"));
    }
}
