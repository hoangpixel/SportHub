using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using Xunit;

namespace SportHub.API.Tests;

public sealed class PaymentManagementTests
{
    [Theory]
    [InlineData("OWNER", "VIEW_OWNER_BOOKINGS", true)]
    [InlineData("OWNER", "VIEW_PAYMENTS", true)]
    [InlineData("STAFF", "VIEW_OWNER_BOOKINGS", false)]
    [InlineData("STAFF", "VIEW_PAYMENTS", true)]
    [InlineData("USER", "VIEW_OWN_BOOKINGS", false)]
    public void ReportPolicyRespectsExistingGrants(string role,string permission,bool allowed)
    {
        var user=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.Role,role),new Claim("permission",permission)},"fixture"));
        Assert.Equal(allowed,PaymentManagementController.CanRead(user));
    }
    private static PaymentManagementController Controller(AppDbContext db,string role,int id) => new(db,TimeProvider.System)
    { ControllerContext=new(){HttpContext=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.NameIdentifier,id.ToString()),new Claim(ClaimTypes.Role,role)},"fixture"))}} };
    [Fact]
    public async Task OwnerSnapshotSurvivesVenueTransferAndFiltersCannotBroadenScope()
    {
        await using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Bookings.AddRange(new Booking{Id=1,UserId=3},new Booking{Id=2,UserId=4});
        db.Payments.AddRange(new Payment{Id=1,BookingId=1,OrderCode=123,Amount=90000,ReceivedAmount=90000,Status=PaymentStatus.Success},
            new Payment{Id=2,BookingId=2,OrderCode=456,Amount=200000,ReceivedAmount=200000,Status=PaymentStatus.Success});
        db.PaymentAllocations.AddRange(new PaymentAllocation{PaymentId=1,BookingDetailId=1,OwnerId=10,VenueId=1,CourtId=1,Amount=90000},
            new PaymentAllocation{PaymentId=2,BookingDetailId=2,OwnerId=20,VenueId=2,CourtId=2,Amount=200000});
        db.Venues.Add(new Venue{Id=1,OwnerId=20}); await db.SaveChangesAsync();
        async Task<JsonElement> List(string role,int id,int? owner=null) => JsonSerializer.SerializeToElement(((OkObjectResult)await Controller(db,role,id).List(ownerId:owner)).Value);
        var a=await List("OWNER",10);Assert.Equal(90000,a.GetProperty("revenue").GetDecimal());Assert.Single(a.GetProperty("records").EnumerateArray());
        var b=await List("OWNER",20);Assert.Equal(200000,b.GetProperty("revenue").GetDecimal());
        Assert.Empty((await List("OWNER",10,20)).GetProperty("records").EnumerateArray());
        Assert.Equal(290000,(await List("ADMIN",1)).GetProperty("revenue").GetDecimal());
        Assert.IsType<ForbidResult>(await Controller(db,"CUSTOMER",3).List());
        Assert.IsType<ForbidResult>(await Controller(db,"OWNER",10).Review(1,new("unauthorized")));
    }
    [Fact]
    public async Task RevenueExcludesHistoricalDemoPendingAndReconciliationPayments()
    {
        await using var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        for(int i=1;i<=5;i++){
            db.Bookings.Add(new Booking{Id=i});
            db.Payments.Add(new Payment{Id=i,BookingId=i,OrderCode=i==1?null:i,Amount=1000,ReceivedAmount=1000,IsDemo=i==2,IsMock=i==3,Status=i==4?PaymentStatus.Pending:PaymentStatus.Success,ReconciliationReason=i==5?"LATE_PAYMENT":null});
            db.PaymentAllocations.Add(new(){PaymentId=i,BookingDetailId=i,OwnerId=10,VenueId=1,CourtId=1,Amount=1000});
        }
        await db.SaveChangesAsync();
        var result=JsonSerializer.SerializeToElement(((OkObjectResult)await Controller(db,"OWNER",10).List()).Value);
        Assert.Equal(0,result.GetProperty("revenue").GetDecimal());
    }
}
