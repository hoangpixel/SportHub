using PayOS;
using PayOS.Models.V2.PaymentRequests;
using PayOS.Models.Webhooks;
using SportHub.API.Data.Seed;
using MySql.Data.MySqlClient;

namespace SportHub.API.Services;

public sealed record PayOSPaymentOptions
{
    public bool Enabled { get; init; }
    public bool DemoEnabled { get; init; }
    public string ClientId { get; init; } = "";
    public string ApiKey { get; init; } = "";
    public string ChecksumKey { get; init; } = "";
    public string FrontendUrl { get; init; } = "http://localhost:5173";

    public static PayOSPaymentOptions Load(IConfiguration configuration, IHostEnvironment environment)
    {
        var options = configuration.GetSection("Payment:PayOS").Get<PayOSPaymentOptions>() ?? new();
        if (options.DemoEnabled)
        {
            var connection = new MySqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"));
            if (!environment.IsDevelopment() || connection.Server != "localhost"
                || connection.Database is not (DevelopmentDemo2026Command.Target or DevelopmentDemo2026Command.DevelopmentTarget))
                throw new InvalidOperationException("payOS demo requires Development and a local SportHub demo database.");
        }
        if (options.Enabled && (string.IsNullOrWhiteSpace(options.ClientId) || string.IsNullOrWhiteSpace(options.ApiKey)
            || string.IsNullOrWhiteSpace(options.ChecksumKey)))
            throw new InvalidOperationException("Configure payOS credentials with user-secrets or environment variables.");
        if (options.Enabled && (!Uri.TryCreate(options.FrontendUrl, UriKind.Absolute, out var url)
            || (url.Scheme != "https" && !(environment.IsDevelopment() && url.IsLoopback && url.Scheme == "http"))))
            throw new InvalidOperationException("payOS FrontendUrl requires HTTPS (localhost HTTP allowed in Development).");
        return options;
    }
}

public sealed record PayOSLink(string Id, long OrderCode, long Amount, string CheckoutUrl, string? QrCode, DateTime ExpiresAtUtc);
public interface IPayOSGateway
{
    Task<PayOSLink> CreateAsync(long orderCode, long amount, DateTime expiresAtUtc, int bookingId);
    Task<WebhookData> VerifyAsync(Webhook webhook);
}

public sealed class PayOSGateway(PayOSPaymentOptions options) : IPayOSGateway, IDisposable
{
    private readonly Lazy<PayOSClient> lazyClient = new(() => new(new PayOSOptions
    {
        ClientId = options.ClientId, ApiKey = options.ApiKey, ChecksumKey = options.ChecksumKey,
        TimeoutMs = 15000, MaxRetries = 1, LogLevel = Microsoft.Extensions.Logging.LogLevel.None
    }));
    private PayOSClient client => lazyClient.Value;

    public async Task<PayOSLink> CreateAsync(long orderCode, long amount, DateTime expiresAtUtc, int bookingId)
    {
        var returnUrl = options.FrontendUrl.TrimEnd('/') + "/payment?bookingId=" + bookingId;
        try
        {
            var result = await client.PaymentRequests.CreateAsync(new CreatePaymentLinkRequest
            {
                OrderCode = orderCode, Amount = amount, Description = "SH" + (orderCode % 10000000).ToString("D7"),
                CancelUrl = returnUrl, ReturnUrl = returnUrl,
                ExpiredAt = new DateTimeOffset(expiresAtUtc, TimeSpan.Zero).ToUnixTimeSeconds()
            });
            return new(result.PaymentLinkId, result.OrderCode, result.Amount, result.CheckoutUrl, result.QrCode,
                result.ExpiredAt.HasValue ? DateTimeOffset.FromUnixTimeSeconds(result.ExpiredAt.Value).UtcDateTime : expiresAtUtc);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A response can be lost after creation. Recover only the persisted orderCode;
            // never create a second provider order to resolve an ambiguous timeout.
            var existing = await client.PaymentRequests.GetAsync(orderCode);
            return new(existing.Id, existing.OrderCode, existing.Amount, "https://pay.payos.vn/web/" + existing.Id, null, expiresAtUtc);
        }
    }

    public Task<WebhookData> VerifyAsync(Webhook webhook) => client.Webhooks.VerifyAsync(webhook);
    public void Dispose() { if (lazyClient.IsValueCreated) lazyClient.Value.Dispose(); }
}
