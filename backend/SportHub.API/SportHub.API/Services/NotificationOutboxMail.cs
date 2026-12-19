using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Json;

namespace SportHub.API.Services;

public interface INotificationMailTransport
{
    Task<SupportMailOutcome> SendAsync(
        string recipient,
        string subject,
        string htmlBody,
        CancellationToken token);
}

public sealed class SmtpNotificationMailTransport(IConfiguration config) : INotificationMailTransport
{
    public async Task<SupportMailOutcome> SendAsync(
        string recipient,
        string subject,
        string htmlBody,
        CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(config["MailTransport:Host"]) ||
            string.IsNullOrWhiteSpace(config["MailTransport:FromAddress"]) ||
            string.IsNullOrWhiteSpace(config["MailTransport:Username"]) ||
            string.IsNullOrWhiteSpace(config["MailTransport:Password"]) ||
            !int.TryParse(config["MailTransport:Port"], out var port) || port is < 1 or > 65535)
        {
            return SupportMailOutcome.SafeToRetry;
        }

        MailMessage mail;
        try
        {
            mail = new MailMessage(config["MailTransport:FromAddress"]!, recipient)
            {
                Subject = subject,
                Body = htmlBody,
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
            }
        }
    }
}

public static class BookingEmailTemplates
{
    public static (string Subject, string HtmlBody) Render(string type, string payloadJson)
    {
        using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson);
        var root = doc.RootElement;

        var title = ReadString(root, "title") ?? "Buổi Open Play";
        var bookingCode = ReadString(root, "bookingCode") ?? "";
        var venueName = ReadString(root, "venueName") ?? "Cơ sở SportHub";
        var courtName = ReadString(root, "courtName") ?? "";
        var playDate = ReadString(root, "playDate") ?? "";
        var startTime = ReadString(root, "startTime") ?? "";
        var reason = ReadString(root, "reason") ?? "Buổi chơi đã bị hủy.";
        var recipientName = ReadString(root, "recipientName") ?? "bạn";
        var currentPlayers = ReadInt(root, "currentPlayers");
        var minPlayers = ReadInt(root, "minPlayers");
        var refundDays = ReadInt(root, "refundDays") ?? 3;
        var isHost = ReadBool(root, "isHost");
        var refundAmount = ReadDecimal(root, "refundAmount");

        var encRecipient = WebUtility.HtmlEncode(recipientName);
        var encTitle = WebUtility.HtmlEncode(title);
        var encCode = WebUtility.HtmlEncode(bookingCode);
        var encVenue = WebUtility.HtmlEncode(string.IsNullOrEmpty(courtName) ? venueName : $"{venueName} · {courtName}");
        var encTime = WebUtility.HtmlEncode(string.IsNullOrEmpty(startTime) ? playDate : $"{playDate} lúc {startTime} (UTC+7)");
        var encReason = WebUtility.HtmlEncode(reason);

        var refundLine = isHost && refundAmount is > 0
            ? $"<p><strong>Hoàn tiền:</strong> Khoản tiền sân <strong>{refundAmount.Value.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))}đ</strong> sẽ được SportHub hoàn trả trong vòng <strong>{refundDays} ngày</strong>.</p>"
            : $"<p><strong>Hoàn tiền:</strong> Tiền đặt sân của chủ kèo sẽ được hoàn trả trong vòng <strong>{refundDays} ngày</strong> theo chính sách của SportHub.</p>";

        if (type == BookingNotificationTypes.OpenPlayAutoCancelledMinNotMet)
        {
            var countInfo = currentPlayers.HasValue && minPlayers.HasValue
                ? $" ({currentPlayers.Value}/{minPlayers.Value} người)"
                : string.Empty;
            var subject = $"SportHub — Hủy buổi Open Play \"{title}\" do chưa đủ số người tối thiểu";
            var body = $"""
                <html><body style="font-family:sans-serif;color:#111827;line-height:1.5">
                <h2 style="color:#047857">SportHub — Thông báo hủy buổi Open Play</h2>
                <p>Xin chào {encRecipient},</p>
                <p>Buổi Open Play <strong>{encTitle}</strong> (Mã đơn: <code>{encCode}</code>) tại <strong>{encVenue}</strong> vào ngày <strong>{encTime}</strong> đã bị hệ thống tự động hủy do đến hạn chốt nhưng chưa đủ số người tối thiểu{WebUtility.HtmlEncode(countInfo)}.</p>
                <p><strong>Lý do:</strong> {encReason}</p>
                {refundLine}
                <p>Cảm ơn bạn đã sử dụng SportHub!</p>
                </body></html>
                """;
            return (subject, body);
        }

        var adminSubject = $"SportHub — Thông báo hủy buổi chơi \"{title}\" ({bookingCode})";
        var adminBody = $"""
            <html><body style="font-family:sans-serif;color:#111827;line-height:1.5">
            <h2 style="color:#047857">SportHub — Thông báo hủy đặt sân</h2>
            <p>Xin chào {encRecipient},</p>
            <p>Buổi chơi <strong>{encTitle}</strong> (Mã đơn: <code>{encCode}</code>) tại <strong>{encVenue}</strong> vào ngày <strong>{encTime}</strong> đã được quản trị viên hủy.</p>
            <p><strong>Lý do hủy:</strong> {encReason}</p>
            {refundLine}
            <p>Nếu cần hỗ trợ thêm, vui lòng liên hệ đội ngũ SportHub.</p>
            </body></html>
            """;
        return (adminSubject, adminBody);
    }

    private static string? ReadString(JsonElement el, string name) =>
        el.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;
    private static int? ReadInt(JsonElement el, string name) =>
        el.TryGetProperty(name, out var prop)
            && prop.ValueKind == JsonValueKind.Number
            && prop.TryGetInt32(out var v) ? v : null;
    private static decimal? ReadDecimal(JsonElement el, string name) =>
        el.TryGetProperty(name, out var prop)
            && prop.ValueKind == JsonValueKind.Number
            && prop.TryGetDecimal(out var v) ? v : null;
    private static bool ReadBool(JsonElement el, string name) =>
        el.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.True;
}
