using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.DTOs.Support;
using SportHub.API.Entities;
using SportHub.API.Exceptions;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Grant administration only. Unique pair/FK enforcement belongs to the database, not a
// conversation lock. Fresh pre-save checks do not make role/ownership revocation linearizable.
public sealed class SupportContactGrantAdminService(AppDbContext db, ISupportActorContext actors,
    ISupportAccessPolicy policy, ISupportResourceOwnershipReader ownership, ISupportWorkflowStore store,
    SupportTransaction transaction, TimeProvider clock) : ISupportContactGrantAdminService
{
    private sealed record Input(int Operator, int Customer, int? Venue, int? Tournament, string? Reason);

    public async Task<int> CreateAsync(SupportContactGrantRequest request, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Capture scalars, never a mutable request or EF entity, across transaction retries.
        var input = new Input(
            request.OperatorId,
            request.CustomerUserId,
            request.VenueId,
            request.TournamentId,
            request.Reason);
        SupportContactGrant grant;
        try
        {
            grant = await transaction.RunAsync(async attemptToken =>
            {
                var reason = Validate(input);
                var actor = await RequireAdmin(null, attemptToken);
                await Targets(input, attemptToken);
                // Pin checks the duplicate pair before resolving resources/OWNER ownership.
                await NoPair(input, attemptToken);
                await Scope(input, attemptToken);
                var utc = clock.GetUtcNow().UtcDateTime;
                var created = new DateTime(utc.Ticks - utc.Ticks % 10, DateTimeKind.Utc);
                var row = new SupportContactGrant
                {
                    OperatorId = input.Operator,
                    CustomerId = input.Customer,
                    VenueId = input.Venue,
                    TournamentId = input.Tournament,
                    GrantedByUserId = actor,
                    Reason = reason,
                    CreatedAt = created
                };
                store.StageGrant(row);
                await RequireAdmin(actor, attemptToken);
                await Targets(input, attemptToken);
                await NoPair(input, attemptToken);
                await Scope(input, attemptToken);
                await RequireAdmin(actor, attemptToken);
                var entries = db.ChangeTracker.Entries().ToArray();
                if (entries.Length != 1
                    || !ReferenceEquals(entries[0].Entity, row)
                    || entries[0].State != EntityState.Added
                    ||
                    row.Id != 0
                    || !db.Entry(row).Property(g => g.Id).IsTemporary
                    ||
                    row.OperatorId != input.Operator
                    || row.CustomerId != input.Customer
                    || row.VenueId != input.Venue
                    ||
                    row.TournamentId != input.Tournament
                    || row.GrantedByUserId != actor
                    || row.Reason != reason
                    || row.CreatedAt != created)
                {
                    throw new ConflictException("Incomplete Support contact grant operation.");
                }
                return row;
            }, token);
        }
        // Only classify a specific pair-key violation after the runner has confirmed safe
        // rollback/disposal. Never unwrap quarantine/uncertain-commit failures into a 409.
        catch (Exception ex) when (PairDuplicate(ex))
        {
            throw new ConflictException("Support contact grant pair already exists.");
        }
        if (grant.Id <= 0)
        {
            throw new SupportTransactionUnavailableException(new InvalidOperationException("Missing generated Support grant identity."));
        }
        return grant.Id; // Confirmed SaveChanges + commit, no raw entity in the response.
    }

    public async Task RevokeAsync(int grantId, CancellationToken token = default)
    {
        if (grantId <= 0)
        {
            throw new ArgumentException("Invalid Support grant identity.");
        }
        await transaction.RunAsync(async attemptToken =>
        {
            var actor = await RequireAdmin(null, attemptToken);
            var row = await store.Grants.SingleOrDefaultAsync(g => g.Id == grantId, attemptToken);
            // Deletion is keyed by this identity, never by pair: a replacement grant must survive.
            if (row is not null)
            {
                store.StageGrantRemoval(row);
            }
            await RequireAdmin(actor, attemptToken);
            var entries = db.ChangeTracker.Entries().ToArray();
            if (row is null ? entries.Length != 0 : entries.Length != 1 || !ReferenceEquals(entries[0].Entity, row) ||
                entries[0].State != EntityState.Deleted || row.Id != grantId)
            {
                throw new ConflictException("Incomplete Support grant revocation.");
            }
            return true;
        }, token);
        // An absent authorized read is idempotent. Concurrent deletion AFTER that read can
        // still produce DbUpdateConcurrencyException/409; do not hide it or retry blindly.
    }

    private static string Validate(Input input)
    {
        if (input.Operator <= 0 || input.Customer <= 0 || input.Venue is <= 0 || input.Tournament is <= 0
            ||
            input.Venue.HasValue
                && input.Tournament.HasValue
            || string.IsNullOrWhiteSpace(input.Reason)
            || input.Reason.Length > 500)
        {
            throw new ArgumentException("Invalid Support contact grant request.");
        }
        return input.Reason.Trim();
    }
    private async Task<int> RequireAdmin(int? expected, CancellationToken token)
    {
        var actor = await actors.RequireActiveActorIdAsync(token);
        if (expected.HasValue && actor != expected)
        {
            throw new SupportAuthenticationRequiredException();
        }
        if (!await policy.IsAdminAsync(actor, token))
        {
            throw new SupportAccessDeniedException();
        }
        return actor;
    }
    private async Task Targets(Input input, CancellationToken token)
    {
        if (!await db.Users.AsNoTracking().AnyAsync(u => u.Id == input.Operator, token))
        {
            throw new KeyNotFoundException();
        }
        if (!await policy.IsOperatorAsync(input.Operator, token))
        {
            throw new ArgumentException("Invalid Support operator.");
        }
        if (!await db.Users.AsNoTracking().AnyAsync(u => u.Id == input.Customer, token))
        {
            throw new KeyNotFoundException();
        }        // Deliberately no customer ACTIVE requirement and no operator Support-permission requirement.
        if (!await policy.HasRoleAsync(input.Customer, "USER", token))
        {
            throw new ArgumentException("Invalid Support customer.");
        }
    }
    private async Task NoPair(Input input, CancellationToken token)
    {
        if (await store.Grants.AnyAsync(g => g.OperatorId == input.Operator && g.CustomerId == input.Customer, token))
        {
            throw new ConflictException("Support contact grant pair already exists.");
        }
    }
    private async Task Scope(Input input, CancellationToken token)
    {
        var owner = await policy.HasRoleAsync(input.Operator, "OWNER", token);
        if (input.Venue is int venue)
        {
            var resource = await ownership.ReadVenueAsync(venue, token) ?? throw new KeyNotFoundException();
            if (resource.VenueId != venue)
            {
                throw new KeyNotFoundException();
            }
            if (owner && resource.OwnerUserId != input.Operator)
            {
                throw new SupportAccessDeniedException();
            }
        }
        else if (input.Tournament is int tournament)
        {
            var resource = await ownership.ReadTournamentAsync(tournament, token) ?? throw new KeyNotFoundException();
            if (resource.TournamentId != tournament)
            {
                throw new KeyNotFoundException();
            }
            if (owner && !resource.IsOwnedBy(input.Operator))
            {
                throw new SupportAccessDeniedException();
            }
        }
        else if (owner)
        {
            throw new SupportAccessDeniedException(); // Includes OWNER+ADMIN targets.
        }
    }
    private static bool PairDuplicate(Exception exception)
    {
        var provider = exception switch
        {
            MySqlException error => error,
            DbUpdateException update when update is not DbUpdateConcurrencyException
                && update.InnerException is MySqlException error => error,
            _ => null
        };
        // Actual EF index name from SupportContactGrantConfiguration. Other keys, PRIMARY,
        // unknown formats, FK/provider errors and wrapped unsafe outcomes are NOT pair conflicts.
        if (provider is not { Number: 1062 })
        {
            return false;
        }
        var message = provider.Message.TrimEnd();
        return message.EndsWith(" for key 'IX_SupportContactGrants_OperatorId_CustomerId'", StringComparison.Ordinal)
            ||
            message.EndsWith(" for key 'SupportContactGrants.IX_SupportContactGrants_OperatorId_CustomerId'", StringComparison.Ordinal);
    }
}
