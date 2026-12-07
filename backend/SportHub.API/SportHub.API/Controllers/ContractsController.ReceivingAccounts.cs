using Microsoft.AspNetCore.Mvc;

namespace SportHub.API.Controllers;

public sealed partial class ContractsController
{
    public sealed record ReceivingAccount(string BankBin, string AccountNumber, string AccountHolder);

    [HttpGet("contracts/receiving-account")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IActionResult> GetReceivingAccount([FromServices] IConfiguration configuration) =>
        Run("ADMIN,STAFF", async () =>
    {
        var accounts = await Rows("""
            SELECT bank_bin, account_number, account_holder
            FROM contract_receiving_accounts WHERE user_id=@p0
            """, Actor);
        var account = accounts.SingleOrDefault();
        return Ok(account is null ? null : new
        {
            bankBin = account["bank_bin"],
            accountNumber = account["account_number"],
            accountHolder = account["account_holder"],
            sePayConfigured = Equals(account["bank_bin"], SePayBankBin)
                && Equals(account["account_number"], configuration["Payment:PlatformSePay:AccountNumber"])
                && ValidText(configuration["Payment:PlatformSePay:WebhookSecret"]!, 1024)
        });
    });

    [HttpPut("contracts/receiving-account")]
    public Task<IActionResult> SaveReceivingAccount(ReceivingAccount request) => Run("ADMIN,STAFF", async () =>
    {
        var bankBin = request.BankBin?.Trim();
        var accountNumber = request.AccountNumber?.Trim();
        var accountHolder = request.AccountHolder?.Trim();
        Check(bankBin is { Length: 6 } && bankBin.All(char.IsAsciiDigit)
            && accountNumber is { Length: >= 1 and <= 34 } && accountNumber.All(char.IsAsciiDigit)
            && accountHolder is { Length: >= 1 and <= 150 } && !accountHolder.Any(char.IsControl),
            "Mã BIN gồm 6 chữ số. Vui lòng nhập số tài khoản và tên chủ tài khoản hợp lệ.", 400);

        await Write("""
            INSERT INTO contract_receiving_accounts (user_id, bank_bin, account_number, account_holder)
            VALUES (@p0, @p1, @p2, @p3)
            ON DUPLICATE KEY UPDATE bank_bin=@p1, account_number=@p2, account_holder=@p3
            """, Actor, bankBin, accountNumber, accountHolder);
        return NoContent();
    });
}
