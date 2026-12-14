using System.Text.Json;
using System.Text.RegularExpressions;

namespace SportHub.API.Services.Assistant;

internal sealed record FaqExcerpt(string Id, string Text);
internal sealed record FaqEntry(string Id, string Question, string[] Keywords, FaqExcerpt[] Replies)
{
    public string? Path { get; init; }
    public string? Title { get; init; }
    public string? Action { get; init; }
    public string? Topic { get; init; }
}

internal static partial class AssistantFaqCatalog
{
    // Every link lands on a public page or lets SportHub's existing route guard handle sign-in.
    private static readonly HashSet<string> Routes =
    [
        "/", "/tournaments", "/venues", "/open-play", "/my-bookings", "/my-bookings?tab=recurring",
        "/review-court", "/my-teams", "/login", "/register", "/profile", "/change-password",
        "/leaderboard", "/profile/matches", "/profile/seasons", "/match-history"
    ];

    private static readonly HashSet<string> FillerWords =
    [
        "a", "ai", "bam", "ban", "bay", "biet", "bi", "cho", "chi", "co", "cua", "da", "dang", "day",
        "de", "do", "duoc", "em", "gi", "giup", "hay", "hoi", "khong", "lam", "la", "lai", "len", "minh",
        "muon", "nao", "nay", "nha", "nhe", "nhi", "nhu", "nhung", "o", "ra", "roi", "sao", "sporthub",
        "tai", "the", "thi", "toi", "tu", "va", "vao", "vay", "voi", "xin"
    ];

    private sealed record Article(string Id, string Question, string Answer, string[] Phrases, string? Action = null);
    private sealed record Group(string Topic, string Path, string Title, Article[] Entries);
    private sealed record Phrase(string Text, string[] Terms);
    private sealed record IndexedEntry(FaqEntry Entry, Phrase[] Phrases);
    internal sealed record Match(FaqEntry Entry, int Score, bool Exact, int PhraseLength, bool CoversQuestion);

    private static readonly IReadOnlyList<IndexedEntry> Index = Load()
        .Select(entry => new IndexedEntry(entry, entry.Keywords.Append(entry.Question).Select(AssistantText.Normalize)
            .Select(QuestionPhrase)
            .Where(text => text.Length > 0).Distinct()
            .Select(text => new Phrase(text, Terms(text).ToArray())).ToArray()))
        .ToArray();

    public static IReadOnlyList<Match> Find(string normalized, IReadOnlyList<string> previous)
    {
        var question = QuestionPhrase(normalized);
        var questionTerms = Terms(question);
        var previousTopics = Index.Where(indexed => previous.Contains(indexed.Entry.Id))
            .Select(indexed => indexed.Entry.Topic).OfType<string>().ToHashSet();
        return Index.Select(indexed => Rank(indexed, question, questionTerms, previous, previousTopics))
            .Where(match => match.Score > 0)
            .OrderByDescending(match => match.Score)
            .Take(4)
            .ToArray();
    }

    public static FaqEntry? Confident(IReadOnlyList<Match> matches, string question)
    {
        if (matches.Count == 0) return null;
        var best = matches[0];
        var next = matches.Count > 1 ? matches[1].Score : 0;
        if (best.Exact && best.Score > next) return best.Entry;
        // A qualifying clause can change which article the user needs.
        if (!best.CoversQuestion || AssistantText.HasPhrase(question, "nhung")
            || AssistantText.HasPhrase(question, "khong muon")) return null;
        var distinctive = best.PhraseLength >= 3 && best.Score - next >= 10;
        return distinctive || best.PhraseLength >= 2 && next == 0 ? best.Entry : null;
    }

    private static Match Rank(IndexedEntry indexed, string normalized, HashSet<string> questionTerms,
        IReadOnlyList<string> previous, HashSet<string> previousTopics)
    {
        var exact = false;
        var longest = 0;
        var overlapScore = 0;
        var coversQuestion = false;
        foreach (var phrase in indexed.Phrases)
        {
            if (phrase.Text == normalized) exact = true;
            if (AssistantText.HasPhrase(normalized, phrase.Text))
            {
                longest = Math.Max(longest, phrase.Terms.Length);
                coversQuestion |= phrase.Terms.Length == questionTerms.Count;
            }
            // A reordered or partially paraphrased question remains a candidate for Ollama.
            if (phrase.Terms.Length < 2) continue;
            var shared = phrase.Terms.Count(questionTerms.Contains);
            if (shared >= 2 && shared * 4 >= phrase.Terms.Length * 3)
            {
                overlapScore = Math.Max(overlapScore, Math.Min(18, shared * 4));
            }
        }

        var score = exact ? 1000 : longest > 0 ? 20 + Math.Min(longest, 8) * 10 : overlapScore;
        if (score == 0 && previous.Contains(indexed.Entry.Id)) score = 12;
        else if (score > 0 && indexed.Entry.Topic is string topic && previousTopics.Contains(topic)) score += 3;
        return new(indexed.Entry, score, exact, longest, coversQuestion);
    }

    private static string QuestionPhrase(string normalized)
    {
        var question = PoliteQuestionPrefix().Replace(normalized, "");
        question = (" " + question + " ").Replace(" nhu the nao ", " the nao ", StringComparison.Ordinal).Trim();
        return PoliteHowEnding().Replace(question, " the nao");
    }

    [GeneratedRegex(@"^(?:(?:cho (?:minh|em|toi|anh|chi)|xin) hoi) ")]
    private static partial Regex PoliteQuestionPrefix();

    [GeneratedRegex(@" the nao (?:a|vay|nhi|nhe|nha)$")]
    private static partial Regex PoliteHowEnding();

    private static HashSet<string> Terms(string normalized) =>
        normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(word => !FillerWords.Contains(word)).ToHashSet();

    private static IReadOnlyList<FaqEntry> Load()
    {
        var home = Read<FaqEntry[]>("SportHub.Assistant.HomeFaq.json");
        var groups = Read<Group[]>("SportHub.Assistant.Knowledge.json");
        var articles = groups.SelectMany(group =>
        {
            if (!Routes.Contains(group.Path))
            {
                throw new InvalidOperationException($"Invalid link for SportHub FAQ group {group.Topic}.");
            }

            return group.Entries.Select(article => new FaqEntry(article.Id, article.Question, article.Phrases,
                [new(article.Id, article.Answer)])
            {
                Path = group.Path,
                Title = group.Title,
                Topic = group.Topic,
                Action = article.Action
            });
        });
        var entries = home.Concat(articles).ToArray();
        if (entries.Any(entry => string.IsNullOrWhiteSpace(entry.Id) || entry.Id.Length > 32
                || string.IsNullOrWhiteSpace(entry.Question) || entry.Keywords.Length == 0
                || entry.Replies.Length == 0 || entry.Replies.Any(reply => string.IsNullOrWhiteSpace(reply.Text))
                || entry.Action is not (null or "support"))
            || entries.Select(entry => entry.Id).Distinct(StringComparer.Ordinal).Count() != entries.Length
            || entries.SelectMany(entry => entry.Replies).Select(reply => reply.Id).Distinct(StringComparer.Ordinal).Count()
                != entries.Sum(entry => entry.Replies.Length))
        {
            throw new InvalidOperationException("SportHub FAQ entries must have unique IDs, keywords and complete replies.");
        }
        return entries;
    }

    private static T Read<T>(string resource)
    {
        using var stream = typeof(AssistantFaqCatalog).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing FAQ resource {resource}.");
        return JsonSerializer.Deserialize<T>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException($"Invalid FAQ resource {resource}.");
    }
}
