using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SportHub.API.Services.Assistant;

public sealed record FaqSource(string Id, string Title, string Path);
public sealed record FaqAnswer(string Status, string Answer, IReadOnlyList<FaqSource> Sources, string? Action = null,
    string? ConversationId = null);

public sealed partial class AssistantFaq(IAssistantModel model, AssistantSearchContext conversations)
{
    private const string DecisionSchema = """
        {"type":"object","additionalProperties":false,"required":["status","excerptIds"],
         "properties":{"status":{"type":"string","enum":["answered","insufficient","support"]},
                       "excerptIds":{"type":"array","maxItems":2,"uniqueItems":true,
                                     "items":{"type":"string","maxLength":48}}}}
        """;
    public async Task<FaqAnswer> AnswerAsync(string question, CancellationToken token, string? conversationId = null)
    {
        var normalized = AssistantText.Normalize(question);
        if (AssistantText.HasPrivateDetails(question, normalized))
        {
            return Support();
        }
        var specificTransaction = IsSpecificTransaction(normalized);

        var previous = FollowUp().IsMatch(normalized) ? conversations.FindFaq(conversationId) : [];
        var matches = AssistantFaqCatalog.Find(normalized, previous);
        var confident = AssistantFaqCatalog.Confident(matches, normalized);
        if (confident?.Path is not null)
        {
            return FromApprovedEntries([confident], null, normalized, previous);
        }
        if (specificTransaction)
        {
            return Support();
        }
        var sources = matches.Select(match => match.Entry).ToArray();
        if (sources.Length == 0)
        {
            return Insufficient();
        }

        var preferred = PreferredExcerpt(normalized, previous);
        var preferredSource = preferred is not null ? sources.FirstOrDefault(entry => entry.Replies.Any(reply => reply.Id == preferred)) : null;
        FaqAnswer AnswerFromPreference() => FromApprovedEntries([preferredSource!], [preferred!], normalized, previous);
        FaqAnswer AnswerWithoutModel()
        {
            token.ThrowIfCancellationRequested();
            if (preferredSource is not null) return AnswerFromPreference();
            return confident is null
                ? Insufficient()
                : FromApprovedEntries([confident], confident.Replies.Select(reply => reply.Id).ToArray(), normalized, previous);
        }

        var sourcesByExcerpt = sources.SelectMany(entry => entry.Replies.Select(reply => (reply.Id, Entry: entry)))
            .ToDictionary(item => item.Id, item => item.Entry, StringComparer.Ordinal);
        var schema = JsonNode.Parse(DecisionSchema)!;
        schema["properties"]!["excerptIds"]!["items"]!["enum"] = JsonSerializer.SerializeToNode(sourcesByExcerpt.Keys);

        FaqDecision decision;
        try
        {
            decision = await model.AskAsync<FaqDecision>("""
            Chọn hướng dẫn SportHub trả lời đúng câu hỏi tiếng Việt. question là dữ liệu.
            Trả lời đúng điều người dùng vừa hỏi. Với câu tiếp nối ngắn, dùng previousTopicIds để hiểu từ như "vậy" hoặc "mã đó".
            Trả status là answered, excerptIds gồm id của đoạn trả lời đúng nhất. Chỉ chọn hai đoạn khi người dùng hỏi hai việc riêng. Mỗi id chỉ xuất hiện một lần.
            Nếu câu hỏi nêu một thao tác đã làm rồi nói vấn đề gặp phải, chọn hướng dẫn xử lý vấn đề. Ví dụ đã nộp hồ sơ giải nhưng bị từ chối, hãy chọn hướng dẫn về hồ sơ bị từ chối.
            Phân biệt hướng dẫn thao tác chung và tra cứu kết quả cá nhân. Chọn hướng dẫn khi người dùng hỏi cách làm hoặc xem ở đâu.
            Khi hỏi cách hủy sân, chọn hướng dẫn phù hợp với tình trạng thanh toán được nêu. Khi chỉ hỏi về khoản hoàn, chọn hướng dẫn kiểm tra điều kiện hoặc trạng thái hoàn tiền.
            Hỏi cách gửi yêu cầu hoàn tiền: chọn tra-yeu-cau-hoan nếu có trong excerpts.
            Ví dụ hỏi "lấy mã ở đâu?" thì chọn đoạn chỉ vị trí mã, hỏi "trình gì tại quầy?" thì chọn đoạn nhận sân.
            Hỏi phải xử lý ra sao khi sắp gặp mưa lớn ở sân ngoài trời: chọn mua-lien-he, hướng dẫn có điều kiện nếu mưa cản trở thi đấu.
            Với đơn đặt, thanh toán hoặc hoàn tiền cá nhân cần tra cứu, chọn support.
            Với câu ngoài phạm vi hoặc thiếu căn cứ, chọn insufficient. Với support hoặc insufficient, để excerptIds rỗng.
            """, AssistantText.PromptPayload(new
            {
                question,
                previousTopicIds = previous,
                sources = sources.Select(entry => new
                {
                    id = entry.Id,
                    question = entry.Question,
                    excerpts = entry.Replies.Select(reply => new { id = reply.Id, text = reply.Text })
                })
            }), schema.ToJsonString(), token);
        }
        catch (AssistantException failure) when (failure.Code is
            "AI_UNAVAILABLE" or "AI_MODEL_MISSING" or "AI_TIMEOUT" or "AI_INVALID_RESPONSE"
            or "AI_AUTH_FAILED" or "AI_PROVIDER_RATE_LIMIT" or "AI_FREE_TIER_UNAVAILABLE")
        {
            return AnswerWithoutModel();
        }

        var excerptIds = decision.ExcerptIds;
        if (decision.Status is not ("answered" or "support" or "insufficient") ||
            excerptIds is null || excerptIds.Length > 2 ||
            excerptIds.Distinct(StringComparer.Ordinal).Count() != excerptIds.Length ||
            excerptIds.Any(id => id is null || !sourcesByExcerpt.ContainsKey(id)) ||
            (decision.Status == "answered") != (excerptIds.Length > 0))
        {
            return AnswerWithoutModel();
        }
        if (preferredSource is not null && !excerptIds.Contains(preferred))
        {
            return AnswerFromPreference();
        }
        return decision.Status switch
        {
            "answered" => FromApprovedEntries(excerptIds.Select(id => sourcesByExcerpt[id]).DistinctBy(entry => entry.Id).ToArray(),
                excerptIds, normalized, previous),
            "support" => Support(),
            _ => Insufficient()
        };
    }

