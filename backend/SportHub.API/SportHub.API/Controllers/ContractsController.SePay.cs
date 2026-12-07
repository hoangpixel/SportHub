using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace SportHub.API.Controllers;

public sealed partial class ContractsController
{
    private const string SePayReferencePrefix = "SEPAY:";
    private const string SePayBankBin = "970422";

    public sealed record SePayTransfer(long Id, string? Gateway, string? AccountNumber, string? TransferType,
        decimal TransferAmount, string? Content, string? TransactionDate);

    [AllowAnonymous]
    [HttpPost("payments/platform-sepay/webhook")]
    [Consumes("application/json")]
    [RequestSizeLimit(32768)]
    public async Task<IActionResult> PlatformSePayWebhook([FromServices] IConfiguration configuration)
    {
        var accountNumber = configuration["Payment:PlatformSePay:AccountNumber"];
        var secret = configuration["Payment:PlatformSePay:WebhookSecret"];
        if (!ValidText(accountNumber!, 34) || !ValidText(secret!, 1024))
        {
            return NotFound();
        }
        var timestamp = Request.Headers["X-SePay-Timestamp"].ToString();
        var signature = Request.Headers["X-SePay-Signature"].ToString();
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (!long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var signedAt)
            || signedAt < now - 300 || signedAt > now + 300 || signature.Length != 71
            || !signature.StartsWith("sha256=", StringComparison.Ordinal))
        {
            return Unauthorized();
        }
        using var body = new MemoryStream();
        await Request.Body.CopyToAsync(body, HttpContext.RequestAborted);
        var bytes = body.ToArray();
        using var hmac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secret!));
        hmac.AppendData(Encoding.ASCII.GetBytes(timestamp + "."));
        hmac.AppendData(bytes);
        var expected = Convert.ToHexString(hmac.GetHashAndReset()).ToLowerInvariant();
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature[7..])))
        {
            return Unauthorized();
        }
        SePayTransfer? transfer;
        try
        {
            transfer = JsonSerializer.Deserialize<SePayTransfer>(bytes, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return BadRequest();
        }

        var accepted = StatusCode(201, new { success = true });
        if (transfer is null || transfer.Id <= 0 || transfer.TransferType != "in"
            || !string.Equals(transfer.Gateway, "MBBank", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(transfer.AccountNumber, accountNumber, StringComparison.Ordinal)
            || transfer.TransferAmount <= 0 || !ValidText(transfer.Content!, 2048)
            || !DateTime.TryParseExact(transfer.TransactionDate, "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var bankTime))
        {
            return accepted;
        }
        var matches = Regex.Matches(transfer.Content!, @"(?<![A-Z0-9])SHPHI([1-9][0-9]{0,18})(?![A-Z0-9])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (matches.Count != 1 || !long.TryParse(matches[0].Groups[1].Value, out var invoiceId))
        {
            return accepted;
        }
        var transactionAt = new DateTimeOffset(bankTime, TimeSpan.FromHours(7)).UtcDateTime;
        var reference = SePayReferencePrefix + transfer.Id.ToString(CultureInfo.InvariantCulture);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, HttpContext.RequestAborted);
        var invoice = (await Rows("""
            SELECT i.contract_id,i.amount_due,i.status,c.currency,c.status AS contract_status,c.term_end_at,
                   q.admin_user_id,q.bank_bin,q.account_number,q.issued_at
            FROM platform_invoices i JOIN owner_platform_contracts c ON c.id=i.contract_id
            JOIN platform_invoice_qr_recipients q ON q.invoice_id=i.id
            WHERE i.id=@p0 FOR UPDATE
            """, invoiceId)).SingleOrDefault();
        if (invoice is null || !Equals(invoice["status"], "UNPAID")
            || invoice["contract_status"] is not ("ACTIVE" or "PENDING_PAYMENT")
            || !Equals(invoice["currency"], "VND") || Money(invoice, "amount_due") != transfer.TransferAmount
            || !Equals(invoice["bank_bin"], SePayBankBin) || !Equals(invoice["account_number"], accountNumber)
            || transactionAt < Date(invoice, "issued_at") || transactionAt >= Date(invoice, "term_end_at")
            || await Exists("SELECT id FROM platform_payments WHERE provider_ref=@p0", reference))
        {
            return accepted;
        }
        await RecordPlatformPayment(invoiceId, invoice["contract_id"], transfer.TransferAmount, "VND",
            reference, Convert.ToInt32(invoice["admin_user_id"]));
        await transaction.CommitAsync(HttpContext.RequestAborted);
        return accepted;
    }
}
