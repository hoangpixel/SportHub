using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using SportHub.API.Controllers;
using SportHub.API.DTOs;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class VenueGeocodingTests
{
    private const string Result = """{"features":[{"geometry":{"coordinates":[106.7012345,10.7761234]},"properties":{"name":"Venue street"}}]}""";

    [Fact]
    public void WardSearchSkipsSameStreetInAnotherWard()
    {
        using var json = JsonDocument.Parse("""
            {"features":[
              {"geometry":{"coordinates":[107.0650780,10.6108380]},"properties":{"full_address":"Lã Xuân Oai, Mỹ Xuân, Phú Mỹ, Thành phố Hồ Chí Minh, Việt Nam"}},
              {"geometry":{"coordinates":[106.78,10.84]},"properties":{"full_address":"40 Lã Xuân Oai, Tang Nhon Phu, Thành phố Hồ Chí Minh, Việt Nam"}}
            ]}
            """);

        Assert.Equal(106.78m, VenueGeocoder.Parse(json.RootElement, "Phường Tăng Nhơn Phú")!.Longitude);
        Assert.Null(VenueGeocoder.Parse(json.RootElement, "Phường Tân Mỹ"));
    }

    [Fact]
    public void MapboxLongitudeLatitudeIsMappedToVenueLatitudeLongitude()
    {
        using var json = JsonDocument.Parse(Result);
        var result = VenueGeocoder.Parse(json.RootElement);
        Assert.Equal(10.7761234m, result!.Latitude);
        Assert.Equal(106.7012345m, result.Longitude);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("{\"features\":[null]}")]
    [InlineData("{\"features\":[{\"geometry\":{\"coordinates\":[181,0]}}]}")]
    [InlineData("{\"features\":[{\"geometry\":{\"coordinates\":[106,91]}}]}")]
    [InlineData("{\"features\":[{\"geometry\":{\"coordinates\":[\"106\",10]}}]}")]
    public void InvalidCoordinatesOrProviderDataAreRejected(string body)
    {
        using var json = JsonDocument.Parse(body);
        Assert.Throws<JsonException>(() => VenueGeocoder.Parse(json.RootElement));
    }

    [Fact]
    public async Task SearchesAreCachedCountryRestrictedAndThrottled()
    {
        using var handler = new Handler(Result);
        using var service = new VenueGeocoder(new Factory(handler), new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Mapbox:AccessToken"] = "test-token" }).Build());
        var first = await service.SearchAsync("123 Street, Vietnam", default);
        Assert.Equal(first, await service.SearchAsync("123 STREET, VIETNAM", default));
        Assert.Equal(1, handler.Calls);
        Assert.Contains("country=vn", handler.LastUri!.Query);
        Assert.Equal("api.mapbox.com", handler.LastUri.Host);
        await Assert.ThrowsAsync<VenueGeocoderBusyException>(() => service.SearchAsync("Other street", default));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task EmptyResultsRemainNullAndAreCached()
    {
        using var handler = new Handler("{\"features\":[]}");
        using var service = new VenueGeocoder(new Factory(handler), new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Mapbox:AccessToken"] = "test-token" }).Build());
        Assert.Null(await service.SearchAsync("Unknown street", default));
        Assert.Null(await service.SearchAsync("Unknown street", default));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public void AddressValidationRequiresEnoughData()
    {
        Assert.False(Valid(new VenueGeocodeRequest { Street = "123 Street", City = "City" }));
        Assert.False(Valid(new VenueGeocodeRequest { Street = "1", Ward = "Ward", City = "City" }));
        Assert.True(Valid(Request()));
        Assert.Equal("123 Street, Ward, City, Vietnam", Request().Query);
    }

    [Theory]
    [InlineData("OWNER")]
    [InlineData("ADMIN")]
    public async Task OwnerAndAdminCanLookUpWithTheExistingPermissionPolicy(string role)
    {
        var controller = Controller(new Fake(() => Task.FromResult<VenueGeocodeLocation?>(new(10m, 106m, "Street"))), role);
        var result = Assert.IsType<VenueGeocodeResponse>(Assert.IsType<OkObjectResult>(await controller.Search(Request(), default)).Value);
        Assert.Equal(10m, result.Location!.Latitude);
        var policy = Assert.Single(typeof(VenueGeocodingController).GetCustomAttributes(typeof(AuthorizeAttribute), false).Cast<AuthorizeAttribute>());
        Assert.Equal(Permissions.ViewVenues, policy.Policy);
    }

    [Fact]
    public async Task OtherRolesCannotUseProxy()
    {
        var called = false;
        var controller = Controller(new Fake(() => { called = true; return Task.FromResult<VenueGeocodeLocation?>(null); }), "STAFF");
        Assert.IsType<ForbidResult>(await controller.Search(Request(), default));
        Assert.False(called);
    }

    [Theory]
    [InlineData("busy", 429)]
    [InlineData("http", 503)]
    [InlineData("json", 503)]
    [InlineData("timeout", 503)]
    public async Task FailureNeverReturnsFakeSuccess(string failure, int expected)
    {
        Exception error = failure switch { "busy" => new VenueGeocoderBusyException(), "http" => new HttpRequestException(),
            "json" => new JsonException(), _ => new TaskCanceledException() };
        var controller = Controller(new Fake(() => Task.FromException<VenueGeocodeLocation?>(error)), "OWNER");
        Assert.Equal(expected, Assert.IsType<ObjectResult>(await controller.Search(Request(), default)).StatusCode);
        if (expected == 429) Assert.Equal("2", controller.Response.Headers.RetryAfter.ToString());
    }

    private static VenueGeocodeRequest Request() => new() { Street = "123 Street", Ward = "Ward", City = "City" };
    private static bool Valid(object value) => Validator.TryValidateObject(value, new ValidationContext(value), new List<ValidationResult>(), true);
    private static VenueGeocodingController Controller(IVenueGeocoder service, string role) => new(service) {
        ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Role, role)], "test"))
        } }
    };
    private sealed class Fake(Func<Task<VenueGeocodeLocation?>> search) : IVenueGeocoder
    {
        public Task<VenueGeocodeLocation?> SearchAsync(string query, CancellationToken cancellationToken, string? ward = null) => search();
    }
    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, false);
    }
    private sealed class Handler(string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public Uri? LastUri { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++; LastUri = request.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }
}
