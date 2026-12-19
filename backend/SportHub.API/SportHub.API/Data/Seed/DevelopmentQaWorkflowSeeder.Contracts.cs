using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;
using SportHub.API.Services;

namespace SportHub.API.Data.Seed;

internal sealed partial class DevelopmentQaWorkflowSeeder
{
    public async Task SeedContractsAsync()
    {
        const string terms = "Gói mô phỏng QA, dùng để kiểm tra kỳ phí, phạm vi cơ sở và số nhân viên được phân công.";
        const decimal fee = 300_000m;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform_plans(code,name,fee_amount,billing_cycle,currency,is_active,terms,terms_version,terms_hash,max_venues,max_staff)
            VALUES('QA-MONTHLY','[QA] Gói cơ sở theo tháng',{fee},'MONTHLY','VND',TRUE,{terms},'1',SHA2({terms},256),3,4)
            """, token);
        var plan = await LastIdAsync();
        var begin = now.AddDays(-45);
        var currentPeriod = begin.AddMonths(1);
        var nextPeriod = begin.AddMonths(2);
        var end = begin.AddMonths(3);

        foreach (var (operatorAccount, employee, facility) in new[]
        {
            (owner, staff, venue), (otherOwner, otherStaff, pickleballCourt.Venue!)
        })
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO owner_platform_contracts(owner_user_id,plan_id,term_start_at,term_end_at,agreed_fee,currency,billing_cycle,
                    status,owner_accepted_at,approved_by_admin_id,admin_approved_at,terms_snapshot,terms_version,terms_hash,terms_accepted_at,max_venues,max_staff)
                VALUES({operatorAccount.Id},{plan},{begin},{end},{fee},'VND','MONTHLY','ACTIVE',{begin.AddDays(-2)},
                    {admin.Id},{begin.AddDays(-1)},{terms},'1',SHA2({terms},256),{begin.AddDays(-2)},3,4)
                """, token);
            var contract = await LastIdAsync();
            await AddInvoiceAsync(contract, begin, currentPeriod, fee, $"QA-PLATFORM-{operatorAccount.Username}-01");
            await AddInvoiceAsync(contract, currentPeriod, nextPeriod, fee, $"QA-PLATFORM-{operatorAccount.Username}-02");
            await AddInvoiceAsync(contract, nextPeriod, end, fee, null);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO owner_staff_contracts(owner_user_id,staff_user_id,start_at,end_at,agreed_rate,currency,terms,
                    status,owner_signed_at,staff_signed_at)
                VALUES({operatorAccount.Id},{employee.Id},{begin},{end},4500000,'VND','[QA] Vận hành sân và hỗ trợ khách.',
                    'ACTIVE',{begin.AddDays(-3)},{begin.AddDays(-2)})
                """, token);
            var employment = await LastIdAsync();
            db.VenueStaffAssignments.Add(new VenueStaffAssignment { Venue = facility, User = employee, AssignedAt = begin });
            await db.SaveChangesAsync(token);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE venue_staff_assignments SET staff_contract_id={employment} WHERE VenueId={facility.Id} AND UserId={employee.Id}
                """, token);

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO staff_payroll_periods(staff_contract_id,period_start_at,period_end_at,gross_amount,adjustment_amount,
                    net_amount,due_at,finalized_by,finalized_at)
                VALUES({employment},{begin},{currentPeriod},4500000,200000,4700000,{currentPeriod.AddDays(7)},
                    {operatorAccount.Id},{currentPeriod.AddDays(1)})
                """, token);
            if (operatorAccount == owner)
            {
                var payroll = await LastIdAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO staff_salary_payments(payroll_period_id,amount,external_ref,verified_by,verified_at)
                    VALUES({payroll},4700000,'QA-SALARY-01',{operatorAccount.Id},{currentPeriod.AddDays(2)})
                    """, token);
            }
        }

        if (!await ContractVenueScope.CanOperateVenue(db, staff.Id, venue.Id, now, token) ||
            await ContractVenueScope.CanOperateVenue(db, otherStaff.Id, venue.Id, now, token))
            throw new InvalidOperationException("QA staff must have access only to their assigned facilities.");
    }

    private async Task AddInvoiceAsync(int contract, DateTime start, DateTime end, decimal fee, string? reference)
    {
        var status = reference is null ? "UNPAID" : "PAID";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform_invoices(contract_id,period_start_at,period_end_at,amount_due,status)
            VALUES({contract},{start},{end},{fee},{status})
            """, token);
        if (reference is null) return;
        var invoice = await LastIdAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform_payments(invoice_id,amount,currency,provider_ref,verified_by,verified_at)
            VALUES({invoice},{fee},'VND',{reference},{admin.Id},{start})
            """, token);
    }
}
