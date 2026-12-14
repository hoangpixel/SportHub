using System.Globalization;
using System.Text.RegularExpressions;

namespace SportHub.API.Services.Assistant;

public static partial class AssistantSearchLanguage
{
    private static readonly IReadOnlyDictionary<string, string> SportAliases = new Dictionary<string, string>
    {
        ["football"] = "bong da", ["soccer"] = "bong da", ["bong da san co"] = "bong da", ["da bong"] = "bong da",
        ["badminton"] = "cau long", ["danh cau long"] = "cau long", ["basketball"] = "bong ro",
        ["volleyball"] = "bong chuyen", ["table tennis"] = "bong ban", ["ping pong"] = "bong ban",
        ["tennis"] = "tennis", ["pickleball"] = "pickleball"
    };

    public static string SportKey(string name)
    {
        var normalized = AssistantText.Normalize(name);
        return SportAliases.GetValueOrDefault(normalized, normalized);
    }

    public static (string? Sport, bool Ambiguous) ReadSport(string question, string? suggested, IEnumerable<string> knownNames)
    {
        var names = knownNames.Select(AssistantText.Normalize)
            .Concat(SportAliases.Keys).Concat(SportAliases.Values).Distinct().ToArray();
        var terms = names.Where(term => term.Length != 0 && AssistantText.HasPhrase(question, term))
            .Distinct().ToArray();
        var specific = terms.Where(term => !terms.Any(other => other.Length > term.Length && AssistantText.HasPhrase(other, term)))
            .Select(SportKey).Distinct().ToArray();
        if (specific.Length != 0) return specific.Length == 1 ? (specific[0], false) : (null, true);
        var written = GroundedTerm(question, suggested) ?? ReadUnlistedSport(question);
        if (written is null)
        {
            return (null, false);
        }
        var normalizedWritten = AssistantText.Normalize(written);
        var near = names.Where(name => IsNearSpelling(normalizedWritten, name)).Select(SportKey).Distinct().ToArray();
        return near.Length switch { 1 => (near[0], false), > 1 => (null, true), _ => (written, false) };
    }

    private static string? ReadUnlistedSport(string question)
    {
        var match = ExplicitSport().Match(question);
        if (!match.Success) return null;
        var sport = match.Groups["sport"].Value;
        return sport.Length <= 80 && sport is not ("phu hop" or "re" or "gan day" or "the thao") ? sport : null;
    }

    public static string? GroundedTerm(string question, string? suggested) =>
        suggested is not null && AssistantText.Normalize(suggested) is { Length: > 0 } term
        && AssistantText.HasPhrase(question, term) ? suggested : null;

    public static string? ReadArea(string question, string? suggested)
    {
        // "Ở Gò Vấp vào ngày mai" is an explicit location even when SportHub has no venue there.
        var location = ExplicitArea().Match(question);
        if (location.Success)
        {
            var area = location.Groups["area"].Value.Trim();
            if (area is "dau" or "bat ky dau" or "bat ky noi nao") return null;
            if (area.Length <= 100) return area;
        }
        return GroundedTerm(question, suggested);
    }

    public static bool AmbiguousArea(string? area) => area is "day" or "gan day" or "gan nha" or "nha" or "quanh day"
        || area is not null && AssistantText.HasPhrase(area, "hoac");

    public static string AreaAlias(string normalized) => normalized switch
    {
        "gv" => "go vap",
        "pn" => "phu nhuan",
        _ => normalized
    };

