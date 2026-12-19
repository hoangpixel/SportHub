using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Helpers;

namespace SportHub.API.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public sealed partial class ContractsController(AppDbContext db) : ControllerBase
{
    private int Actor => VenueAccess.UserId(User)!.Value;
    private static DateTime Now => DateTime.UtcNow;

    private async Task<IActionResult> Run(string roles, Func<Task<IActionResult>> action)
    {
        if (VenueAccess.UserId(User) is null || !roles.Split(',').Any(role => VenueAccess.HasRole(User, role)))
        {
            return Forbid();
        }
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        try
        {
            await RequireRow("SELECT Id FROM Users WHERE Id=@p0 AND Status=0", Actor);
            var result = await action();
            await transaction.CommitAsync();
            return result;
        }
        catch (ContractError error)
        {
            return StatusCode(error.Status, new { message = error.Message });
        }
        catch (MySqlException error) when (error.Number is 1062 or 1205 or 1213)
        {
            return Conflict(new
            {
                message = "Giao dịch hợp đồng trùng hoặc đang được xử lý. Vui lòng tải lại."
            });
        }
    }

    private System.Data.Common.DbCommand Command(string sql, object?[] values)
    {
        var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        command.CommandText = sql;
        for (var index = 0; index < values.Length; index++)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = $"@p{index}";
            parameter.Value = values[index] ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        return command;
    }

