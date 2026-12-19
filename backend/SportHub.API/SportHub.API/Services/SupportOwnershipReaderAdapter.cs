using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;
using SportHub.API.Repositories;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Bind at invocation, never at DI resolution: a workflow may begin its transaction later.
public sealed class SupportOwnershipReaderAdapter(AppDbContext db) : ISupportResourceOwnershipReader
{
    private SupportResourceOwnershipReader Current() => new(db.Database.GetDbConnection(),
        db.Database.CurrentTransaction?.GetDbTransaction());

    public Task<SupportVenueOwnership?> ReadVenueAsync(int venueId, CancellationToken token = default) =>
        Current().ReadVenueAsync(venueId, token);
    public Task<SupportTournamentOwnership?> ReadTournamentAsync(
        int tournamentId,
        CancellationToken token = default) =>
        Current().ReadTournamentAsync(tournamentId, token);
}
