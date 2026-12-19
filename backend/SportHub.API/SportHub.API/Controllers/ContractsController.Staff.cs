using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Enums;

namespace SportHub.API.Controllers;

public sealed partial class ContractsController
{
    private static bool IsVndCurrency(object? currency) =>
        string.Equals(
            Convert.ToString(currency, CultureInfo.InvariantCulture)?.Trim(),
            "VND",
            StringComparison.OrdinalIgnoreCase);

    private static decimal PayrollAmount(decimal amount, object? currency) =>
        IsVndCurrency(currency) ? decimal.Round(amount, 0, MidpointRounding.AwayFromZero) : amount;

    public sealed record StaffOffer(int StaffId, DateTimeOffset StartAt, int DurationMonths, decimal Rate,
        string Currency, string Terms);
    public sealed record PayrollPeriod(DateTimeOffset StartAt, DateTimeOffset EndAt,
        DateTimeOffset DueAt, decimal Gross, decimal Adjustment);

    [HttpGet("owner/staff-contracts")]
    public Task<IActionResult> OwnerStaff() => StaffList(true);

    [HttpGet("staff/contracts")]
    public Task<IActionResult> StaffMine() => StaffList(false);

    private Task<IActionResult> StaffList(bool owner) =>
        Run(owner ? "OWNER" : "STAFF", async () =>
    {
        var rows = await Rows(
            """
            SELECT c.id,c.owner_user_id,c.staff_user_id,c.start_at,c.end_at,c.agreed_rate,c.currency,c.terms,c.status,
                   c.owner_signed_at,c.staff_signed_at,c.terminated_at,o.Username AS owner_username,s.Username AS staff_username
            FROM owner_staff_contracts c JOIN Users o ON o.Id=c.owner_user_id JOIN Users s ON s.Id=c.staff_user_id
            WHERE CASE WHEN @p0 THEN c.owner_user_id ELSE c.staff_user_id END=@p1 ORDER BY c.id DESC
            """,
            owner,
            Actor);
        var now = Now;
        foreach (var row in rows)
        {
            var stored = row["status"];
            row["stored_status"] = stored;
            if (Date(row, "end_at") <= now && stored is "OFFERED" or "SCHEDULED" or "ACTIVE")
            {
                row["status"] = Equals(stored, "OFFERED") ? "EXPIRED" : "ENDED";
            }
        }
        return Ok(rows);
    });

