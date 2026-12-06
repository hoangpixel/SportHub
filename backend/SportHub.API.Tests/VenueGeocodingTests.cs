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
    private const string Empty = """{"features":[]}""";

    [Theory]
    [InlineData("206/12/5", "high", "matched", "rooftop", true, "exact", true)]
    [InlineData("206/12/5", "exact", "matched", "point", false, "exact", false)]
    [InlineData("206/12", "high", "matched", "rooftop", true, "street", false)]
    [InlineData("206/12/6", "high", "matched", "rooftop", true, null, false)]
    [InlineData("206/12/5", "", "", "", true, "address-suggestion", false)]
    [InlineData("206/12/5", "high", "unmatched", "rooftop", true, "address-suggestion", false)]
    [InlineData("206/12/5", "high", "matched", "interpolated", true, "address-suggestion", false)]
    public async Task MapboxChecksWholeAlleyAndProviderMetadata(string number, string confidence, string numberMatch,
        string accuracy, bool permanent, string? level, bool canSave)
    {
        using var handler = new Handler((_, _) => Task.FromResult(Ok(Mapbox(number, confidence, numberMatch, accuracy))));
        using var service = Service(handler, permanent, photon: false);

        var result = await service.SearchAsync(Alley(), default);

        Assert.Equal(level, result?.MatchLevel);
        Assert.Equal(canSave, result?.CanSave ?? false);
        if (result is not null)
        {
            Assert.Equal(10.76m, result.Latitude);
            Assert.Equal(106.66m, result.Longitude);
        }
        var query = Uri.UnescapeDataString(handler.LastUri!.Query);
        Assert.Contains("q=206/12/5 Đường số 20, Phường 3, Gò Vấp, TP.HCM, Vietnam", query);
        Assert.Contains("country=vn&language=vi", query);
        Assert.Equal(permanent, query.Contains("permanent=true"));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task OnlyVerifiedPermanentResultsAreCached(bool permanent, int calls)
    {
        using var handler = new Handler((_, _) => Task.FromResult(Ok(Mapbox())));
        using var service = Service(handler, permanent);
        Assert.Equal(await service.SearchAsync(Alley(), default), await service.SearchAsync(Alley(), default));
        Assert.Equal(calls, handler.Calls);
    }

    [Fact]
    public async Task EmptyResponsesUseTheBoundedFallbackAndStayNull()
    {
        using var handler = new Handler((_, _) => Task.FromResult(Ok(Empty)));
        using var service = Service(handler);
        Assert.Null(await service.SearchAsync(Alley(), default));
        Assert.Null(await service.SearchAsync(Alley(), default));
        Assert.Equal(2, handler.Calls);
        Assert.Equal("photon.komoot.io", handler.LastUri!.Host);
        Assert.DoesNotContain("test-token", handler.LastUri.Query);
    }

    [Fact]
    public async Task PhotonReturnsAQualifiedAddressSuggestionWithoutPersistence()
    {
        const string photon = """
            {"features":[{"geometry":{"coordinates":[106.66,10.76]},"properties":{
                "housenumber":"206/12/5","street":"Đường số 20","district":"Gò Vấp","city":"Hồ Chí Minh"}}]}
            """;
        using var handler = new Handler((request, _) => Task.FromResult(Ok(request.RequestUri!.Host == "api.mapbox.com" ? Empty : photon)));
        using var service = Service(handler);
        var result = await service.SearchAsync(Alley(), default);
        Assert.Equal("photon", result!.Provider);
        Assert.Equal("address-suggestion", result.MatchLevel);
        Assert.False(result.CanSave);
    }

    [Theory]
    [InlineData("mapbox")]
    [InlineData("photon")]
    public async Task UpstreamRateLimitStopsFallbackAndPassesRetryAfterToController(string provider)
    {
        using var handler = new Handler((request, _) =>
        {
            if ((request.RequestUri!.Host == "api.mapbox.com") != (provider == "mapbox"))
                return Task.FromResult(Ok(Empty));
            var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            limited.Headers.RetryAfter = new(System.TimeSpan.FromSeconds(13));
            return Task.FromResult(limited);
        });
        using var service = Service(handler);
        var controller = Controller(service, "OWNER");
        var result = Assert.IsType<ObjectResult>(await controller.Search(Alley(), default));
        Assert.Equal(429, result.StatusCode);
        Assert.Equal("13", controller.Response.Headers.RetryAfter.ToString());
        Assert.Contains(provider, JsonSerializer.Serialize(result.Value));
        Assert.Equal(provider == "mapbox" ? 1 : 2, handler.Calls);
        var second = await Assert.ThrowsAsync<VenueGeocoderBusyException>(() => service.SearchAsync(Alley(), default));
        Assert.Equal(provider, second.SourceCode);
        Assert.Equal(provider == "mapbox" ? 1 : 3, handler.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IdenticalLookupsShareOneRequestAndOnlyCancelWhenAllWaitersLeave(bool cancelBoth)
    {
        var entered = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var handler = new Handler(async (_, token) =>
        {
            entered.SetResult(token);
            await release.Task.WaitAsync(token);
            return Ok(Mapbox());
        });
        using var service = Service(handler);
        using var firstCancel = new CancellationTokenSource();
        using var secondCancel = new CancellationTokenSource();
        var first = service.SearchAsync(Alley(), firstCancel.Token);
        var token = await entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var second = service.SearchAsync(Alley(), secondCancel.Token);
        firstCancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.False(token.IsCancellationRequested);
        if (cancelBoth)
        {
            secondCancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
            Assert.True(token.IsCancellationRequested);
        }
        else
        {
            release.SetResult();
            Assert.Equal("exact", (await second)!.MatchLevel);
        }
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task InvalidProviderCoordinatesReturnUnavailable()
    {
        using var handler = new Handler((_, _) => Task.FromResult(Ok(Mapbox().Replace("106.66", "181"))));
        using var service = Service(handler);
        var response = Assert.IsType<ObjectResult>(await Controller(service, "OWNER").Search(Alley(), default));
        Assert.Equal(503, response.StatusCode);
    }

    private static VenueGeocodeRequest Alley() => new()
    {
        Street = " 206/12/5 Đường số 20 ", Ward = "Phường 3", District = "Gò Vấp", City = "TP.HCM"
    };

    private static string Mapbox(string number = "206/12/5", string confidence = "high",
        string numberMatch = "matched", string accuracy = "rooftop") => JsonSerializer.Serialize(new
    {
        features = new[] { new
        {
            geometry = new { coordinates = new[] { 106.66m, 10.76m } },
            properties = new
            {
                feature_type = "address",
                full_address = $"{number} Đường số 20, Phường 3, Quận Gò Vấp, Hồ Chí Minh, Việt Nam",
                match_code = new { confidence, address_number = numberMatch, street = "matched" },
                coordinates = new { accuracy }
            }
        } }
    });

    private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static VenueGeocoder Service(Handler handler, bool permanent = false, bool photon = true) =>
        new(new Factory(handler), new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MAPBOX_ACCESS_TOKEN"] = "test-token",
            ["Mapbox:PermanentGeocoding"] = permanent.ToString(),
            ["VenueGeocoding:PhotonEnabled"] = photon.ToString()
        }).Build());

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
        public Task<VenueGeocodeLocation?> SearchAsync(VenueGeocodeRequest address, CancellationToken cancellationToken) => search();
    }
    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, false);
    }
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public Uri? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            LastUri = request.RequestUri;
            return send(request, cancellationToken);
        }
    }
}
