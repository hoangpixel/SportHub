using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using SportHub.API.DTOs;

namespace SportHub.API.Services;

public interface IVenueGeocoder
{
    Task<VenueGeocodeLocation?> SearchAsync(VenueGeocodeRequest address, CancellationToken cancellationToken);
}

public sealed class VenueGeocoderBusyException(
    string source = "internal",
    int retryAfterSeconds = 2) : Exception
{
    public string SourceCode { get; } = source;
    public int RetryAfterSeconds { get; } = retryAfterSeconds;
}

public sealed class VenueGeocoder(
    IHttpClientFactory clients,
    IConfiguration configuration) : IVenueGeocoder, IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 1000 });
    private readonly object sync = new();
    private readonly Dictionary<VenueGeocodeRequest, Lookup> pending = new();
    private readonly ProviderLimit mapbox = new();
    private readonly ProviderLimit photon = new();

    public async Task<VenueGeocodeLocation?> SearchAsync(
        VenueGeocodeRequest address,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        address = address.Trimmed();
        Lookup lookup;
        lock (sync)
        {
            if (cache.TryGetValue<VenueGeocodeResponse>(address, out var cached))
            {
                return cached!.Location;
            }
            if (!pending.TryGetValue(address, out lookup!))
            {
                if (pending.Count >= 32)
                {
                    throw new VenueGeocoderBusyException();
                }
                lookup = new Lookup();
                pending.Add(address, lookup);
                lookup.Result = RunAsync(address, lookup);
            }
            lookup.Waiters++;
        }

        try
        {
            return await lookup.Result.WaitAsync(cancellationToken);
        }
        finally
        {
            lock (sync)
            {
                if (--lookup.Waiters == 0 && pending.TryGetValue(address, out var current) && current == lookup)
                {
                    pending.Remove(address);
                    lookup.Stop.Cancel();
                    _ = lookup.Result.ContinueWith(task =>
                    {
                        _ = task.Exception;
                    }, TaskContinuationOptions.OnlyOnFaulted);
                }
            }
        }
    }

    private async Task<VenueGeocodeLocation?> RunAsync(VenueGeocodeRequest address, Lookup lookup)
    {
        // Let the first caller register before completing any synchronous provider response.
        await Task.Yield();
        try
        {
            var token = lookup.Stop.Token;
            var accessToken = (configuration["MAPBOX_ACCESS_TOKEN"] ?? configuration["Mapbox:AccessToken"])?.Trim();
            if (string.IsNullOrEmpty(accessToken))
            {
                throw new HttpRequestException("Mapbox token is missing.");
            }
            var permanent = configuration.GetValue<bool>("Mapbox:PermanentGeocoding");
            using var client = clients.CreateClient("VenueGeocoding");
            var baseUrl = configuration["VENUE_GEOCODING_BASE_URL"] ?? "https://api.mapbox.com";
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var mapboxUri) || mapboxUri.Scheme != "https"
                || mapboxUri.UserInfo.Length != 0 || mapboxUri.Query.Length != 0 || mapboxUri.Fragment.Length != 0)
            {
                throw new HttpRequestException("Invalid Mapbox endpoint.");
            }
            var url = baseUrl.TrimEnd('/') + "/search/geocode/v6/forward"
                + $"?q={Uri.EscapeDataString(address.Query)}&limit=5&country=vn&language=vi"
                + (permanent ? "&permanent=true" : "")
                + $"&access_token={Uri.EscapeDataString(accessToken)}";
            using var result = await mapbox.GetAsync(client, url, "mapbox", token);
            var location = SelectMapbox(result.RootElement, address, permanent);

            if (location?.MatchLevel != "exact" && configuration.GetValue("VenueGeocoding:PhotonEnabled", true))
            {
                var endpoint = (configuration["VenueGeocoding:BaseUrl"] ?? "https://photon.komoot.io").TrimEnd('/');
                if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != "https"
                    || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0)
                {
                    throw new HttpRequestException("Invalid Photon endpoint.");
                }
                using var fallback = await photon.GetAsync(client,
                    $"{endpoint}/api/?q={Uri.EscapeDataString(address.Query)}&limit=5&countrycode=VN", "photon", token);
                var candidate = SelectPhoton(fallback.RootElement, address);
                if (candidate is not null
                    && (location is null
                    || Rank(candidate.MatchLevel) > Rank(location.MatchLevel)))
                {
                    location = candidate;
                }
            }

            lock (sync)
            {
                if (!token.IsCancellationRequested
                    && (location is null
                    || location is { Provider: "mapbox", CanSave: true }))
                {
                    cache.Set(
                        address,
                        new VenueGeocodeResponse(location),
                        new MemoryCacheEntryOptions
                        {
                            Size = 1,
                            AbsoluteExpirationRelativeToNow = location is null ? TimeSpan.FromSeconds(10) : TimeSpan.FromHours(24)
                        });
                }
            }
            return location;
        }
        finally
        {
            lock (sync)
            {
                if (pending.TryGetValue(address, out var current) && current == lookup)
                {
                    pending.Remove(address);
                }
                lookup.Stop.Dispose();
            }
        }
    }

    private static int Rank(string level) => level switch
    {
        "exact" => 4,
        "address-suggestion" => 3,
        "street" => 2,
        _ => 1
    };

    private static VenueGeocodeLocation? SelectMapbox(
        JsonElement root,
        VenueGeocodeRequest request,
        bool permanent)
    {
        var candidates = new List<VenueGeocodeLocation>();
        var (number, street) = SplitStreet(request.Street);
        foreach (var feature in Features(root))
        {
            var properties = Child(feature, "properties");
            var type = Read(properties, "feature_type");
            var label = Read(properties, "full_address");
            if (label.Length == 0)
            {
                label = Read(properties, "name");
            }
            var context = Child(properties, "context");
            var labelArea = label.Split(',').Skip(1).ToArray();
            var sameCity = labelArea.Concat(ContextNames(context)).Any(value => City(value) == City(request.City))
                || type is "place" or "region" && City(Read(properties, "name")) == City(request.City);
            if (!sameCity)
            {
                continue;
            }
            var match = Child(properties, "match_code");
            var district = string.IsNullOrEmpty(request.District)
                || District(Read(Child(context, "district"), "name")) == District(request.District)
                || labelArea.Any(value => District(value) == District(request.District)
                    && !Regex.IsMatch(Normalize(value), @"^(phuong|xa|thi tran|ward) "));
            var ward = string.IsNullOrEmpty(request.Ward)
                || new[]
                {
                    "neighborhood",
                    "locality"
                }.Any(key => Ward(Read(Child(context, key), "name")) == Ward(request.Ward))
                || labelArea.Any(value => Ward(value) == Ward(request.Ward)
                    && !Regex.IsMatch(Normalize(value), @"^(quan|huyen|thi xa|district) "));
            var level = "";
            if (type == "address")
            {
                var structured = Child(context, "address");
                var (labelNumber, labelStreet) = SplitStreet(label.Split(',')[0]);
                var candidateNumber = Read(structured, "address_number");
                var candidateStreet = Read(structured, "street_name");
                if (candidateNumber.Length == 0)
                {
                    candidateNumber = labelNumber;
                }
                if (candidateStreet.Length == 0)
                {
                    candidateStreet = labelStreet;
                }
                if (Street(candidateStreet) != Street(street))
                {
                    continue;
                }
                var fullNumber = number.Length != 0 && HouseNumber(candidateNumber) == HouseNumber(number);
                if (!fullNumber && candidateNumber.Length != 0 && !IsMainAddress(number, candidateNumber))
                {
                    continue;
                }
                var precision = Read(Child(properties, "coordinates"), "accuracy");
                var exact = fullNumber && district && ward
                    && Read(match, "confidence") is "exact" or "high"
                    && Read(match, "address_number") == "matched" && Read(match, "street") == "matched"
                    && precision is "" or "rooftop" or "parcel" or "point"
                    && new[] { "place", "region", "locality" }.All(key => Read(match, key) != "unmatched");
                level = exact ? "exact" : fullNumber ? "address-suggestion" : "street";
            }
            else if (type == "street" && Street(Read(properties, "name")) == Street(street)
                && (!string.IsNullOrEmpty(request.District) && district || !string.IsNullOrEmpty(request.Ward) && ward))
            {
                level = "street";
            }
            else if (type is "neighborhood" or "locality" or "district" or "place" or "region"
                            && IsRequestedArea(Read(properties, "name"), request))
            {
                level = "area";
            }
            if (level.Length != 0)
            {
                candidates.Add(Coordinates(feature, label, level, "mapbox", permanent && level == "exact"));
            }
        }
        return Best(candidates);
    }

    private static VenueGeocodeLocation? SelectPhoton(JsonElement root, VenueGeocodeRequest request)
    {
        var candidates = new List<VenueGeocodeLocation>();
        var (number, street) = SplitStreet(request.Street);
        foreach (var feature in Features(root))
        {
            var properties = Child(feature, "properties");
            var city = Read(properties, "city");
            var district = Read(properties, "district");
            if (!new[] { city, Read(properties, "county"), Read(properties, "state") }
                .Any(value => City(value) == City(request.City)))
            {
                continue;
            }
            var name = Read(properties, "street");
            if (name.Length == 0)
            {
                name = Read(properties, "name");
            }
            var candidateNumber = Read(properties, "housenumber");
            if (Street(name) != Street(street))
            {
                continue;
            }
            var fullNumber = number.Length != 0 && HouseNumber(candidateNumber) == HouseNumber(number);
            if (!fullNumber && candidateNumber.Length != 0 && !IsMainAddress(number, candidateNumber))
            {
                continue;
            }
            var level = fullNumber ? "address-suggestion" : "street";
            if (!fullNumber
                && !string.IsNullOrEmpty(request.District)
                && District(district) != District(request.District))
            {
                continue;
            }
            var label = string.Join(", ", new[]
{
    fullNumber ? $"{candidateNumber} {name}" : name,
    district,
    city
}
                .Where(value => value.Length != 0));
            candidates.Add(Coordinates(feature, label, level, "photon", false));
        }
        return Best(candidates);
    }

    private static VenueGeocodeLocation? Best(List<VenueGeocodeLocation> candidates)
    {
        var first = candidates.OrderByDescending(value => Rank(value.MatchLevel)).FirstOrDefault();
        if (first is { MatchLevel: "exact" } && candidates.Any(value => value.MatchLevel == "exact"
            && (value.Latitude != first.Latitude || value.Longitude != first.Longitude)))
        {
            return first with { MatchLevel = "address-suggestion", CanSave = false };
        }
        return first;
    }

    private static bool IsRequestedArea(string name, VenueGeocodeRequest request) =>
        name.Length != 0 && (City(name) == City(request.City)
            || !string.IsNullOrEmpty(request.District) && District(name) == District(request.District)
            || !string.IsNullOrEmpty(request.Ward) && Ward(name) == Ward(request.Ward));

    private static (string Number, string Street) SplitStreet(string text)
    {
        var match = Regex.Match(text.Trim(), @"^(?<number>\d+[a-zA-Z]?(?:\s*[/\-]\s*\d+[a-zA-Z]?)*)\s+(?<street>.+)$");
        return match.Success ? (match.Groups["number"].Value, match.Groups["street"].Value) : ("", text);
    }

    private static string Normalize(string value)
    {
        var plain = new string(value.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            .ToArray());
        return Regex.Replace(plain.Replace('đ', 'd'), @"\s+", " ");
    }

    private static string HouseNumber(string value) => Regex.Replace(Normalize(value), @"\s+", "");
    private static bool IsMainAddress(string requested, string candidate) =>
        HouseNumber(requested).StartsWith(HouseNumber(candidate) + "/", StringComparison.Ordinal);
    private static string Street(string value) => Regex.Replace(Normalize(value), @"^duong ", "");
    private static string Ward(string value) =>
        Regex.Replace(
        Normalize(value),
        @"^(phuong|xa|thi tran|dac khu|ward|commune) ",
        "");
    private static string District(string value) =>
        Regex.Replace(
        Normalize(value),
        @"^(quan|huyen|thi xa|thanh pho|district) | district$",
        "");
    private static string City(string value)
    {
        var city = Regex.Replace(Normalize(value), @"^(thanh pho|tinh|tp\.?)\s*| city$", "");
        return city is "hcm" or "sai gon" ? "ho chi minh" : city;
    }

    private static JsonElement Child(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var child) ? child : default;

    private static string Read(JsonElement value, string key) =>
        Child(value, key) is { ValueKind: JsonValueKind.String } child ? child.GetString()! : "";

    private static IEnumerable<string> ContextNames(JsonElement context)
    {
        foreach (var key in new[] { "neighborhood", "locality", "district", "place", "region" })
        {
            yield return Read(Child(context, key), "name");
        }
    }

    private static JsonElement.ArrayEnumerator Features(JsonElement root)
    {
        var features = Child(root, "features");
        if (features.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Invalid geocoding response.");
        }
        return features.EnumerateArray();
    }

    private static VenueGeocodeLocation Coordinates(
        JsonElement feature,
        string label,
        string level,
        string provider,
        bool canSave)
    {
        var coordinates = Child(Child(feature, "geometry"), "coordinates");
        if (coordinates.ValueKind != JsonValueKind.Array || coordinates.GetArrayLength() < 2
            || coordinates[0].ValueKind != JsonValueKind.Number || !coordinates[0].TryGetDecimal(out var longitude)
            || coordinates[1].ValueKind != JsonValueKind.Number || !coordinates[1].TryGetDecimal(out var latitude)
            || Math.Abs(latitude) > 90 || Math.Abs(longitude) > 180)
        {
            throw new JsonException("Invalid geocoding coordinates.");
        }
        return new(latitude, longitude, label, level, provider, canSave);
    }

    public void Dispose() => cache.Dispose();

    private sealed class Lookup
    {
        public CancellationTokenSource Stop { get; } = new(TimeSpan.FromSeconds(18));
        public Task<VenueGeocodeLocation?> Result { get; set; } = null!;
        public int Waiters { get; set; }
    }

    private sealed class ProviderLimit
    {
        private readonly SemaphoreSlim gate = new(1, 1);
        private DateTimeOffset nextRequest;
        private DateTimeOffset blockedUntil;

        public async Task<JsonDocument> GetAsync(
            HttpClient client,
            string url,
            string provider,
            CancellationToken token)
        {
            if (!await gate.WaitAsync(TimeSpan.FromSeconds(2), token))
            {
                throw new VenueGeocoderBusyException();
            }
            try
            {
                var now = DateTimeOffset.UtcNow;
                if (blockedUntil > now)
                {
                    throw new VenueGeocoderBusyException(provider, (int)Math.Ceiling((blockedUntil - now).TotalSeconds));
                }
                if (nextRequest > now)
                {
                    await Task.Delay(nextRequest - now, token);
                }
                nextRequest = DateTimeOffset.UtcNow.AddMilliseconds(1100);
                using var response = await client.GetAsync(url, token);
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    var retryAfter = response.Headers.RetryAfter;
                    var delay = retryAfter?.Delta ?? (retryAfter?.Date - DateTimeOffset.UtcNow) ?? TimeSpan.FromSeconds(2);
                    var seconds = (int)Math.Clamp(Math.Ceiling(delay.TotalSeconds), 1, int.MaxValue);
                    blockedUntil = DateTimeOffset.UtcNow.AddSeconds(seconds);
                    throw new VenueGeocoderBusyException(provider, seconds);
                }
                response.EnsureSuccessStatusCode();
                return JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            }
            catch (HttpRequestException)
            {
                throw new HttpRequestException("Address provider request failed.");
            }
            finally
            {
                gate.Release();
            }
        }
    }
}
