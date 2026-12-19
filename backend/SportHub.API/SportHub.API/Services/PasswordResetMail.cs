using System.Net;
using System.Net.Mail;
using System.Text;
using System.Threading.Channels;

namespace SportHub.API.Services;

public interface IPasswordResetMail
{
    void RequireReady();
    Task SendAsync(string recipient, string otp, CancellationToken token);
}

public sealed class SmtpPasswordResetMail(
    IConfiguration config,
    ILogger<SmtpPasswordResetMail>? logger = null) : IPasswordResetMail
{
    public void RequireReady()
    {
        if (!bool.TryParse(config["PasswordResetSmtp:Enabled"], out var enabled) || !enabled ||
            string.IsNullOrWhiteSpace(config["PasswordResetSmtp:Host"]) ||
            !int.TryParse(config["PasswordResetSmtp:Port"], out var port) || port is < 1 or > 65535 ||
            string.IsNullOrWhiteSpace(config["PasswordResetSmtp:Password"]))
        {
            throw new PasswordResetFault(503);
        }
        try
        {
            PasswordResetCrypto.Email(config["PasswordResetSmtp:Username"]);
        }
        catch (PasswordResetFault)
        {
            throw new PasswordResetFault(503);
        }
    }
    public async Task SendAsync(string recipient, string otp, CancellationToken token)
    {
        RequireReady();
        var address = PasswordResetCrypto.Email(recipient);
        if (otp.Length != 6 || otp.Any(c => c is < '0' or > '9'))
        {
            throw new PasswordResetFault(400);
        }
        try
        {
            using var client = new SmtpClient(config["PasswordResetSmtp:Host"], int.Parse(config["PasswordResetSmtp:Port"]!))
            {
                EnableSsl = true,
                UseDefaultCredentials = false,
                Credentials = new NetworkCredential(config["PasswordResetSmtp:Username"], config["PasswordResetSmtp:Password"]),
                DeliveryMethod = SmtpDeliveryMethod.Network
            };
            using var message = new MailMessage(config["PasswordResetSmtp:Username"]!, address)
            {
                Subject = "SportHub - Mã xác thực đặt lại mật khẩu",
                BodyEncoding = Encoding.UTF8,
                SubjectEncoding = Encoding.UTF8,
                IsBodyHtml = false,
                Body = $"Mã xác thực SportHub: {otp}\nMã có hiệu lực trong 5 phút kể từ lúc yêu cầu. Chỉ mã mới nhất có hiệu lực.\nKhông chia sẻ mã. Nếu bạn không yêu cầu, hãy bỏ qua thư này."
            };
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await client.SendMailAsync(message, timeout.Token);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            logger?.LogWarning("Password reset email delivery timed out.");
            throw new PasswordResetFault(503);
        }
        catch (SmtpException exception)
        {
            logger?.LogWarning("Password reset email delivery failed with SMTP status {SmtpStatus}.", exception.StatusCode);
            throw new PasswordResetFault(503);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning("Password reset email delivery failed with error type {ErrorType}.", exception.GetType().Name);
            throw new PasswordResetFault(503);
        }
    }
}

// Transient secrets exist only in this bounded in-memory queue, never a persisted job payload.
public sealed class PasswordResetDelivery
{
    public required int UserId { get; init; }
    public required string Nonce { get; init; }
    public required string Destination { get; init; }
    public required string Otp { get; init; }
    public override string ToString() => "PasswordResetDelivery[REDACTED]";
}
public interface IPasswordResetQueue { bool Enqueue(PasswordResetDelivery delivery); }
public sealed class PasswordResetQueue : IPasswordResetQueue
{
    internal Channel<PasswordResetDelivery> Channel { get; } = System.Threading.Channels.Channel.CreateBounded<PasswordResetDelivery>(
        new BoundedChannelOptions(100)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true
        });
    public bool Enqueue(PasswordResetDelivery delivery) => Channel.Writer.TryWrite(delivery);
}
public sealed class PasswordResetMailWorker(PasswordResetQueue queue, IServiceScopeFactory scopes,
    ILogger<PasswordResetMailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var delivery in queue.Channel.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<PasswordResetService>().DeliverAsync(delivery, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError("Password reset email worker failed with error type {ErrorType}.", exception.GetType().Name);
            }
        }
    }
}
