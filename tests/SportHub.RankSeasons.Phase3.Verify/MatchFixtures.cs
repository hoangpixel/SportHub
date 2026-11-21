using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using SportHub.API.Domain.Ranking;
using SportHub.RankSeasons.Phase2.Verify;

namespace SportHub.RankSeasons.Phase3.Verify;

internal sealed record MatchFixture(FixtureGroup Group,int TournamentId,int RoundId,int Team1,int Team2,int MatchId,int Actor,int[] Players);
internal sealed class MatchFixtures
{
    public FixtureRegistry Parents { get; set; }=new(){Prefix="rs_p3_"+Guid.NewGuid().ToString("N")};
    public Dictionary<string,List<int>> Rows { get; set; }=[];
    public List<int> PermissionIds { get; set; }=[];
    public bool Cleaned { get; set; }
    public void Save(string folder)
    {
        lock(Rows)
        {
            Parents.Save(Path.Combine(folder,"parents.json"));
            FixtureRegistry.WriteJournal(Path.Combine(folder,"fixtures.json"),this);
        }
    }
    public void Add(string table,int id)
    {
        lock(Rows)
        {
            if(!Rows.TryGetValue(table,out var ids)) Rows[table]=ids=[];
            if(!ids.Contains(id)) ids.Add(id);
        }
    }

