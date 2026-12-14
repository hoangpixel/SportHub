using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs.Booking;
using SportHub.API.DTOs.OpenPlay;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using SportHub.API.Services.Assistant;
using Xunit;

namespace SportHub.API.Tests;

public sealed class AssistantTests
{
    private const string UppercaseVenueQuestion = "TÌM SÂN CẦU LÔNG Ở GÒ VẤP VÀO NGÀY MAI VỚI GIÁ NHỎ HƠN 200";
    private const string CompleteVenueQuestion = "Tìm sân cầu lông ở Gò Vấp ngày mai, dưới 200 nghìn một giờ";
    private const string RejectedRegistrationQuestion = "Tôi đăng ký giải nhưng hồ sơ báo không được duyệt, gửi lại được không?";
    private static readonly AssistantSearchIntent.Extracted WrongExtraction =
        new("Bóng đá", "Quận 1", "hôm nay", null, null, 200_000, "total", null, "budget");
    private static readonly FixedClock SearchClock = new(new(2026, 12, 13, 14, 0, 0, TimeSpan.Zero));
    [Fact]
    public async Task Ollama_sends_schema_and_uses_chat_content_instead_of_thinking()
    {
        using var handler = new StubHandler(async (request, token) =>
        {
            Assert.Equal("/api/chat", request.RequestUri!.AbsolutePath);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            Assert.False(body.RootElement.GetProperty("think").GetBoolean());
            Assert.False(body.RootElement.GetProperty("stream").GetBoolean());
            Assert.Equal("qwen3:4b", body.RootElement.GetProperty("model").GetString());
            Assert.Equal("object", body.RootElement.GetProperty("format").GetProperty("type").GetString());
            return ModelReply("""{"status":"answered","excerptIds":["mua-lien-he"]}""");
        });
        using var http = new HttpClient(handler);
        var result = await Client(http).AskAsync<AssistantFaq.FaqDecision>("instructions", "question", """{"type":"object"}""", default);
        Assert.Equal("answered", result.Status);
        Assert.Equal("mua-lien-he", Assert.Single(result.ExcerptIds));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"status":"answered","excerptIds":[]}""", "length")]
    [InlineData("""{"status":"answered","sources":[]}""")]
    [InlineData("""{"status":"answered","excerptIds":"mua-lien-he"}""")]
    [InlineData("""{"status":"answered","excerptIds":[],"extra":true}""")]
    public async Task Ollama_rejects_malformed_or_incomplete_responses(string json, string finish = "stop")
    {
        using var http = new HttpClient(new StubHandler((_, _) => Task.FromResult(ModelReply(json, finish))));
        var error = await Assert.ThrowsAsync<AssistantException>(() =>
            Client(http).AskAsync<AssistantFaq.FaqDecision>("instructions", "question", "{}", default));
        Assert.Equal("AI_INVALID_RESPONSE", error.Code);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "AI_MODEL_MISSING")]
    [InlineData(HttpStatusCode.InternalServerError, "AI_UNAVAILABLE")]
    public async Task Ollama_returns_structured_errors(HttpStatusCode status, string code)
    {
        using var http = new HttpClient(new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(status))));
        var error = await Assert.ThrowsAsync<AssistantException>(() =>
            Client(http).AskAsync<AssistantFaq.FaqDecision>("instructions", "question", "{}", default));
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task Ollama_timeout_and_client_cancellation_have_distinct_behavior()
    {
        using var http = new HttpClient(new StubHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return ModelReply("{}");
        }));
        var timeout = await Assert.ThrowsAsync<AssistantException>(() =>
            Client(http, 1).AskAsync<AssistantFaq.FaqDecision>("instructions", "question", "{}", default));
        Assert.Equal(504, timeout.Status);
        Assert.Equal("AI_TIMEOUT", timeout.Code);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Client(http).AskAsync<AssistantFaq.FaqDecision>("instructions", "question", "{}", cancelled.Token));
    }

    [Theory]
    [InlineData("Nếu trời mưa thì sao?", "troi-mua", "mua-lien-he", "liên hệ cơ sở")]
    [InlineData("Có lịch cố định hằng tuần không?", "lich-co-dinh", "lich-xem-truoc", "giá tham khảo")]
    [InlineData("Check-in nhận sân bằng gì?", "check-in", "checkin-trinh-ma", "mã QR")]
    [InlineData("Nhóm mình thiếu người thì chơi ở đâu?", "thieu-nguoi", "openplay-tim-nhom", "Open Play")]
    [InlineData("Có thể đổi lịch hoặc hoàn tiền không?", "troi-mua", "chi-tiet-huy-hoan", "chi tiết lượt đặt")]
    public async Task Faq_uses_approved_content_and_canonical_links(string question, string id, string excerpt, string answer)
    {
        var model = new FakeModel(new AssistantFaq.FaqDecision("answered", [excerpt]));
        using var conversations = new AssistantSearchContext();
        var result = await new AssistantFaq(model, conversations).AnswerAsync(question, default);
        Assert.Equal("answered", result.Status);
        Assert.Contains(answer, result.Answer);
        Assert.Equal("/#faq-" + id, Assert.Single(result.Sources).Path);
        Assert.Equal(id == "thieu-nguoi" ? "openPlay" : null, result.Action);
    }

    [Fact]
    public async Task Faq_answers_every_prepared_question_with_its_approved_article_without_ollama()
    {
        using var catalog = typeof(AssistantFaq).Assembly.GetManifestResourceStream("SportHub.Assistant.Knowledge.json")!;
        using var data = await JsonDocument.ParseAsync(catalog);
        using var conversations = new AssistantSearchContext();
        var model = new FakeModel(null);
        var faq = new AssistantFaq(model, conversations);

        foreach (var group in data.RootElement.EnumerateArray())
        {
            var path = group.GetProperty("path").GetString();
            foreach (var entry in group.GetProperty("entries").EnumerateArray())
            {
                var id = entry.GetProperty("id").GetString();
                var answer = entry.GetProperty("answer").GetString();
                var action = entry.TryGetProperty("action", out var actionValue) ? actionValue.GetString() : null;
                var questions = entry.GetProperty("phrases").EnumerateArray().Select(phrase => phrase.GetString()!)
                    .Prepend(entry.GetProperty("question").GetString()!);
                foreach (var question in questions)
                {
                    var result = await faq.AnswerAsync(question, default);
                    Assert.True(result.Status == "answered" && result.Answer == answer,
                        $"Unexpected answer for '{question}' in '{id}': {result.Answer}");
                    var source = Assert.Single(result.Sources);
                    Assert.Equal(id, source.Id);
                    Assert.Equal(path, source.Path);
                    Assert.Equal(action, result.Action);
                }
            }
        }

        Assert.Equal(0, model.Calls);
    }

    [Theory]
    [InlineData("tôi muốn tham gia giải đấu", "giai-tham-gia", "/tournaments", "Gửi đăng ký")]
    [InlineData("toi muon tham gia giai dau", "giai-tham-gia", "/tournaments", "Gửi đăng ký")]
    [InlineData("Đăng ký Open Play", "keo-tham-gia", "/open-play", "còn lại rồi xác nhận")]
    [InlineData("Xin vào kèo với bạn mình nhé", "keo-cung-ban", "/open-play", "người đi cùng")]
    [InlineData("Tham gia giải đấu nhưng chưa có đội", "giai-chua-co-doi", "/tournaments", "Đội của tôi")]
    [InlineData("Sửa đề cử", "giai-sua-de-cu", "/tournaments", "Lưu đề cử")]
    [InlineData("Cho em xin rút hồ sơ giải đấu với ạ", "giai-rut", "/tournaments", "Hủy đăng ký")]
    [InlineData("Quên mật khẩu", "tk-quen-mk", "/login", "đặt mật khẩu mới")]
    [InlineData("Đăng ký tài khoản", "tk-dang-ky", "/register", "xác nhận mật khẩu")]
    [InlineData("Thanh toán tiền sân", "tra-tien", "/my-bookings", "quét mã")]
    [InlineData("Bị trừ tiền nhưng đặt sân chưa thành công", "tra-chua-xac-nhan", "/my-bookings", "đối soát")]
    public async Task Faq_distinguishes_similar_workflows(string question, string id, string path, string answer)
    {
        using var conversations = new AssistantSearchContext();
        var result = await new AssistantFaq(new FakeModel(null), conversations).AnswerAsync(question, default);

        Assert.Equal("answered", result.Status);
        Assert.Contains(answer, result.Answer);
        var source = Assert.Single(result.Sources);
        Assert.Equal(id, source.Id);
        Assert.Equal(path, source.Path);
        Assert.Equal(id == "tra-chua-xac-nhan" ? "support" : null, result.Action);
    }

    [Theory]
    [InlineData("đặt sân như thế nào", "san-dat", "ngày và khung giờ")]
    [InlineData("DAT SAN NHU THE NAO?", "san-dat", "ngày và khung giờ")]
    [InlineData("Cho mình hỏi đặt sân như thế nào ạ?", "san-dat", "ngày và khung giờ")]
    [InlineData("Cách đặt sân", "san-dat", "ngày và khung giờ")]
    [InlineData("Đặt sân ở đâu", "san-dat", "ngày và khung giờ")]
    [InlineData("Thanh toán tiền đặt sân thế nào?", "tra-tien", "quét mã")]
    public async Task Faq_answers_booking_question_variants_without_ollama(string question, string id, string answer)
    {
        using var conversations = new AssistantSearchContext();
        var faq = new AssistantFaq(new FakeModel(null), conversations);

        var result = await faq.AnswerAsync(question, default);

        Assert.Equal("answered", result.Status);
        Assert.Contains(answer, result.Answer);
        Assert.Equal(id, Assert.Single(result.Sources).Id);
        Assert.Null(result.Action);
    }

    [Theory]
    [InlineData("hủy sân như thế nào", "don-huy", "Hủy đơn chờ", "support")]
    [InlineData("HUY SAN NHU THE NAO?", "don-huy", "Hủy đơn chờ", "support")]
    [InlineData("Cho em hỏi hủy sân như thế nào ạ?", "don-huy", "Hủy đơn chờ", "support")]
    [InlineData("Tôi đã đặt sân giờ muốn hủy", "don-huy", "Hủy đơn chờ", "support")]
    [InlineData("Chưa thanh toán thì hủy sân thế nào?", "don-huy-cho", "Hủy đơn chờ", null)]
    [InlineData("Mình đã thanh toán rồi muốn hủy sân", "don-huy-da-tra", "gửi qua Liên hệ hỗ trợ", "support")]
    [InlineData("Hủy sân có được hoàn tiền không?", "don-dieu-kien-hoan", "Lịch sử thanh toán / hoàn tiền", "support")]
    [InlineData("Tôi muốn đổi lịch đặt sân", "don-doi-lich", "đổi khung giờ", "support")]
    public async Task Faq_answers_cancellation_questions_when_ollama_is_unreachable(
        string question, string id, string answer, string? action)
    {
        using var conversations = new AssistantSearchContext();
        using var http = new HttpClient(new StubHandler((_, _) => throw new HttpRequestException("Connection refused")));
        var faq = new AssistantFaq(Client(http), conversations);

        var result = await faq.AnswerAsync(question, default);

        Assert.Equal("answered", result.Status);
        Assert.Contains(answer, result.Answer);
        var source = Assert.Single(result.Sources);
        Assert.Equal(id, source.Id);
        Assert.Equal("/my-bookings", source.Path);
        Assert.Equal(action, result.Action);
    }

    [Fact]
    public async Task Faq_defers_to_ollama_when_a_clause_changes_the_workflow()
    {
        using var conversations = new AssistantSearchContext();
        var model = new SequenceModel(new AssistantFaq.FaqDecision("answered", ["giai-tu-choi"]));
        var faq = new AssistantFaq(model, conversations);

        var result = await faq.AnswerAsync(RejectedRegistrationQuestion, default);

        Assert.Equal("giai-tu-choi", Assert.Single(result.Sources).Id);
        Assert.Contains("không có nút gửi lại", result.Answer);
        using var payload = JsonDocument.Parse(Assert.Single(model.Inputs));
        var candidates = payload.RootElement.GetProperty("sources").EnumerateArray()
            .Select(entry => entry.GetProperty("id").GetString());
        Assert.Contains("giai-tham-gia", candidates);
        Assert.Contains("giai-tu-choi", candidates);
    }

    [Fact]
    public async Task Faq_routes_specific_transactions_and_ignores_out_of_scope_questions()
    {
        var model = new FakeModel(null);
        using var conversations = new AssistantSearchContext();
        var faq = new AssistantFaq(model, conversations);
        var outside = await faq.AnswerAsync("Mặt trăng cách Trái Đất bao xa?", default);
        Assert.Equal("insufficient", outside.Status);
        Assert.Equal("support", outside.Action);
        Assert.Empty(outside.Sources);
        var support = await faq.AnswerAsync("Kiểm tra giúp mình hoàn tiền đơn đặt sân ABC12345", default);
        Assert.Equal("support", support.Action);
        Assert.Empty(support.Sources);
        var cancel = await faq.AnswerAsync("Hủy đơn đặt sân ABC12345", default);
        Assert.Equal("support", cancel.Status);
        Assert.Empty(cancel.Sources);
        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public async Task Faq_discards_excerpt_ids_that_were_not_retrieved()
    {
        using var conversations = new AssistantSearchContext();
        var faq = new AssistantFaq(new FakeModel(new AssistantFaq.FaqDecision("answered", ["checkin-trinh-ma"])), conversations);
        var result = await faq.AnswerAsync(RejectedRegistrationQuestion, default);
        Assert.Equal("insufficient", result.Status);
        Assert.Empty(result.Sources);
        Assert.Equal("support", result.Action);
    }

    [Theory]
    [InlineData("làm sao để hoàn tiền", "tra-yeu-cau-hoan", "gửi mã và lý do yêu cầu hoàn tiền")]
    [InlineData("LAM SAO DE HOAN TIEN?", "tra-yeu-cau-hoan", "gửi mã và lý do yêu cầu hoàn tiền")]
    [InlineData("Cho mình hỏi làm sao để hoàn tiền ạ?", "tra-yeu-cau-hoan", "gửi mã và lý do yêu cầu hoàn tiền")]
    [InlineData("Kiểm tra trạng thái hoàn tiền", "tra-hoan", "chọn lượt đặt")]
    [InlineData("Hủy sân được hoàn bao nhiêu?", "don-dieu-kien-hoan", "kiểm tra điều kiện hủy")]
    public async Task Faq_answers_refund_questions_from_the_catalog(string question, string id, string answer)
    {
        using var conversations = new AssistantSearchContext();
        var faq = new AssistantFaq(new FakeModel(null), conversations);

        var result = await faq.AnswerAsync(question, default);

        Assert.Equal("answered", result.Status);
        Assert.Contains(answer, result.Answer);
        var source = Assert.Single(result.Sources);
        Assert.Equal(id, source.Id);
        Assert.Equal("/my-bookings", source.Path);
        Assert.Equal("support", result.Action);
    }

    [Theory]
    [InlineData(503, "AI_UNAVAILABLE")]
    [InlineData(503, "AI_MODEL_MISSING")]
    [InlineData(504, "AI_TIMEOUT")]
    [InlineData(502, "AI_INVALID_RESPONSE")]
    [InlineData(503, "AI_AUTH_FAILED")]
    [InlineData(429, "AI_PROVIDER_RATE_LIMIT")]
    [InlineData(503, "AI_FREE_TIER_UNAVAILABLE")]
    public async Task Faq_endpoint_returns_support_when_model_cannot_resolve_an_ambiguous_question(int status, string code)
    {
        using var conversations = new AssistantSearchContext();
        using var http = new HttpClient(new StubHandler((_, _) => throw new AssistantException(status, code, "Ollama failure")));
        var faq = new AssistantFaq(Client(http), conversations);
        var api = new AssistantController(new() { Enabled = true }, faq, null!, NullLogger<AssistantController>.Instance);

        var response = Assert.IsType<OkObjectResult>(await api.Faq(new(RejectedRegistrationQuestion), default));
        var result = Assert.IsType<FaqAnswer>(response.Value);

        Assert.Equal("insufficient", result.Status);
        Assert.Equal("support", result.Action);
        Assert.Empty(result.Sources);
        Assert.DoesNotContain("Ollama", result.Answer);
    }

    [Theory]
    [InlineData("Nếu trời mưa thì sao?", "troi-mua", "liên hệ cơ sở")]
    [InlineData("Open Play", "thieu-nguoi", "nhóm đang cần người")]
    public async Task Faq_uses_approved_home_guidance_when_ollama_is_offline(string question, string id, string answer)
    {
        using var conversations = new AssistantSearchContext();
        using var http = new HttpClient(new StubHandler((_, _) => throw new HttpRequestException("Connection refused")));
        var faq = new AssistantFaq(Client(http), conversations);

        var result = await faq.AnswerAsync(question, default);

        Assert.Equal("answered", result.Status);
        Assert.Contains(answer, result.Answer);
        Assert.Equal("/#faq-" + id, Assert.Single(result.Sources).Path);
    }

    [Theory]
    [InlineData("Kiểm tra hồ sơ với email customer@example.test")]
    [InlineData("Giúp tôi đặt sân, liên hệ 0912 345 678")]
    [InlineData("Hoàn tiền lượt đặt bk-20261213123ab")]
    [InlineData("Kiểm tra mã giao dịch là 123456")]
    [InlineData("Tôi tên Nguyễn Văn A, muốn tìm sân cầu lông")]
    public async Task Assistant_keeps_detected_private_details_out_of_model_requests(string question)
    {
        var model = new FakeModel(null);
        using var conversations = new AssistantSearchContext();
        var faq = await new AssistantFaq(model, conversations).AnswerAsync(question, default);
        Assert.Equal("support", faq.Action);
        var search = new AssistantSearch(model, null!, null!, null!, SearchClock, conversations);
        var invalid = await Assert.ThrowsAsync<AssistantException>(() => search.SearchAsync(new("venue", question), default));
        Assert.Equal("AI_INVALID_INPUT", invalid.Code);
        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public async Task Faq_retries_the_model_on_the_next_question_after_a_connection_failure()
    {
        var attempts = 0;
        using var conversations = new AssistantSearchContext();
        using var http = new HttpClient(new StubHandler((_, _) =>
        {
            if (++attempts == 1) throw new HttpRequestException("Connection refused");
            return Task.FromResult(ModelReply("""{"status":"answered","excerptIds":["giai-tu-choi"]}"""));
        }));
        var faq = new AssistantFaq(Client(http), conversations);

        var unavailable = await faq.AnswerAsync(RejectedRegistrationQuestion, default);
        var recovered = await faq.AnswerAsync(RejectedRegistrationQuestion, default);

        Assert.Equal("insufficient", unavailable.Status);
        Assert.Equal("answered", recovered.Status);
        Assert.Equal("giai-tu-choi", Assert.Single(recovered.Sources).Id);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task Faq_follow_up_selects_a_relevant_approved_excerpt_and_unrelated_question_clears_context()
    {
        using var conversations = new AssistantSearchContext();
        var model = new SequenceModel(
            new AssistantFaq.FaqDecision("answered", ["checkin-trinh-ma"]),
            new AssistantFaq.FaqDecision("answered", ["checkin-lay-ma"]));
        var faq = new AssistantFaq(model, conversations);
        var first = await faq.AnswerAsync("Tới nơi trình gì để nhận sân?", default);
        Assert.Contains("nhân viên quầy", first.Answer);
        var next = await faq.AnswerAsync("Vậy mã đó lấy ở đâu?", default, first.ConversationId);
        Assert.Contains("Lịch đặt của tôi", next.Answer);
        Assert.DoesNotContain("nhân viên quầy", next.Answer);
        Assert.Equal("/#faq-check-in", Assert.Single(next.Sources).Path);
        using var payload = JsonDocument.Parse(model.Inputs[1]);
        Assert.Equal("check-in", payload.RootElement.GetProperty("previousTopicIds")[0].GetString());
        Assert.Contains("Vậy mã đó lấy ở đâu?", model.Inputs[1]);

        var outside = await faq.AnswerAsync("Mặt trăng cách Trái Đất bao xa?", default, next.ConversationId);
        Assert.Equal("support", outside.Action);
        Assert.Null(outside.ConversationId);
        Assert.Null(conversations.Find("venue", next.ConversationId));
        Assert.Equal(2, model.Inputs.Count);
    }

    [Fact]
    public async Task Faq_recovers_when_the_model_misses_a_conditional_weather_answer()
    {
        using var conversations = new AssistantSearchContext();
        var model = new SequenceModel(new AssistantFaq.FaqDecision("answered", ["mua-lien-he"]),
            new AssistantFaq.FaqDecision("insufficient", []));
        var faq = new AssistantFaq(model, conversations);
        var rain = await faq.AnswerAsync("Sân ngoài trời sắp có mưa lớn, tới nơi rồi xử lý thế nào?", default);
        Assert.Contains("Nếu mưa to", rain.Answer);
        Assert.Equal("troi-mua", Assert.Single(rain.Sources).Id);
        var refund = await faq.AnswerAsync("Vậy xem mức hoàn ở đâu?", default, rain.ConversationId);
        Assert.Contains("chi tiết lượt đặt", refund.Answer);
        Assert.DoesNotContain("Nếu mưa to", refund.Answer);
    }

    [Theory]
    [InlineData("hôm nay", "2026-12-14")]
    [InlineData("tối mai", "2026-12-15")]
    [InlineData("thứ Sáu này", "2026-12-18")]
    [InlineData("20/12", "2026-12-20")]
    public void Relative_dates_use_Vietnam_at_UTC_midnight_boundary(string question, string expected)
    {
        var today = DateOnly.FromDateTime(VenueClock.ToVenueLocal(new DateTime(2026, 12, 13, 17, 1, 0, DateTimeKind.Utc)));
        Assert.Equal(expected, AssistantSearchIntent.ResolveDate(question, today)?.ToString("yyyy-MM-dd"));
    }

    [Theory]
    [InlineData("Tìm kèo tối mai còn hai chỗ", "18:00", "23:59")]
    [InlineData("Tìm sân tối mai từ 18:30 đến 22:00", "18:30", "22:00")]
    [InlineData("Tìm sân mai từ 18 đến 22 giờ", "18:00", "22:00")]
    [InlineData("Tìm kèo mai còn hai chỗ", null, null)]
    [InlineData("Tìm sân ngày mai tối đa 200k/giờ", null, null)]
    public void Written_time_takes_priority_over_model_guess(string question, string? start, string? end)
    {
        var model = new AssistantSearchIntent.Extracted(null, null, "mai", "06:00", "12:00", null, null, null, null);
        var (filters, _) = AssistantSearchIntent.Resolve(model, question, new DateOnly(2026, 12, 13));
        Assert.Equal(start, filters.StartTime);
        Assert.Equal(end, filters.EndTime);
        Assert.Equal("2026-12-14", filters.Date);
    }

    [Theory]
    [InlineData("Ngân sách tối đa 200k tối mai", null, "18:00")]
    [InlineData("Tối mai tối đa 200k/giờ", "hour", "18:00")]
    [InlineData("Tối mai tối đa 200k mỗi người", "person", "18:00")]
    [InlineData("Tối mai tối đa 200k mỗi khung", "slot", "18:00")]
    [InlineData("Tối mai tối đa 200k cả buổi", "total", "18:00")]
    [InlineData("Tối mai dưới 200 nghìn một giờ", "hour", "18:00")]
    [InlineData("toi mai duoi hai tram nghin mot gio", "hour", "18:00")]
    public void Budget_unit_requires_explicit_wording(string question, string? unit, string? start)
    {
        var model = new AssistantSearchIntent.Extracted(null, null, "tối mai", "06:00", "12:00", 200_000, "total", null, null);
        var (filters, _) = AssistantSearchIntent.Resolve(model, question, new DateOnly(2026, 12, 13));
        Assert.Equal(unit, filters.BudgetUnit);
        Assert.Equal(start, filters.StartTime);
        Assert.Equal(200_000, filters.BudgetVnd);
    }

    [Theory]
    [InlineData(-1, null, null)]
    [InlineData(100000001, null, null)]
    [InlineData(null, 51, null)]
    [InlineData(null, 0, null)]
    [InlineData(null, null, "25:15")]
    public void Invalid_ranges_are_rejected(int? vnd, int? seats, string? time)
    {
        var filters = new AssistantSearchFilters(BudgetVnd: vnd, Seats: seats, StartTime: time);
        Assert.Equal(400, Assert.Throws<AssistantException>(() => AssistantSearchIntent.CheckShape(filters, false)).Status);
        Assert.Equal(502, Assert.Throws<AssistantException>(() => AssistantSearchIntent.CheckShape(filters, true)).Status);
    }

    [Fact]
    public void Location_search_ignores_a_model_budget_unit_when_the_user_did_not_mention_a_budget()
    {
        var extracted = new AssistantSearchIntent.Extracted("null", "quận 5", "null", "00:00", "23:59", null, "total", null, "area", "direct");

        var (filters, clarification) = AssistantSearchIntent.Resolve(extracted, "tìm sân ở quận 5", new DateOnly(2026, 12, 14));

        Assert.Equal("quan 5", AssistantText.Normalize(filters.Area!));
        Assert.Null(filters.Sport);
        Assert.Null(filters.Date);
        Assert.Null(filters.StartTime);
        Assert.Null(filters.EndTime);
        Assert.Null(filters.BudgetUnit);
        Assert.Null(clarification);
    }

    [Fact]
    public async Task Named_area_without_venues_is_empty_and_unspecified_area_prompts()
    {
        using var db = await CreateSearchData();
        using var conversations = new AssistantSearchContext();
        var search = new AssistantSearch(new FakeModel(WrongExtraction), db, null!, null!, SearchClock, conversations);
        var noVenue = await search.SearchAsync(new("venue", "Tìm sân cầu lông ở Bình Tân ngày mai"), default);
        Assert.Equal("empty", noVenue.Status);
        var noArea = await search.SearchAsync(new("venue", "Tìm sân cầu lông gần đây ngày mai"), default);
        Assert.Equal("clarify", noArea.Status);
        Assert.NotNull(noArea.ClarificationId);
    }

    [Fact]
    public async Task Complete_query_with_no_active_sport_returns_empty_without_substitution()
    {
        using var db = await CreateSearchData();
        (await db.Sports.SingleAsync(item => item.Id == 1)).Status = "INACTIVE";
        await db.SaveChangesAsync();
        using var conversations = new AssistantSearchContext();
        var search = new AssistantSearch(new FakeModel(WrongExtraction), db, null!, null!, SearchClock, conversations);
        var result = await search.SearchAsync(new("venue", CompleteVenueQuestion), default);
        Assert.Equal("empty", result.Status);
        Assert.Empty(result.Venues);
    }

    [Fact]
    public async Task Location_follow_up_keeps_the_original_ward()
    {
        using var db = await CreateSearchData();
        using var conversations = new AssistantSearchContext();
        var venue = await db.Venues.SingleAsync(item => item.Id == 7);
        venue.City = "Hồ Chí Minh";
        venue.Ward = "Phường 1";
        db.Venues.AddRange(new Venue { Id = 19, Name = "Phường 1 ở Huế", Address = "Phường 1", City = "Huế", Ward = "Phường 1" },
            new Venue { Id = 20, Name = "Phường 2 ở Hồ Chí Minh", Address = "Phường 2", City = "Hồ Chí Minh", Ward = "Phường 2" });
        db.Courts.Add(new Court { Id = 21, Name = "Sân phường 2", VenueId = 20, SportId = 1 });
        await db.SaveChangesAsync();
        var search = new AssistantSearch(new FakeModel(WrongExtraction), db, new AvailabilityFixture(), null!, SearchClock, conversations);

        var first = await search.SearchAsync(new("venue", "Tìm sân cầu lông ở Phường 1 thứ Sáu này"), default);
        Assert.Equal("clarify", first.Status);
        var second = await search.SearchAsync(new("venue", "Hồ Chí Minh", first.ClarificationId), default);
        var court = Assert.Single(second.Venues);
        Assert.Equal(8, court.CourtId);
        Assert.Equal("2026-12-18", court.Date);
    }

    [Fact]
    public async Task Uppercase_question_keeps_sport_area_and_Vietnam_date_in_budget_follow_up()
    {
        using var db = await CreateSearchData();
        using var conversations = new AssistantSearchContext();
        var model = new FakeModel(WrongExtraction);
        var booking = new AvailabilityFixture();
        var search = new AssistantSearch(model, db, booking, null!, SearchClock, conversations);
        var first = await search.SearchAsync(new("venue", UppercaseVenueQuestion), default);
        Assert.Equal("clarify", first.Status);
        Assert.Equal("Bạn muốn dưới 200.000 ₫ mỗi giờ hay cho cả buổi?", first.Message);
        Assert.Empty(booking.Requests);
        Assert.DoesNotContain("filters", JsonSerializer.Serialize(first), StringComparison.OrdinalIgnoreCase);

        var resolved = await search.SearchAsync(new("venue", "200 nghìn một giờ", first.ClarificationId), default);
        Assert.Equal("results", resolved.Status);
        Assert.Null(resolved.ClarificationId);
        Assert.Equal(8, Assert.Single(resolved.Venues).CourtId);
        Assert.Equal((8, new DateTime(2026, 12, 14)), Assert.Single(booking.Requests));
        Assert.Equal(1, model.Calls);

        var total = await search.SearchAsync(new("venue", "cho cả buổi", first.ClarificationId), default);
        Assert.Equal(120_000m, Assert.Single(total.Venues).PriceVnd);

        var differentQuery = await search.SearchAsync(new("venue",
            "Tìm sân bóng đá ở Quận 1 ngày mai, tối đa 200 nghìn một giờ", first.ClarificationId), default);
        Assert.Equal(18, Assert.Single(differentQuery.Venues).CourtId);
        Assert.Equal(2, model.Calls);
    }

    [Fact]
    public async Task Complete_venue_query_searches_once_and_enforces_exclusive_budget_on_refresh()
    {
        using var db = await CreateSearchData();
        using var conversations = new AssistantSearchContext();
        var booking = new AvailabilityFixture();
        var model = new FakeModel(WrongExtraction);
        var search = new AssistantSearch(model, db, booking, null!, SearchClock, conversations);
        var request = new AssistantSearchRequest("venue", CompleteVenueQuestion);
        var first = await search.SearchAsync(request, default);
        Assert.Equal("results", first.Status);
        var court = Assert.Single(first.Venues);
        Assert.Equal(8, court.CourtId);
        Assert.Equal(120_000m, court.PriceVnd);
        Assert.Equal(1, model.Calls);

        booking.Price = 200_000;
        var refreshed = await search.SearchAsync(request, default);
        Assert.Equal("empty", refreshed.Status);
        Assert.Empty(refreshed.Venues);
    }

    [Fact]
    public async Task Venue_conversation_updates_only_area_and_a_full_query_starts_over()
    {
        using var db = await CreateSearchData();
        using var conversations = new AssistantSearchContext();
        db.Venues.Add(new Venue { Id = 27, Name = "Sân Phú Nhuận", Address = "Phú Nhuận", District = "Phú Nhuận" });
        db.Courts.Add(new Court { Id = 28, Name = "Sân C", VenueId = 27, SportId = 1 });
        await db.SaveChangesAsync();
        var booking = new AvailabilityFixture();
        var search = new AssistantSearch(new FakeModel(WrongExtraction), db, booking, null!, SearchClock, conversations);

        var first = await search.SearchAsync(new("venue", "Tìm sân cầu lôgn ở gv tối mai, dưới hai trăm nghìn một giờ"), default);
        Assert.Equal(8, Assert.Single(first.Venues).CourtId);
        Assert.Contains("1 sân có khung giờ", first.Message);
        var second = await search.SearchAsync(new("venue", "đổi sang Phú Nhận, còn lại giữ nguyên", first.ConversationId), default);
        Assert.Equal(28, Assert.Single(second.Venues).CourtId);
        var state = Assert.IsType<AssistantSearchContext.SearchTurn>(conversations.Find("venue", second.ConversationId)).Filters;
        Assert.Equal("cau long", state.Sport);
        Assert.Equal("phu nhuan", state.Area);
        Assert.Equal("2026-12-14", state.Date);
        Assert.Equal("18:00", state.StartTime);
        Assert.Equal(200_000, state.BudgetVnd);
        Assert.Equal("hour", state.BudgetUnit);
        Assert.True(state.BudgetExclusive);
        Assert.Null(conversations.Find("openPlay", second.ConversationId));

        var independent = await search.SearchAsync(new("venue",
            "thôi, tìm sân bóng đá ở Quận 7 sáng Chủ nhật", second.ConversationId), default);
        var independentState = Assert.IsType<AssistantSearchContext.SearchTurn>(
            conversations.Find("venue", independent.ConversationId)).Filters;
        Assert.Equal("bong da", independentState.Sport);
        Assert.Equal("quan 7", independentState.Area);
        Assert.Equal("06:00", independentState.StartTime);
        Assert.Equal("12:00", independentState.EndTime);
        Assert.Null(independentState.BudgetVnd);
    }

    [Fact]
    public async Task OpenPlay_matches_requested_sport_area_evening_and_two_remaining_seats()
    {
        using var db = await CreateSearchData();
        using var conversations = new AssistantSearchContext();
        var day = new DateTime(2026, 12, 14);
        db.Users.Add(new User { Id = 1, Username = "fixture-host" });
        db.TimeSlots.Add(new TimeSlot { Id = 10, StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(10) });
        var friday = day.AddDays(4);
        db.Bookings.AddRange(Game(1, 8, 9, 3, day), Game(2, 8, 9, 2, day), Game(3, 18, 9, 5, day), Game(4, 8, 10, 5, day),
            Game(5, 8, 9, 3, friday), Game(6, 8, 9, 2, friday), Game(7, 8, 10, 4, friday));
        await db.SaveChangesAsync();
        var service = new OpenPlayService(db, SearchClock);
        var model = new FakeModel(WrongExtraction);
        var search = new AssistantSearch(model, db, null!, service, SearchClock, conversations);
        var result = await search.SearchAsync(new("openPlay", "toi mai tim keo cau long o Go Vap con cho cho 2 nguoi"), default);
        var card = Assert.Single(result.OpenPlay);
        Assert.Equal(1, card.Id);
        var details = await service.GetAsync(card.Id, null, default);
        Assert.Equal("Badminton", details.Sport.Name);
        Assert.Equal("Gò Vấp", details.Venue.District);
        Assert.Equal(day.AddHours(18), card.StartsAt);
        Assert.Equal(2, card.AvailableSlots);
        Assert.Equal(details.AvailableSlots, card.AvailableSlots);

        var updated = await search.SearchAsync(new("openPlay", "đổi sang tối thứ Sáu", result.ConversationId), default);
        var fridayCard = Assert.Single(updated.OpenPlay);
        Assert.Equal(5, fridayCard.Id);
        Assert.Equal(friday.AddHours(18), fridayCard.StartsAt);
        Assert.Equal(2, fridayCard.AvailableSlots);
        Assert.Equal(1, model.Calls);

        Booking Game(int id, int court, int slot, int capacity, DateTime date) => new()
        {
            Id = id, UserId = 1, BookingCode = "QA-" + id, BookingDate = date, BookingType = "OPEN_PLAY",
            Status = BookingStatus.Confirmed, OpenPlayTitle = "Fixture " + id, MinPlayers = 2, MaxPlayers = capacity,
            JoinDeadline = date.AddHours(8), BookingDetails = [new() { CourtId = court, TimeSlotId = slot, Date = date }],
            Participants = [new() { UserId = 1, Status = "JOINED" }]
        };
    }

    private static async Task<AppDbContext> CreateSearchData()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Venues.AddRange(new Venue { Id = 7, Name = "Gò Vấp", Address = "Gò Vấp", District = "Gò Vấp" },
            new Venue { Id = 17, Name = "Quận 1", Address = "Quận 1", District = "Quận 1" });
        db.Sports.AddRange(new Sport { Id = 1, Name = "Badminton" }, new Sport { Id = 2, Name = "Football" });
        db.Courts.AddRange(new Court { Id = 8, Name = "Sân A", VenueId = 7, SportId = 1 },
            new Court { Id = 18, Name = "Sân B", VenueId = 17, SportId = 2 });
        db.TimeSlots.Add(new TimeSlot { Id = 9, StartTime = TimeSpan.FromHours(18), EndTime = TimeSpan.FromHours(19) });
        await db.SaveChangesAsync();
        return db;
    }

    [Fact]
    public void Area_matching_uses_active_records_and_normalized_aliases()
    {
        AssistantSearch.LocationOption[] known = [new("TP. Hồ Chí Minh", "Quận 3", "Phường 1"),
            new("Hà Nội", "Ba Đình", "Phường 1")];
        Assert.Equal(known[0], Assert.Single(AssistantSearch.MatchArea("Q.3, TP.HCM", known)));
        Assert.Equal(2, AssistantSearch.MatchArea("Phường 1", known).Length);
        Assert.Empty(AssistantSearch.MatchArea("Quận 5", known));
    }

    [Fact]
    public void Venue_budget_uses_actual_slot_duration_and_requires_contiguous_slots_for_total()
    {
        AssistantSearch.PricedSlot[] available = [new(TimeSpan.FromHours(18), TimeSpan.FromHours(18.5), 70_000),
            new(TimeSpan.FromHours(19), TimeSpan.FromHours(20), 120_000)];
        Assert.Equal(120_000m, AssistantSearch.FindSlot(available, new(18, 0), new(20, 0), 130_000, "hour")?.Price);
        Assert.Null(AssistantSearch.FindSlot(available, new(18, 0), new(20, 0), 500_000, "total"));
        Assert.Null(AssistantSearch.FindSlot([], new(18, 0), new(20, 0), 500_000, "hour"));
        Assert.Equal(220_000m, AssistantSearch.FindSlot(
            [.. available, new(TimeSpan.FromHours(18.5), TimeSpan.FromHours(19), 30_000)],
            new(18, 0), new(20, 0), 220_000, "total")?.Price);
    }

    [Theory]
    [InlineData(2, "OPEN", true)]
    [InlineData(1, "OPEN", false)]
    [InlineData(0, "FULL", false)]
    [InlineData(5, "CLOSED", false)]
    public void OpenPlay_uses_effective_state_and_actual_remaining_seats(int seats, string status, bool matches)
    {
        var item = new OpenPlaySessionDto { AvailableSlots = seats, EffectiveStatus = status };
        Assert.Equal(matches, AssistantSearch.MatchesOpenPlay(item, new(Seats: 2), null, null));
    }

    private static OllamaAssistantModel Client(HttpClient http, int seconds = 10) =>
        new(http, new AssistantOptions { Enabled = true, TimeoutSeconds = seconds }, NullLogger<OllamaAssistantModel>.Instance);

    private static HttpResponseMessage ModelReply(string content, string reason = "stop") =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(new
        {
            done = true, done_reason = reason, message = new { content, thinking = "{wrong field}" }
        }) };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class FakeModel(object? response) : IAssistantModel
    {
        public int Calls { get; private set; }

        public Task<T> AskAsync<T>(string instructions, string input, string schema, CancellationToken token)
        {
            Calls++;
            return Task.FromResult((T)(response ?? throw new InvalidOperationException("Unexpected model request.")));
        }
    }

    private sealed class SequenceModel(params object[] replies) : IAssistantModel
    {
        public List<string> Inputs { get; } = [];

        public Task<T> AskAsync<T>(string instructions, string input, string schema, CancellationToken token)
        {
            var reply = replies[Inputs.Count];
            Inputs.Add(input);
            return Task.FromResult((T)reply);
        }
    }

    private sealed class AvailabilityFixture : IBookingService
    {
        public decimal Price { get; set; } = 120_000;
        public List<(int CourtId, DateTime Date)> Requests { get; } = [];

        public Task<AvailabilityResponse> GetAvailabilityAsync(int courtId, DateTime date)
        {
            Requests.Add((courtId, date));
            return Task.FromResult(new AvailabilityResponse
            {
                CourtId = courtId,
                Date = date,
                Slots = [new() { TimeSlotId = 9, Price = Price, IsAvailable = true }]
            });
        }

        public Task<BookingResponse> CreateBookingAsync(int userId, CreateBookingRequest request) =>
            throw new InvalidOperationException("Assistant searches must only read booking availability.");
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