    public static bool IsNearSpelling(string left, string right)
    {
        if (left.Length < 5 || right.Length < 5 || left[0] != right[0]
            || left.Any(char.IsDigit) || right.Any(char.IsDigit)
            || left.Count(letter => letter == ' ') != right.Count(letter => letter == ' ')
            || Math.Abs(left.Length - right.Length) > 1 || left == right) return false;
        if (left.Length > right.Length) (left, right) = (right, left);
        var index = 0;
        while (index < left.Length && left[index] == right[index]) index++;
        if (left.Length < right.Length) return left.AsSpan(index).SequenceEqual(right.AsSpan(index + 1));
        return left.AsSpan(index + 1).SequenceEqual(right.AsSpan(index + 1))
            || index + 1 < left.Length && left[index] == right[index + 1] && left[index + 1] == right[index]
            && left.AsSpan(index + 2).SequenceEqual(right.AsSpan(index + 2));
    }

    public static string? UpdateTarget(string question)
    {
        var normalized = AssistantText.Normalize(question);
        if (LooksLikeSearch(normalized)) return null;
        var explicitUpdate = ChangePrefix().Match(question);
        if (explicitUpdate.Success)
        {
            var target = KeepRest().Replace(question[explicitUpdate.Length..], "").Trim(' ', ',', '.', '!', '?');
            return target.Length > 0 ? target : null;
        }
        return IsBudgetReply(question) || AssistantSearchIntent.IsScheduleReply(question)
            || FollowUpQuestion().IsMatch(normalized) ? question : null;
    }

    public readonly record struct Budget(int? Amount, string? Unit, bool Exclusive);