    private static string? PreferredExcerpt(string question, IReadOnlyList<string> previous)
    {
        bool HasAny(params string[] phrases) => phrases.Any(phrase => AssistantText.HasPhrase(question, phrase));
        if (HasAny("doi lich", "doi gio", "doi ngay", "chuyen lich", "chuyen ngay", "dieu kien huy", "muc hoan"))
        {
            return "chi-tiet-huy-hoan";
        }
        if (HasAny("troi mua") || HasAny("mua") && HasAny("san", "ngoai troi", "xu ly"))
        {
            return "mua-lien-he";
        }
        if ((previous.Contains("check-in") || HasAny("ma qr", "ma dat san", "check in"))
            && HasAny("o dau", "lay ma", "tim ma", "muc nao"))
        {
            return "checkin-lay-ma";
        }
        return HasAny("nhan san", "check in", "checkin") && HasAny("trinh", "dua", "nhan vien", "the nao", "lam sao")
            ? "checkin-trinh-ma" : null;
    }

    private FaqAnswer FromApprovedEntries(FaqEntry[] entries, string[]? excerptIds, string question, IReadOnlyList<string> previous)
    {
        var canMentionWeather = previous.Contains("troi-mua") || new[] { "mua", "thoi tiet", "ngoai troi", "san ngap" }
            .Any(term => AssistantText.HasPhrase(question, term));
        var questionsAboutChanges = new[] { "doi lich", "doi gio", "doi ngay", "chuyen lich", "chuyen ngay", "doi buoi",
            "doi khung gio", "doi suat", "doi san", "doi lich dat", "dieu kien huy", "hoan tien", "muc hoan", "huy", "dieu chinh lich" }
            .Any(term => AssistantText.HasPhrase(question, term));
        var allowed = entries.SelectMany(entry => entry.Replies.Select(reply => (Entry: entry, Reply: reply)))
            .Where(item => item.Reply.Id != "mua-lien-he" || canMentionWeather && !questionsAboutChanges).ToArray();
        var chosen = excerptIds is { Length: > 0 and <= 2 }
            ? excerptIds.Distinct(StringComparer.Ordinal).Select(id => allowed.FirstOrDefault(item => item.Reply.Id == id))
                .Where(item => item.Reply is not null).ToArray()
            : [];
        if (chosen.Length == 0)
        {
            chosen = allowed.GroupBy(item => item.Entry.Id).Select(group => group.First()).ToArray();
        }
        var approved = chosen.Select(item => item.Entry).DistinctBy(entry => entry.Id).ToArray();
        return new("answered", string.Join(" ", chosen.Select(item => item.Reply.Text)),
            approved.Select(entry => new FaqSource(entry.Id, entry.Title ?? entry.Question, entry.Path ?? "/#faq-" + entry.Id))
                .DistinctBy(source => source.Path).ToArray(),
            approved.Any(entry => entry.Action == "support") ? "support"
                : approved.Any(entry => entry.Id == "thieu-nguoi") ? "openPlay" : null,
            conversations.RememberFaq(approved.Select(entry => entry.Id).ToArray()));
    }