    private async Task<List<Dictionary<string, object?>>> Rows(string sql, params object?[] values)
    {
        await using var command = Command(sql, values);
        await using var reader = await command.ExecuteReaderAsync(HttpContext.RequestAborted);
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync(HttpContext.RequestAborted))
        {
            var row = new Dictionary<string, object?>();
            for (var index = 0; index < reader.FieldCount; index++)
            {
                var value = reader.GetValue(index);
                row[reader.GetName(index)] = value switch
                {
                    DBNull => null,
                    DateTime date => DateTime.SpecifyKind(date, DateTimeKind.Utc),
                    _ => value
                };
            }
            rows.Add(row);
        }
        return rows;
    }

    private async Task<Dictionary<string, object?>> RequireRow(string sql, params object?[] values)
        => (await Rows(sql, values)).FirstOrDefault()
            ?? throw new ContractError(404, "Không tìm thấy bản ghi hợp đồng.");

    private async Task<int> Write(string sql, params object?[] values)
    {
        await using var command = Command(sql, values);
        return await command.ExecuteNonQueryAsync(HttpContext.RequestAborted);
    }

    private async Task<bool> Exists(
        string sql,
        params object?[] values) => (await Rows(sql, values)).Count != 0;

    private async Task Change(string sql, params object?[] values)
    {
        Check(await Write(sql, values) == 1, "Hợp đồng không ở trạng thái phù hợp.");
    }

    private static void Check(bool condition, string message, int status = 409)
    {
        if (!condition)
        {
            throw new ContractError(status, message);
        }
    }

    private static DateTime Date(Dictionary<string, object?> row, string field) => (DateTime)row[field]!;
    private static decimal Money(
        Dictionary<string, object?> row,
        string field) => Convert.ToDecimal(row[field]);
    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string SelectionHash(Dictionary<string, object?> row) => Hash(string.Join('\n',
        new[]
        {
            "id",
            "code",
            "name",
            "fee_amount",
            "billing_cycle",
            "currency",
            "terms_hash",
            "terms_version",
            "max_venues",
            "max_staff"
        }
            .Select(key => Convert.ToString(row[key], CultureInfo.InvariantCulture) ?? "null")));

    private static DateTime End(DateTimeOffset start, int months)
    {
        Check(start != default && months is >= 1 and <= 120 && start.Year is >= 1900 and <= 9988,
            "Thời hạn hợp đồng không hợp lệ.", 400);
        var end = start.ToOffset(TimeSpan.FromHours(7)).AddMonths(months).UtcDateTime;
        Check(end > Now, "Thời hạn hợp đồng đã qua.", 400);
        return end;
    }

    private static bool ValidAmount(decimal amount) =>
        Math.Abs(amount) < 10000000000000000m
        && decimal.Round(amount, 2) == amount;
    private static bool ValidCurrency(string currency) => currency is { Length: 3 }
        && currency.All(char.IsAsciiLetterUpper);
    private static bool ValidText(
        string value,
        int limit) => !string.IsNullOrWhiteSpace(value)
        && value.Length <= limit;
    private sealed class ContractError(int status, string message) : Exception(message)
    {
        public int Status { get; } = status;
    }

    public sealed record Plan(string Name, decimal Amount, string Cycle, string Currency, string Terms,
        string TermsVersion, int? MaxVenues, int? MaxStaff);
    public sealed record Subscription(
        long PlanId,
        DateTimeOffset StartAt,
        int DurationMonths,
        bool TermsAccepted,
        string TermsHash,
        string SelectionHash);
    public sealed record Receipt(decimal Amount, string Currency, string Reference);

    [HttpGet("platform-plans")]
    public Task<IActionResult> Plans() => Run("ADMIN,OWNER", async () =>
    {
        var plans = await Rows("SELECT * FROM platform_plans WHERE is_active=true ORDER BY id");
        foreach (var plan in plans)
        {
            plan["selection_hash"] = SelectionHash(plan);
        }
        return Ok(plans);
    });

    [HttpPost("admin/platform-plans")]
    public Task<IActionResult> CreatePlan(Plan plan) => SavePlan(null, plan);

    [HttpPut("admin/platform-plans/{id:long}")]
    public Task<IActionResult> EditPlan(long id, Plan plan) => SavePlan(id, plan);

    private Task<IActionResult> SavePlan(long? id, Plan plan) =>
        Run("ADMIN", async () =>
    {
        Check(ValidText(plan.Name, 150) && ValidText(plan.Terms, 12000) && ValidText(plan.TermsVersion, 40)
            && plan.Cycle is "MONTHLY" or "YEARLY" && ValidCurrency(plan.Currency)
            && ValidAmount(plan.Amount) && plan.Amount >= 0 && plan.MaxVenues is not < 0 && plan.MaxStaff is not < 0,
            "Thông tin gói không hợp lệ.", 400);
        var hash = Hash(plan.Terms);
        object?[] values = [plan.Name, plan.Amount, plan.Cycle, plan.Currency, plan.Terms, plan.TermsVersion,
            hash, plan.MaxVenues, plan.MaxStaff, id.HasValue ? id.Value : $"PLAN-{Guid.NewGuid():N}"];
        if (id.HasValue)
        {
            var prior = await RequireRow("SELECT * FROM platform_plans WHERE id=@p0 FOR UPDATE", id);
            Check(Equals(prior["terms_hash"], hash) || !Equals(prior["terms_version"], plan.TermsVersion),
                "Khi đổi điều khoản, cần đặt phiên bản mới.");
            await Write("""
                UPDATE platform_plans SET name=@p0,fee_amount=@p1,billing_cycle=@p2,currency=@p3,terms=@p4,
                    terms_version=@p5,terms_hash=@p6,max_venues=@p7,max_staff=@p8 WHERE id=@p9
                """, values);
        }
        else
        {
            await Write("""
                INSERT INTO platform_plans(name,fee_amount,billing_cycle,currency,terms,terms_version,terms_hash,max_venues,max_staff,code)
                VALUES (@p0,@p1,@p2,@p3,@p4,@p5,@p6,@p7,@p8,@p9)
                """, values);
        }
        return NoContent();
    });

    [HttpPost("owner/platform-contracts")]
    public Task<IActionResult> Subscribe(Subscription request) =>
        Run("OWNER", async () =>
    {
        await LockUser(Actor);
        var start = request.StartAt.UtcDateTime;
        var end = End(request.StartAt, request.DurationMonths);
        var plan = await RequireRow("SELECT * FROM platform_plans WHERE id=@p0 AND is_active=true FOR UPDATE", request.PlanId);
        Check(request.TermsAccepted
            && Equals(plan["terms_hash"], request.TermsHash)
            && SelectionHash(plan) == request.SelectionHash,
            "Điều khoản hoặc thông tin gói đã thay đổi. Vui lòng tải lại gói.");
        await CheckCapacity(Actor, plan, start, end);
        Check(!await Exists("""
            SELECT id FROM owner_platform_contracts WHERE owner_user_id=@p0 AND term_start_at<@p1 AND term_end_at>@p2
            AND status IN ('ACTIVE','PENDING_APPROVAL','PENDING_PAYMENT') LIMIT 1
            """, Actor, end, start), "Đã có hợp đồng nền tảng trùng kỳ.");
        await Write(
            """
            INSERT INTO owner_platform_contracts(owner_user_id,plan_id,term_start_at,term_end_at,agreed_fee,currency,
                billing_cycle,status,owner_accepted_at,terms_snapshot,terms_version,terms_hash,terms_accepted_at,max_venues,max_staff)
            SELECT @p0,id,@p1,@p2,fee_amount,currency,billing_cycle,'PENDING_APPROVAL',@p3,terms,terms_version,terms_hash,@p3,max_venues,max_staff
            FROM platform_plans WHERE id=@p4
            """,
            Actor,
            start,
            end,
            Now,
            request.PlanId);
        return NoContent();
    });

    private Task<Dictionary<string, object?>> LockUser(int id) =>
        RequireRow("SELECT Id FROM Users WHERE Id=@p0 AND Status=0 FOR UPDATE", id);

    private async Task CheckCapacity(
        int owner,
        Dictionary<string, object?> plan,
        DateTime start,
        DateTime end)
    {
        if (plan["max_venues"] is int venues)
        {
            Check(await db.Venues.CountAsync(venue => venue.OwnerId == owner) <= venues, "Vượt hạn mức cơ sở của gói.");
        }
        if (plan["max_staff"] is int staff)
        {
            await CheckStaffCapacity(owner, staff, start, end, null);
        }
    }

    private async Task CheckStaffCapacity(int owner, int limit, DateTime start, DateTime end, long? candidate)
    {
        var contracts = await Rows("""
            SELECT start_at,end_at FROM owner_staff_contracts WHERE owner_user_id=@p0 AND start_at<@p1 AND end_at>@p2
            AND status IN ('ACTIVE','SCHEDULED') AND (@p3 IS NULL OR id<>@p3)
            """, owner, end, start, candidate);
        var starts = contracts
            .Select(row => Date(row, "start_at"))
            .Where(date => date > start).Append(start);
        var additional = candidate.HasValue ? 1 : 0;
        Check(starts.All(date => additional + contracts.Count(row => Date(row, "start_at") <= date
            && Date(row, "end_at") > date) <= limit),
            "Vượt hạn mức nhân viên của gói.");
    }
}
