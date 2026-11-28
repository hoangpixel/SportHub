using Microsoft.AspNetCore.Mvc;

namespace SportHub.API.Controllers;

public sealed partial class ContractsController
{
    [HttpGet("owner/billing")]
    public Task<IActionResult> OwnerBilling() => Billing(false);

    [HttpGet("admin/platform-contracts")]
    public Task<IActionResult> AdminBilling() => Billing(true);

    private Task<IActionResult> Billing(bool admin) => Run(admin ? "ADMIN" : "OWNER", async () =>
    {
        var rows = await Rows("""
            SELECT c.*, u.Username AS owner_username,p.name AS plan_name,i.id AS invoice_id,i.status AS invoice_status,
                   i.period_start_at,i.period_end_at,i.amount_due,payment.provider_ref,payment.verified_at,
                   verifier.Username AS verified_by_username,approver.Username AS approved_by_username,
                   IF(payment.id IS NULL,0,1) AS verified_payment,
                   IF(c.status IN ('PENDING_APPROVAL','PENDING_PAYMENT','REJECTED')
                      AND NOT EXISTS (SELECT 1 FROM platform_invoices x LEFT JOIN platform_payments y ON y.invoice_id=x.id
                                      WHERE x.contract_id=c.id AND (x.status<>'UNPAID' OR y.id IS NOT NULL)),1,0) AS can_delete
            FROM owner_platform_contracts c JOIN Users u ON u.Id=c.owner_user_id JOIN platform_plans p ON p.id=c.plan_id
            LEFT JOIN platform_invoices i ON i.contract_id=c.id LEFT JOIN platform_payments payment ON payment.invoice_id=i.id
            LEFT JOIN Users verifier ON verifier.Id=payment.verified_by LEFT JOIN Users approver ON approver.Id=c.approved_by_admin_id
            WHERE (@p0 IS NULL OR c.owner_user_id=@p0) ORDER BY c.id DESC,i.period_start_at DESC
            """, admin ? (int?)null : Actor);
        var now = Now;
        foreach (var group in rows.GroupBy(row => row["id"]))
        {
            var first = group.First();
            var stored = (string)first["status"]!;
            var status = stored;
            if (stored is "ACTIVE" or "PENDING_APPROVAL" or "PENDING_PAYMENT")
            {
                if (Date(first, "term_end_at") <= now) status = "EXPIRED";
                else if (stored == "ACTIVE")
                {
                    if (Date(first, "term_start_at") > now) status = "SCHEDULED";
                    else if (!group.Any(row => Equals(row["invoice_status"], "PAID") && Convert.ToInt32(row["verified_payment"]) == 1
                        && Date(row, "period_start_at") <= now && Date(row, "period_end_at") > now))
                        status = "PAST_DUE";
                }
            }
            foreach (var row in group)
            {
                row["stored_status"] = stored;
                row["status"] = status;
            }
        }
        return Ok(rows);
    });

    [HttpGet("owner/entitlement")]
    public Task<IActionResult> OwnerEntitlement() => Run("OWNER", async () =>
    {
        var entitlement = await Entitlement(Actor, Now);
        return entitlement is null
            ? Ok(new { allowed = false, reason = "Chưa có kỳ phí đã đối soát còn hiệu lực." })
            : Ok(new { allowed = true, validUntil = Date(entitlement, "valid_until"), reason = "" });
    });

    private async Task<Dictionary<string, object?>?> Entitlement(int owner, DateTime now) =>
        (await Rows("""
            SELECT c.*,LEAST(c.term_end_at,i.period_end_at) AS valid_until FROM owner_platform_contracts c
            JOIN platform_invoices i ON i.contract_id=c.id JOIN platform_payments p ON p.invoice_id=i.id
            JOIN Users u ON u.Id=c.owner_user_id AND u.Status=0
            WHERE c.owner_user_id=@p0 AND c.status='ACTIVE' AND i.status='PAID'
              AND c.term_start_at<=@p1 AND c.term_end_at>@p1 AND i.period_start_at<=@p1 AND i.period_end_at>@p1
            ORDER BY valid_until DESC LIMIT 1
            """, owner, now)).SingleOrDefault();

    [HttpPost("admin/platform-contracts/{id:long}/approve")]
    public Task<IActionResult> Approve(long id) => Run("ADMIN", async () =>
    {
        var contract = await RequireRow("SELECT * FROM owner_platform_contracts WHERE id=@p0 FOR UPDATE", id);
        var owner = Convert.ToInt32(contract["owner_user_id"]);
        await LockUser(owner);
        await CheckCapacity(owner, contract, Date(contract, "term_start_at"), Date(contract, "term_end_at"));
        await Change("""
            UPDATE owner_platform_contracts SET status='PENDING_PAYMENT',approved_by_admin_id=@p1,admin_approved_at=@p2
            WHERE id=@p0 AND status='PENDING_APPROVAL' AND term_end_at>@p2
            """, id, Actor, Now);
        await AddInvoice(id);
        return NoContent();
    });

