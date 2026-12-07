using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs.Booking;
using SportHub.API.Entities;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class MergeAvailabilityRoutingTests
{
    [Fact]
    public async Task NumericAvailabilityUrlUsedByVenueUiReturnsVenueSlotArray()
    {
        var databaseName = Guid.NewGuid().ToString();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(CourtsController).Assembly);
        builder.Services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(databaseName));
        builder.Services.AddScoped<CourtUsageReader, EmptyUsage>();
        builder.Services.AddScoped<IBookingService, LegacyAvailabilityTrap>();
        await using var app = builder.Build();
        app.MapControllers();

        var date = CourtUsageReader.LocalNow.Date.AddDays(1);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            context.Venues.Add(new Venue { Id = 1, OwnerId = 1, Name = "Merge venue", Address = "Test" });
            context.Sports.Add(new Sport { Id = 1, Name = "Fixture Sport", Status = "ACTIVE" });
            context.Courts.Add(new Court { Id = 1, VenueId = 1, SportId = 1, Name = "Merge court" });
            context.TimeSlots.Add(new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) });
            context.CourtSchedules.Add(new CourtSchedule
            {
                CourtId = 1,
                DayOfWeek = date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek,
                OpenTime = TimeSpan.FromHours(6),
                CloseTime = TimeSpan.FromHours(22)
            });
            context.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 1, Price = 100 });
            await context.SaveChangesAsync();
        }

        await app.StartAsync();
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            using var response = await client.GetAsync($"/api/courts/1/availability?date={date:yyyy-MM-dd}");
            response.EnsureSuccessStatusCode();
            using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(JsonValueKind.Array, payload.RootElement.ValueKind);
            var slot = Assert.Single(payload.RootElement.EnumerateArray());
            Assert.Equal(1, slot.GetProperty("timeSlotId").GetInt32());
            Assert.Equal(100, slot.GetProperty("price").GetDecimal());
            Assert.True(slot.GetProperty("isAvailable").GetBoolean());
        }
        finally
        {
            await app.StopAsync();
        }
    }

    private sealed class EmptyUsage(AppDbContext context) : CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance)
    {
        public override Task<CourtUsageResult> ReadAsync(int courtId, DateTime from, DateTime? until = null) =>
            Task.FromResult(new CourtUsageResult(true, Array.Empty<CourtReservation>()));
    }

    private sealed class LegacyAvailabilityTrap : IBookingService
    {
        public Task<BookingResponse> CreateBookingAsync(int userId, CreateBookingRequest request) =>
            throw new InvalidOperationException("The availability request must not create a booking.");

        public Task<AvailabilityResponse> GetAvailabilityAsync(int courtId, DateTime date) =>
            throw new InvalidOperationException("The numeric UI URL must select the constrained Venue route.");
    }
}
