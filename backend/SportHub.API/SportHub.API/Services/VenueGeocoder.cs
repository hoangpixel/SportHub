using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using SportHub.API.DTOs;

namespace SportHub.API.Services;

public interface IVenueGeocoder
{
    Task<VenueGeocodeLocation?> SearchAsync(string query, CancellationToken cancellationToken);
}

public sealed class VenueGeocoderBusyException : Exception;

public sealed class VenueGeocoder(IHttpClientFactory clients, IConfiguration configuration) : IVenueGeocoder, IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 1000 });
    private readonly SemaphoreSlim gate = new(1, 1);
    private DateTimeOffset nextRequest;

    public async Task<VenueGeocodeLocation?> SearchAsync(string query, CancellationToken cancellationToken)
    {
        var key = query.ToUpperInvariant();
        if (cache.TryGetValue<VenueGeocodeResponse>(key, out var cached)) return cached!.Location;
        if (!await gate.WaitAsync(0, cancellationToken)) throw new VenueGeocoderBusyException();
        try
        {
            if (DateTimeOffset.UtcNow < nextRequest) throw new VenueGeocoderBusyException();
            nextRequest = DateTimeOffset.UtcNow.AddSeconds(1.1);
            var token = configuration["Mapbox:AccessToken"];
            if (string.IsNullOrWhiteSpace(token)) throw new HttpRequestException("Mapbox access token is not configured.");
            using var response = await clients.CreateClient("VenueGeocoding").GetAsync(
                $"https://api.mapbox.com/search/geocode/v6/forward?q={Uri.EscapeDataString(query)}&limit=1&country=vn&language=vi&access_token={Uri.EscapeDataString(token)}", cancellationToken);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var location = Parse(json.RootElement);
            cache.Set(key, new VenueGeocodeResponse(location), new MemoryCacheEntryOptions {
                AbsoluteExpirationRelativeToNow = location == null ? TimeSpan.FromMinutes(10) : TimeSpan.FromHours(24), Size = 1 });
            return location;
        }
        finally { gate.Release(); }
    }

    public static VenueGeocodeLocation? Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("features", out var features) || features.ValueKind != JsonValueKind.Array)
            throw new JsonException("Invalid geocoding response.");
        if (features.GetArrayLength() == 0) return null;
        var feature = features[0];
        if (feature.ValueKind != JsonValueKind.Object || !feature.TryGetProperty("geometry", out var geometry)
            || geometry.ValueKind != JsonValueKind.Object || !geometry.TryGetProperty("coordinates", out var coordinates)
            || coordinates.ValueKind != JsonValueKind.Array || coordinates.GetArrayLength() < 2
            || coordinates[0].ValueKind != JsonValueKind.Number || coordinates[1].ValueKind != JsonValueKind.Number
            || !coordinates[0].TryGetDecimal(out var longitude) || !coordinates[1].TryGetDecimal(out var latitude)
            || latitude < -90 || latitude > 90 || longitude < -180 || longitude > 180)
            throw new JsonException("Invalid geocoding coordinates.");
        var name = feature.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object && (properties.TryGetProperty("full_address", out var value) || properties.TryGetProperty("name", out value))
            && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
        return new VenueGeocodeLocation(latitude, longitude, name);
    }

    public void Dispose() { cache.Dispose(); gate.Dispose(); }
}
