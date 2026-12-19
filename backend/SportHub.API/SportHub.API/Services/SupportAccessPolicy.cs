using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Data.ReadModels;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed class SupportAccessDeniedException() : Exception("Support access denied.");

// Standalone N3.2 policy. No controller/workflow/production DI integration in this phase.
public sealed class SupportAccessPolicy(
    AppDbContext db,
    ISupportResourceOwnershipReader ownership) : ISupportAccessPolicy
{
    private sealed record Actor(
        int Id,
        UserStatus Status,
        HashSet<string> Roles,
        HashSet<string> Permissions,
        bool VenueStaff);
    private async Task<Actor?> LoadActor(int id, CancellationToken token)
    {
        if (id <= 0)
        {
            return null;
        }        // Avoid EF identity-map snapshots loaded earlier in a request. Nothing is cached across calls.
        var u = await db.Users
            .AsNoTracking()
            .Include(u => u.UserRoles)
            .ThenInclude(r => r.Role)
            .ThenInclude(r => r.RolePermissions)
            .ThenInclude(p => p.Permission)
            .SingleOrDefaultAsync(u => u.Id == id, token);
        if (u is null)
        {
            return null;
        }
        var roles = u.UserRoles.Select(r => r.Role.Name).ToHashSet(StringComparer.Ordinal);
        var venueStaff = u.Status == UserStatus.Active && roles.Contains("STAFF") && !roles.Contains("OWNER")
            && !roles.Contains("ADMIN") && db.Database.IsRelational()
            && await db.Database.SqlQuery<int>($"""
                SELECT staff_user_id AS Value FROM owner_staff_contracts
                WHERE staff_user_id={id} AND staff_signed_at IS NOT NULL
                """).AnyAsync(token);
        return new(
            u.Id,
            u.Status,
            roles,
            u.UserRoles
                .SelectMany(r => r.Role.RolePermissions)
                .Select(p => p.Permission.Name).ToHashSet(StringComparer.Ordinal),
            venueStaff);
    }
    private static bool Role(Actor? a, string role) => a?.Roles.Contains(role) == true;
    private static bool Active(Actor? a) => a?.Status == UserStatus.Active;
    private static bool Admin(Actor? a) => Active(a) && Role(a, "ADMIN");
    private static bool Operator(Actor? a) => Active(a) && (Role(a, "ADMIN") || Role(a, "STAFF") || Role(a, "OWNER"));
    private static bool Permission(
        Actor? a,
        string code) => Admin(a) || a?.Permissions.Contains(code) == true;
    // Like J2EE helpers, GENERAL helpers require STAFF; global ADMIN bypass is at conversation level.
    private static bool GeneralView(Actor? a) => Operator(a) && a?.VenueStaff == false && Role(a, "STAFF") &&
        (Permission(a, Permissions.ViewGeneralSupport) || Permission(a, Permissions.ManageGeneralSupport));
    private static bool GeneralReply(Actor? a) =>
        Operator(a)
        && a?.VenueStaff == false
        && Role(a, "STAFF")
        && Permission(a, Permissions.ManageGeneralSupport);
    private static bool ScopedView(Actor? a) =>
        Operator(a)
        && (Permission(a, Permissions.ViewSupport)
        || Permission(a, Permissions.ManageSupport));
    private static bool General(Conversation c) => c.VenueId is null && c.TournamentId is null;
    private Task<Conversation?> Conversation(int id, CancellationToken token) =>
        db.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, token);
    private Task<SupportContactGrant?> Grant(int actor, int customer, CancellationToken token) =>
        db.Set<SupportContactGrant>()
            .AsNoTracking()
            .SingleOrDefaultAsync(g => g.OperatorId == actor
                && g.CustomerId == customer, token);

    private sealed record BookedVenue
    {
        public int CustomerId { get; init; }
        public int VenueId { get; init; }
    }

    private IQueryable<BookedVenue> StaffBookings(int actor)
    {
        var venues = ContractVenueScope.StaffVenues(db, actor, DateTime.UtcNow);
        return (from booking in db.Bookings
                join detail in db.BookingDetails on booking.Id equals detail.BookingId
                join court in db.Courts on detail.CourtId equals court.Id
                where booking.UserId.HasValue && venues.Contains(court.VenueId)
                select new BookedVenue
                {
                    CustomerId = booking.UserId.Value,
                    VenueId = court.VenueId
                }).Distinct();
    }

    public async Task<IReadOnlyList<int>?> ReadEmploymentContactVenuesAsync(
        int actorId,
        int customerId,
        CancellationToken token = default)
    {
        var actor = await LoadActor(actorId, token);
        if (actor?.VenueStaff != true)
        {
            return null;
        }
        if (!Permission(actor, Permissions.ManageSupport))
        {
            return [];
        }
        return await StaffBookings(actorId).Where(booking => booking.CustomerId == customerId)
            .Select(booking => booking.VenueId).Order().ToListAsync(token);
    }

    private async Task<bool> OwnsScope(Actor a, SupportContactGrant g, CancellationToken token)
    {
        if (!Role(a, "OWNER"))
        {
            return true;
        }
        if (g.VenueId is int venue)
        {
            var resource = await ownership.ReadVenueAsync(venue, token);
            if (resource?.VenueId == venue && resource.OwnerUserId == a.Id)
            {
                return true;
            }
        }
        if (g.TournamentId is int tournament)
        {
            var resource = await ownership.ReadTournamentAsync(tournament, token);
            if (resource?.TournamentId == tournament && resource.IsOwnedBy(a.Id))
            {
                return true;
            }
        }
        return false;
    }
    private async Task<bool> View(Actor? a, Conversation c, CancellationToken token)
    {
        if (!Active(a))
        {
            return false;
        }
        if (a!.Id == c.CustomerId || Admin(a))
        {
            return true;
        }
        if (!Operator(a))
        {
            return false;
        }
        if (General(c))
        {
            return GeneralView(a);
        }
        if (!ScopedView(a))
        {
            return false;
        }
        if (a.VenueStaff)
        {
            return c.VenueId.HasValue && !c.TournamentId.HasValue && await StaffBookings(a.Id)
                .AnyAsync(booking => booking.VenueId == c.VenueId && booking.CustomerId == c.CustomerId, token);
        }
        var grant = await Grant(a.Id, c.CustomerId, token);
        return grant is not null && grant.VenueId == c.VenueId && grant.TournamentId == c.TournamentId
            && await OwnsScope(a, grant, token);
    }
    private async Task<bool> Contact(Actor? a, int customerId, CancellationToken token)
    {
        if (!Operator(a) || customerId <= 0)
        {
            return false;
        }
        if (Admin(a) || GeneralReply(a))
        {
            return true;
        }
        if (a!.VenueStaff)
        {
            return Permission(a, Permissions.ManageSupport)
                && await StaffBookings(a.Id).AnyAsync(booking => booking.CustomerId == customerId, token);
        }
        var grant = await Grant(a!.Id, customerId, token);
        return grant is not null && await OwnsScope(a, grant, token);
    }
    public async Task<bool> HasRoleAsync(
        int actorId,
        string role,
        CancellationToken token = default) =>
        Role(await LoadActor(actorId, token), role);
    public async Task<bool> HasPermissionAsync(
        int actorId,
        string permission,
        CancellationToken token = default) =>
        Permission(await LoadActor(actorId, token), permission);
    public async Task<bool> IsAdminAsync(
        int actorId,
        CancellationToken token = default) =>
        Admin(await LoadActor(actorId, token));
    public async Task<bool> IsOperatorAsync(
        int actorId,
        CancellationToken token = default) =>
        Operator(await LoadActor(actorId, token));
    public async Task<bool> CanViewGeneralAsync(
        int actorId,
        CancellationToken token = default) =>
        GeneralView(await LoadActor(actorId, token));
    public async Task<bool> CanReplyGeneralAsync(
        int actorId,
        CancellationToken token = default) =>
        GeneralReply(await LoadActor(actorId, token));
    public async Task<bool> CanViewScopedAsync(
        int actorId,
        CancellationToken token = default) =>
        ScopedView(await LoadActor(actorId, token));
    public async Task<bool> CanViewConversationAsync(
        int actorId,
        int conversationId,
        CancellationToken token = default)
    {
        var a = await LoadActor(actorId, token);
        var c = await Conversation(conversationId, token);
        return c is not null && await View(a, c, token);
    }
    public async Task<bool> CanReplyConversationAsync(
        int actorId,
        int conversationId,
        CancellationToken token = default)
    {
        var a = await LoadActor(actorId, token);
        if (!Operator(a))
        {
            return false;
        }
        var c = await Conversation(conversationId, token);
        return c is not null && await View(a, c, token) &&
            (Admin(a) || (General(c) ? GeneralReply(a) : Permission(a, Permissions.ManageSupport)));
    }
    public async Task<bool> CanManageConversationAsync(
        int actorId,
        int conversationId,
        CancellationToken token = default)
    {
        var a = await LoadActor(actorId, token);
        if (!Operator(a))
        {
            return false;
        }
        var c = await Conversation(conversationId, token);
        return c is not null && (Admin(a) || (!General(c) && Role(a, "OWNER") &&
            Permission(a, Permissions.ManageSupport) && await View(a, c, token)));
    }
    public async Task<bool> CanContactCustomerAsync(
        int actorId,
        int customerId,
        CancellationToken token = default) =>
        await Contact(await LoadActor(actorId, token), customerId, token);
    private static bool OperatorAccess(Actor? a) => Operator(a) && (ScopedView(a) || GeneralView(a));
    public async Task RequireOperatorAsync(int actorId, CancellationToken token = default)
    {
        if (!OperatorAccess(await LoadActor(actorId, token)))
        {
            throw new SupportAccessDeniedException();
        }
    }
    public async Task RequireContactAsync(int actorId, int customerId, CancellationToken token = default)
    {
        var a = await LoadActor(actorId, token);
        if (!OperatorAccess(a) || !await Contact(a, customerId, token))
        {
            throw new SupportAccessDeniedException();
        }
    }
    public async Task<IQueryable<User>> ApplyContactableCustomersAsync(
        IQueryable<User> source,
        int actorId,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var a = await LoadActor(actorId, token);
        // Match J2EE searchCustomers: requireOperator first, then contact (not view) semantics.
        if (!OperatorAccess(a))
        {
            throw new SupportAccessDeniedException();
        }
        var eligible = source.Where(u => u.Status == UserStatus.Active && u.UserRoles.Any(r => r.Role.Name == "USER"));
        if (Admin(a) || GeneralReply(a))
        {
            return eligible;
        }
        if (a!.VenueStaff)
        {
            var bookings = StaffBookings(actorId);
            return Permission(a, Permissions.ManageSupport)
                ? eligible.Where(u => bookings.Any(booking => booking.CustomerId == u.Id))
                : eligible.Where(_ => false);
        }
        var owner = Role(a, "OWNER");
        var grants = db.Set<SupportContactGrant>().AsNoTracking().Where(g => g.OperatorId == actorId);
        var venues = db.Venues.AsNoTracking();
        var tournaments = db.Set<SupportTournamentOwnershipRow>().AsNoTracking();
        // All evidence belongs to the same grant and is evaluated in SQL at enumeration.
        // A STAFF generic grant is valid for contact; an OWNER still needs actual ownership.
        return eligible.Where(u => grants.Any(g => g.CustomerId == u.Id &&
            (!owner ||
                (g.VenueId != null && venues.Any(v => v.Id == g.VenueId && v.OwnerId == actorId)) ||
                (g.TournamentId != null && tournaments.Any(t => t.Id == g.TournamentId &&
                    (t.CreatedByUserId == actorId ||
                        (t.VenueId != null && venues.Any(v => v.Id == t.VenueId && v.OwnerId == actorId))))))));
    }
    public async Task<IQueryable<Conversation>> ApplyVisibleToAsync(
        IQueryable<Conversation> source,
        int actorId,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var a = await LoadActor(actorId, token);
        if (!Operator(a))
        {
            return source.Where(c => false);
        }
        if (Admin(a))
        {
            return source;
        }
        var general = GeneralView(a);
        var scoped = ScopedView(a);
        if (a!.VenueStaff)
        {
            var bookings = StaffBookings(actorId);
            return source.Where(c => scoped && c.VenueId != null && c.TournamentId == null
                && bookings.Any(booking => booking.VenueId == c.VenueId && booking.CustomerId == c.CustomerId));
        }
        var owner = Role(a, "OWNER");
        var grants = db.Set<SupportContactGrant>().AsNoTracking().Where(g => g.OperatorId == actorId);
        var venues = db.Venues.AsNoTracking();
        var tournaments = db.Set<SupportTournamentOwnershipRow>().AsNoTracking();
        // Ownership and exact grants are SQL predicates evaluated at execution's database read view.
        // No ownership IDs/authorized tuples are loaded or cached. Actor capabilities above are
        // still a construction-time snapshot (N3.3); REPEATABLE READ may retain an older read view.
        return source.Where(c => (general && c.VenueId == null && c.TournamentId == null) ||
            (scoped && (c.VenueId != null || c.TournamentId != null) && grants.Any(g =>
                g.CustomerId == c.CustomerId && g.VenueId == c.VenueId && g.TournamentId == c.TournamentId &&
                (!owner ||
                    (g.VenueId != null && venues.Any(v => v.Id == g.VenueId && v.OwnerId == actorId)) ||
                    (g.TournamentId != null && tournaments.Any(t => t.Id == g.TournamentId &&
                        (t.CreatedByUserId == actorId ||
                            (t.VenueId != null && venues.Any(v => v.Id == t.VenueId && v.OwnerId == actorId)))))))));
    }
}
