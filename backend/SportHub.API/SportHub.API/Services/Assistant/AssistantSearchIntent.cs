using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SportHub.API.Services.Assistant;

public sealed record AssistantSearchRequest(string? Scope, string? Question, string? ConversationId = null, string? ClarificationId = null);
public sealed record AssistantSearchFilters(string? Sport = null, string? Area = null, string? Date = null,
    string? StartTime = null, string? EndTime = null, int? BudgetVnd = null, string? BudgetUnit = null, int? Seats = null,
    bool BudgetExclusive = false, bool ExactTimeRange = false);

public sealed record AssistantSearchResult(string Status, string? Message,
    IReadOnlyList<AssistantVenueResult> Venues, IReadOnlyList<AssistantOpenPlayResult> OpenPlay, string? ConversationId = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ClarificationId => Status == "clarify" ? ConversationId : null;
}

public sealed record AssistantVenueResult(int Id, string Name, string Address, string Sport,
    int? CourtId = null, string? CourtName = null, string? Date = null, string? StartTime = null, string? EndTime = null,
    decimal? PriceVnd = null);
public sealed record AssistantOpenPlayResult(int Id, string Title, string Venue, string Address, string Sport,
    DateTime StartsAt, DateTime EndsAt, string Status, int AvailableSlots, long? FeePerPersonVnd);

public static partial class AssistantSearchIntent
{
    public const int MaximumBudget = 100_000_000;
    public const int MaximumSeats = 50;
    public const int VenueDays = 7;
    public const int OpenPlayDays = 90;
    public const string Schema = """
        {"type":"object","additionalProperties":false,
         "required":["sport","area","dateText","startTime","endTime","budgetVnd","budgetUnit","seats","clarify","tone"],
         "properties":{
           "sport":{"type":["string","null"],"maxLength":80},
           "area":{"type":["string","null"],"maxLength":100},
           "dateText":{"type":["string","null"],"maxLength":40},
           "startTime":{"type":["string","null"],"pattern":"^[0-9]{2}:[0-9]{2}$"},
           "endTime":{"type":["string","null"],"pattern":"^[0-9]{2}:[0-9]{2}$"},
           "budgetVnd":{"type":["integer","null"],"minimum":0,"maximum":100000000},
           "budgetUnit":{"enum":["hour","slot","total","person",null]},
           "seats":{"type":["integer","null"],"minimum":1,"maximum":50},
           "clarify":{"enum":["date","area","budget","time","sport","other",null]},
           "tone":{"enum":["direct","friendly",null]}
         }}
        """;

    public sealed record Extracted(
        [property: JsonRequired] string? Sport, [property: JsonRequired] string? Area, [property: JsonRequired] string? DateText,
        [property: JsonRequired] string? StartTime, [property: JsonRequired] string? EndTime,
        [property: JsonRequired] int? BudgetVnd, [property: JsonRequired] string? BudgetUnit,
        [property: JsonRequired] int? Seats, [property: JsonRequired] string? Clarify, [property: JsonRequired] string? Tone = null);

    public static Extracted NoModelFields { get; } = new(null, null, null, null, null, null, null, null, null);

    public static (AssistantSearchFilters Filters, string? Clarify) Resolve(
        Extracted fields, string question, DateOnly today, IEnumerable<string>? sports = null)
    {
        if (fields.DateText?.Length > 40 || fields.Tone is not (null or "direct" or "friendly")
            || fields.Clarify is not (null or "date" or "area" or "budget" or "time" or "sport" or "other"))
        {
            throw AssistantException.InvalidModel();
        }

        CheckShape(new(fields.Sport, fields.Area, null, fields.StartTime, fields.EndTime,
            fields.BudgetVnd, fields.BudgetUnit, fields.Seats), fromModel: true);

        var normalized = AssistantText.Normalize(question);
        var dateMention = RelativeDate().Match(normalized);
        var explicitDate = VisibleDate().Match(question);
        var dateText = explicitDate.Success ? explicitDate.Value : dateMention.Success ? dateMention.Value
            : AssistantSearchLanguage.GroundedTerm(normalized, fields.DateText);
        var date = dateText is not null ? ResolveDate(dateText, today) : null;
        string? clarify = null;
        if (dateText is not null && date is null || MultipleDates().IsMatch(normalized) ||
            explicitDate.Success && explicitDate.NextMatch().Success || dateMention.Success && dateMention.NextMatch().Success)
        {
            clarify = "date";
            date = null;
        }

        var (start, end, invalidTime, exactTimeRange) = ResolveTimes(question);
        if (invalidTime)
        {
            clarify ??= "time";
        }
        var (sport, ambiguousSport) = AssistantSearchLanguage.ReadSport(normalized, fields.Sport, sports ?? []);
        var area = AssistantSearchLanguage.ReadArea(normalized, fields.Area);
        if (ambiguousSport)
        {
            clarify ??= "sport";
        }
        if (AssistantSearchLanguage.AmbiguousArea(area))
        {
            clarify ??= "area";
        }
        var budget = AssistantSearchLanguage.ReadBudget(question);
        var amount = budget.Amount ?? (AssistantSearchLanguage.HasSpelledBudget(normalized) ? fields.BudgetVnd : null);
        if (amount is null && (budget.Unit is not null || AssistantSearchLanguage.HasBudgetCue(normalized)))
        {
            clarify ??= "budget";
        }
        if (sport is null && area is null && date is null && start is null && end is null && amount is null)
        {
            clarify ??= fields.Clarify == "other" || !AssistantSearchLanguage.LooksLikeSearch(normalized) ? "other" : null;
        }
        var filters = new AssistantSearchFilters(sport, area,
            date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), start, end, amount, budget.Unit,
            AssistantSearchLanguage.ReadSeats(normalized), budget.Exclusive, exactTimeRange);

