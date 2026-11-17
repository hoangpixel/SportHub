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
        if(journal.Parents.Prefix.StartsWith("rs_p7_") || (journal.Parents.Prefix.StartsWith("rs_p8_") || journal.Parents.Prefix.StartsWith("rs_p11_")))
        {
            await using(var cmd=transaction.Connection!.CreateCommand())
            {
                cmd.Transaction=transaction;cmd.CommandText=$"SELECT Id,Name FROM RankSeasons WHERE SportId IN ({Set(journal.Parents.Sports.Keys)}) AND LEFT(Name,CHAR_LENGTH(@p))=@p";
                var p=cmd.CreateParameter();p.ParameterName="@p";p.Value=journal.Parents.Prefix+"_";cmd.Parameters.Add(p);
                await using var r=await cmd.ExecuteReaderAsync(cancellationToken);
                while(await r.ReadAsync(cancellationToken))lock(journal.Rows)journal.Parents.Seasons[r.GetInt32(0)]=r.GetString(1);
            }
            await Read("rankseasonvoidaudits",$"SeasonId IN ({Set(journal.Parents.Seasons.Keys)}) AND SportId IN ({Set(journal.Parents.Sports.Keys)}) AND ActorUserId IN ({Set(journal.Parents.Users.Keys)})");
            if((journal.Parents.Prefix.StartsWith("rs_p8_") || journal.Parents.Prefix.StartsWith("rs_p11_")))
                await Read("rankseasonlifecycleaudits",$"SeasonId IN ({Set(journal.Parents.Seasons.Keys)}) AND SportId IN ({Set(journal.Parents.Sports.Keys)}) AND (ActorUserId IS NULL OR ActorUserId IN ({Set(journal.Parents.Users.Keys)}))");
        }
        if(journal.Parents.Prefix.StartsWith("rs_p11_"))
            await Read("rankseasonfinalizationaudits",$"SeasonId IN ({Set(journal.Parents.Seasons.Keys)}) AND SportId IN ({Set(journal.Parents.Sports.Keys)}) AND ActorUserId IN ({Set(journal.Parents.Users.Keys)})");
        foreach(var table in new[]{"UserSportRanks","UserSeasonEnrollments","UserSeasonRankResults"})
        {
            await using var cmd=transaction.Connection!.CreateCommand();cmd.Transaction=transaction;
            cmd.CommandText=table=="UserSportRanks"?$"SELECT Id,UserId,SportId FROM {table} WHERE UserId IN ({Set(journal.Parents.Users.Keys)}) AND SportId IN ({Set(journal.Parents.Sports.Keys)})":
                $"SELECT Id,SeasonId,UserId FROM {table} WHERE UserId IN ({Set(journal.Parents.Users.Keys)}) AND SeasonId IN ({Set(journal.Parents.Seasons.Keys)})";
            await using var r=await cmd.ExecuteReaderAsync(cancellationToken);
            while(await r.ReadAsync(cancellationToken))
                lock(journal.Rows)
                {
                    if(table=="UserSportRanks")
                    {var id=new SportHub.RankSeasons.Phase2.Verify.RankIdentity(r.GetInt32(0),r.GetInt32(1),r.GetInt32(2));if(!journal.Parents.Ranks.Contains(id))journal.Parents.Ranks.Add(id);}
                    else
                    {var id=new SportHub.RankSeasons.Phase2.Verify.SnapshotIdentity(r.GetInt32(0),r.GetInt32(1),r.GetInt32(2));var ids=table=="UserSeasonEnrollments"?journal.Parents.Enrollments:journal.Parents.Snapshots;if(!ids.Contains(id))ids.Add(id);}
                }
        }
        journal.Save(folder);
        return result;
    }
}
