using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.DTOs.Rank;
using SportHub.API.Domain.Ranking;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;

namespace SportHub.RankSeasons.Phase4.Verify;

internal sealed record TournamentFixture(FixtureGroup Group,int Tournament,int Actor,int[] Teams,int[] Registrations,int[][] Rosters,int[] Selected,int Match);
internal sealed class Phase4Suite(string connection,string folder,MatchFixtures journal)
{
    public int Assertions { get; private set; }
    private AppDbContext Context()=>new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection).AddInterceptors(new FixtureCommitJournal(journal,folder)).Options);
    private void Check(bool value,string message) { Assertions++;if(!value) throw new Exception(message); }
    private static RankedMatchService Service(AppDbContext c,MatchIntegrationRepository? repo=null)=>
        new(c,repo??new(c),new TeamEloPolicyV1(new EloRatingService()),TimeProvider.System);
    internal static TournamentRegistrationService Registration(AppDbContext context) =>
        new(context, new MatchIntegrationRepository(context), TimeProvider.System, new ReadOnlyImages());

    private sealed class ReadOnlyImages : IImageStorageService
    {
        public Task<string> UploadAsync(IFormFile file, string folder) => throw new NotSupportedException();

        public Task DeleteAsync(string? imageUrl, string folder) => throw new NotSupportedException();
    }
    public IEnumerable<(string,Func<Task>)> Cases()
    {
        yield return ("A Team Elo 2v2/2v3/current selected/reserves/negative/overflow",TeamElo);
        yield return ("B Draw equal/unequal/tie-break/final/counters",Draw);
        yield return ("C Walkover/forfeit/no-rating/idempotency/bracket",Administrative);
        yield return ("D Registration/approval/duplicates/capacity/concurrency",Registrations);
        yield return ("E Freeze/start eligibility/historical roster/integrity",FrozenRoster);
        yield return ("F Season/result races/transaction rollback/evidence gate",Transactions);
        yield return ("G Permission/database authorization/regression boundaries",Security);
    }
    private async Task<int> Insert(AppDbContext c,string table,string query,params (string,object?)[] values)
    {
        await using var transaction=c.Database.CurrentTransaction is null?await c.Database.BeginTransactionAsync():null;
        var sql=new MatchIntegrationRepository(c); await sql.ExecuteAsync(query,values);
        await using var cmd=sql.Command("SELECT LAST_INSERT_ID()");
        var id=Convert.ToInt32(await cmd.ExecuteScalarAsync()); journal.Add(table,id);journal.Save(folder);
        if(transaction is not null)await transaction.CommitAsync();
        return id;
    }
    private async Task Capture(int tournament)
    {
        await using var c=Context();await c.Database.OpenConnectionAsync();var sql=new MatchIntegrationRepository(c);
        foreach(var (table,where) in new[]{("tournament_teams","tournament_id=@id"),("tournament_rounds","tournament_id=@id"),("matches","tournament_id=@id"),
            ("tournament_team_members","tournament_id=@id"),("tournament_roster_nominations","tournament_team_id IN(SELECT id FROM tournament_teams WHERE tournament_id=@id)"),
            ("match_participants","match_id IN(SELECT id FROM matches WHERE tournament_id=@id)")})
        {
            await using var q=sql.Command($"SELECT id FROM {table} WHERE {where}",("@id",tournament));
            await using var r=await q.ExecuteReaderAsync();while(await r.ReadAsync())journal.Add(table,r.GetInt32(0));
        }
        journal.Save(folder);
    }
    internal async Task<TournamentFixture> Create(string name,int[]? a=null,int[]? b=null,bool ready=true,bool activate=true)
    {
        a??=[300,400];b??=[350,350];
        var ratings=new[]{350,a[0],a[1],900,b[0],b[1],b.Length>2?b[2]:350,950,350,350,350,350,350,350};
        var g=await journal.Parents.CreateAsync(name,ratings,connection,Path.Combine(folder,"parents.json"),initialStatus:activate?RankSeasonStatus.ACTIVE:RankSeasonStatus.UPCOMING,zeroCounters:true);
        int[] teams=new int[8];int[][] rosters=new int[8][];var actor=g.UserIds[0];
        await using(var c=Context())
        {
            await c.Database.OpenConnectionAsync();
            await c.UserSportRanks.Where(r=>r.SportId==g.SportId || r.SportId==g.OtherSportId).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RankedMatches,0).SetProperty(r=>r.Wins,0).SetProperty(r=>r.Losses,0).SetProperty(r=>r.Draws,0));
            var sql=new MatchIntegrationRepository(c);var permissions=new List<int>();
            foreach(var namePermission in new[]{Permissions.ManageMatches,Permissions.ManageTournaments,Permissions.RegisterTournament})
            {
                await using var q=sql.Command("SELECT Id FROM Permissions WHERE Name=@name",("@name",namePermission));
                var value=await q.ExecuteScalarAsync();
                var id=value is null?await Insert(c,"permissions","INSERT INTO Permissions(Name,Description,CreatedAt) VALUES(@name,@p,UTC_TIMESTAMP(6))",("@name",namePermission),("@p",journal.Parents.Prefix)):Convert.ToInt32(value);
                permissions.Add(id);if(!journal.PermissionIds.Contains(id))journal.PermissionIds.Add(id);
            }
            var manager=await Insert(c,"roles","INSERT INTO Roles(Name,Description,CreatedAt) VALUES(@name,@p,UTC_TIMESTAMP(6))",("@name",journal.Parents.Prefix+"_m"+g.SportId),("@p",journal.Parents.Prefix));
            var owner=await Insert(c,"roles","INSERT INTO Roles(Name,Description,CreatedAt) VALUES(@name,@p,UTC_TIMESTAMP(6))",("@name",journal.Parents.Prefix+"_o"+g.SportId),("@p",journal.Parents.Prefix));
            foreach(var p in permissions)await Insert(c,"rolepermissions","INSERT INTO RolePermissions(RoleId,PermissionId,CreatedAt) VALUES(@r,@p,UTC_TIMESTAMP(6))",("@r",manager),("@p",p));
            await Insert(c,"rolepermissions","INSERT INTO RolePermissions(RoleId,PermissionId,CreatedAt) VALUES(@r,@p,UTC_TIMESTAMP(6))",("@r",owner),("@p",permissions[2]));
            await Insert(c,"userroles","INSERT INTO UserRoles(UserId,RoleId,CreatedAt) VALUES(@u,@r,UTC_TIMESTAMP(6))",("@u",actor),("@r",manager));
            foreach(var u in g.UserIds.Skip(1))await Insert(c,"userroles","INSERT INTO UserRoles(UserId,RoleId,CreatedAt) VALUES(@u,@r,UTC_TIMESTAMP(6))",("@u",u),("@r",owner));
            for(var i=0;i<8;i++)
            {
                rosters[i]=i==0?[g.UserIds[1],g.UserIds[2],g.UserIds[3]]:i==7?[g.UserIds[4],g.UserIds[5],g.UserIds[6],g.UserIds[7]]:[g.UserIds[7+i]];
                teams[i]=await Insert(c,"teams","INSERT INTO Teams(OwnerUserId,SportId,Name,Status,CreatedAt) VALUES(@u,@s,@name,'ACTIVE',UTC_TIMESTAMP(6))",("@u",rosters[i][0]),("@s",g.SportId),("@name",journal.Parents.Prefix+"_"+name+"_T"+i));
                foreach(var u in rosters[i])await Insert(c,"teammembers","INSERT INTO TeamMembers(TeamId,UserId,TeamRole,Status,JoinedAt) VALUES(@t,@u,'MEMBER','ACTIVE',UTC_TIMESTAMP(6))",("@t",teams[i]),("@u",u));
            }
        }
        var today=DateTime.UtcNow.AddHours(7).Date;int tournament;
        await using(var c=Context())
        {
            tournament=await Registration(c).CreateAsync(new(){Name=journal.Parents.Prefix+"_"+name,SportId=g.SportId,StartDate=today,EndDate=today.AddDays(1),RegistrationStart=today,RegistrationEnd=today},actor);
            journal.Add("tournaments",tournament);journal.Save(folder);
            await Registration(c).SetStatusAsync(tournament,"REGISTRATION_OPEN",actor);
        }
        var tt=new int[8];
        for(var i=0;i<8;i++)
        {
            await using var c=Context();
            tt[i]=(await Registration(c).RegisterAsync(tournament,teams[i],rosters[i],rosters[i][0])).Id;
            await Capture(tournament);
            if(ready){await Registration(c).ReviewAsync(tournament,tt[i],true,actor);await Capture(tournament);}
        }
        var selected=rosters[0].Take(2).Concat(rosters[7].Take(b.Length)).ToArray();
        var result=new TournamentFixture(g,tournament,actor,teams,tt,rosters,selected,0);
        if(ready)
        {
            await using var c=Context();
            await Registration(c).SetStatusAsync(tournament,"REGISTRATION_CLOSED",actor);
            Check(await new TournamentBracketStore(c).GenerateSingleEliminationBracketAsync(tournament,actor),"Bracket generation failed.");
            await Capture(tournament);
            await Registration(c).SetStatusAsync(tournament,"ONGOING",actor);
            var match=(await new TournamentBracketStore(c).GetBracketAsync(tournament)).SelectMany(r=>r.Matches).Single(m=>m.Team1Id==tt[0] && m.Team2Id==tt[7]);
            result=result with{Match=match.Id};
        }
        return result;
    }
    private async Task Start(TournamentFixture f)
    {
        await using var c=Context();var result=await Service(c).StartAsync(f.Match,f.Selected,f.Actor);
        Check(result.Success,"Start: "+result.Code);await Capture(f.Tournament);
    }
    private async Task<MatchIntegrationResult> Result(TournamentFixture f,MatchResultCommand command)
    {await using var c=Context();return await Service(c).RecordResultAsync(f.Match,command,f.Actor);}
    private async Task<MatchRecord> Read(int id) {await using var c=Context();return (await new MatchIntegrationRepository(c).FindAsync(id,false))!;}
    private async Task<List<MatchHistory>> History(int id) {await using var c=Context();return await new MatchIntegrationRepository(c).HistoryAsync(id,default);}
    private async Task<int[]> Ratings(TournamentFixture f) {await using var c=Context();return await c.UserSportRanks.Where(r=>r.SportId==f.Group.SportId).OrderBy(r=>r.UserId).Select(r=>r.RatingPoints).ToArrayAsync();}
    private async Task Close(TournamentFixture f) {await using var c=Context();await new RankSeasonRepository(c).TransitionAsync(f.Group.SeasonId,RankSeasonStatus.CLOSING,DateTime.UtcNow);}
    private async Task<bool> Gate(TournamentFixture f)
    {
        await using var c=Context();await using var tx=await c.Database.BeginTransactionAsync();
        await RankSeasonWriteLock.AcquireAsync(c,f.Group.SportId);
        var s=await c.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==f.Group.SeasonId);
        return await new MatchEvidenceCompletionGate(c,new(c),Service(c)).IsCompleteAsync(new(s.Id,s.SportId,s.StartAt,s.EndAt,s.Version));
    }
    private async Task Rejected(Func<Task> call,string message)
    {
        try {await call();}catch(Exception e)when(e is ConflictException or TeamException or ArgumentException){Check(true,message);return;}
        throw new Exception(message);
    }
    private async Task TeamElo()
    {
        foreach(var n in new[]{2,3})
        {
            var f=await Create("elo"+n,b:Enumerable.Repeat(350,n).ToArray());await Start(f);
            // Change selected ratings after registration: result must use current locked ranks, not freeze snapshots.
            await using(var c=Context())
            {
                foreach(var user in f.Selected)await c.UserSportRanks.Where(r=>r.SportId==f.Group.SportId && r.UserId==user).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RatingPoints,350).SetProperty(r=>r.RankTier,RankTier.GOLD));
            }
            var before=await Ratings(f);
            Check((await Result(f,new(2,0))).Success,"Team result failed.");
            var h=await History(f.Match);Check(h.Count==2+n && h.All(p=>p.Before==350 && p.Delta==(p.TeamId==f.Registrations[0]?16:-16)),"Full team delta/current selected allocation changed.");
            var after=await Ratings(f);
            foreach(var i in Enumerable.Range(0,before.Length))if(!f.Selected.Contains(f.Group.UserIds[i]))Check(before[i]==after[i],"Reserve changed.");
            Check((await Result(f,new(2,0))).Code=="AlreadyProcessed","Normal retry not idempotent.");
            Check((await Result(f,new(0,2))).Code=="ResultConflict","Changed normal result accepted.");
        }
        var negative=await Create("negative",a:[-10,-10],b:[-10,-10]);await Start(negative);Check((await Result(negative,new(0,1))).Success,"Negative result failed.");
        Check((await History(negative.Match)).Where(p=>p.TeamId==negative.Registrations[0]).All(p=>p.After==-26),"Negative ratings clamped.");
        var overflow=await Create("overflow",a:[int.MaxValue,int.MaxValue],b:[int.MaxValue,int.MaxValue]);await Start(overflow);
        try{await Result(overflow,new(1,0));throw new Exception("Overflow not rejected.");}catch(OverflowException){}
        Check((await Read(overflow.Match)).Status=="IN_PROGRESS" && (await History(overflow.Match)).All(p=>p.Result=="PENDING") && (await Ratings(overflow))[1]==int.MaxValue,"Overflow leaked partial state.");
        await using(var c=Context())
        {
            await c.UserSportRanks.Where(r=>r.SportId==overflow.Group.SportId && overflow.Selected.Contains(r.UserId)).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RatingPoints,350).SetProperty(r=>r.RankTier,RankTier.GOLD));
            await c.UserSportRanks.Where(r=>r.SportId==overflow.Group.SportId && r.UserId==overflow.Selected[0]).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RankedMatches,int.MaxValue).SetProperty(r=>r.Wins,int.MaxValue));
        }
        try{await Result(overflow,new(1,0));throw new Exception("Counter overflow not rejected.");}catch(OverflowException){}
        Check((await History(overflow.Match)).All(p=>p.Result=="PENDING") && (await Read(overflow.Match)).AuditedAt is null,"Counter overflow leaked audit.");
    }
    private async Task Draw()
    {
        foreach(var unequal in new[]{false,true})
        {
            var f=await Create("draw"+unequal,a:[300,400],b:unequal?[500,500]:[350,350]);await Start(f);
            Check((await Result(f,new(1,1))).Code=="TieBreakRequired","Draw advanced without tie-break.");
            Check((await Read(f.Match)).Status=="IN_PROGRESS","Missing tie-break completed match.");
            var command=new MatchResultCommand(1,1,TieBreakWinnerTeamId:f.Registrations[7],TieBreakType:"PENALTIES");
            var retries=await Task.WhenAll(Result(f,command),Result(f,command));
            Check(retries.Count(r=>r.Code=="Processed")==1 && retries.Count(r=>r.Code=="AlreadyProcessed")==1,"Concurrent draw applied twice.");
            var delta=new EloRatingService().Calculate(350,unequal?500:350,EloOutcome.Draw);
            var h=await History(f.Match);Check(h.All(p=>p.Result=="DRAW" && p.Delta==(p.TeamId==f.Registrations[0]?delta.DeltaA:delta.DeltaB)),"Draw Elo incorrect.");
            var m=await Read(f.Match);var next=await Read(m.NextMatch!.Value);
            Check(m.Outcome=="Draw" && m.TieBreakActor==f.Actor && m.TieBreakAt==m.AuditedAt && (next.Team1==m.Winner || next.Team2==m.Winner),"Tie-break audit/advancement failed.");
            await using(var c=Context())Check(await c.UserSportRanks.CountAsync(r=>r.SportId==f.Group.SportId && f.Selected.Contains(r.UserId) && r.RankedMatches==1 && r.Draws==1 && r.Wins==0 && r.Losses==0)==4,"Draw counters failed.");
            Check((await Result(f,command)).Code=="AlreadyProcessed","Draw retry failed.");await Close(f);Check(await Gate(f),"Draw evidence failed.");
        }
        // A complete real bracket proves the final has the same explicit tie-break requirement.
        var final=await Create("finaldraw");await using var context=Context();
        var rounds=await new TournamentBracketStore(context).GetBracketAsync(final.Tournament);
        foreach(var round in rounds.OrderBy(r=>r.RoundNumber))
        {
            var fresh=(await new TournamentBracketStore(context).GetBracketAsync(final.Tournament)).Single(r=>r.RoundNumber==round.RoundNumber);
            foreach(var m in fresh.Matches)
            {
                if(round.RoundNumber<3)Check((await Service(context).RecordResultAsync(m.Id,new(Kind:"WALKOVER",ForfeitingTeamId:m.Team2Id,Reason:"fixture withdrawal"),final.Actor)).Success,"Bracket walkover failed.");
                else
                {
                    var roster=await new MatchIntegrationRepository(context).RosterAsync((await Read(m.Id)),default);
                    var players=roster.GroupBy(p=>p.TournamentTeamId).Select(p=>p.First().UserId).ToArray();
                    Check((await Service(context).StartAsync(m.Id,players,final.Actor)).Success,"Final start failed.");
                    Check((await Service(context).RecordResultAsync(m.Id,new(0,0),final.Actor)).Code=="TieBreakRequired","Final allowed an unaudited draw.");
                    Check((await Service(context).RecordResultAsync(m.Id,new(0,0,TieBreakWinnerTeamId:m.Team1Id,TieBreakType:"SHOOTOUT"),final.Actor)).Success,"Final tie-break failed.");
                }
            }
        }
        await Capture(final.Tournament);
        await Registration(context).SetStatusAsync(final.Tournament,"COMPLETED",final.Actor);
    }
    private async Task Administrative()
    {
        foreach(var kind in new[]{"WALKOVER","FORFEIT"})
        {
            var f=await Create(kind.ToLowerInvariant());var before=await Ratings(f);if(kind=="FORFEIT")await Start(f);
            var cmd=new MatchResultCommand(Kind:kind,ForfeitingTeamId:f.Registrations[7],Reason:"documented withdrawal");
            Check(!(await Result(f,cmd with{Team1Score=3,Team2Score=0})).Success,"Fake administrative score accepted.");
            var retries=await Task.WhenAll(Result(f,cmd),Result(f,cmd));
            Check(retries.Count(r=>r.Code=="Processed")==1 && retries.Count(r=>r.Code=="AlreadyProcessed")==1,"Concurrent administrative result applied twice.");
            Check((await Result(f,cmd)).Code=="AlreadyProcessed","Admin retry failed.");
            Check((await Result(f,cmd with{Reason="different reason"})).Code=="ResultConflict","Changed admin retry accepted.");
            Check((await Ratings(f)).SequenceEqual(before),"Admin Elo changed.");
            var m=await Read(f.Match);var h=await History(f.Match);
            Check(m.ProcessedAt is null && m.AuditedAt==m.RecordedAt && m.Score1 is null && m.Score2 is null && m.PolicyId==RankedMatchService.AdministrativePolicy,"No-rating marker incorrect.");
            Check(kind=="WALKOVER"?m.SeasonId is null && h.Count==0:m.SeasonId==f.Group.SeasonId && h.Count==f.Selected.Length && h.All(p=>p.Result=="FORFEIT" && p.Before==p.After && p.Delta==0 && p.BeforeTier==p.AfterTier),"Admin provenance/receipt incorrect.");
            await using(var c=Context())Check(!await c.UserSportRanks.AnyAsync(r=>r.SportId==f.Group.SportId && (r.RankedMatches!=0 || r.Wins!=0 || r.Losses!=0 || r.Draws!=0)),"Admin counters changed.");
            await Close(f);Check(await Gate(f)==(kind=="FORFEIT"),"Gate treated zero matches/admin incorrectly.");
        }
    }
    private async Task Registrations()
    {
        var f=await Create("registration",ready:false);await using var c=Context();var service=Registration(c);
        Check((await service.GetRegistrationAsync(f.Tournament,f.Registrations[0],f.Rosters[0][0])).Status=="PENDING","Owner auto-approved.");
        Check((await service.ListAsync(f.Tournament,f.Actor)).Count==8 && (await service.GetRegistrationAsync(f.Tournament,f.Registrations[0],f.Actor)).NominatedUserIds!.SequenceEqual(f.Rosters[0]),"Manager cannot inspect pending roster.");
        await Rejected(()=>service.RegisterAsync(f.Tournament,f.Teams[0],f.Rosters[0],f.Actor),"Duplicate team allowed.");
        await Rejected(()=>service.NominateAsync(f.Tournament,f.Registrations[0],[f.Group.UserIds[13]],f.Rosters[0][0]),"Outsider accepted.");
        // The same player may belong to both teams. Only approval within one tournament is exclusive.
        await Insert(c,"teammembers","INSERT INTO TeamMembers(TeamId,UserId,TeamRole,Status,JoinedAt) VALUES(@t,@u,'MEMBER','ACTIVE',UTC_TIMESTAMP(6))",("@t",f.Teams[1]),("@u",f.Rosters[0][0]));
        await service.NominateAsync(f.Tournament,f.Registrations[1],[f.Rosters[0][0]],f.Actor);await Capture(f.Tournament);
        async Task<bool> Approve(int id) {await using var cx=Context();try{await Registration(cx).ReviewAsync(f.Tournament,id,true,f.Actor);return true;}catch(ConflictException){return false;}}
        var concurrent=await Task.WhenAll(Approve(f.Registrations[0]),Approve(f.Registrations[1]));
        Check(concurrent.Count(x=>x)==1,"Overlapping concurrent approvals did not have one winner.");
        await Capture(f.Tournament);
        var loser=concurrent[0]?1:0;await service.NominateAsync(f.Tournament,f.Registrations[loser],loser==0?f.Rosters[0].Skip(1).ToArray():f.Rosters[1],f.Actor);await service.ReviewAsync(f.Tournament,f.Registrations[loser],true,f.Actor);
        for(var i=2;i<7;i++)await service.ReviewAsync(f.Tournament,f.Registrations[i],true,f.Actor);
        // A ninth team competes for the final approved slot.
        var t9=await Insert(c,"teams","INSERT INTO Teams(OwnerUserId,SportId,Name,Status,CreatedAt) VALUES(@u,@s,@name,'ACTIVE',UTC_TIMESTAMP(6))",("@u",f.Actor),("@s",f.Group.SportId),("@name",journal.Parents.Prefix+"_capacity9"));
        await Insert(c,"teammembers","INSERT INTO TeamMembers(TeamId,UserId,TeamRole,Status,JoinedAt) VALUES(@t,@u,'OWNER','ACTIVE',UTC_TIMESTAMP(6))",("@t",t9),("@u",f.Actor));
        await c.Teams.Where(t=>t.Id==t9).ExecuteUpdateAsync(s=>s.SetProperty(t=>t.SportId,f.Group.OtherSportId));
        await Rejected(()=>service.RegisterAsync(f.Tournament,t9,[f.Actor],f.Actor),"Other Sport team registered.");
        await c.Teams.Where(t=>t.Id==t9).ExecuteUpdateAsync(s=>s.SetProperty(t=>t.SportId,f.Group.SportId));
        var ninth=await service.RegisterAsync(f.Tournament,t9,[f.Actor],f.Actor);await Capture(f.Tournament);
        var capacity=await Task.WhenAll(Approve(f.Registrations[7]),Approve(ninth.Id));Check(capacity.Count(x=>x)==1,"Concurrent max-teams failed.");
        await Capture(f.Tournament);
        var pendingId=capacity[0]?ninth.Id:f.Registrations[7];
        var sql=new MatchIntegrationRepository(c);
        try
        {
            await sql.ExecuteAsync("INSERT INTO tournament_team_members(tournament_team_id,tournament_id,user_id,rating_points_snapshot,rank_tier_snapshot,registered_at) VALUES(@team,@t,@u,350,'GOLD',UTC_TIMESTAMP(6))",("@team",pendingId),("@t",f.Tournament),("@u",f.Rosters[0][0]));
            throw new Exception("Database tournament/user unique constraint missing.");
        }catch(MySqlException e)when(e.Number==1062){}
        try
        {
            await sql.ExecuteAsync("INSERT INTO tournament_team_members(tournament_team_id,tournament_id,user_id,rating_points_snapshot,rank_tier_snapshot,registered_at) VALUES(@team,0,@u,350,'GOLD',UTC_TIMESTAMP(6))",("@team",pendingId),("@u",f.Actor));
            throw new Exception("TournamentTeam/Tournament mismatch accepted.");
        }catch(MySqlException e)when(e.Number is 1452 or 1644){}
        Check((await service.ReviewAsync(f.Tournament,pendingId,false,f.Actor)).Status=="REJECTED","Manager rejection failed.");
        await using(var q=new MatchIntegrationRepository(c).Command("SELECT COUNT(*) FROM tournament_teams WHERE tournament_id=@t AND registration_status='APPROVED'",("@t",f.Tournament)))Check(Convert.ToInt32(await q.ExecuteScalarAsync())==8,"Approved count exceeded eight.");
        // Reuse exactly the same teams/users in another tournament of the same sport.
        var today=DateTime.UtcNow.AddHours(7).Date;
        var other=await service.CreateAsync(new(){Name=journal.Parents.Prefix+"_other",SportId=f.Group.SportId,StartDate=today,EndDate=today.AddDays(1),RegistrationStart=today,RegistrationEnd=today},f.Actor);
        journal.Add("tournaments",other);journal.Save(folder);await service.SetStatusAsync(other,"REGISTRATION_OPEN",f.Actor);
        var registration=await service.RegisterAsync(other,f.Teams[0],f.Rosters[0],f.Actor);await Capture(other);await service.ReviewAsync(other,registration.Id,true,f.Actor);await Capture(other);
        Check(!await new TournamentBracketStore(c).GenerateSingleEliminationBracketAsync(other,f.Actor),"Bracket generated while registration open.");
        await service.SetStatusAsync(f.Tournament,"REGISTRATION_CLOSED",f.Actor);
        await Rejected(()=>service.ReviewAsync(f.Tournament,capacity[0]?ninth.Id:f.Registrations[7],true,f.Actor),"Closed registration approved.");
    }
    private async Task FrozenRoster()
    {
        var f=await Create("freeze");await using var c=Context();
        await Rejected(()=>Registration(c).NominateAsync(f.Tournament,f.Registrations[0],[f.Rosters[0][0]],f.Actor),"Approved roster amended.");
        async Task Trigger(string query)
        {try{await c.Database.ExecuteSqlRawAsync(query);throw new Exception("Immutable trigger bypassed.");}catch(MySqlException e)when(e.Number==1644){}}
        await Trigger($"UPDATE tournament_team_members SET rating_points_snapshot=1 WHERE tournament_team_id={f.Registrations[0]}");
        await Trigger($"UPDATE tournament_teams SET roster_count=1 WHERE id={f.Registrations[0]}");
        // Pending invitation is not accepted membership, so it cannot pass nomination.
        var pending=await Create("pending",ready:false);
        await c.TeamMembers.Where(m=>m.TeamId==pending.Teams[0] && m.UserId==pending.Rosters[0][0]).ExecuteUpdateAsync(s=>s.SetProperty(m=>m.Status,"PENDING"));
        await Rejected(()=>Registration(c).ReviewAsync(pending.Tournament,pending.Registrations[0],true,pending.Actor),"Pending member was frozen.");
        await c.TeamMembers.Where(m=>m.TeamId==pending.Teams[0]).ExecuteUpdateAsync(s=>s.SetProperty(m=>m.Status,"ACTIVE"));
        // Negative fixture only: remove its owned enrollment before removing the FK-protected rank.
        await c.UserSeasonEnrollments.Where(e=>e.SeasonId==pending.Group.SeasonId && e.UserId==pending.Rosters[0][0]).ExecuteDeleteAsync();
        await c.UserSportRanks.Where(r=>r.SportId==pending.Group.SportId && r.UserId==pending.Rosters[0][0]).ExecuteDeleteAsync();
        await Rejected(()=>Registration(c).ReviewAsync(pending.Tournament,pending.Registrations[0],true,pending.Actor),"Rankless member was frozen.");
        await c.Users.Where(u=>u.Id==f.Selected[0]).ExecuteUpdateAsync(s=>s.SetProperty(u=>u.Status,UserStatus.Inactive));
        Check(!(await Service(c).StartAsync(f.Match,f.Selected,f.Actor)).Success,"Inactive user started.");
        await c.Users.Where(u=>u.Id==f.Selected[0]).ExecuteUpdateAsync(s=>s.SetProperty(u=>u.Status,UserStatus.Active));
        Check(!(await Service(c).StartAsync(f.Match,[f.Actor,f.Selected[2]],f.Actor)).Success,"Outside roster started.");
        await Start(f);
        await c.TeamMembers.Where(m=>m.TeamId==f.Teams[0] && m.UserId==f.Selected[0]).ExecuteDeleteAsync();
        await c.Users.Where(u=>u.Id==f.Selected[0]).ExecuteUpdateAsync(s=>s.SetProperty(u=>u.Status,UserStatus.Inactive));
        Check((await Result(f,new(1,0))).Success,"Current membership/account rewrote historical result.");
        await Close(f);Check(await Gate(f),"Gate depended on current membership.");
        // Privileged DELETE is outside V1 API; missing historical rows must fail integrity validation.
        await using(var tx=await c.Database.BeginTransactionAsync())
        {
            await c.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM tournament_team_members WHERE tournament_team_id={f.Registrations[0]}");
            var repo=new MatchIntegrationRepository(c);
            Check(!await Service(c).EvidenceValidAsync((await repo.FindAsync(f.Match,false))!,await repo.HistoryAsync(f.Match,default),true),"Missing frozen roster passed integrity.");
            await tx.RollbackAsync();
        }
    }
    private async Task Transactions()
    {
        var f=await Create("race");await Start(f);
        var results=await Task.WhenAll(Result(f,new(1,0)),Result(f,new(1,0)));
        Check(results.Count(r=>r.Code=="Processed")==1 && results.Count(r=>r.Code=="AlreadyProcessed")==1,"Concurrent retry double applied.");
        await Close(f);Check(await Gate(f),"Valid V1 gate failed.");
        await using(var c=Context())
        {
            await c.UserSportRanks.Where(r=>r.SportId==f.Group.SportId && r.UserId==f.Actor).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RankedMatches,7));
            Check(!await Gate(f),"Legacy counters attributed to current season.");
        }
        var closing=await Create("closing");await Start(closing);await Close(closing);
        Check((await Result(closing,new(2,0))).Success,"Started match could not finish in CLOSING.");
        var blocked=(await new TournamentBracketStore(Context()).GetBracketAsync(closing.Tournament)).SelectMany(r=>r.Matches).First(m=>m.Team1Id is not null && m.Id!=closing.Match);
        await using(var c=Context())Check((await Service(c).StartAsync(blocked.Id,[closing.Group.UserIds[8],closing.Group.UserIds[13]],closing.Actor)).Code=="ActiveSeasonRequired","CLOSING allowed new start.");
        foreach(var kind in new[]{"NORMAL","DRAW","FORFEIT","WALKOVER"})
        {
            var rollback=await Create("rollback"+kind);if(kind!="WALKOVER")await Start(rollback);var before=await Ratings(rollback);
            var command=kind switch {
                "NORMAL"=>new MatchResultCommand(1,0),
                "DRAW"=>new(1,1,TieBreakWinnerTeamId:rollback.Registrations[0],TieBreakType:"SHOOTOUT"),
                _=>new(Kind:kind,ForfeitingTeamId:rollback.Registrations[7],Reason:"fixture withdrawal")};
            await using(var c=Context())
            {
                try{await Service(c,new FailAdvance(c)).RecordResultAsync(rollback.Match,command,rollback.Actor);throw new Exception("Fault not injected.");}catch(InjectedFault){}
            }
            var m=await Read(rollback.Match);
            Check(m.Status==(kind=="WALKOVER"?"SCHEDULED":"IN_PROGRESS") && m.AuditedAt is null && m.Kind is null && m.ProcessedAt is null &&
                (await History(rollback.Match)).All(p=>p.Result=="PENDING") && (await Ratings(rollback)).SequenceEqual(before),"Rollback leaked Elo/receipts/result: "+kind);
            var next=await Read(m.NextMatch!.Value);Check(next.Team1 is null && next.Team2 is null,"Rollback leaked advance.");
            await Close(rollback);Check(!await Gate(rollback),"Unprocessed match passed gate.");
        }
        // Close-vs-start is serialized by the same Sport lock; either start binds ACTIVE or it is refused.
        var startRace=await Create("startrace");
        var race=Task.Run(async()=>{await using var c=Context();return await Service(c).StartAsync(startRace.Match,startRace.Selected,startRace.Actor);});
        await Close(startRace);var started=await race;var read=await Read(startRace.Match);
        Check(started.Success?read.SeasonId==startRace.Group.SeasonId && read.StartVersion==2:read.SeasonId is null,"Start/close race corrupted provenance.");
        if(started.Success)Check((await Result(startRace,new(1,0))).Success,"Race-start could not settle.");
    }
    private async Task Security()
    {
        var f=await Create("security",ready:false);await using var c=Context();var service=Registration(c);
        var today=DateTime.UtcNow.AddHours(7).Date;
        var definition=new CreateTournamentRequest{Name=journal.Parents.Prefix+"_invalid",SportId=f.Group.SportId,StartDate=today,EndDate=today,RegistrationStart=today,RegistrationEnd=today};
        definition.StartDate=today.AddDays(-1);
        await Rejected(()=>service.CreateAsync(definition,f.Actor),"Past tournament dates accepted.");
        definition.StartDate=today;definition.BracketType="ROUND_ROBIN";
        await Rejected(()=>service.CreateAsync(definition,f.Actor),"Unsupported bracket accepted.");
        definition.BracketType="SINGLE_ELIMINATION";
        await c.Sports.Where(s=>s.Id==f.Group.SportId).ExecuteUpdateAsync(s=>s.SetProperty(s=>s.Status,"INACTIVE"));
        await Rejected(()=>service.CreateAsync(definition,f.Actor),"Inactive Sport accepted.");
        await c.Sports.Where(s=>s.Id==f.Group.SportId).ExecuteUpdateAsync(s=>s.SetProperty(s=>s.Status,"ACTIVE"));
        await Rejected(()=>service.ReviewAsync(f.Tournament,f.Registrations[0],true,f.Rosters[0][0]),"Owner self-approved.");
        await Rejected(()=>service.NominateAsync(f.Tournament,f.Registrations[0],f.Rosters[0],f.Rosters[7][0]),"Other owner nominated.");
        await Rejected(()=>service.SetStatusAsync(f.Tournament,"ONGOING",f.Actor),"Invalid lifecycle skipped.");
        await Rejected(()=>service.RegisterAsync(f.Tournament,f.Teams[0],f.Rosters[0],0),"Missing actor accepted.");
        var ready=await Create("permissions");Check((await Service(c).StartAsync(ready.Match,ready.Selected,ready.Rosters[0][0])).Code=="Forbidden","Registration claim granted match management.");
        await c.Users.Where(u=>u.Id==ready.Actor).ExecuteUpdateAsync(s=>s.SetProperty(u=>u.Status,UserStatus.Inactive));
        Check((await Service(c).StartAsync(ready.Match,ready.Selected,ready.Actor)).Code=="Forbidden","Inactive DB actor retained authority.");
        await c.Users.Where(u=>u.Id==ready.Actor).ExecuteUpdateAsync(s=>s.SetProperty(u=>u.Status,UserStatus.Active));
        await Start(ready);
        Check((await Service(c).RecordResultAsync(ready.Match,new(1,0),0)).Code=="Forbidden","Fallback actor accepted.");
        Check((await Service(c).RecordResultAsync(ready.Match,new(1,0),ready.Rosters[0][0])).Code=="Forbidden","Owner recorded result.");
        Check((await new TournamentBracketStore(c).RecordResultAsync(ready.Match,1,0,null,ready.Actor)).Success,"Runtime compatibility result path failed.");
        Check((await Read(ready.Match)).PolicyId==TeamEloPolicyV1.Identity,"Runtime bypassed V1 audit.");
        await Close(ready);
        var gate=new UnavailableSeasonMatchCompletionGate();Check(!await gate.IsCompleteAsync(new(ready.Group.SeasonId,ready.Group.SportId,DateTime.UtcNow,DateTime.UtcNow,3)),"Runtime finalize opened.");
        await Rejected(()=>new UserSportRankService(new UserSportRankRepository(c)).ApplyEloChangeAsync(ready.Selected[0],ready.Group.SportId,32),"Manual Elo bypassed season.");
    }
}
internal sealed class InjectedFault:Exception;
internal sealed class FailAdvance(AppDbContext c):MatchIntegrationRepository(c)
{
    public override async Task ExecuteAsync(string sql,params (string Name,object? Value)[] parameters)
    {await base.ExecuteAsync(sql,parameters);if(sql.Contains("SET tournament_team"))throw new InjectedFault();}
}
