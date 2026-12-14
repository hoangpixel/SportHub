using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Services.Assistant;
using Xunit;

namespace SportHub.API.Tests;

public sealed class GeminiAssistantTests
{
    [Fact]
    public async Task Gemini_sends_structured_output_to_the_fixed_host_and_reads_only_final_text()
    {
        using var http = new HttpClient(new Handler(async (request, token) =>
        {
            Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent",
                request.RequestUri!.AbsoluteUri);
            Assert.Equal("test-key", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var root = body.RootElement;
            Assert.Equal("instructions", root.GetProperty("systemInstruction").GetProperty("parts")[0].GetProperty("text").GetString());
            Assert.Equal("current question", root.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString());
            var config = root.GetProperty("generationConfig");
            Assert.Equal("application/json", config.GetProperty("responseMimeType").GetString());
            var schema = config.GetProperty("responseJsonSchema");
            Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
            var fields = schema.GetProperty("properties");
            Assert.False(fields.GetProperty("sport").TryGetProperty("maxLength", out _));
            Assert.Equal("null", fields.GetProperty("budgetUnit").GetProperty("anyOf")[1].GetProperty("type").GetString());
            return Reply("""
                {"sport":"cầu lông","area":null,"dateText":null,"startTime":null,"endTime":null,
                "budgetVnd":null,"budgetUnit":null,"seats":null,"clarify":null,"tone":null}
                """);
        }));
        var result = await Client(http).AskAsync<AssistantSearchIntent.Extracted>(
            "instructions", "current question", AssistantSearchIntent.Schema, default);
        Assert.Equal("cầu lông", result.Sport);
    }

    [Theory]
    [InlineData(400, "AI_AUTH_FAILED", """{"error":{"details":[{"reason":"API_KEY_INVALID"}]}}""")]
    [InlineData(401, "AI_AUTH_FAILED")]
    [InlineData(403, "AI_AUTH_FAILED")]
    [InlineData(403, "AI_FREE_TIER_UNAVAILABLE", """{"error":{"message":"The Gemini API free tier is not available for this project."}}""")]
    [InlineData(404, "AI_MODEL_MISSING")]
    [InlineData(429, "AI_PROVIDER_RATE_LIMIT")]
    [InlineData(500, "AI_UNAVAILABLE")]
    public async Task Gemini_maps_provider_errors_without_exposing_upstream_details(int status, string code, string? body = null)
    {
        using var http = new HttpClient(new Handler((_, _) => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(body ?? """{"error":{"message":"private upstream details"}}""")
        })));
        var error = await Assert.ThrowsAsync<AssistantException>(() =>
            Client(http).AskAsync<AssistantFaq.FaqDecision>("instructions", "question", "{}", default));
        Assert.Equal(code, error.Code);
        Assert.Equal(status == 429 ? 429 : 503, error.Status);
        Assert.DoesNotContain("private upstream details", error.Message);
    }

    [Theory]
    [InlineData("""{"status":"answered","excerptIds":[]}""", "MAX_TOKENS")]
    [InlineData("""{"status":"answered","excerptIds":["troi-mua"],"extra":true}""", "STOP")]
    [InlineData("""{"status":"answered","sourceIds":[]}""", "STOP")]
    [InlineData("invalid JSON", "STOP")]
    public async Task Gemini_rejects_incomplete_or_invalid_structured_output(string body, string finish)
    {
        using var http = new HttpClient(new Handler((_, _) => Task.FromResult(Reply(body, finish))));
        var error = await Assert.ThrowsAsync<AssistantException>(() =>
            Client(http).AskAsync<AssistantFaq.FaqDecision>("instructions", "question", "{}", default));
        Assert.Equal("AI_INVALID_RESPONSE", error.Code);
    }

    [Fact]
    public async Task Gemini_distinguishes_timeout_from_client_cancellation()
    {
        using var http = new HttpClient(new Handler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Reply("{}");
        }));
        var error = await Assert.ThrowsAsync<AssistantException>(() =>
            Client(http, 1).AskAsync<AssistantFaq.FaqDecision>("instructions", "question", "{}", default));
        Assert.Equal(504, error.Status);
        Assert.Equal("AI_TIMEOUT", error.Code);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Client(http).AskAsync<AssistantFaq.FaqDecision>("instructions", "question", "{}", cancelled.Token));
    }

    private static GeminiAssistantModel Client(HttpClient http, int seconds = 10) =>
        new(http, new()
        {
            Enabled = true,
            Provider = "Gemini",
            Gemini = new() { Model = "gemini-2.5-flash", ApiKey = "test-key" },
            TimeoutSeconds = seconds
        }, NullLogger<GeminiAssistantModel>.Instance);

    private static HttpResponseMessage Reply(string text, string finish = "STOP") =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(new
        {
            candidates = new[] { new { finishReason = finish, content = new
            {
                parts = new[] { new { thought = true, text = "Ignore this part" }, new { thought = false, text } }
            } } }
        }) };

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) => send(request, token);
    }
}