    public async Task<MatchFixture> CreateAsync(string connection,string folder,string name,bool ranked=true)
    {
        var group=await Parents.CreateAsync(name,[350,350,900],connection,Path.Combine(folder,"parents.json"),initialStatus:RankSeasonStatus.ACTIVE,zeroCounters:true);
        await using var context=FixtureRegistry.Context(connection);
        await using var transaction=await context.Database.BeginTransactionAsync();
        var sql=new MatchIntegrationRepository(context);
        var actor=group.UserIds[0];
        // This fixture starts with a known empty season; no unproven legacy match counters.
        await context.UserSportRanks.Where(r=>r.SportId==group.SportId || r.SportId==group.OtherSportId)
            .ExecuteUpdateAsync(setters=>setters.SetProperty(r=>r.RankedMatches,0).SetProperty(r=>r.Wins,0)
                .SetProperty(r=>r.Losses,0).SetProperty(r=>r.Draws,0));
        async Task<int> Insert(string table,string text,params (string,object?)[] values)
        {
            await sql.ExecuteAsync(text,values);
            await using var id=sql.Command("SELECT LAST_INSERT_ID()");
            var value=Convert.ToInt32(await id.ExecuteScalarAsync());
            Add(table,value); Save(folder); return value;
        }
        await using var permissionQuery=sql.Command("SELECT Id FROM Permissions WHERE Name='MANAGE_MATCHES'");
        var permissionValue=await permissionQuery.ExecuteScalarAsync();
        var permission=permissionValue is null?await Insert("permissions","INSERT INTO Permissions(Name,Description,CreatedAt) VALUES('MANAGE_MATCHES',@prefix,UTC_TIMESTAMP(6))",("@prefix",Parents.Prefix)):Convert.ToInt32(permissionValue);
        if(!PermissionIds.Contains(permission)) PermissionIds.Add(permission);
        var role=await Insert("roles","INSERT INTO Roles(Name,Description,CreatedAt) VALUES(@name,@description,UTC_TIMESTAMP(6))",("@name",Parents.Prefix+"_"+name),("@description",Parents.Prefix));
        await Insert("rolepermissions","INSERT INTO RolePermissions(RoleId,PermissionId,CreatedAt) VALUES(@role,@permission,UTC_TIMESTAMP(6))",("@role",role),("@permission",permission));
        await Insert("userroles","INSERT INTO UserRoles(UserId,RoleId,CreatedAt) VALUES(@user,@role,UTC_TIMESTAMP(6))",("@user",actor),("@role",role));
        var teamIds=new List<int>();
        for(var side=0;side<2;side++)
        {
            var team=await Insert("teams","INSERT INTO Teams(OwnerUserId,SportId,Name,Status,CreatedAt) VALUES(@owner,@sport,@name,'ACTIVE',UTC_TIMESTAMP(6))",
                ("@owner",actor),("@sport",group.SportId),("@name",Parents.Prefix+"_"+name+"_T"+side));
            teamIds.Add(team);
            await Insert("teammembers","INSERT INTO TeamMembers(TeamId,UserId,TeamRole,Status,JoinedAt) VALUES(@team,@user,'OWNER','ACTIVE',UTC_TIMESTAMP(6))",
                ("@team",team),("@user",group.UserIds[side]));
        }
        // A current TeamMember who is absent from the registered tournament roster must not receive Elo.
        await Insert("teammembers","INSERT INTO TeamMembers(TeamId,UserId,TeamRole,Status,JoinedAt) VALUES(@team,@user,'MEMBER','ACTIVE',UTC_TIMESTAMP(6))",
            ("@team",teamIds[0]),("@user",group.UserIds[2]));
        var tournament=await Insert("tournaments","INSERT INTO tournaments(sport_id,created_by,name,start_date,end_date,status,is_ranked) VALUES(@sport,@actor,@name,CURDATE(),CURDATE(),'ONGOING',@ranked)",
            ("@sport",group.SportId),("@actor",actor),("@name",Parents.Prefix+"_"+name),("@ranked",ranked));
        var round=await Insert("tournament_rounds","INSERT INTO tournament_rounds(tournament_id,round_number,name) VALUES(@t,1,@name)",("@t",tournament),("@name",Parents.Prefix));
        var registered=new List<int>();
        for(var side=0;side<2;side++)
        {
            var team=await Insert("tournament_teams","INSERT INTO tournament_teams(tournament_id,team_id,registration_status,seed_number) VALUES(@t,@team,'PENDING',@seed)",
                ("@t",tournament),("@team",teamIds[side]),("@seed",side+1));
            registered.Add(team);
            await Insert("tournament_team_members","INSERT INTO tournament_team_members(tournament_team_id,tournament_id,user_id,rating_points_snapshot,rank_tier_snapshot,registered_at) VALUES(@team,@t,@user,350,'GOLD',UTC_TIMESTAMP(6))",
                ("@team",team),("@t",tournament),("@user",group.UserIds[side]));
            await sql.ExecuteAsync("UPDATE tournament_teams SET registration_status='APPROVED',reviewed_by=@actor,reviewed_at=UTC_TIMESTAMP(6),roster_frozen_at=UTC_TIMESTAMP(6),roster_count=1,roster_hash=@hash WHERE id=@id",
                ("@actor",actor),("@hash",TournamentRosterIntegrity.Hash(new[]{(group.UserIds[side],350,"GOLD")})),("@id",team));
        }
        var match=await Insert("matches","INSERT INTO matches(tournament_id,round_id,match_number,tournament_team1_id,tournament_team2_id) VALUES(@t,@r,1,@a,@b)",
            ("@t",tournament),("@r",round),("@a",registered[0]),("@b",registered[1]));
        Save(folder);
        await transaction.CommitAsync();
        Console.WriteLine($"Match fixture {name}: tournament={tournament}; match={match}; season={group.SeasonId}; actor={actor}; players={string.Join(',',group.UserIds.Take(2))}");
        return new(group,tournament,round,registered[0],registered[1],match,actor,group.UserIds.Take(2).ToArray());
    }

