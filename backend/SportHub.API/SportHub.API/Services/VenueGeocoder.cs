using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using SportHub.API.DTOs;

namespace SportHub.API.Services;

public interface IVenueGeocoder
{
    Task<VenueGeocodeLocation?> SearchAsync(string query, CancellationToken cancellationToken, string? ward = null);
}

public sealed class VenueGeocoderBusyException : Exception;

public sealed class VenueGeocoder(IHttpClientFactory clients, IConfiguration configuration) : IVenueGeocoder, IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 1000 });
    private readonly SemaphoreSlim gate = new(1, 1);
    private DateTimeOffset nextRequest;

    public async Task<VenueGeocodeLocation?> SearchAsync(string query, CancellationToken cancellationToken, string? ward = null)
    {
        var key = (query.ToUpperInvariant(), NormalizeWard(ward));
        if (cache.TryGetValue<VenueGeocodeResponse>(key, out var cached)) return cached!.Location;
        if (!await gate.WaitAsync(0, cancellationToken)) throw new VenueGeocoderBusyException();
        try
        {
            if (DateTimeOffset.UtcNow < nextRequest) throw new VenueGeocoderBusyException();
            nextRequest = DateTimeOffset.UtcNow.AddSeconds(1.1);
            var token = configuration["Mapbox:AccessToken"];
            if (string.IsNullOrWhiteSpace(token)) throw new HttpRequestException("Mapbox access token is not configured.");
            using var response = await clients.CreateClient("VenueGeocoding").GetAsync(
                $"https://api.mapbox.com/search/geocode/v6/forward?q={Uri.EscapeDataString(query)}&limit=5&autocomplete=false&country=vn&language=vi&access_token={Uri.EscapeDataString(token)}", cancellationToken);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var location = Parse(json.RootElement, ward);
            cache.Set(key, new VenueGeocodeResponse(location), new MemoryCacheEntryOptions {
                AbsoluteExpirationRelativeToNow = location == null ? TimeSpan.FromMinutes(10) : TimeSpan.FromHours(24), Size = 1 });
            return location;
        }
        finally { gate.Release(); }
    }

    public static VenueGeocodeLocation? Parse(JsonElement root, string? ward = null)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("features", out var features) || features.ValueKind != JsonValueKind.Array)
            throw new JsonException("Invalid geocoding response.");
        var expectedWard = NormalizeWard(ward);
        foreach (var feature in features.EnumerateArray())
        {
            if (expectedWard.Length == 0 || MatchesWard(feature, expectedWard))
                return ParseFeature(feature);
        }
        return null;
    }

    private static bool MatchesWard(JsonElement feature, string ward)
    {
        if (feature.ValueKind != JsonValueKind.Object || !feature.TryGetProperty("properties", out var properties)
            || properties.ValueKind != JsonValueKind.Object) return false;
        if (properties.TryGetProperty("context", out var context) && context.ValueKind == JsonValueKind.Object)
        {
            foreach (var level in new[] { "neighborhood", "locality", "district", "place" })
            {
                if (context.TryGetProperty(level, out var area) && area.ValueKind == JsonValueKind.Object
                    && area.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                    && NormalizeWard(name.GetString()) == ward) return true;
            }
        }
        return properties.TryGetProperty("full_address", out var address) && address.ValueKind == JsonValueKind.String
            && address.GetString()!.Split(',').Skip(1).Any(part => NormalizeWard(part) == ward);
    }

    private static string NormalizeWard(string? name)
    {
        var normalized = string.Concat((name ?? "").Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark))
            .Replace('đ', 'd');
        foreach (var prefix in new[] { "phuong ", "xa ", "dac khu ", "ward ", "commune " })
            if (normalized.StartsWith(prefix, StringComparison.Ordinal)) return normalized[prefix.Length..].Trim();
        return normalized;
    }

    private static VenueGeocodeLocation ParseFeature(JsonElement feature)
    {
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
