using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SportHub.API.Services.Assistant;

public sealed class GeminiAssistantOptions
{
    public string? ApiKey { get; set; }
    public string Model { get; set; } = "gemini-3.5-flash-lite";
}

public sealed partial class GeminiAssistantModel(
    HttpClient http,
    AssistantOptions options,
    ILogger<GeminiAssistantModel> logger) : IAssistantModel
{
    private const string ApiRoot = "https://generativelanguage.googleapis.com/v1beta/models/";

    public async Task<T> AskAsync<T>(string instructions, string input, string schema, CancellationToken token)
    {
        if (!options.Enabled)
        {
            throw new AssistantException(503, "AI_DISABLED", "Trợ lý AI đang tắt trong phiên này.");
        }

        var model = options.Gemini.Model?.Trim();
        var apiKey = options.Gemini.ApiKey?.Trim();
        if (!string.Equals(options.Provider, "Gemini", StringComparison.OrdinalIgnoreCase)
            || model is null || !ModelId().IsMatch(model))
        {
            throw new AssistantException(503, "AI_MODEL_MISSING", "Cấu hình model Gemini chưa hợp lệ.");
        }
        if (string.IsNullOrWhiteSpace(apiKey) || apiKey.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            throw AuthenticationFailure();
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 1, 300)));
        var started = Stopwatch.GetTimestamp();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, ApiRoot + model + ":generateContent")
            {
                Content = JsonContent.Create(new
                {
                    systemInstruction = new { parts = new[] { new { text = instructions } } },
                    contents = new[] { new { role = "user", parts = new[] { new { text = input } } } },
                    generationConfig = new
                    {
                        responseMimeType = "application/json",
                        responseJsonSchema = SupportedSchema(JsonNode.Parse(schema)!.AsObject()),
                        maxOutputTokens = 2048
                    }
                })
            };
            request.Headers.Add("x-goog-api-key", apiKey);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw await ReadFailureAsync(response, timeout.Token);
            }

            await response.Content.LoadIntoBufferAsync(AssistantModelJson.MaximumResponseBytes, timeout.Token);
            var body = await response.Content.ReadFromJsonAsync<GeminiResponse>(cancellationToken: timeout.Token);
            var candidate = body?.Candidates?.FirstOrDefault();
            if (candidate?.FinishReason != "STOP" || candidate.Content?.Parts is not { Length: > 0 } parts)
            {
                throw AssistantException.InvalidModel();
            }

            var answer = AssistantModelJson.Read<T>(string.Concat(parts.Where(part => part is { Thought: false }).Select(part => part!.Text)));
            var effectiveModel = body?.ModelVersion is { } version && ModelId().IsMatch(version) ? version : model;
            logger.LogInformation("Gemini assistant model {Model} completed in {ElapsedMs} ms",
                effectiveModel, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return answer;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw LogFailure(new(504, "AI_TIMEOUT", "Gemini phản hồi quá lâu. Bạn có thể thử lại hoặc dùng bộ lọc thường."));
        }
        catch (Exception error) when (error is IOException
            || error is HttpRequestException { HttpRequestError: not HttpRequestError.ConfigurationLimitExceeded })
        {
            throw LogFailure(new(503, "AI_UNAVAILABLE", "SportHub chưa kết nối được với Gemini. Vui lòng thử lại sau."));
        }
        catch (Exception error) when (error is JsonException or HttpRequestException)
        {
            throw LogFailure(AssistantException.InvalidModel());
        }
        catch (AssistantException failure)
        {
            LogFailure(failure);
            throw;
        }

        AssistantException LogFailure(AssistantException failure)
        {
            logger.LogWarning("Gemini assistant model {FailureCode} after {ElapsedMs} ms",
                failure.Code, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return failure;
        }
    }

    private static async Task<AssistantException> ReadFailureAsync(HttpResponseMessage response, CancellationToken token)
    {
        switch (response.StatusCode)
        {
            case HttpStatusCode.TooManyRequests:
                return new(429, "AI_PROVIDER_RATE_LIMIT", "Gemini đang giới hạn lượt sử dụng. Vui lòng thử lại sau.");
            case HttpStatusCode.Unauthorized:
                return AuthenticationFailure();
            case HttpStatusCode.NotFound:
                return new(503, "AI_MODEL_MISSING", "Model Gemini đã cấu hình hiện không khả dụng.");
            case HttpStatusCode.BadRequest:
            case HttpStatusCode.Forbidden:
                try
                {
                    await response.Content.LoadIntoBufferAsync(AssistantModelJson.MaximumResponseBytes, token);
                    var body = await response.Content.ReadFromJsonAsync<GeminiErrorResponse>(cancellationToken: token);
                    var error = body?.Error;
                    if (error?.Message?.Contains("free tier is not available for this project", StringComparison.OrdinalIgnoreCase) == true
                        || error?.Details?.Any(detail => detail?.Reason == "BILLING_DISABLED") == true)
                    {
                        return new(503, "AI_FREE_TIER_UNAVAILABLE", "Project Gemini hiện chưa có quyền dùng Free Tier.");
                    }
                    if (error?.Details?.Any(detail => detail?.Reason?.StartsWith("API_KEY_", StringComparison.Ordinal) == true) == true)
                    {
                        return AuthenticationFailure();
                    }
                }
                catch (JsonException)
                {
                    // The upstream body is never included in a user response or log.
                }
                return response.StatusCode == HttpStatusCode.Forbidden ? AuthenticationFailure() : AssistantException.InvalidModel();
            default:
                return new(503, "AI_UNAVAILABLE", "Gemini tạm thời chưa sẵn sàng. Vui lòng thử lại sau.");
        }
    }

    private static AssistantException AuthenticationFailure() =>
        new(503, "AI_AUTH_FAILED", "Gemini chưa được cấp quyền cho SportHub. Vui lòng thử lại sau.");

    private static JsonObject SupportedSchema(JsonObject schema)
    {
        // These constraints are checked by SportHub after model selection or extraction.
        schema.Remove("maxLength");
        schema.Remove("pattern");
        schema.Remove("uniqueItems");
        if (schema["enum"] is JsonArray values && values.Any(value => value is null))
        {
            schema.Remove("enum");
            schema["anyOf"] = new JsonArray(
                new JsonObject { ["type"] = "string", ["enum"] = new JsonArray(values.OfType<JsonValue>().Select(value => value.DeepClone()).ToArray()) },
                new JsonObject { ["type"] = "null" });
        }
        if (schema["properties"] is JsonObject properties)
        {
            foreach (var (_, child) in properties)
            {
                SupportedSchema(child!.AsObject());
            }
        }
        if (schema["items"] is JsonObject items) SupportedSchema(items);
        return schema;
    }

    [GeneratedRegex(@"\Agemini-[A-Za-z0-9][A-Za-z0-9.-]{0,99}\z")]
    private static partial Regex ModelId();

    private sealed record GeminiResponse(Candidate?[]? Candidates, string? ModelVersion);
    private sealed record Candidate(string? FinishReason, CandidateContent? Content);
    private sealed record CandidateContent(Part?[]? Parts);
    private sealed record Part(string? Text, bool Thought = false);
    private sealed record GeminiErrorResponse(GeminiError? Error);
    private sealed record GeminiError(string? Message, GeminiErrorDetail?[]? Details);
    private sealed record GeminiErrorDetail(string? Reason);
}
