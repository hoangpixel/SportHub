using System.Net;
using System.Net.Mail;
using System.Text;
using System.Diagnostics.CodeAnalysis;

namespace SportHub.API.Services;

public enum SupportMailOutcome { Confirmed, SafeToRetry, Failed, Ambiguous }
public interface ISupportMailTransport
{
    Task<SupportMailOutcome> SendAsync(string recipient, int conversationId, CancellationToken token);
}

public static class SupportMailAttempt
{
    public static async Task<string> RunAsync(Func<Task<bool>> eligible, Func<Task<SupportMailOutcome>> send)
    {
        if (!await eligible())
        {
            return "SUPPRESSED";
        }
        try
        {
            return SupportNotificationDispatcher.EmailStatus(await send());
        }
        catch
        {
            return "AMBIGUOUS";
        }
    }
}

// Independent from OTP: no PasswordReset feature flags, template, queue or error handling changes.
public sealed class SupportSmtpTransport(
    IConfiguration config,
    IHostEnvironment? environment = null) : ISupportMailTransport
{
    public static bool TryFrontendBaseUrl(
        string? value,
        IHostEnvironment? environment,
        [NotNullWhen(true)] out Uri? url)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out url) || string.IsNullOrEmpty(url.Host)
            ||
            !string.IsNullOrEmpty(url.UserInfo)
            || !string.IsNullOrEmpty(url.Query)
            || !string.IsNullOrEmpty(url.Fragment))
        {
            return false;
        }
        if (url.Scheme == Uri.UriSchemeHttps)
        {
            return true;
        }
        if (environment?.IsDevelopment() != true || url.Scheme != Uri.UriSchemeHttp)
        {
            return false;
        }        // Compare the parsed host, never substring/suffix or DNS resolution. Production fails closed.
        if (string.Equals(url.Host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (!IPAddress.TryParse(url.DnsSafeHost, out var address))
        {
            return false;
        }
        return IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);
    }

    public static string Template(int conversationId, Uri url) =>
        $"<html><body><h1 style=\"color:#047857\">SportHub</h1><h2>Bạn có tin nhắn hỗ trợ mới</h2>" +
        $"<p>Hội thoại #{conversationId}</p><p>Đăng nhập SportHub để xem nội dung.</p>" +
        $"<a href=\"{WebUtility.HtmlEncode(url.AbsoluteUri)}\">Mở SportHub</a></body></html>";

    public async Task<SupportMailOutcome> SendAsync(
        string recipient,
        int conversationId,
        CancellationToken token)
    {
        // Validation happens BEFORE SMTP invocation: only this category is known unsent.
        if (!bool.TryParse(config["SupportEmail:Enabled"], out var enabled) || !enabled)
        {
            return SupportMailOutcome.SafeToRetry;
        }
        if (!TryFrontendBaseUrl(config["SupportEmail:FrontendBaseUrl"], environment, out var url) ||
            string.IsNullOrWhiteSpace(config["MailTransport:Host"])
            ||
            string.IsNullOrWhiteSpace(config["MailTransport:Username"])
            || string.IsNullOrWhiteSpace(config["MailTransport:Password"])
            ||
            !int.TryParse(config["MailTransport:Port"], out var port)
            || port is < 1 or > 65535)
        {
            return SupportMailOutcome.SafeToRetry;
        }
        MailMessage mail;
        try
        {
            mail = new MailMessage(config["MailTransport:FromAddress"]!, recipient)
            {
                Subject = $"SportHub — Tin nhắn hỗ trợ mới #{conversationId}",
                Body = Template(conversationId, url),
                IsBodyHtml = true,
                BodyEncoding = Encoding.UTF8,
                SubjectEncoding = Encoding.UTF8
            };
        }
        catch
        {
            return SupportMailOutcome.Failed;
        }
        using (mail)
        using (var client = new SmtpClient(config["MailTransport:Host"], port)
        {
            EnableSsl = true,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(config["MailTransport:Username"], config["MailTransport:Password"])
        })
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            try
            {
                await client.SendMailAsync(mail, timeout.Token);
                return SupportMailOutcome.Confirmed;
            }
            catch
            {
                return SupportMailOutcome.Ambiguous;
            } // Includes lost ACK/cancellation: NEVER replay automatically.
        }
    }
}