    [HttpPost("admin/platform-contracts/{id:long}/reject")]
    public Task<IActionResult> Reject(long id) => PlatformTransition(
        "UPDATE owner_platform_contracts SET status='REJECTED' WHERE id=@p0 AND status='PENDING_APPROVAL'", id);

    [HttpPost("admin/platform-contracts/{id:long}/terminate")]
    public Task<IActionResult> TerminatePlatform(long id) => PlatformTransition(
        "UPDATE owner_platform_contracts SET status='TERMINATED' WHERE id=@p0 AND status IN ('PENDING_PAYMENT','ACTIVE')", id);

    private Task<IActionResult> PlatformTransition(string sql, long id) => Run("ADMIN", async () =>
    {
        await Change(sql, id);
        return NoContent();
    });

    [HttpPost("admin/platform-contracts/{id:long}/invoices")]
    public Task<IActionResult> Invoice(long id) => Run("ADMIN", async () =>
    {
        await AddInvoice(id);
        return NoContent();
    });

    private async Task AddInvoice(long id)
    {
        var contract = await RequireRow("""
            SELECT * FROM owner_platform_contracts WHERE id=@p0 AND status IN ('ACTIVE','PENDING_PAYMENT') FOR UPDATE
            """, id);
        var previous = (await Rows("""
            SELECT period_end_at FROM platform_invoices WHERE contract_id=@p0 ORDER BY period_end_at DESC LIMIT 1
            """, id)).SingleOrDefault();
        var start = previous is null ? Date(contract, "term_start_at") : Date(previous, "period_end_at");
        var termEnd = Date(contract, "term_end_at");
        Check(start < termEnd, "Hợp đồng đã có đủ kỳ phí.");
        var end = start.AddMonths(Equals(contract["billing_cycle"], "YEARLY") ? 12 : 1);
        await Write("""
            INSERT INTO platform_invoices(contract_id,period_start_at,period_end_at,amount_due,status)
            VALUES(@p0,@p1,@p2,@p3,'UNPAID')
            """, id, start, end < termEnd ? end : termEnd, contract["agreed_fee"]);
    }

    [HttpPost("admin/platform-invoices/{id:long}/verify")]
    public Task<IActionResult> Verify(long id, Receipt request) => Run("ADMIN", async () =>
    {
        Check(ValidText(request.Reference, 100) && ValidCurrency(request.Currency)
            && ValidAmount(request.Amount) && request.Amount >= 0, "Thông tin đối soát không hợp lệ.", 400);
        var invoice = await RequireRow("""
            SELECT i.*,c.currency,c.status AS contract_status FROM platform_invoices i
            JOIN owner_platform_contracts c ON c.id=i.contract_id WHERE i.id=@p0 FOR UPDATE
            """, id);
        Check(Money(invoice, "amount_due") == request.Amount && Equals(invoice["currency"], request.Currency),
            "Số tiền hoặc loại tiền không khớp hóa đơn.");
        if (Equals(invoice["status"], "PAID"))
        {
            Check(await Exists("SELECT id FROM platform_payments WHERE invoice_id=@p0 AND provider_ref=@p1", id, request.Reference),
                "Hóa đơn đã đối soát.");
            return NoContent();
        }
        Check(invoice["contract_status"] is "ACTIVE" or "PENDING_PAYMENT", "Hợp đồng không còn nhận đối soát.");
        await Write("""
            INSERT INTO platform_payments(invoice_id,amount,currency,provider_ref,verified_by,verified_at)
            VALUES(@p0,@p1,@p2,@p3,@p4,@p5)
            """, id, request.Amount, request.Currency, request.Reference, Actor, Now);
        await Write("UPDATE platform_invoices SET status='PAID' WHERE id=@p0", id);
        await Write("UPDATE owner_platform_contracts SET status='ACTIVE' WHERE id=@p0 AND status='PENDING_PAYMENT'", invoice["contract_id"]);
        return NoContent();
    });

    [HttpDelete("admin/platform-contracts/{id:long}")]
    public Task<IActionResult> DeletePlatform(long id) => Run("ADMIN", async () =>
    {
        var contract = await RequireRow("SELECT status FROM owner_platform_contracts WHERE id=@p0 FOR UPDATE", id);
        Check(contract["status"] is "PENDING_APPROVAL" or "PENDING_PAYMENT" or "REJECTED",
            "Chỉ được xóa hợp đồng chưa hoạt động.");
        Check(!await Exists("""
            SELECT i.id FROM platform_invoices i LEFT JOIN platform_payments p ON p.invoice_id=i.id
            WHERE i.contract_id=@p0 AND (i.status<>'UNPAID' OR p.id IS NOT NULL)
            """, id), "Hợp đồng đã phát sinh giao dịch.");
        await Write("DELETE FROM platform_invoices WHERE contract_id=@p0", id);
        await Write("DELETE FROM owner_platform_contracts WHERE id=@p0", id);
        return NoContent();
    });
}