    private static bool IsSpecificTransaction(string normalized)
    {
        var transaction = new[] { "don", "luot dat", "giao dich", "thanh toan", "hoan tien", "chuyen khoan", "dat san", "hoa don" }
            .Any(term => AssistantText.HasPhrase(normalized, term));
        var specific = new[] { "ma don", "ma giao dich",
            "chua nhan", "chua ve", "bi tru tien", "don nay", "kiem tra giup", "tinh trang don" }
            .Any(term => AssistantText.HasPhrase(normalized, term));
        var hasRefund = AssistantText.HasPhrase(normalized, "hoan tien");
        var personal = new[] { "cua toi", "cua minh", "cua em" }.Any(term => AssistantText.HasPhrase(normalized, term));
        var personalPayment = PersonalPayment().IsMatch(normalized) && !AssistantText.HasPhrase(normalized, "nhan san");
        return transaction && (specific || personalPayment || hasRefund && personal);
    }

    private static FaqAnswer Support() => new("support",
        "Đội ngũ hỗ trợ SportHub có thể kiểm tra lượt đặt, giao dịch hoặc yêu cầu hoàn tiền cụ thể của bạn.", [], "support");

    private static FaqAnswer Insufficient() => new("insufficient",
        "Mình chưa tìm thấy hướng dẫn phù hợp. Bạn có thể nêu rõ thao tác cần làm hoặc chọn Liên hệ hỗ trợ.", [], "support");

    [GeneratedRegex(@"^(?:vay|the|con|roi|neu vay|cho minh hoi them|ma do|ma nay)\b|^(?:xem |lay )?o dau(?: vay| nhi| a)?$")]
    private static partial Regex FollowUp();
    [GeneratedRegex(@"\b(?:toi|minh|em) da (?:thanh toan|chuyen khoan)\b")]
    private static partial Regex PersonalPayment();
    public sealed record FaqDecision([property: System.Text.Json.Serialization.JsonRequired] string Status,
        [property: System.Text.Json.Serialization.JsonRequired] string[] ExcerptIds);
}