        return (filters, clarify);
    }

    public static (string? Start, string? End, bool Invalid, bool ExactRange) ResolveTimes(string question)
    {
        var bareRange = BareHourRange().Match(question);
        if (bareRange.Success)
        {
            var from = int.Parse(bareRange.Groups[1].Value, CultureInfo.InvariantCulture);
            var to = int.Parse(bareRange.Groups[2].Value, CultureInfo.InvariantCulture);
            return from < 24 && to < 24 ? ($"{from:00}:00", $"{to:00}:00", false, true) : (null, null, true, false);
        }
        var explicitTimes = WrittenTime().Matches(question);
        if (explicitTimes.Count > 0)
        {
            var times = new List<string>();
            foreach (Match match in explicitTimes)
            {
                var hour = int.Parse(match.Groups["hour"].Value, CultureInfo.InvariantCulture);
                var minute = match.Groups["minute"].Success
                    ? int.Parse(match.Groups["minute"].Value, CultureInfo.InvariantCulture) : 0;
                var suffix = DayPart().Match(question[(match.Index + match.Length)..].TrimStart());
                if (suffix.Success)
                {
                    var part = AssistantText.Normalize(suffix.Value);
                    if (part is "chieu" or "toi" && hour < 12) hour += 12;
                }
                if (hour > 23 || minute > 59) return (null, null, true, false);
                times.Add($"{hour:00}:{minute:00}");
            }

            if (times.Count > 2) return (null, null, true, false);
            if (times.Count == 2) return (times[0], times[1], false, true);
            var before = AssistantText.Normalize(question[..explicitTimes[0].Index]);
            return before.EndsWith("truoc", StringComparison.Ordinal) || before.EndsWith("den", StringComparison.Ordinal)
                ? (null, times[0], false, false) : (times[0], null, false, false);
        }

        var normalized = AssistantText.Normalize(question);
        var period = PeriodMention().Match(normalized).Groups["period"].Value;
        if (period.Length == 0)
        {
            period = AssistantText.Normalize(AccentedPeriod().Match(question).Value);
        }
        return period switch
        {
            "toi" => ("18:00", "23:59", false, false),
            "sang" => ("06:00", "12:00", false, false),
            "chieu" => ("12:00", "18:00", false, false),
            _ => (null, null, false, false)
        };
    }

    public static DateOnly? ResolveDate(string value, DateOnly today)
    {
        var text = AssistantText.Normalize(value);
        if (text is "nay" or "hom nay" or "toi nay" or "sang nay" or "chieu nay")
        {
            return today;
        }
        if (text == "ngay kia")
        {
            return today.AddDays(2);
        }
        if (text is "mai" or "ngay mai" or "toi mai" or "sang mai" or "chieu mai")
        {
            return today.AddDays(1);
        }
        var weekday = Weekday().Match(text);
        if (weekday.Success)
        {
            var day = weekday.Groups[1].Value switch
            {
                "hai" or "2" => DayOfWeek.Monday,
                "ba" or "3" => DayOfWeek.Tuesday,
                "tu" or "4" => DayOfWeek.Wednesday,
                "nam" or "5" => DayOfWeek.Thursday,
                "sau" or "6" => DayOfWeek.Friday,
                "bay" or "7" => DayOfWeek.Saturday,
                _ => DayOfWeek.Sunday
            };
            return today.AddDays(((int)day - (int)today.DayOfWeek + 7) % 7);
        }
        if (DateOnly.TryParseExact(value, ["yyyy-MM-dd", "d/M/yyyy", "d-M-yyyy"],
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }
        return DateOnly.TryParseExact(value + "/" + today.Year, "d/M/yyyy", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out date) ? date : null;
    }

    public static TimeOnly? Time(string? value) =>
        TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

    public static bool HasDate(string value) =>
        VisibleDate().IsMatch(value) || RelativeDate().IsMatch(AssistantText.Normalize(value));

    public static bool IsScheduleReply(string value)
    {
        var text = AssistantText.Normalize(value);
        var date = RelativeDate().Match(text);
        if (!date.Success) return VisibleDate().Match(value.Trim()) is { Success: true, Index: 0 } exact
            && exact.Length == value.Trim().Length;
        var prefix = text[..date.Index].Trim();
        var suffix = text[(date.Index + date.Length)..].Trim();
        return (prefix is "" or "vao" or "toi" or "sang" or "chieu" or "buoi toi" or "buoi sang" or "buoi chieu")
            && (suffix is "" or "nhe" or "nha" or "a");
    }

    public static bool HasDateOrTime(string value) =>
        HasDate(value) || WrittenTime().IsMatch(value) || BareHourRange().IsMatch(value);

    public static void CheckShape(AssistantSearchFilters filters, bool fromModel)
    {
        if (filters.Sport?.Trim().Length is 0 or > 80 || filters.Area?.Trim().Length is 0 or > 100
            || filters.Date?.Length > 10 || filters.StartTime is not null && Time(filters.StartTime) is null
            || filters.EndTime is not null && Time(filters.EndTime) is null
            || filters.BudgetVnd is < 0 or > MaximumBudget || filters.Seats is < 1 or > MaximumSeats
            || filters.BudgetUnit is not (null or "hour" or "slot" or "total" or "person")
            // Model units are only suggestions. Resolve reads the unit from the user's words.
            || !fromModel && filters.BudgetVnd is null && filters.BudgetUnit is not null)
        {
            throw fromModel ? AssistantException.InvalidModel()
                : AssistantException.InvalidInput("Bộ lọc không hợp lệ. Vui lòng kiểm tra lại giờ, ngân sách và số chỗ.");
        }
    }

    // The phrases are matched against accent-normalized Vietnamese.
    [GeneratedRegex(@"\b(?:hom nay|ngay mai|ngay kia|toi nay|toi mai|sang nay|sang mai|chieu nay|chieu mai|mai|thu (?:hai|ba|tu|nam|sau|bay|[2-7])(?: nay)?|chu nhat(?: nay)?)\b")]
    private static partial Regex RelativeDate();

    [GeneratedRegex(@"\b(?:\d{4}-\d{2}-\d{2}|\d{1,2}/\d{1,2}(?:/\d{4})?|\d{1,2}-\d{1,2}-\d{4})\b")]
    private static partial Regex VisibleDate();

    [GeneratedRegex(@"\b(?:tuan sau|tuan toi|thang sau|cuoi tuan|hom qua|nhieu ngay|ngay nao cung duoc)\b")]
    private static partial Regex MultipleDates();

    [GeneratedRegex(@"^(?:thu (hai|ba|tu|nam|sau|bay|[2-7])|chu nhat)(?: nay)?$")]
    private static partial Regex Weekday();

    [GeneratedRegex(@"(?i)\b(?<hour>[0-9]{1,2})\s*(?::\s*(?<minute>[0-9]{1,2})|h(?:\s*(?<minute>[0-9]{1,2}))?|giờ(?:\s*(?<minute>[0-9]{1,2})\s*phút)?)(?![\d\p{L}])")]
    private static partial Regex WrittenTime();

    [GeneratedRegex(@"(?i)\btừ\s+([0-9]{1,2})\s+(?:đến|tới)\s+([0-9]{1,2})\s*(?:h|giờ)\b(?!\s*\d)")]
    private static partial Regex BareHourRange();

    [GeneratedRegex(@"(?i)^(sáng|chiều|tối)\b")]
    private static partial Regex DayPart();

    [GeneratedRegex(@"\b(?:buoi\s+(?<period>toi|sang|chieu)|(?<period>toi|sang|chieu)\s+(?:mai|nay|thu\s+(?:hai|ba|tu|nam|sau|bay|[2-7])|chu nhat|ngay|hom))\b")]
    private static partial Regex PeriodMention();

    [GeneratedRegex(@"(?i)\b(?:tối(?!\s+đa\b)|sáng|chiều)\b")]
    private static partial Regex AccentedPeriod();
}
