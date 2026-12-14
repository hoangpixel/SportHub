using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace SportHub.API.Services.Assistant;

public sealed class AssistantOptions
{
    public bool Enabled { get; set; }
    public string Provider { get; set; } = "Ollama";
    public string BaseUrl { get; set; } = "http://127.0.0.1:11434";
    public string Model { get; set; } = "qwen3:4b";
    public GeminiAssistantOptions Gemini { get; set; } = new();
    public int TimeoutSeconds { get; set; } = 60;
    public int RequestsPerMinute { get; set; } = 12;
}

public static class AssistantRegistration
{
    public const string RatePolicy = "sporthub-assistant";

    public static IServiceCollection AddSportHubAssistant(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection("Ai").Get<AssistantOptions>() ?? new();
        services.AddSingleton(options);
        var modelClient = string.Equals(options.Provider, "Ollama", StringComparison.OrdinalIgnoreCase)
            ? services.AddHttpClient<IAssistantModel, OllamaAssistantModel>(client => client.Timeout = Timeout.InfiniteTimeSpan)
            : services.AddHttpClient<IAssistantModel, GeminiAssistantModel>(client => client.Timeout = Timeout.InfiniteTimeSpan);
        modelClient
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false
            })
            .RemoveAllLoggers();
        services.AddScoped<AssistantFaq>();
        services.AddSingleton<AssistantSearchContext>();
        services.AddScoped<AssistantSearch>();
        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = async (context, token) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var after))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Ceiling(after.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                await context.HttpContext.Response.WriteAsJsonAsync(
                    new AssistantError("AI_RATE_LIMIT", "Bạn đã gửi nhiều yêu cầu. Vui lòng thử lại sau ít phút."), token);
            };
            limiter.AddPolicy(RatePolicy, context => RateLimitPartition.GetSlidingWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "local",
                _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = Math.Clamp(options.RequestsPerMinute, 1, 60),
                    SegmentsPerWindow = 2,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        });
        return services;
    }
}

public sealed record AssistantError(string Code, string Message);

public sealed class AssistantException(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;

    public static AssistantException InvalidModel() =>
        new(502, "AI_INVALID_RESPONSE", "Trợ lý chưa hiểu yêu cầu. Bạn có thể diễn đạt lại hoặc dùng bộ lọc thường.");

    public static AssistantException InvalidInput(string message) => new(400, "AI_INVALID_INPUT", message);
}

public interface IAssistantModel
{
    Task<T> AskAsync<T>(string instructions, string input, string schema, CancellationToken token);
}

internal static class AssistantModelJson
{
    public const int MaximumResponseBytes = 64 * 1024;
    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false,
        NumberHandling = JsonNumberHandling.Strict
    };

    public static T Read<T>(string content) =>
        JsonSerializer.Deserialize<T>(content, Strict) ?? throw AssistantException.InvalidModel();
}

public sealed class OllamaAssistantModel(
    HttpClient http,
    AssistantOptions options,
    ILogger<OllamaAssistantModel> logger) : IAssistantModel
{
    public async Task<T> AskAsync<T>(string instructions, string input, string schema, CancellationToken token)
    {
        if (!options.Enabled)
        {
            throw new AssistantException(503, "AI_DISABLED", "Trợ lý AI đang tắt trong phiên này.");
        }
        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var address) || !address.IsLoopback
            || address.Scheme is not ("http" or "https") || address.UserInfo.Length != 0
            || address.Query.Length != 0 || address.Fragment.Length != 0 || address.AbsolutePath != "/"
            || string.IsNullOrWhiteSpace(options.Model) || options.Model.Length > 120)
        {
            throw new AssistantException(503, "AI_UNAVAILABLE", "Cấu hình Ollama local chưa sẵn sàng.");
        }

        using var format = JsonDocument.Parse(schema);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 1, 300)));
        var started = Stopwatch.GetTimestamp();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(address, "/api/chat"))
            {
                Content = JsonContent.Create(new
                {
                    model = options.Model,
                    stream = false,
                    think = false,
                    format = format.RootElement,
                    options = new { temperature = 0, num_predict = 400 },
                    messages = new[] { new { role = "system", content = instructions }, new { role = "user", content = input } }
                })
            };
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw response.StatusCode == HttpStatusCode.NotFound
                    ? new AssistantException(503, "AI_MODEL_MISSING", "Ollama chưa có model được cấu hình. Vui lòng tải model rồi thử lại.")
                    : new AssistantException(503, "AI_UNAVAILABLE", "Ollama chưa sẵn sàng. Vui lòng thử lại sau.");
            }

            await response.Content.LoadIntoBufferAsync(AssistantModelJson.MaximumResponseBytes, timeout.Token);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
            if (body.RootElement.ValueKind != JsonValueKind.Object ||
                !body.RootElement.TryGetProperty("done", out var done) || done.ValueKind != JsonValueKind.True ||
                !body.RootElement.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object ||
                !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String ||
                body.RootElement.TryGetProperty("done_reason", out var reason) &&
                reason.ValueKind == JsonValueKind.String && reason.GetString() == "length")
            {
                throw AssistantException.InvalidModel();
            }

            var answer = AssistantModelJson.Read<T>(content.GetString()!);
            logger.LogInformation("Assistant model completed in {ElapsedMs} ms", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return answer;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw ModelFailure("AI_TIMEOUT", "Ollama trả lời quá lâu. Bạn có thể thử lại hoặc tiếp tục bằng bộ lọc thường.", 504);
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError != HttpRequestError.ConfigurationLimitExceeded)
        {
            throw ModelFailure("AI_UNAVAILABLE", "SportHub chưa kết nối được với Ollama. Vui lòng thử lại sau.", 503);
        }
        catch (IOException)
        {
            throw ModelFailure("AI_UNAVAILABLE", "Kết nối với Ollama bị gián đoạn. Vui lòng thử lại.", 503);
        }
        catch (Exception exception) when (exception is JsonException or HttpRequestException)
        {
            throw ModelFailure("AI_INVALID_RESPONSE", "Trợ lý trả về dữ liệu không hợp lệ. Vui lòng thử lại.", 502);
        }
        catch (AssistantException exception)
        {
            logger.LogWarning("Assistant model {FailureCode} after {ElapsedMs} ms",
                exception.Code, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }

        AssistantException ModelFailure(string code, string message, int status)
        {
            logger.LogWarning("Assistant model {FailureCode} after {ElapsedMs} ms",
                code, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            return new(status, code, message);
        }
    }
}
