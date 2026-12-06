using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PayOS;
using PayOS.Models.Webhooks;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

// Controller -> official SDK signature verification -> service -> isolated DB -> receipt.
// No production credentials, provider network requests or real bank transactions.
public sealed class PayOSSignedWebhookFlowTests
{
    private const string Key="signed-fixture-checksum-only";
    private sealed class Gateway : IPayOSGateway, IDisposable
    {
        private readonly PayOSClient client=new(new PayOSOptions{ClientId="fixture",ApiKey="fixture",ChecksumKey=Key});
        public Task<PayOSLink> CreateAsync(long orderCode,long amount,DateTime expiry,int bookingId) =>
            Task.FromResult(new PayOSLink("fixture-"+orderCode,orderCode,amount,"https://pay.payos.vn/web/fixture","fixture-qr",expiry));
        public Task<WebhookData> VerifyAsync(Webhook webhook)=>client.Webhooks.VerifyAsync(webhook);
        public Task<System.Text.Json.JsonElement> LookupAsync(long orderCode) => throw new NotSupportedException();
        public Webhook Signed(PaymentAttemptReceipt p,long? amount=null)=>new(){Code="00",Success=true,
            Data=new(){OrderCode=p.OrderCode!.Value,PaymentLinkId=p.PaymentLinkId!,Amount=amount??(long)p.Amount,Code="00",Currency="VND",Reference="fixture-ref-"+p.Id,TransactionDateTime="2026-12-02 12:00:00"}};
        public void Sign(Webhook webhook)=>webhook.Signature=client.Crypto.CreateSignatureFromObject(webhook.Data,Key)!;
        public void Dispose()=>client.Dispose();
    }
    [Theory]
    [InlineData("success")]
    [InlineData("wrong-amount")]
    [InlineData("tampered")]
    [InlineData("late")]
    [InlineData("cancelled")]
    public async Task SignedCallbackUpdatesOnlyItsOwnBookingAndReceipt(string scenario)
    {
        await using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Users.AddRange(new User{Id=1},new User{Id=2},new User{Id=3});
        db.TimeSlots.Add(new(){Id=1,StartTime=TimeSpan.FromHours(8),EndTime=TimeSpan.FromHours(9)});
        for(int i=1;i<=2;i++){
            db.Venues.Add(new(){Id=i,OwnerId=i+1});db.Courts.Add(new(){Id=i,VenueId=i});
            db.Bookings.Add(new(){Id=i,UserId=1,BookingCode="SIGNED-FIXTURE-"+i,Subtotal=i*90000,TotalAmount=i*90000,
                CreatedAtUtc=DateTime.UtcNow,HoldExpiresAtUtc=DateTime.UtcNow.AddMinutes(15),BookingDate=CourtUsageReader.LocalNow.Date.AddDays(5),
                BookingDetails=[new(){CourtId=i,TimeSlotId=1,Date=CourtUsageReader.LocalNow.Date.AddDays(5),Price=i*90000}]});
        }
        await db.SaveChangesAsync();using var gateway=new Gateway();
        var options=new PayOSPaymentOptions{Enabled=true};var policy=new PendingBookingPolicy(TimeProvider.System,new());
        var reader=new BookingPaymentReader(db,policy,options);
        var service=new PayOSPaymentService(db,options,gateway,policy,reader,NullLogger<PayOSPaymentService>.Instance);
        var a=(await service.StartAsync(1,1,0,90000)).Payment!;await service.StartAsync(1,2,0,180000);
        var webhook=gateway.Signed(a,scenario=="wrong-amount"?1000:null);gateway.Sign(webhook);
        if(scenario=="tampered")webhook.Data.Amount++;
        if(scenario=="late"){var booking=await db.Bookings.FindAsync(1);booking!.HoldExpiresAtUtc=DateTime.UtcNow.AddMinutes(-1);await db.SaveChangesAsync();}
        if(scenario=="cancelled"){(await db.Bookings.FindAsync(1))!.Status=BookingStatus.Cancelled;await db.SaveChangesAsync();}
        var controller=new PayOSWebhookController(service);
        var result=await controller.Receive(webhook);
        Assert.Equal(scenario=="tampered"?400:200,((ObjectResult)result).StatusCode);
        Assert.Equal(BookingStatus.Pending,(await db.Bookings.FindAsync(2))!.Status);
        Assert.Equal(0,(await db.Payments.SingleAsync(x=>x.BookingId==2)).ReceivedAmount);
        if(scenario=="success"){
            Assert.IsType<OkObjectResult>(await controller.Receive(webhook));
            var receiptController=new BookingPaymentController(reader,service){ControllerContext=new(){HttpContext=new DefaultHttpContext{
                User=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.NameIdentifier,"1")},"fixture"))}}};
            var receipt=Assert.IsType<BookingPaymentReceipt>(Assert.IsType<OkObjectResult>(await receiptController.Get(1)).Value);
            Assert.Equal("CONFIRMED",receipt.BookingStatus);Assert.Equal("SUCCESS",receipt.Payment!.Status);
            Assert.Equal(90000,receipt.Payment.ReceivedAmount);Assert.Single(db.PayOSWebhookEvents);
            Assert.Equal(90000,await db.Payments.RealRevenueAmountAsync());
        }else Assert.NotEqual(PaymentStatus.Success,(await db.Payments.FindAsync(a.Id))!.Status);
    }
}