    [HttpGet("owner/contracts/staff-options")]
    public Task<IActionResult> StaffOptions([FromQuery] string? keyword = null) => Run("OWNER", async () =>
    {
        var query = db.Users.Where(user => user.Id != Actor && user.Status == UserStatus.Active
            && user.UserRoles.Any(role => role.Role.Name == "STAFF" || role.Role.Name == "ROLE_STAFF"));
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            query = query.Where(user => user.Username.Contains(keyword) ||
                (user.Profile != null && user.Profile.FullName != null && user.Profile.FullName.Contains(keyword)));
        }
        return Ok(await query.OrderBy(user => user.Username).Take(50).Select(user => new
        {
            id = user.Id,
            username = user.Username,
            full_name = user.Profile == null ? null : user.Profile.FullName
        }).ToListAsync());
    });

    [HttpPost("owner/staff-contracts")]
    public Task<IActionResult> Offer(StaffOffer request) =>
        Run("OWNER", async () =>
    {
        Check(ValidAmount(request.Rate) && request.Rate >= 0 && ValidCurrency(request.Currency)
            && ValidText(request.Terms, 2000), "Điều khoản nhân viên không hợp lệ.", 400);
        Check(Actor != request.StaffId && await IsStaff(request.StaffId), "Tài khoản nhân viên không hợp lệ.");
        Check(await Entitlement(Actor, Now) is not null, "Owner chưa có kỳ phí còn hiệu lực.", 403);
        await Write(
            """
            INSERT INTO owner_staff_contracts(owner_user_id,staff_user_id,start_at,end_at,agreed_rate,currency,terms,status,owner_signed_at)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,'OFFERED',@p7)
            """,
            Actor,
            request.StaffId,
            request.StartAt.UtcDateTime,
            End(request.StartAt, request.DurationMonths),
            request.Rate,
            request.Currency,
            request.Terms,
            Now);
        return NoContent();
    });

    private Task<bool> IsStaff(int staff) => db.Users.AnyAsync(user => user.Id == staff
        && user.Status == UserStatus.Active
        && user.UserRoles.Any(role => role.Role.Name == "STAFF" || role.Role.Name == "ROLE_STAFF"));

    [HttpPost("staff/contracts/{id:long}/accept")]
    public Task<IActionResult> Accept(long id) => StaffTransition(id, "STAFF", "ACCEPT");

    [HttpPost("staff/contracts/{id:long}/decline")]
    public Task<IActionResult> Decline(long id) => StaffTransition(id, "STAFF", "DECLINE");

    [HttpPost("owner/staff-contracts/{id:long}/activate")]
    public Task<IActionResult> Activate(long id) => StaffTransition(id, "OWNER", "ACTIVATE");

    [HttpPost("owner/staff-contracts/{id:long}/terminate")]
    public Task<IActionResult> TerminateStaff(long id) => StaffTransition(id, "OWNER", "TERMINATE");

    [HttpPost("owner/staff-contracts/{id:long}/withdraw")]
    public Task<IActionResult> Withdraw(long id) => StaffTransition(id, "OWNER", "WITHDRAW");

    private Task<IActionResult> StaffTransition(long id, string role, string action) => Run(role, async () =>
    {
        var identity = await RequireRow("""
            SELECT owner_user_id,staff_user_id FROM owner_staff_contracts WHERE id=@p0
            AND CASE WHEN @p1 THEN owner_user_id ELSE staff_user_id END=@p2
            """, id, role == "OWNER", Actor);
        var owner = Convert.ToInt32(identity["owner_user_id"]);
        var staff = Convert.ToInt32(identity["staff_user_id"]);
        foreach (var user in new[] { owner, staff }.Order())
        {
            await RequireRow("SELECT Id FROM Users WHERE Id=@p0 FOR UPDATE", user);
        }
        var contract = await RequireRow("SELECT * FROM owner_staff_contracts WHERE id=@p0 FOR UPDATE", id);
        var state = (string)contract["status"]!;
        var now = Now;
        var start = Date(contract, "start_at");
        var end = Date(contract, "end_at");

        if (action is "DECLINE" or "WITHDRAW")
        {
            Check(state == "OFFERED", "Lời mời đã được xử lý.");
            await Write("UPDATE owner_staff_contracts SET status=@p1 WHERE id=@p0",
                id, action == "DECLINE" ? "DECLINED" : "CANCELED");
        }
        else if (action == "TERMINATE")
        {
            Check(state is "ACTIVE" or "SCHEDULED", "Hợp đồng không thể kết thúc.");
            await Write("UPDATE owner_staff_contracts SET status='TERMINATED',terminated_at=@p1 WHERE id=@p0", id, now);
            await RevokeAssignments(id, now);
        }
        else
        {
            Check(end > now && (action == "ACCEPT" ? state == "OFFERED" : state == "SCHEDULED" && start <= now),
                "Hợp đồng không ở trạng thái phù hợp.");
            Check(await IsStaff(staff), "Tài khoản nhân viên không còn hiệu lực.", 403);
            var entitlement = await Entitlement(owner, now);
            Check(entitlement is not null, "Owner chưa có kỳ phí còn hiệu lực.", 403);
            var expired = await Rows("""
                SELECT id FROM owner_staff_contracts WHERE staff_user_id=@p0 AND status='ACTIVE' AND end_at<=@p1
                """, staff, now);
            foreach (var row in expired)
            {
                var expiredId = Convert.ToInt64(row["id"]);
                await Write("UPDATE owner_staff_contracts SET status='ENDED' WHERE id=@p0", expiredId);
                await RevokeAssignments(expiredId, now);
            }
            Check(!await Exists("""
                SELECT id FROM owner_staff_contracts WHERE staff_user_id=@p0 AND id<>@p1
                AND status IN ('ACTIVE','SCHEDULED') AND start_at<@p2 AND end_at>@p3 LIMIT 1
                """, staff, id, end, start), "Nhân viên đã có hợp đồng trùng thời gian.");
            if (entitlement!["max_staff"] is int limit)
            {
                await CheckStaffCapacity(owner, limit, start, end, id);
            }
            await Write("""
                UPDATE owner_staff_contracts SET status=@p1,staff_signed_at=COALESCE(staff_signed_at,@p2) WHERE id=@p0
                """, id, start > now ? "SCHEDULED" : "ACTIVE", now);
        }
        return NoContent();
    });

    private Task<int> RevokeAssignments(long id, DateTime now) => Write("""
        UPDATE venue_staff_assignments SET IsActive=false,RevokedAt=@p1 WHERE staff_contract_id=@p0 AND IsActive=true
        """, id, now);

    [HttpGet("owner/payroll")]
    public Task<IActionResult> Payroll() => PayrollList(true);

    [HttpGet("staff/payslips")]
    public Task<IActionResult> Payslips() => PayrollList(false);

    private Task<IActionResult> PayrollList(bool owner) =>
        Run(owner ? "OWNER" : "STAFF", async () =>
    {
        var periods = await Rows(
            """
            SELECT p.*,c.owner_user_id,c.staff_user_id,c.currency,o.Username AS owner_username,s.Username AS staff_username,
                   COALESCE((SELECT SUM(y.amount) FROM staff_salary_payments y WHERE y.payroll_period_id=p.id),0) AS paid_amount
            FROM staff_payroll_periods p JOIN owner_staff_contracts c ON c.id=p.staff_contract_id
            JOIN Users o ON o.Id=c.owner_user_id JOIN Users s ON s.Id=c.staff_user_id
            WHERE CASE WHEN @p0 THEN c.owner_user_id ELSE c.staff_user_id END=@p1 ORDER BY p.period_start_at DESC,p.id DESC
            """,
            owner,
            Actor);
        foreach (var period in periods)
        {
            if (IsVndCurrency(period["currency"]))
            {
                period["currency"] = "VND";
            }
            period["net_amount"] = PayrollAmount(Money(period, "net_amount"), period["currency"]);
            period["paid_amount"] = PayrollAmount(Money(period, "paid_amount"), period["currency"]);
        }
        return Ok(periods);
    });

    [HttpPost("owner/staff-contracts/{id:long}/payroll")]
    public Task<IActionResult> FinalizePayroll(long id, PayrollPeriod request) =>
        Run("OWNER", async () =>
    {
        var contract = await RequireRow(
            "SELECT * FROM owner_staff_contracts WHERE id=@p0 AND owner_user_id=@p1 FOR UPDATE",
            id,
            Actor);
        var start = request.StartAt.UtcDateTime;
        var end = request.EndAt.UtcDateTime;
        var due = request.DueAt.UtcDateTime;
        Check(contract["staff_signed_at"] is not null && start < end && end <= Now && due >= end
            && start >= Date(contract, "start_at") && end <= Date(contract, "end_at")
            && (contract["terminated_at"] is not DateTime terminated || end <= terminated),
            "Kỳ lương phải thuộc thời gian đã làm việc theo hợp đồng.");
        Check(!await Exists(
            """
            SELECT id FROM staff_payroll_periods WHERE staff_contract_id=@p0 AND period_start_at<@p1 AND period_end_at>@p2
            """,
            id,
            end,
            start), "Kỳ lương đã chốt hoặc trùng kỳ đã chốt.");
        Check(ValidAmount(request.Gross) && request.Gross >= 0 && ValidAmount(request.Adjustment),
            "Số tiền không hợp lệ.", 400);
        var net = PayrollAmount(request.Gross + request.Adjustment, contract["currency"]);
        Check(ValidAmount(net) && net >= 0, "Tiền lương thực nhận không hợp lệ.", 400);
        await Write(
            """
            INSERT INTO staff_payroll_periods(staff_contract_id,period_start_at,period_end_at,gross_amount,adjustment_amount,
                net_amount,due_at,finalized_by,finalized_at) VALUES(@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8)
            """,
            id,
            start,
            end,
            request.Gross,
            request.Adjustment,
            net,
            due,
            Actor,
            Now);
        return NoContent();
    });

    [HttpPost("owner/payroll/{id:long}/payments")]
    public Task<IActionResult> Salary(long id, Receipt request) =>
        Run("OWNER", async () =>
    {
        var payroll = await RequireRow("""
            SELECT p.net_amount,c.currency,
                   COALESCE((SELECT SUM(payment.amount) FROM staff_salary_payments payment
                             WHERE payment.payroll_period_id=p.id),0) AS paid_amount
            FROM staff_payroll_periods p JOIN owner_staff_contracts c ON c.id=p.staff_contract_id
            WHERE p.id=@p0 AND c.owner_user_id=@p1 FOR UPDATE
            """, id, Actor);
        Check(ValidText(request.Reference, 100) && ValidAmount(request.Amount) && request.Amount > 0
            && string.Equals(Convert.ToString(payroll["currency"], CultureInfo.InvariantCulture)?.Trim(),
                request.Currency?.Trim(), StringComparison.OrdinalIgnoreCase)
            && (!IsVndCurrency(payroll["currency"]) || decimal.Truncate(request.Amount) == request.Amount),
            "Thông tin thanh toán không hợp lệ.", 400);
        var reference = request.Reference.Trim();
        var existing = (await Rows("SELECT payroll_period_id,amount FROM staff_salary_payments WHERE external_ref=@p0", reference)).SingleOrDefault();
        if (existing is not null)
        {
            Check(Convert.ToInt64(existing["payroll_period_id"]) == id && Money(existing, "amount") == request.Amount,
                "Mã đối soát đã được sử dụng.");
            return NoContent();
        }
        var paid = PayrollAmount(Money(payroll, "paid_amount"), payroll["currency"]);
        var payable = PayrollAmount(Money(payroll, "net_amount"), payroll["currency"]);
        Check(paid + request.Amount <= payable, "Số tiền vượt phần lương còn lại.");
        await Write("""
            INSERT INTO staff_salary_payments(payroll_period_id,amount,external_ref,verified_by,verified_at)
            VALUES(@p0,@p1,@p2,@p3,@p4)
            """, id, request.Amount, reference, Actor, Now);
        return NoContent();
    });

    [HttpGet("owner/payroll/{id:long}/vietqr")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public Task<IActionResult> PayrollVietQr(long id) => Run("OWNER", async () =>
    {
        var payroll = await RequireRow("""
            SELECT p.net_amount,c.currency,a.bank_bin,a.account_number,a.account_holder,
                   COALESCE((SELECT SUM(payment.amount) FROM staff_salary_payments payment
                             WHERE payment.payroll_period_id=p.id),0) AS paid_amount
            FROM staff_payroll_periods p
            JOIN owner_staff_contracts c ON c.id=p.staff_contract_id
            LEFT JOIN contract_receiving_accounts a ON a.user_id=c.staff_user_id
            WHERE p.id=@p0 AND c.owner_user_id=@p1
            """, id, Actor);
        var amount = PayrollAmount(Money(payroll, "net_amount"), payroll["currency"])
            - PayrollAmount(Money(payroll, "paid_amount"), payroll["currency"]);
        Check(IsVndCurrency(payroll["currency"]) && amount > 0,
            "VietQR chỉ tạo được khi kỳ lương VND còn số dư phải trả.");
        var bankBin = payroll["bank_bin"] as string;
        var accountNumber = payroll["account_number"] as string;
        var accountHolder = payroll["account_holder"] as string;
        Check(bankBin is { Length: 6 } && bankBin.All(char.IsAsciiDigit)
            && accountNumber is { Length: >= 1 and <= 34 } && accountNumber.All(char.IsAsciiDigit)
            && accountHolder is { Length: >= 1 and <= 150 } && !accountHolder.Any(char.IsControl),
            "Nhân viên chưa cấu hình tài khoản nhận lương hợp lệ.");

        var transferContent = $"SHLUONG{id.ToString(CultureInfo.InvariantCulture)}";
        return Ok(new
        {
            bankBin = bankBin!,
            accountNumber = accountNumber!,
            accountHolder = accountHolder!,
            amount,
            transferContent,
            qrPayload = BuildInvoiceVietQr(bankBin!, accountNumber!, amount, transferContent)
        });
    });
}