    public static Budget ReadBudget(string question, bool reply = false)
    {
        var text = AssistantText.Normalize(question);
        var unit = ReadBudgetUnit(question);
        var exclusive = IsExclusive(text) || question.Contains('<') && !question.Contains("<=", StringComparison.Ordinal);
        foreach (Match match in Money().Matches(question))
        {
            var prefix = AssistantText.Normalize(question[..match.Index]);
            var suffix = AssistantText.Normalize(question[(match.Index + match.Length)..]);
            var currency = AssistantText.Normalize(match.Groups["currency"].Value);
            if (currency.Length == 0 && (!(reply || BudgetCue().IsMatch(prefix))
                || suffix is "gio" or "h" || suffix.StartsWith("gio ", StringComparison.Ordinal)))
            {
                continue;
            }
            var written = match.Groups["amount"].Value;
            var numeric = ThousandsGrouped().IsMatch(written)
                ? written.Replace(".", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal)
                : written.Replace(',', '.');
            if (!decimal.TryParse(numeric, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
            {
                throw AssistantException.InvalidInput("Bạn muốn chi tối đa bao nhiêu tiền?");
            }
            var multiplier = currency switch
            {
                "k" or "nghin" or "ngan" => 1_000,
                "tr" or "trieu" => 1_000_000,
                "" when amount < 1_000 => 1_000,
                _ => 1
            };
            if (amount > AssistantSearchIntent.MaximumBudget / (decimal)multiplier)
            {
                throw AssistantException.InvalidInput("Ngân sách cần nằm trong khoảng 0–100.000.000 ₫.");
            }
            var vnd = amount * multiplier;
            if (vnd != decimal.Truncate(vnd))
            {
                throw AssistantException.InvalidInput("Vui lòng nhập ngân sách theo số đồng.");
            }
            return new((int)vnd, unit, exclusive);
        }

        var spelled = SpelledMoney().Match(text);
        var spokenAmount = spelled.Success ? SpokenNumber(spelled.Groups["number"].Value) : null;
        var scale = spelled.Groups["scale"].Value switch { "trieu" => 1_000_000, "dong" => 1, _ => 1_000 };
        var total = spokenAmount * (long)scale;
        if (total > AssistantSearchIntent.MaximumBudget)
        {
            throw AssistantException.InvalidInput("Ngân sách cần nằm trong khoảng 0–100.000.000 ₫.");
        }
        return new((int?)total, unit, exclusive);
    }

    private static int? SpokenNumber(string text)
    {
        var digits = new Dictionary<string, int>
        {
            ["mot"] = 1, ["hai"] = 2, ["ba"] = 3, ["bon"] = 4, ["tu"] = 4, ["nam"] = 5,
            ["lam"] = 5, ["sau"] = 6, ["bay"] = 7, ["tam"] = 8, ["chin"] = 9
        };
        var tokens = text.Split(' ');
        var index = 0;
        var total = 0;
        if (tokens.Length >= 2 && tokens[1] == "tram" && digits.TryGetValue(tokens[0], out var hundreds))
        {
            total = hundreds * 100;
            index = 2;
        }
        if (index < tokens.Length && tokens[index] is "linh" or "le") index++;
        if (index < tokens.Length && tokens[index] == "muoi")
        {
            total += 10;
            index++;
        }
        else if (index + 1 < tokens.Length && (tokens[index + 1] is "muoi" or "chuc")
            && digits.TryGetValue(tokens[index], out var tens))
        {
            total += tens * 10;
            index += 2;
        }
        if (index < tokens.Length && digits.TryGetValue(tokens[index], out var ones))
        {
            total += ones;
            index++;
        }
        return index == tokens.Length && total > 0 ? total : null;
    }

    public static bool IsBudgetReply(string question)
    {
        var normalized = AssistantText.Normalize(question.Replace("/", " per ", StringComparison.Ordinal));
        return BudgetReply().IsMatch(SpelledMoney().Replace(normalized, "200000"));
    }

    public static bool LooksLikeSearch(string normalized) =>
        new[] { "tim san", "dat san", "tim keo", "open play", "muon choi", "can san", "can keo" }
            .Any(term => AssistantText.HasPhrase(normalized, term));

    public static bool HasSpelledBudget(string normalized) => SpelledMoney().IsMatch(normalized);
    public static bool HasBudgetCue(string normalized) => PriceMention().IsMatch(normalized);

    public static int? ReadSeats(string normalized)
    {
        var seat = SeatCount().Match(normalized);
        if (!seat.Success) return null;

        var number = seat.Groups["count"].Value;
        var seats = int.TryParse(number, out var numeric) ? numeric : number switch
        {
            "mot" => 1, "hai" => 2, "ba" => 3, "bon" or "tu" => 4, "nam" => 5, "sau" => 6,
            "bay" => 7, "tam" => 8, "chin" => 9, "muoi" => 10, _ => 0
        };
        return seats is >= 1 and <= AssistantSearchIntent.MaximumSeats ? seats
            : throw AssistantException.InvalidInput("Vui lòng chọn từ 1 đến 50 chỗ.");
    }

    private static bool IsExclusive(string text) =>
        new[] { "duoi", "nho hon", "thap hon", "it hon" }.Any(term => AssistantText.HasPhrase(text, term));

    private static string? ReadBudgetUnit(string question)
    {
        var text = AssistantText.Normalize(question.Replace("/", " per ", StringComparison.Ordinal));
        var units = new List<string>();
        if (HasAny("per gio", "per 1 gio", "per h", "moi gio", "mot gio", "1 gio", "theo gio", "tren gio", "tung gio")) units.Add("hour");
        if (HasAny("per khung", "moi khung", "theo khung", "tung khung", "per slot", "moi slot")) units.Add("slot");
        if (HasAny("per nguoi", "per 1 nguoi", "moi nguoi", "theo nguoi", "tren nguoi", "dau nguoi")) units.Add("person");
        if (HasAny("ca buoi", "ca tran", "tong ca", "tong chi phi", "tong cong", "tong ngan sach", "tong tien", "tong toi da")) units.Add("total");
        if (units.Count == 0 && text is "gio" or "tinh gio") return "hour";
        return units.Count == 1 ? units[0] : null;

        bool HasAny(params string[] phrases) => phrases.Any(phrase => AssistantText.HasPhrase(text, phrase));
    }

    [GeneratedRegex(@"\b(?:o|tai|khu vuc|quanh|gan)\s+(?<area>.+?)(?=\s+(?:vao|voi|ngay|hom|mai|toi|sang|chieu|thu\s+(?:hai|ba|tu|nam|sau|bay|[2-7])|chu nhat|tu\s+\d|gia\s+(?:nho|thap|duoi|toi|khoang|tam|\d)|ngan sach|duoi|nho hon|thap hon|toi da|con|can)\b|$)")]
    private static partial Regex ExplicitArea();

    [GeneratedRegex(@"\b(?:tim san|dat san|tim keo)\s+(?<sport>(?!(?:o|tai|vao|toi|ngay|mai|con|gan|quanh|khu vuc|duoi|gia|khoang)\b).+?)(?=\s+(?:o|tai|khu vuc|quanh|gan|vao|ngay|toi|mai|con|can|duoi|voi|gia)\b|$)")]
    private static partial Regex ExplicitSport();

    [GeneratedRegex(@"(?i)\b(?<amount>\d+(?:[.,]\d+)*)(?:\s*(?<currency>k|nghìn|ngàn|nghin|ngan|triệu|trieu|tr|vnd|đồng|dong|đ))?\b")]
    private static partial Regex Money();

    [GeneratedRegex(@"^\d{1,3}(?:[.,]\d{3})+$")]
    private static partial Regex ThousandsGrouped();

    [GeneratedRegex(@"\b(?:gia|ngan sach|toi da|khong qua|duoi|nho hon|thap hon|it hon|khoang|tam)(?:\s+(?:la|nho hon|thap hon|khong qua|toi da|duoi|tu|muc|khoang|tam))*$")]
    private static partial Regex BudgetCue();

    [GeneratedRegex(@"\b(?:ngan sach|gia nho hon|gia thap hon|gia duoi|gia toi da|chi phi toi da)\b")]
    private static partial Regex PriceMention();

    [GeneratedRegex(@"\b(?<number>(?:mot|hai|ba|bon|tu|nam|lam|sau|bay|tam|chin|muoi|chuc|tram|linh|le)(?:\s+(?:mot|hai|ba|bon|tu|nam|lam|sau|bay|tam|chin|muoi|chuc|tram|linh|le)){0,4})\s+(?<scale>nghin|ngan|trieu|dong)\b")]
    private static partial Regex SpelledMoney();

    [GeneratedRegex(@"(?i)^\s*(?:vậy\s+|vay\s+|thế\s+|the\s+)?(?:đổi|doi|chuyển|chuyen|dời|doi|thay)\s+(?:(?:khu vực|khu vuc|môn|mon|ngày|ngay|giờ|gio)\s+)?(?:sang|qua|thành|thanh|bằng|bang)\s+")]
    private static partial Regex ChangePrefix();

    [GeneratedRegex(@"(?i)[,;.]?\s*(?:còn lại|con lai)\s+(?:thì\s+|thi\s+)?(?:giữ nguyên|giu nguyen|như cũ|nhu cu).*$")]
    private static partial Regex KeepRest();

    [GeneratedRegex(@"^(?:con\s+)?(?:o|tai|ngay|toi|sang|chieu)\s+.{1,65}\s+thi sao$")]
    private static partial Regex FollowUpQuestion();

    [GeneratedRegex(@"^(?:(?:minh |toi |em )?(?:muon |chon |lay |tinh )?)?(?:(?:duoi |toi da |khoang |tam )?\d+(?:\s+\d{3})*(?:\s*(?:k|nghin|ngan|trieu|vnd|dong|d))?(?:\s+|$))?(?:(?:cho |tinh |theo |tinh theo )?(?:per |moi |mot |1 |tren )?(?:gio|khung|slot|nguoi|ca buoi|ca tran|tong cong))?(?:\s+(?:a|nhe|nha))?$")]
    private static partial Regex BudgetReply();

    [GeneratedRegex(@"\b(?:cho |con |can |it nhat )*(?<count>\d+|mot|hai|ba|bon|tu|nam|sau|bay|tam|chin|muoi)\s+(?:cho|nguoi|suat)\b")]
    private static partial Regex SeatCount();
}
