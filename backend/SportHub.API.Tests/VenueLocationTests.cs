using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class VenueLocationTests : IDisposable
{
    private readonly AppDbContext context;
    private readonly VenuesController controller;

    public VenueLocationTests()
    {
        context = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        context.Users.Add(new User { Id = 1, Username = "owner", UserRoles = [new UserRole { Role = new Role { Name = "OWNER" } }] });
        context.Venues.AddRange(new Venue { Id = 1, OwnerId = 1, Name = "Own venue", Address = "Address", Latitude = 10m, Longitude = 106m },
            new Venue { Id = 2, OwnerId = 2, Name = "Other venue", Address = "Address", Latitude = 21m, Longitude = 105m });
        context.SaveChanges();
        controller = new(context, new CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance));
        AsUser(1, "OWNER");
    }

    [Theory]
    [InlineData(-90, -180)]
    [InlineData(90, 180)]
    [InlineData(0, 0)]
    [InlineData(10.762622, 106.660172)]
    public void CreateAndUpdateAcceptValidCoordinates(double latitude, double longitude)
    {
        AssertValid(new CreateVenueDto { Name = "Venue", Address = "Address", Latitude = (decimal)latitude, Longitude = (decimal)longitude });
        AssertValid(new UpdateVenueDto { Name = "Venue", Address = "Address", Latitude = (decimal)latitude, Longitude = (decimal)longitude });
    }

    [Theory]
    [InlineData(-90.0001, 0)]
    [InlineData(90.0001, 0)]
    [InlineData(0, -180.0001)]
    [InlineData(0, 180.0001)]
    public void CreateAndUpdateRejectOutOfRangeCoordinates(double latitude, double longitude)
    {
        Assert.False(IsValid(new CreateVenueDto { Name = "Venue", Address = "Address", Latitude = (decimal)latitude, Longitude = (decimal)longitude }));
        Assert.False(IsValid(new UpdateVenueDto { Name = "Venue", Address = "Address", Latitude = (decimal)latitude, Longitude = (decimal)longitude }));
    }

    [Fact]
    public void MissingCoordinatesAreOptionalButPartialCoordinatesAreInvalid()
    {
        AssertValid(new CreateVenueDto { Name = "Venue", Address = "Address" });
        AssertValid(new UpdateVenueDto { Name = "Venue", Address = "Address" });
        Assert.False(IsValid(new CreateVenueDto { Name = "Venue", Address = "Address", Latitude = 10m }));
        Assert.False(IsValid(new UpdateVenueDto { Name = "Venue", Address = "Address", Longitude = 106m }));
    }

    [Fact]
    public async Task CreatePersistsCoordinatesAndReturnsThemInPublicAndOwnerReads()
    {
        var result = Assert.IsType<CreatedAtActionResult>(await controller.CreateVenue(new() {
            Name = "Map venue", Address = "Address", Latitude = 10.762622m, Longitude = 106.660172m }));
        var created = Assert.IsType<VenueDto>(result.Value);
        Assert.Equal(10.762622m, created.Latitude);
        Assert.Equal(106.660172m, created.Longitude);
        var saved = await context.Venues.FindAsync(created.Id);
        Assert.Equal(created.Latitude, saved!.Latitude);
        Assert.Equal(created.Longitude, saved.Longitude);
        var detail = Assert.IsType<VenueDto>(Assert.IsType<OkObjectResult>(await controller.GetVenue(created.Id)).Value);
        Assert.Equal(created.Latitude, detail.Latitude);
        var publicList = Assert.IsType<List<VenueDto>>(Assert.IsType<OkObjectResult>(await controller.GetVenues(null, null, null, null)).Value);
        Assert.Equal(created.Longitude, publicList.Single(venue => venue.Id == created.Id).Longitude);
        var ownerList = Assert.IsType<List<VenueDto>>(Assert.IsType<OkObjectResult>(await controller.GetOwnerVenues(null)).Value);
        Assert.Equal(created.Latitude, ownerList.Single(venue => venue.Id == created.Id).Latitude);
        Assert.DoesNotContain(ownerList, venue => venue.OwnerId != 1);
    }

    [Fact]
    public async Task OwnerUpdatePersistsCoordinatesAndLegacyUpdateDoesNotEraseThem()
    {
        Assert.IsType<NoContentResult>(await controller.UpdateVenue(1, new() {
            Name = "Updated", Address = "Address", Latitude = 0m, Longitude = 0m }));
        Assert.IsType<NoContentResult>(await controller.UpdateVenue(1, new() { Name = "Legacy update", Address = "Address" }));
        var saved = await context.Venues.FindAsync(1);
        Assert.Equal(0m, saved!.Latitude);
        Assert.Equal(0m, saved.Longitude);
    }

    [Fact]
    public async Task OwnerCannotChangeOtherOwnersCoordinatesButAdminCan()
    {
        var dto = new UpdateVenueDto { Name = "Updated", Address = "Address", Latitude = 16m, Longitude = 108m };
        Assert.IsType<ForbidResult>(await controller.UpdateVenue(2, dto));
        Assert.Equal(21m, (await context.Venues.FindAsync(2))!.Latitude);
        Assert.IsType<ForbidResult>(await controller.CreateVenue(new() { OwnerId = 2, Name = "Other", Address = "Address", Latitude = 16m, Longitude = 108m }));
        AsUser(9, "ADMIN");
        Assert.IsType<NoContentResult>(await controller.UpdateVenue(2, dto));
        Assert.Equal(16m, (await context.Venues.FindAsync(2))!.Latitude);
    }

    [Fact]
    public async Task PublicMapContractExposesActiveCoordinatesAndExcludesInactiveVenues()
    {
        context.Venues.AddRange(
            new Venue { Id = 3, OwnerId = 1, Name = "Inactive", Address = "Address", Status = "INACTIVE", Latitude = 16m, Longitude = 108m },
            new Venue { Id = 4, OwnerId = 1, Name = "No coordinates", Address = "Address", Status = "ACTIVE" });
        await context.SaveChangesAsync();
        var result = Assert.IsType<List<VenueDto>>(Assert.IsType<OkObjectResult>(await controller.GetVenues(null, null, null, null)).Value);
        Assert.All(result, venue => Assert.True(venue.IsActive));
        Assert.DoesNotContain(result, venue => venue.Id == 3);
        var located = Assert.Single(result, venue => venue.Id == 1);
        Assert.Equal(10m, located.Latitude);
        Assert.Equal(106m, located.Longitude);
        var unlocated = Assert.Single(result, venue => venue.Id == 4);
        Assert.Null(unlocated.Latitude);
        Assert.Null(unlocated.Longitude);
        Assert.IsType<NotFoundResult>(await controller.GetVenue(3));
    }

    [Fact]
    public async Task PublicVenuesReturnsAllActiveRecordsBeyondFrontendPageSize()
    {
        context.Venues.AddRange(Enumerable.Range(10, 125).Select(id => new Venue {
            Id = id, OwnerId = 1, Name = $"API venue {id}", Address = "Address", Status = "ACTIVE",
            Latitude = 10.8462918m, Longitude = 106.7506357m }));
        await context.SaveChangesAsync();
        var result = Assert.IsType<List<VenueDto>>(Assert.IsType<OkObjectResult>(await controller.GetVenues(null, null, null, null)).Value);
        Assert.Equal(127, result.Count);
        Assert.Equal(127, result.Select(venue => venue.Id).Distinct().Count());
        Assert.All(result, venue => {
            Assert.True(venue.IsActive);
            Assert.NotNull(venue.Latitude);
            Assert.NotNull(venue.Longitude);
        });
    }

    private void AsUser(int id, string role) => controller.ControllerContext = new() {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Role, role)], "test")) }
    };

    private static bool IsValid(object dto) => Validator.TryValidateObject(dto, new ValidationContext(dto), new List<ValidationResult>(), true);
    private static void AssertValid(object dto) => Assert.True(IsValid(dto));
    public void Dispose() => context.Dispose();
}
