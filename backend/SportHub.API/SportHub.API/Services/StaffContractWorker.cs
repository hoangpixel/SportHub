using System.Data;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;

namespace SportHub.API.Services;

internal sealed class StaffContractWorker(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<StaffContractWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        if (!configuration.GetValue("CONTRACT_SCHEDULER_ENABLED", true))
        {
            return;
        }
        var delay = Math.Max(1000, configuration.GetValue("CONTRACT_SCHEDULER_DELAY_MS", 30000));
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(delay));
        while (await timer.WaitForNextTickAsync(token))
        {
            try
            {
                await Tick(token);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                logger.LogWarning(error, "Staff contract processing failed. It will retry on the next tick.");
            }
        }
    }

    private async Task Tick(CancellationToken token)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;

        await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE owner_staff_contracts SET status='ENDED'
                WHERE status IN ('ACTIVE','SCHEDULED') AND end_at<={now}
                """, token);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE venue_staff_assignments a JOIN owner_staff_contracts c ON c.id=a.staff_contract_id
                SET a.IsActive=false,a.RevokedAt={now}
                WHERE a.IsActive=true AND c.status='ENDED'
                """, token);
            await tx.CommitAsync(token);
        }

        var scheduled = await db.Database.SqlQuery<ScheduledContract>($"""
            SELECT id AS Id,owner_user_id AS OwnerId,staff_user_id AS StaffId FROM owner_staff_contracts
            WHERE status='SCHEDULED' AND start_at<={now} AND end_at>{now} ORDER BY id
            """).ToListAsync(token);
        foreach (var item in scheduled)
        {
            try
            {
                await Activate(db, item, DateTime.UtcNow, token);
            }
            catch (MySqlException error) when (error.Number is 1062 or 1205 or 1213)
            {
                logger.LogDebug("Concurrent change to scheduled staff contract {ContractId}", item.Id);
            }
        }
    }

    private static async Task Activate(
        AppDbContext db,
        ScheduledContract item,
        DateTime now,
        CancellationToken token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        foreach (var user in new[] { item.OwnerId, item.StaffId }.Order())
        {
            var active = await db.Database.SqlQuery<int>($"""
                SELECT Id AS Value FROM Users WHERE Id={user} AND Status=0 FOR UPDATE
                """).ToListAsync(token);
            if (active.Count != 1)
            {
                return;
            }
        }

        var contracts = await db.Database.SqlQuery<ContractInterval>($"""
            SELECT id AS Id,staff_user_id AS StaffId,start_at AS StartAt,end_at AS EndAt,status AS Status
            FROM owner_staff_contracts WHERE id={item.Id}
               OR ((owner_user_id={item.OwnerId} OR staff_user_id={item.StaffId}) AND status IN ('ACTIVE','SCHEDULED'))
            """).ToListAsync(token);
        var candidate = contracts.SingleOrDefault(contract => contract.Id == item.Id);
        if (candidate is null || candidate.Status != "SCHEDULED" || candidate.EndAt <= now)
        {
            return;
        }
        var overlapping = contracts.Where(contract => contract.Id != item.Id
            && contract.StartAt < candidate.EndAt && contract.EndAt > candidate.StartAt).ToList();
        if (overlapping.Any(contract => contract.StaffId == item.StaffId))
        {
            return;
        }
        var limits = await db.Database.SqlQuery<int?>($"""
            SELECT p.max_staff AS Value FROM owner_platform_contracts p
            JOIN platform_invoices i ON i.contract_id=p.id JOIN platform_payments payment ON payment.invoice_id=i.id
            WHERE p.owner_user_id={item.OwnerId} AND p.status='ACTIVE' AND p.term_start_at<={now} AND p.term_end_at>{now}
              AND i.status='PAID' AND i.period_start_at<={now} AND i.period_end_at>{now}
            ORDER BY LEAST(p.term_end_at,i.period_end_at) DESC LIMIT 1
            """).ToListAsync(token);
        if (limits.Count != 1)
        {
            return;
        }
        var starts = overlapping
            .Select(contract => contract.StartAt)
            .Where(date => date > candidate.StartAt).Append(candidate.StartAt);
        if (limits[0] is int limit
            && starts.Any(date => 1 + overlapping.Count(contract => contract.StartAt <= date
            && contract.EndAt > date) > limit))
        {
            return;
        }
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE owner_staff_contracts c
            JOIN owner_platform_contracts p ON p.owner_user_id=c.owner_user_id
            JOIN platform_invoices i ON i.contract_id=p.id JOIN platform_payments payment ON payment.invoice_id=i.id
            JOIN (SELECT Id FROM Users WHERE Id={item.StaffId}) staff ON staff.Id=c.staff_user_id
            SET c.status='ACTIVE'
            WHERE c.id={item.Id} AND c.status='SCHEDULED' AND c.staff_signed_at IS NOT NULL
              AND c.start_at<={now} AND c.end_at>{now}
              AND p.status='ACTIVE' AND p.term_start_at<={now} AND p.term_end_at>{now}
              AND i.status='PAID' AND i.period_start_at<={now} AND i.period_end_at>{now}
              AND EXISTS (SELECT 1 FROM UserRoles ur JOIN Roles r ON r.Id=ur.RoleId
                          WHERE ur.UserId=c.staff_user_id AND r.Name IN ('STAFF','ROLE_STAFF'))
            """, token);
        await tx.CommitAsync(token);
    }

    private sealed class ContractInterval
    {
        public long Id { get; set; }
        public int StaffId { get; set; }
        public DateTime StartAt { get; set; }
        public DateTime EndAt { get; set; }
        public string Status { get; set; } = "";
    }

    private sealed class ScheduledContract
    {
        public long Id { get; set; }
        public int OwnerId { get; set; }
        public int StaffId { get; set; }
    }
}
