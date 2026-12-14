using Microsoft.Extensions.Caching.Memory;

namespace SportHub.API.Services.Assistant;

public sealed class AssistantSearchContext : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 512 });

    public sealed record SearchTurn(string Scope, string? Field, AssistantSearchFilters Filters, string? Tone);

    public string Remember(string scope, string? field, AssistantSearchFilters filters, string? tone) =>
        Store(new SearchTurn(scope, field, filters, tone));

    public string RememberFaq(IReadOnlyList<string> sources) => Store(sources.ToArray());

    public SearchTurn? Find(string scope, string? id) =>
        Find<SearchTurn>(id) is { } turn && turn.Scope == scope ? turn : null;

    public IReadOnlyList<string> FindFaq(string? id) => Find<string[]>(id) ?? [];

    private string Store<T>(T turn) where T : class
    {
        var id = Guid.NewGuid().ToString("N");
        cache.Set(id, turn, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
            Size = 1
        });
        return id;
    }

    private T? Find<T>(string? id) where T : class =>
        Guid.TryParseExact(id, "N", out _) && cache.TryGetValue(id!, out var value) ? value as T : null;

    public void Dispose() => cache.Dispose();
}
