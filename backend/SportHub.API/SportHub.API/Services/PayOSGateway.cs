using PayOS;
using PayOS.Models.V2.PaymentRequests;
using PayOS.Models.Webhooks;
using System.Text.Json;

namespace SportHub.API.Services;

public sealed record PayOSPaymentOptions
{
    public bool Enabled { get; init; }
    public string ClientId { get; init; } = "";
    public string ApiKey { get; init; } = "";
    public string ChecksumKey { get; init; } = "";
    public string FrontendUrl { get; init; } = "http://localhost:5173";

    public static PayOSPaymentOptions Load(IConfiguration configuration, IHostEnvironment environment)
    {
        var options = configuration.GetSection("Payment:PayOS").Get<PayOSPaymentOptions>() ?? new();
        // Legacy DemoEnabled configuration is intentionally ignored. New links always charge the booking total.
        if (options.Enabled && (string.IsNullOrWhiteSpace(options.ClientId) || string.IsNullOrWhiteSpace(options.ApiKey)
            || string.IsNullOrWhiteSpace(options.ChecksumKey)))
        {
            return options with { Enabled = false };
        }
        if (options.Enabled && (!Uri.TryCreate(options.FrontendUrl, UriKind.Absolute, out var url)
            || (url.Scheme != "https" && !(environment.IsDevelopment() && url.IsLoopback && url.Scheme == "http"))))
        {
            throw new InvalidOperationException("payOS FrontendUrl requires HTTPS (localhost HTTP allowed in Development).");
        }
        return options;
    }
}

public sealed record PayOSLink(
    string Id,
    long OrderCode,
    long Amount,
    string CheckoutUrl,
    string? QrCode,
    DateTime ExpiresAtUtc);
public interface IPayOSGateway
{
    Task<PayOSLink> CreateAsync(long orderCode, long amount, DateTime expiresAtUtc, int bookingId);
    Task<PayOSLink> CreateGroupAsync(long orderCode, long amount, DateTime expiresAtUtc, int bookingGroupId)
        => CreateAsync(orderCode, amount, expiresAtUtc, bookingGroupId);
    Task<WebhookData> VerifyAsync(Webhook webhook);
    Task<JsonElement> LookupAsync(long orderCode);
}

public sealed class PayOSGateway(PayOSPaymentOptions options) : IPayOSGateway, IDisposable
{
    private readonly Lazy<PayOSClient> lazyClient = new(() => new(new PayOSOptions
    {
        ClientId = options.ClientId,
        ApiKey = options.ApiKey,
        ChecksumKey = options.ChecksumKey,
        TimeoutMs = 15000,
        MaxRetries = 1,
        LogLevel = Microsoft.Extensions.Logging.LogLevel.None
    }));
    private PayOSClient client => lazyClient.Value;

    public async Task<PayOSLink> CreateAsync(
        long orderCode,
        long amount,
        DateTime expiresAtUtc,
        int bookingId)
        => await CreateLinkAsync(orderCode, amount, expiresAtUtc, "bookingId", bookingId);

    public async Task<PayOSLink> CreateGroupAsync(
        long orderCode,
        long amount,
        DateTime expiresAtUtc,
        int bookingGroupId)
        => await CreateLinkAsync(orderCode, amount, expiresAtUtc, "bookingGroupId", bookingGroupId);

    private async Task<PayOSLink> CreateLinkAsync(
        long orderCode,
        long amount,
        DateTime expiresAtUtc,
        string targetParameter,
        int targetId)
    {
        var returnUrl = options.FrontendUrl.TrimEnd('/') + "/payment?" + targetParameter + "=" + targetId;
        // Only creation can establish ownership. A lookup by orderCode can return
        // a link created by another database on the same payOS channel.
        var result = await client.PaymentRequests.CreateAsync(new CreatePaymentLinkRequest
        {
            OrderCode = orderCode,
            Amount = amount,
            Description = "SH" + (orderCode % 10000000).ToString("D7"),
            CancelUrl = returnUrl,
            ReturnUrl = returnUrl,
            ExpiredAt = new DateTimeOffset(expiresAtUtc, TimeSpan.Zero).ToUnixTimeSeconds()
        });
        return new(
            result.PaymentLinkId,
            result.OrderCode,
            result.Amount,
            result.CheckoutUrl,
            result.QrCode,
            result.ExpiredAt.HasValue ? DateTimeOffset.FromUnixTimeSeconds(result.ExpiredAt.Value).UtcDateTime : expiresAtUtc);
    }

    public Task<WebhookData> VerifyAsync(Webhook webhook) => client.Webhooks.VerifyAsync(webhook);
    public async Task<JsonElement> LookupAsync(long orderCode)
    {
        var result = await client.PaymentRequests.GetAsync(orderCode);
        return JsonSerializer.SerializeToElement(result, JsonSerializerOptions.Web);
    }
    public void Dispose()
    {
        if (lazyClient.IsValueCreated)
        {
            lazyClient.Value.Dispose();
        }
    }
}
