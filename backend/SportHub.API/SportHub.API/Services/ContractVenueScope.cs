using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;

namespace SportHub.API.Services;

public interface IContractVenueScope
{
    Task<bool> OwnerEntitled(int owner, DateTime now, CancellationToken token = default);
    IQueryable<int> ActiveEmployees(int owner, DateTime now);
    IQueryable<ContractVenueAssignment> StaffAssignments(DateTime now);
    Task<long?> FindAssignableContract(int owner, int staff, DateTime now);
    Task BindAssignment(int venue, int staff, long contract);
}

public sealed record ContractVenueAssignment(int VenueId, int StaffId);

public sealed class ContractVenueScope(AppDbContext db) : IContractVenueScope
{
    public Task<bool> OwnerEntitled(int owner, DateTime now, CancellationToken token = default) =>
        HasOwnerEntitlement(db, owner, now, token);

    public static Task<bool> HasOwnerEntitlement(
        AppDbContext db,
        int owner,
        DateTime now,
        CancellationToken token = default) =>
        db.Database.SqlQuery<int>($"""
            SELECT p.owner_user_id AS Value FROM owner_platform_contracts p
            JOIN Users u ON u.Id=p.owner_user_id AND u.Status=0
            JOIN platform_invoices i ON i.contract_id=p.id AND i.status='PAID'
            JOIN platform_payments payment ON payment.invoice_id=i.id
            WHERE p.owner_user_id={owner} AND p.status='ACTIVE'
              AND p.term_start_at<={now} AND p.term_end_at>{now}
              AND i.period_start_at<={now} AND i.period_end_at>{now}
            """).AnyAsync(token);

    public static async Task<bool> CanOperateVenue(
        AppDbContext db,
        int actor,
        int venue,
        DateTime now,
        CancellationToken token = default)
    {
        var roles = await db.UserRoles
            .AsNoTracking()
            .Where(link => link.UserId == actor && link.User.Status == SportHub.API.Enums.UserStatus.Active)
            .Select(link => link.Role.Name)
            .ToListAsync(token);
        if (roles.Contains("ADMIN"))
        {
            return true;
        }
        if (roles.Contains("OWNER"))
        {
            return await db.Venues.AnyAsync(item => item.Id == venue && item.OwnerId == actor, token)
                && await HasOwnerEntitlement(db, actor, now, token);
        }
        return roles.Contains("STAFF") && await StaffVenues(db, actor, now).ContainsAsync(venue, token);
    }

    public static async Task<bool> CanOperateMatch(
        AppDbContext db,
        int actor,
        int match,
        DateTime now,
        CancellationToken token = default)
    {
        if (await db.UserRoles.AnyAsync(link => link.UserId == actor && link.Role.Name == "ADMIN"
            && link.User.Status == SportHub.API.Enums.UserStatus.Active, token))
        {
            return true;
        }
        var venue = await db.Database.SqlQuery<int?>($"""
            SELECT COALESCE(c.venue_id,t.venue_id) AS Value FROM matches m
            JOIN tournaments t ON t.id=m.tournament_id LEFT JOIN courts c ON c.id=m.court_id
            WHERE m.id={match}
            """).SingleOrDefaultAsync(token);
        return venue.HasValue && await CanOperateVenue(db, actor, venue.Value, now, token);
    }
    public IQueryable<int> ActiveEmployees(int owner, DateTime now) => db.Database.SqlQuery<int>($"""
        SELECT staff_user_id AS Value FROM owner_staff_contracts
        WHERE owner_user_id={owner} AND status='ACTIVE' AND staff_signed_at IS NOT NULL
          AND start_at<={now} AND end_at>{now}
        """);

    public static IQueryable<int> StaffVenues(AppDbContext db, int? staff, DateTime now) =>
        new ContractVenueScope(db).StaffAssignments(now)
            .Where(assignment => assignment.StaffId == staff)
            .Select(assignment => assignment.VenueId);



    public IQueryable<ContractVenueAssignment> StaffAssignments(DateTime now) =>
        db.Database.SqlQuery<ContractVenueAssignment>($"""
        SELECT a.VenueId AS VenueId,a.UserId AS StaffId
        FROM venue_staff_assignments a
        JOIN venues v ON v.id=a.VenueId
        JOIN owner_staff_contracts c ON c.id=a.staff_contract_id AND c.owner_user_id=v.owner_id AND c.staff_user_id=a.UserId
        JOIN Users u ON u.Id=a.UserId AND u.Status=0
        JOIN Users owner ON owner.Id=v.owner_id AND owner.Status=0
        WHERE a.IsActive=true AND a.RevokedAt IS NULL AND v.status='ACTIVE'
          AND EXISTS (SELECT 1 FROM UserRoles ur JOIN Roles r ON r.Id=ur.RoleId
                      WHERE ur.UserId=a.UserId AND r.Name IN ('STAFF','ROLE_STAFF'))
          AND c.status='ACTIVE' AND c.staff_signed_at IS NOT NULL AND c.start_at<={now} AND c.end_at>{now}
          AND EXISTS (
              SELECT 1 FROM owner_platform_contracts p
              JOIN platform_invoices i ON i.contract_id=p.id
              JOIN platform_payments payment ON payment.invoice_id=i.id
              WHERE p.owner_user_id=v.owner_id AND p.status='ACTIVE' AND i.status='PAID'
                AND p.term_start_at<={now} AND p.term_end_at>{now}
                AND i.period_start_at<={now} AND i.period_end_at>{now}
          )
        """);

    public async Task<long?> FindAssignableContract(int owner, int staff, DateTime now)
    {
        var ids = await db.Database.SqlQuery<long>($"""
            SELECT c.id AS Value FROM owner_staff_contracts c
            WHERE c.owner_user_id={owner} AND c.staff_user_id={staff}
              AND c.status='ACTIVE' AND c.staff_signed_at IS NOT NULL AND c.start_at<={now} AND c.end_at>{now}
              AND EXISTS (
                  SELECT 1 FROM owner_platform_contracts p
                  JOIN platform_invoices i ON i.contract_id=p.id
                  JOIN platform_payments payment ON payment.invoice_id=i.id
                  WHERE p.owner_user_id=c.owner_user_id AND p.status='ACTIVE' AND i.status='PAID'
                    AND p.term_start_at<={now} AND p.term_end_at>{now}
                    AND i.period_start_at<={now} AND i.period_end_at>{now}
              ) FOR UPDATE
            """).ToListAsync();
        return ids.Count == 1 ? ids[0] : null;
    }

    public Task BindAssignment(
        int venue,
        int staff,
        long contract) => db.Database.ExecuteSqlInterpolatedAsync($"""
        UPDATE venue_staff_assignments
        SET AssignedAt=CASE WHEN staff_contract_id <=> {contract} THEN AssignedAt ELSE UTC_TIMESTAMP(6) END,
            staff_contract_id={contract}
        WHERE VenueId={venue} AND UserId={staff}
        """);
}