    public async Task CleanupAsync(string connection,string folder)
    {
        var target=new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(connection);
        if(target.Database!=Parents.Database || target.Port!=3306 || !new[]{"localhost","127.0.0.1","::1"}.Contains(target.Server,StringComparer.OrdinalIgnoreCase))throw new InvalidOperationException("Cleanup target differs from registry.");
        var expectedTables=new[]{"permissions","roles","rolepermissions","userroles","teams","teammembers","tournament_roster_nominations","rankseasonvoidaudits","rankseasonlifecycleaudits","rankseasonfinalizationaudits"}.Concat(SupplementalSchema.Tables).ToHashSet();
        if(Rows.Keys.Any(t=>!expectedTables.Contains(t)) || Rows.Values.SelectMany(ids=>ids).Any(id=>id<=0) || !(Parents.Prefix.StartsWith("rs_p3_") || Parents.Prefix.StartsWith("rs_p4_") || Parents.Prefix.StartsWith("rs_p5_") || Parents.Prefix.StartsWith("rs_p6_") || Parents.Prefix.StartsWith("rs_p7_") || (Parents.Prefix.StartsWith("rs_p8_") || Parents.Prefix.StartsWith("rs_p11_"))))
            throw new InvalidOperationException("Invalid Phase 3 fixture registry.");
        await using var context=FixtureRegistry.Context(connection);
        await context.Database.OpenConnectionAsync();
        await using var transaction=await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        var sql=new MatchIntegrationRepository(context);
        int[] Ids(string table)=>Rows.TryGetValue(table,out var ids)?ids.ToArray():[];
        string Set(IEnumerable<int> ids)=>string.Join(',',ids.DefaultIfEmpty(-1));
        foreach(var id in Parents.Sports.Keys.Order())
        {
            await using var exists=sql.Command("SELECT COUNT(*) FROM Sports WHERE Id=@id",("@id",id));
            if(Convert.ToInt32(await exists.ExecuteScalarAsync())>0) await RankSeasonWriteLock.AcquireAsync(context,id);
        }
        if (Parents.Prefix.StartsWith("rs_p4_") || Parents.Prefix.StartsWith("rs_p5_") || Parents.Prefix.StartsWith("rs_p6_") || Parents.Prefix.StartsWith("rs_p7_") || (Parents.Prefix.StartsWith("rs_p8_") || Parents.Prefix.StartsWith("rs_p11_")))
        {
            // Recover a service commit whose response/ID journal write was interrupted.
            // Require owned Sport + actor + exact fixture name prefix before adopting a tournament.
            await using (var q=sql.Command($"SELECT id FROM tournaments WHERE sport_id IN ({Set(Parents.Sports.Keys)}) AND created_by IN ({Set(Parents.Users.Keys)}) AND LEFT(name,CHAR_LENGTH(@p))=@p",("@p",Parents.Prefix+"_")))
            await using (var r=await q.ExecuteReaderAsync()) while(await r.ReadAsync()) Add("tournaments",r.GetInt32(0));
            foreach(var (table,where) in new[]{("tournament_teams","tournament_id"),("tournament_rounds","tournament_id"),("matches","tournament_id"),("tournament_team_members","tournament_id")})
            {
                await using var q=sql.Command($"SELECT id FROM {table} WHERE {where} IN ({Set(Ids("tournaments"))})");
                await using var r=await q.ExecuteReaderAsync();while(await r.ReadAsync())Add(table,r.GetInt32(0));
            }
            await using(var q=sql.Command($"SELECT id FROM tournament_roster_nominations WHERE tournament_team_id IN ({Set(Ids("tournament_teams"))})"))
            await using(var r=await q.ExecuteReaderAsync()) while(await r.ReadAsync()) Add("tournament_roster_nominations",r.GetInt32(0));
        }
        await using(var history=sql.Command($"SELECT id FROM match_participants WHERE match_id IN ({Set(Ids("matches"))})"))
        await using(var reader=await history.ExecuteReaderAsync())
            while(await reader.ReadAsync()) Add("match_participants",reader.GetInt32(0));
        Save(folder);
        var owned=Rows.ToDictionary(p=>p.Key,p=>p.Value.ToHashSet(),StringComparer.OrdinalIgnoreCase);
        owned["users"]=Parents.Users.Keys.ToHashSet(); owned["sports"]=Parents.Sports.Keys.ToHashSet(); owned["rankseasons"]=Parents.Seasons.Keys.ToHashSet();
        owned["usersportranks"]=Parents.Ranks.Select(r=>r.Id).ToHashSet();
        if(Parents.Prefix.StartsWith("rs_p7_") || (Parents.Prefix.StartsWith("rs_p8_") || Parents.Prefix.StartsWith("rs_p11_")))
        {
            await using var q=sql.Command($"SELECT Id FROM RankSeasonVoidAudits WHERE SeasonId IN ({Set(Parents.Seasons.Keys)}) AND SportId IN ({Set(Parents.Sports.Keys)}) AND ActorUserId IN ({Set(Parents.Users.Keys)})");
            await using var r=await q.ExecuteReaderAsync();while(await r.ReadAsync())Add("rankseasonvoidaudits",r.GetInt32(0));
            owned["rankseasonvoidaudits"]=Ids("rankseasonvoidaudits").ToHashSet();Save(folder);
        }
        if((Parents.Prefix.StartsWith("rs_p8_") || Parents.Prefix.StartsWith("rs_p11_")))
        {
            await using var q=sql.Command($"SELECT Id FROM RankSeasonLifecycleAudits WHERE SeasonId IN ({Set(Parents.Seasons.Keys)}) AND SportId IN ({Set(Parents.Sports.Keys)}) AND (ActorUserId IS NULL OR ActorUserId IN ({Set(Parents.Users.Keys)}))");
            await using var r=await q.ExecuteReaderAsync();while(await r.ReadAsync())Add("rankseasonlifecycleaudits",r.GetInt32(0));
            owned["rankseasonlifecycleaudits"]=Ids("rankseasonlifecycleaudits").ToHashSet();Save(folder);
        }
        if(Parents.Prefix.StartsWith("rs_p11_"))
        {
            await using var q=sql.Command($"SELECT Id FROM RankSeasonFinalizationAudits WHERE SeasonId IN ({Set(Parents.Seasons.Keys)}) AND SportId IN ({Set(Parents.Sports.Keys)}) AND ActorUserId IN ({Set(Parents.Users.Keys)})");
            await using var r=await q.ExecuteReaderAsync();while(await r.ReadAsync())Add("rankseasonfinalizationaudits",r.GetInt32(0));
            owned["rankseasonfinalizationaudits"]=Ids("rankseasonfinalizationaudits").ToHashSet();Save(folder);
        }
        var parentUserIds=Parents.Users.Keys.ToArray();
        foreach(var user in await context.Users.Where(u=>parentUserIds.Contains(u.Id)).AsNoTracking().ToListAsync())
            if(user.Username!=Parents.Users[user.Id] || user.Email!=user.Username+"@example.test") throw new InvalidOperationException("Parent user identity mismatch.");
        var parentSportIds=Parents.Sports.Keys.ToArray();
        foreach(var sport in await context.Sports.Where(s=>parentSportIds.Contains(s.Id)).AsNoTracking().ToListAsync())
            if(sport.Name!=Parents.Sports[sport.Id]) throw new InvalidOperationException("Parent sport identity mismatch.");
        var parentSeasonIds=Parents.Seasons.Keys.ToArray();
        foreach(var season in await context.RankSeasons.Where(s=>parentSeasonIds.Contains(s.Id)).AsNoTracking().ToListAsync())
            if(season.Name!=Parents.Seasons[season.Id] || !parentSportIds.Contains(season.SportId)) throw new InvalidOperationException("Parent season identity mismatch.");
        var archives=await context.UserSeasonRankResults.Where(r=>parentUserIds.Contains(r.UserId) || parentSeasonIds.Contains(r.SeasonId)).AsNoTracking().ToListAsync();
        if(archives.Any(r=>!parentUserIds.Contains(r.UserId) || !parentSeasonIds.Contains(r.SeasonId))) throw new InvalidOperationException("Unowned archive depends on fixture parents.");
        owned["userseasonrankresults"]=archives.Select(r=>r.Id).ToHashSet();
        var enrollments=await context.UserSeasonEnrollments.Where(e=>parentUserIds.Contains(e.UserId) || parentSeasonIds.Contains(e.SeasonId)).AsNoTracking().ToListAsync();
        if(enrollments.Any(e=>!parentUserIds.Contains(e.UserId) || !parentSeasonIds.Contains(e.SeasonId) || !Parents.Ranks.Contains(new(e.UserSportRankId,e.UserId,e.SportId))))throw new InvalidOperationException("Unowned enrollment depends on fixture parents.");
        owned["userseasonenrollments"]=enrollments.Select(e=>e.Id).ToHashSet();
        var userSet=Set(Parents.Users.Keys); var sportSet=Set(Parents.Sports.Keys);
        var predicates=new Dictionary<string,string>
        {
            ["teams"]=$"Name LIKE @prefix AND OwnerUserId IN ({userSet}) AND SportId IN ({sportSet})",
            ["teammembers"]=$"TeamId IN ({Set(Ids("teams"))}) AND UserId IN ({userSet})",
            ["tournaments"]=$"name LIKE @prefix AND sport_id IN ({sportSet}) AND created_by IN ({userSet})",
            ["tournament_rounds"]=$"tournament_id IN ({Set(Ids("tournaments"))})",
            ["tournament_teams"]=$"tournament_id IN ({Set(Ids("tournaments"))}) AND team_id IN ({Set(Ids("teams"))})",
            ["tournament_team_members"]=$"tournament_team_id IN ({Set(Ids("tournament_teams"))}) AND user_id IN ({userSet})",
            ["tournament_roster_nominations"]=$"tournament_team_id IN ({Set(Ids("tournament_teams"))}) AND user_id IN ({userSet}) AND nominated_by IN ({userSet})",
            ["matches"]=$"tournament_id IN ({Set(Ids("tournaments"))}) AND round_id IN ({Set(Ids("tournament_rounds"))})",
            ["match_participants"]=$"match_id IN ({Set(Ids("matches"))}) AND user_id IN ({userSet}) AND tournament_team_id IN ({Set(Ids("tournament_teams"))})",
            ["roles"]="Name LIKE @prefix",
            ["permissions"]="Name IN ('MANAGE_MATCHES','MANAGE_TOURNAMENTS','REGISTER_TOURNAMENT','MANAGE_RANK_SEASONS','FINALIZE_RANK_SEASONS') AND Description=@description",
            ["rankseasonfinalizationaudits"]=$"SeasonId IN ({Set(Parents.Seasons.Keys)}) AND SportId IN ({sportSet}) AND ActorUserId IN ({userSet})",
            ["rankseasonvoidaudits"]=$"SeasonId IN ({Set(Parents.Seasons.Keys)}) AND SportId IN ({sportSet}) AND ActorUserId IN ({userSet})",
            ["rankseasonlifecycleaudits"]=$"SeasonId IN ({Set(Parents.Seasons.Keys)}) AND SportId IN ({sportSet}) AND ((Source='SCHEDULER' AND ActorUserId IS NULL) OR (Source='MANUAL' AND ActorUserId IN ({userSet})))",
            ["rolepermissions"]=$"RoleId IN ({Set(Ids("roles"))}) AND PermissionId IN ({Set(PermissionIds)})",
            ["userroles"]=$"UserId IN ({userSet}) AND RoleId IN ({Set(Ids("roles"))})"
        };
        foreach(var (table,ids) in Rows)
        {
            await using var check=sql.Command($"SELECT COUNT(*) FROM `{table}` WHERE id IN ({Set(ids)}) AND NOT ({predicates[table]})",("@prefix",Parents.Prefix+"%"),("@description",Parents.Prefix));
            if(Convert.ToInt32(await check.ExecuteScalarAsync())!=0) throw new InvalidOperationException("Ownership mismatch: "+table);
        }
        var references=new List<(string Table,string Column,string Parent,string ParentColumn)>();
        await using(var query=sql.Command("SELECT TABLE_NAME,COLUMN_NAME,REFERENCED_TABLE_NAME,REFERENCED_COLUMN_NAME FROM information_schema.KEY_COLUMN_USAGE WHERE CONSTRAINT_SCHEMA=DATABASE() AND REFERENCED_TABLE_SCHEMA=DATABASE()"))
        await using(var reader=await query.ExecuteReaderAsync())
            while(await reader.ReadAsync()) references.Add((reader.GetString(0),reader.GetString(1),reader.GetString(2),reader.GetString(3)));
        foreach(var (table,column,parent,parentColumn) in references)
        {
            if(!owned.TryGetValue(parent,out var parentIds) || parentIds.Count==0) continue;
            var allowed=owned.TryGetValue(table,out var childIds)?$" AND id NOT IN ({Set(childIds)})":"";
            await using var query=sql.Command($"SELECT COUNT(*) FROM `{table.Replace("`","``")}` WHERE `{column.Replace("`","``")}` IN (SELECT `{parentColumn.Replace("`","``")}` FROM `{parent.Replace("`","``")}` WHERE id IN ({Set(parentIds)})){allowed}");
            if(Convert.ToInt32(await query.ExecuteScalarAsync())!=0) throw new InvalidOperationException("Unowned dependency in "+table+"; cleanup aborted before deletion.");
        }
        await using(var command=sql.Command($"DELETE FROM match_participants WHERE id IN ({Set(Ids("match_participants"))})")) await command.ExecuteNonQueryAsync();
        if(Parents.Prefix.StartsWith("rs_p11_"))
        {await using var auditDelete=sql.Command($"DELETE FROM RankSeasonFinalizationAudits WHERE Id IN ({Set(Ids("rankseasonfinalizationaudits"))})");await auditDelete.ExecuteNonQueryAsync();}
        var remaining=Ids("matches").ToHashSet();
        while(remaining.Count>0)
        {
            int? leaf=null;
            foreach(var id in remaining)
            {
                await using var reference=sql.Command("SELECT COUNT(*) FROM matches WHERE next_match_id=@id",("@id",id));
                if(Convert.ToInt32(await reference.ExecuteScalarAsync())==0) {leaf=id;break;}
            }
            if(leaf is null) throw new InvalidOperationException("Match linkage cycle; cleanup rolled back.");
            await using var command=sql.Command("DELETE FROM matches WHERE id=@id",("@id",leaf));
            await command.ExecuteNonQueryAsync(); remaining.Remove(leaf.Value);
        }
        foreach(var table in new[]{"tournament_roster_nominations","tournament_team_members","tournament_teams","tournament_rounds","tournaments","teammembers","teams","userroles","rolepermissions","roles","permissions"})
        { await using var command=sql.Command($"DELETE FROM `{table}` WHERE id IN ({Set(Ids(table))})"); await command.ExecuteNonQueryAsync(); }
        if(Parents.Prefix.StartsWith("rs_p7_") || (Parents.Prefix.StartsWith("rs_p8_") || Parents.Prefix.StartsWith("rs_p11_")))
        {await using var command=sql.Command($"DELETE FROM RankSeasonVoidAudits WHERE Id IN ({Set(Ids("rankseasonvoidaudits"))})");await command.ExecuteNonQueryAsync();}
        if((Parents.Prefix.StartsWith("rs_p8_") || Parents.Prefix.StartsWith("rs_p11_")))
        {await using var command=sql.Command($"DELETE FROM RankSeasonLifecycleAudits WHERE Id IN ({Set(Ids("rankseasonlifecycleaudits"))})");await command.ExecuteNonQueryAsync();}
        await transaction.CommitAsync();
        await Parents.CleanupAsync(connection,Path.Combine(folder,"parents.json"));
        Cleaned=true; Save(folder);
        Console.WriteLine("PASS Phase 3 fixture cleanup; exact IDs journaled in "+Path.Combine(folder,"fixtures.json"));
    }
}
