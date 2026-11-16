using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SportHub.RankSeasons.Phase3.Verify;

namespace SportHub.RankSeasons.Phase4.Verify;

// Verification-only hook: record service-generated IDs while the transaction is still uncommitted.
internal sealed class FixtureCommitJournal(MatchFixtures journal,string folder):DbTransactionInterceptor
{
    public override async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
        TransactionEventData eventData,InterceptionResult result,CancellationToken cancellationToken=default)
    {
        string Set(IEnumerable<int> ids)=>string.Join(',',ids.DefaultIfEmpty(-1));
        async Task Read(string table,string where)
        {
            await using var cmd=transaction.Connection!.CreateCommand();cmd.Transaction=transaction;
            cmd.CommandText=$"SELECT id FROM {table} WHERE {where}";
            var p=cmd.CreateParameter();p.ParameterName="@prefix";p.Value=journal.Parents.Prefix+"_";cmd.Parameters.Add(p);
            await using var reader=await cmd.ExecuteReaderAsync(cancellationToken);
            while(await reader.ReadAsync(cancellationToken))journal.Add(table,reader.GetInt32(0));
        }
        await Read("tournaments",$"sport_id IN ({Set(journal.Parents.Sports.Keys)}) AND created_by IN ({Set(journal.Parents.Users.Keys)}) AND LEFT(name,CHAR_LENGTH(@prefix))=@prefix");
        var tournaments=journal.Rows.GetValueOrDefault("tournaments")??[];
        foreach(var table in new[]{"tournament_teams","tournament_rounds","matches","tournament_team_members"})
            await Read(table,$"tournament_id IN ({Set(tournaments)})");
        await Read("tournament_roster_nominations",$"tournament_team_id IN ({Set(journal.Rows.GetValueOrDefault("tournament_teams")??[])})");
        await Read("match_participants",$"match_id IN ({Set(journal.Rows.GetValueOrDefault("matches")??[])})");
        journal.Save(folder);
        return result;
    }
}
