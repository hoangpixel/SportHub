using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;

namespace SportHub.RankSeasons.Phase11.Verify;

// Records acknowledged creations and exact natural-key children of those operations.
// Unknown rows are observable, never automatically claimed, even under an owned parent.
internal sealed class E2EFixtureSession(string cs,string folder,ReviewedSchemaPolicy? reviewedPolicy=null,string? approvedBaselineHash=null)
{
    private readonly E2EFixtureOwnership ownership=new();
    private readonly SemaphoreSlim sync=new(1);
    private FixtureBaseline? baseline;
    private string? schema;
    private IReadOnlyList<FixtureRow> rows=[];
    private readonly List<PendingChild> expected=[];
    private readonly List<HarnessOperation> operations=[];
    private readonly List<HarnessAttempt> attempts=[];
    private readonly string runId=Guid.NewGuid().ToString("N");
    private HarnessJournal Journal=>new(Path.Combine(folder,"journal-v3"));
    private HarnessJournalState State()=>new(3,new("localhost",3306,E2EFixtureOwnership.Database),runId,schema!,baseline!.Contents.Select(p=>new BaselineRecord(p.Key,p.Value)).OrderBy(p=>p.Key.Table,StringComparer.Ordinal).ThenBy(p=>p.Key.Id,StringComparer.Ordinal).ToArray(),ownership.Proofs.ToArray(),expected.ToArray(),operations.ToArray(),attempts.ToArray()){ScheduledSeasonIds=scheduled.Order().ToArray()};
    private static bool T(FixtureRow row,string name)=>string.Equals(row.Key.Table,name,StringComparison.OrdinalIgnoreCase);
    private readonly HashSet<int> scheduled=[];
    private static string N(string s)=>s.Replace("_","").ToLowerInvariant();
    private static string? V(FixtureRow r,string c)=>r.Values.SingleOrDefault(p=>N(p.Key)==N(c)).Value;
    private FixtureRow One(string table,int id)=>rows.Single(r=>T(r,table)&&V(r,"id")==id.ToString(CultureInfo.InvariantCulture));
    private FixtureKey Owned(string table,int id)
    {var key=One(table,id).Key;if(!ownership.Owns(key))throw new InvalidOperationException("Operation references an unowned fixture.");return key;}
    private static int I(FixtureRow row,string field)=>int.Parse(V(row,field)!,CultureInfo.InvariantCulture);
    private void Register(FixtureRow row,string operation,IEnumerable<string> identity,params FixtureKey[] parents)
    {
        if(baseline!.Contents.ContainsKey(row.Key))throw new InvalidOperationException("Cannot register a baseline row.");
        var required=identity.ToArray();
        if(required.Any(c=>!row.Values.Keys.Any(k=>N(k)==N(c))))throw new InvalidOperationException("Required creation provenance column is missing.");
        var columns=required.Concat(new[]{"id","createdat","joinedat","enrolledat","archivedat","nominatedat","registeredat","frozenat"})
            .SelectMany(c=>row.Values.Keys.Where(k=>N(k)==N(c))).Distinct().ToArray();
        ownership.Register(row,operation,columns,parents);
    }
    private void Expect(string table,string op,FixtureKey[] parents,params (string,string?)[] fields)
    {expected.Add(new(table,fields.ToDictionary(p=>p.Item1,p=>p.Item2),op,parents));}
    private async Task Read()
    {await using var db=await E2EFixtureStore.OpenAsync(cs);rows=await db.ReadLockedAsync();if(schema is not null&&schema!=db.SchemaHash)throw new InvalidOperationException("Fixture schema changed.");schema=db.SchemaHash;}
    private void Fulfill()
    {
        foreach(var e in expected.ToArray())
        {
            var found=rows.Where(r=>T(r,e.Table)&&e.Fields.All(p=>r.Values.Keys.Any(k=>N(k)==N(p.Key))&&V(r,p.Key)==p.Value)).ToArray();
            if(found.Length>1)throw new InvalidOperationException("Ambiguous generated-child creation provenance.");
            if(found.Length==1){Register(found[0],e.Operation,e.Identity??e.Fields.Keys.ToArray(),e.Parents);expected.Remove(e);}
        }
    }
    internal async Task CaptureBaselineAsync()
    {
        if(File.Exists(Path.Combine(folder,"scenario-registry.json"))||Directory.Exists(Path.Combine(folder,"journal-v3")))throw new InvalidDataException("Existing registry: owner-reviewed reconciliation required; never recapture baseline.");
        if(!HarnessJournalState.Hex(approvedBaselineHash))throw new UnauthorizedAccessException("Stage A owner-approved content baseline seal required before database access.");
        await Read();baseline=FixtureBaseline.Capture(rows);
        var records=State().Baseline;
        var seal=HarnessJournalState.BaselineSeal(records);
        if(seal!=approvedBaselineHash)throw new InvalidDataException("Current baseline differs from approved Stage A content.");
        await Persist();
    }
    internal async Task VerifyStartupAsync()
    {await Read();if(!baseline!.Preserved(rows)||rows.Count!=baseline.Contents.Count)throw new InvalidOperationException("Startup changed the previously approved baseline.");}
    private Task Persist(){Journal.Append(State());return Task.CompletedTask;}
    internal async Task<string> BeginOperationAsync(string kind,string path,object? intent)
    {
        await sync.WaitAsync();try
        {
            var id=Guid.NewGuid().ToString("N");
            var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(intent))));
            operations.Add(new(id,kind,path,hash,"PENDING"));await Persist();return id;
        }finally{sync.Release();}
    }
    internal async Task ConfirmOperationAsync(string id,object receipt)
    {
        await sync.WaitAsync();try
        {
            var index=operations.FindIndex(o=>o.Id==id);if(index<0||operations[index].State!="PENDING")throw new InvalidDataException("Missing pending intent.");
            var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(receipt))));
            operations[index]=operations[index] with{State="CONFIRMED",ReceiptHash=hash,Receipt=JsonSerializer.Serialize(receipt)};await Persist();
        }finally{sync.Release();}
    }
    private HarnessTransactionState Transaction(string kind,FixtureKey[] keys)
    {
        if(State().RecoveryBlocked)throw new InvalidOperationException("Unresolved operations/cleanup: owner reconciliation required before mutation.");
        var id=Guid.NewGuid().ToString("N");attempts.Add(new(id,kind,keys,HarnessTransactionPhase.NOT_STARTED));
        return new(async phase=>{var index=attempts.FindIndex(a=>a.Id==id);attempts[index]=attempts[index] with{Phase=phase};await Persist();},
            recordFailure:async (error,rollback)=>{var index=attempts.FindIndex(a=>a.Id==id);attempts[index]=attempts[index] with{ErrorType=error,RollbackErrorType=rollback};await Persist();});
    }
    internal async Task JournalAsync()
    {
        await sync.WaitAsync();try
        {
            await Read();Fulfill();
            var transport=Path.Combine(folder,"transport-fault-result.json");
            if(File.Exists(transport))
            {
                using var doc=JsonDocument.Parse(await File.ReadAllTextAsync(transport));var p=doc.RootElement;
                if(p.GetProperty("Outcome").GetString()=="Finalized")
                {
                    var season=p.GetProperty("SeasonId").GetInt32();
                    if(rows.Any(r=>T(r,"rankseasons")&&V(r,"id")==season.ToString()))ClaimFinalization(season,p.GetProperty("AuditId").GetInt32(),p.GetProperty("EvidenceFingerprint").GetString()!);
                    else if(!ownership.Proofs.Any(p=>p.Key.Table.Equals("rankseasons",StringComparison.OrdinalIgnoreCase)&&p.Key.Id==JsonSerializer.Serialize(new[]{season.ToString()})))throw new InvalidOperationException("Missing acknowledged Season identity.");
                }
            }
            await Persist();
        }finally{sync.Release();}
    }
    internal async Task RecordSqlCreationAsync(string table,int id)
    {
        await sync.WaitAsync();try
        {
            await Read();var row=One(table,id);FixtureKey[] parents=table switch
            {
                "roles"=>[],
                "rolepermissions"=>[Owned("roles",I(row,"roleid"))],
                "userroles"=>[Owned("users",I(row,"userid")),Owned("roles",I(row,"roleid"))],
                _=>throw new InvalidOperationException("Unregistered direct SQL/EF creation kind.")
            };
            Register(row,"CONTROLLED_INSERT_RETURNED_ID",table=="roles"?["name"]:table=="userroles"?["userid","roleid"]:["roleid","permissionid"],parents);
            await Persist();
        }finally{sync.Release();}
    }
    internal async Task RevokePermissionAsync(int role,string permission)
    {
        await sync.WaitAsync();try
        {
            if(State().RecoveryBlocked)throw new InvalidOperationException("Unresolved journal blocks grant revocation before database access.");
            await using var db=await E2EFixtureStore.OpenAsync(cs,true,reviewedPolicy);rows=await db.ReadLockedAsync();
            if(schema!=db.SchemaHash)throw new InvalidOperationException("Schema changed before owned grant revocation.");
            _=ownership.Plan(E2EFixtureOwnership.Database,baseline!,rows);
            var catalog=rows.Single(r=>T(r,"permissions")&&V(r,"name")==permission);
            var grant=rows.Single(r=>T(r,"rolepermissions")&&V(r,"roleid")==role.ToString()&&V(r,"permissionid")==V(catalog,"id"));
            if(!ownership.Owns(grant.Key))throw new InvalidOperationException("Refuse revocation of an unowned grant.");
            await Transaction("REVOKE_GRANT",[grant.Key]).RunAsync(db,async()=>{await db.DeleteExactAsync(grant.Key);return true;});
        }finally{sync.Release();}
    }
    internal async Task ExpectSchedulerAsync(IEnumerable<int> ids)
    {
        await sync.WaitAsync();try
        {
            await Read();foreach(var id in ids)
            {
                _=Owned("rankseasons",id);scheduled.Add(id);
            }
            await Persist();
        }finally{sync.Release();}
    }
    internal async Task RecordSchedulerReportAsync(JsonElement report)
    {
        if(!report.TryGetProperty("lastTick",out var tick)||tick.ValueKind!=JsonValueKind.Object)return;
        await sync.WaitAsync();try
        {
            await Read();foreach(var item in tick.GetProperty("items").EnumerateArray().Where(i=>i.GetProperty("changed").GetBoolean()))
            {
                var season=item.GetProperty("seasonId").GetInt32();if(!scheduled.Contains(season))continue;
                if(item.GetProperty("outcome").GetString()!="Transitioned")throw new InvalidOperationException("Unacknowledged scheduler creation.");
                var audit=One("rankseasonlifecycleaudits",item.GetProperty("auditId").GetInt32());var version=item.GetProperty("version").GetInt32();
                if(I(audit,"seasonid")!=season||I(audit,"newversion")!=version||I(audit,"previousversion")!=version-1||V(audit,"source")!="SCHEDULER"||V(audit,"actoruserid") is not null)
                    throw new InvalidOperationException("Scheduler audit receipt provenance differs.");
                Register(audit,"WORKER_TRANSITION_RETURNED_AUDIT_ID",["seasonid","sportid","source","newversion","previousversion"],Owned("rankseasons",season));
            }
            await Persist();
        }finally{sync.Release();}
    }
    private void ClaimFinalization(int season,int audit,string evidence)
    {
        var parent=Owned("rankseasons",season);var decision=One("rankseasonfinalizationaudits",audit);
        if(I(decision,"seasonid")!=season||V(decision,"evidencefingerprint")!=evidence||V(decision,"policyid")!=RankSeasonFinalizationAudit.Policy||V(decision,"outcome")!="FINALIZED")throw new InvalidOperationException("Invalid finalization creation receipt.");
        var actor=Owned("users",I(decision,"actoruserid"));
        var snapshots=rows.Where(r=>T(r,"userseasonrankresults")&&V(r,"seasonid")==season.ToString()).ToArray();
        var entities=snapshots.Select(r=>new UserSeasonRankResult(season,I(r,"userid"),I(r,"finalrating"),Enum.Parse<RankTier>(V(r,"finaltier")!),I(r,"finalposition"),I(r,"rankedmatches"),I(r,"wins"),I(r,"losses"),I(r,"draws"),DateTime.SpecifyKind(DateTime.Parse(V(r,"archivedat")!,CultureInfo.InvariantCulture),DateTimeKind.Utc))).ToArray();
        if(snapshots.Length!=I(decision,"snapshotcount")||snapshots.Where((r,i)=>I(r,"nextseasoninitialrating")!=entities[i].NextSeasonInitialRating).Any()||SeasonFinalizationInspector.SnapshotHash(entities)!=V(decision,"snapshotfingerprint"))throw new InvalidOperationException("Generated snapshot count/hash is not sealed by the acknowledged decision.");
        Register(decision,"FINALIZE_API_AUDIT_RECEIPT",["seasonid","sportid","actoruserid","evidencefingerprint","snapshotfingerprint"],parent,actor);
        foreach(var r in snapshots)Register(r,"FINALIZE_SEALED_SNAPSHOT",r.Values.Keys,parent,Owned("users",I(r,"userid")));
    }
    internal async Task RecordApiAsync(string method,string path,object? body,JsonElement result,int actor,bool rankCreated=false)
    {
        if(method=="GET"||result.ValueKind!=JsonValueKind.Object)return;
        await sync.WaitAsync();try
        {
            await Read();var b=JsonSerializer.SerializeToElement(body);string? B(string k)=>b.ValueKind==JsonValueKind.Object&&b.TryGetProperty(k,out var v)?v.ToString():null;
            int Id(string k="id")=>result.GetProperty(k).GetInt32();
            void Root(string table,int id,string[] fields,params FixtureKey[] parents)
            {var r=One(table,id);Register(r,"API_ACKNOWLEDGED_"+method+"_"+path,fields,parents);}
            if(path=="auth/register")
            {
                var id=Id();var r=One("users",id);if(V(r,"username")!=B("username")||V(r,"email")!=B("email"))throw new InvalidOperationException("Registration receipt differs from creation intent.");
                Root("users",id,["username","email"]);var user=Owned("users",id);
                Expect("userprofiles","REGISTER_PROFILE",[user],("userid",id.ToString()),("fullname",B("fullName")));
                var role=rows.Single(x=>T(x,"roles")&&V(x,"name")=="USER");Expect("userroles","REGISTER_DEFAULT_ROLE",[user],("userid",id.ToString()),("roleid",V(role,"id")));
            }
            else if(path=="admin/sports")Root("sports",Id(),["name"]);
            else if(path=="teams")
            {
                Root("teams",Id(),["name","sportid","owneruserid"],Owned("users",actor),Owned("sports",int.Parse(B("sportId")!)));
                Expect("teammembers","CREATE_OWNER_MEMBERSHIP",[Owned("teams",Id()),Owned("users",actor)],("teamid",Id().ToString()),("userid",actor.ToString()),("teamrole","OWNER"));
            }
            else if(path=="tournaments")Root("tournaments",Id(),["name","sportid","createdby"],Owned("sports",int.Parse(B("sportId")!)),Owned("users",actor));
            else if(path=="rank-seasons")
            {
                Root("rankseasons",Id("seasonId"),["name","sportid","seasonnumber"],Owned("sports",int.Parse(B("sportId")!)));
                Root("rankseasonlifecycleaudits",Id("auditId"),["seasonid","sportid","actoruserid","source","newversion","previousversion","newstatus","previousstatus"],Owned("rankseasons",Id("seasonId")),Owned("users",actor));
            }
            else if(Regex.Match(path,@"^tournaments/(\d+)/registrations$") is {Success:true} registration)
            {
                var tournament=int.Parse(registration.Groups[1].Value);var team=int.Parse(B("teamId")!);Root("tournament_teams",Id(),["tournamentid","teamid"],Owned("tournaments",tournament),Owned("teams",team));
                foreach(var user in b.GetProperty("userIds").EnumerateArray().Select(x=>x.GetInt32()))Expect("tournament_roster_nominations","REGISTER_NOMINATION",[Owned("tournament_teams",Id()),Owned("users",user)],("tournamentteamid",Id().ToString()),("userid",user.ToString()),("nominatedby",actor.ToString()));
            }
            else if(Regex.Match(path,@"^tournaments/\d+/registrations/(\d+)/review$") is {Success:true} review&&b.GetProperty("approve").GetBoolean())
            {
                var id=int.Parse(review.Groups[1].Value);var reg=One("tournament_teams",id);var nominated=rows.Where(r=>T(r,"tournament_roster_nominations")&&V(r,"tournamentteamid")==id.ToString()&&ownership.Owns(r.Key)).ToArray();
                var frozen=rows.Where(r=>T(r,"tournament_team_members")&&V(r,"tournamentteamid")==id.ToString()).ToArray();
                if(nominated.Length!=frozen.Length||frozen.Length!=I(reg,"rostercount")||frozen.Any(r=>V(r,"tournamentid")!=V(reg,"tournamentid"))||TournamentRosterIntegrity.Hash(frozen.Select(r=>(I(r,"userid"),I(r,"ratingpointssnapshot"),V(r,"ranktiersnapshot")!)))!=V(reg,"rosterhash"))throw new InvalidOperationException("Frozen roster provenance is inconsistent.");
                foreach(var n in nominated)Expect("tournament_team_members","APPROVED_ROSTER_SEAL",[Owned("tournament_teams",id),Owned("users",I(n,"userid"))],("tournamentteamid",id.ToString()),("tournamentid",V(reg,"tournamentid")),("userid",V(n,"userid")));
            }
            else if(Regex.Match(path,@"^tournaments/(\d+)/bracket/generate$") is {Success:true} bracket)
            {
                var id=int.Parse(bracket.Groups[1].Value);var tournament=Owned("tournaments",id);
                var rounds=rows.Where(r=>T(r,"tournament_rounds")&&V(r,"tournamentid")==id.ToString()).ToArray();
                var matches=rows.Where(r=>T(r,"matches")&&V(r,"tournamentid")==id.ToString()).ToArray();
                if(rounds.Length!=3||matches.Length!=7)throw new InvalidOperationException("Acknowledged fixed bracket has unexpected children.");
                foreach(var number in new[]{1,2,3})
                {
                    var round=rounds.Single(r=>I(r,"roundnumber")==number);Register(round,"BRACKET_ROUND_SLOT",["tournamentid","roundnumber"],tournament);
                    for(var slot=1;slot<=(number==1?4:number==2?2:1);slot++)Register(matches.Single(r=>V(r,"roundid")==V(round,"id")&&I(r,"matchnumber")==slot),"BRACKET_MATCH_SLOT",["tournamentid","roundid","matchnumber"],tournament,round.Key);
                }
            }
            else if(Regex.Match(path,@"^user-sport-ranks/me/sports/(\d+)$") is {Success:true} rank)
            {
                if(!rankCreated)throw new InvalidOperationException("Rank creation was not acknowledged as new; preserve any foreign/pre-existing row.");
                var sport=int.Parse(rank.Groups[1].Value);var r=One("usersportranks",Id());
                if(I(r,"userid")!=actor||I(r,"sportid")!=sport)throw new InvalidOperationException("Returned rank identity does not match the request.");
                Register(r,"CREATE_RANK_RETURNED_ID_AND_CREATION_RECEIPT",["userid","sportid"],Owned("users",actor),Owned("sports",sport));
                foreach(var s in rows.Where(r=>T(r,"rankseasons")&&ownership.Owns(r.Key)&&V(r,"sportid")==sport.ToString()&&V(r,"status")=="ACTIVE"))Enrollment(s,r,"NEW_RANK");
            }
            else if(Regex.Match(path,@"^matches/(\d+)/start$") is {Success:true} start)
            {
                var id=int.Parse(start.Groups[1].Value);var match=Owned("matches",id);var m=One("matches",id);var users=b.GetProperty("userIds").EnumerateArray().Select(v=>v.GetInt32()).ToArray();
                if(V(m,"status")!="IN_PROGRESS"||I(m,"startedby")!=actor||I(m,"startrostercount")!=users.Length)throw new InvalidOperationException("Start acknowledgement differs from persisted operation.");
                if(rows.Count(r=>T(r,"match_participants")&&V(r,"matchid")==id.ToString())!=users.Length)throw new InvalidOperationException("Unexpected start receipt population.");
                foreach(var user in users)
                {
                    var frozen=rows.Single(r=>T(r,"tournament_team_members")&&V(r,"userid")==user.ToString()&&ownership.Owns(r.Key)&&(V(r,"tournamentteamid")==V(m,"tournamentteam1id")||V(r,"tournamentteamid")==V(m,"tournamentteam2id")));
                    var fields=new Dictionary<string,string?>{{"matchid",id.ToString()},{"userid",user.ToString()},{"tournamentteamid",V(frozen,"tournamentteamid")},{"createdat",V(m,"actualstartat")},{"result","PENDING"},{"ratingchange","0"},{"ratingbefore",null},{"ratingafter",null}};
                    expected.Add(new("match_participants",fields,"ACKNOWLEDGED_SELECTED_START_PLAYER",[match,Owned("users",user),Owned("tournament_teams",I(frozen,"tournamentteamid"))],["matchid","userid","tournamentteamid","createdat"]));
                }
            }
            else if(Regex.Match(path,@"^rank-seasons/(\d+)/(activate|close|void|finalize)$") is {Success:true} seasonAction)
            {
                var id=int.Parse(seasonAction.Groups[1].Value);var action=seasonAction.Groups[2].Value;var parent=Owned("rankseasons",id);
                var code=result.GetProperty("code").GetString();
                if(action=="finalize"&&code=="Finalized")ClaimFinalization(id,Id("auditId"),B("expectedEvidenceFingerprint")!);
                else if(action!="finalize"&&(code is "Transitioned" or "Voided")&&result.TryGetProperty("auditId",out var audit)&&audit.ValueKind==JsonValueKind.Number)
                    Root(action=="void"?"rankseasonvoidaudits":"rankseasonlifecycleaudits",audit.GetInt32(),action=="void"?["seasonid","sportid","actoruserid","previousversion","policyid","reason","evidencefingerprint","voidedat"]:["seasonid","sportid","actoruserid","source","newversion","previousversion","newstatus","previousstatus"],parent,Owned("users",actor));
                if(action=="activate"&&code=="Transitioned")foreach(var r in rows.Where(r=>T(r,"usersportranks")&&ownership.Owns(r.Key)&&V(r,"sportid")==V(One("rankseasons",id),"sportid")))Enrollment(One("rankseasons",id),r,I(r,"rankedmatches")==0?"FRESH_START":"LEGACY_CARRY_FORWARD");
            }
            Fulfill();await Persist();
        }finally{sync.Release();}
    }
    private void Enrollment(FixtureRow season,FixtureRow rank,string source)=>Expect("userseasonenrollments","ACTIVATION_OR_NEW_RANK_BASELINE",[season.Key,rank.Key,Owned("users",I(rank,"userid"))],
        ("seasonid",V(season,"id")),("userid",V(rank,"userid")),("sportid",V(rank,"sportid")),("usersportrankid",V(rank,"id")),("activationversion",V(season,"version")),("enrollmentsource",source),
        ("initialrating",V(rank,"ratingpoints")),("initialranktier",V(rank,"ranktier")),("baselinerankedmatches",V(rank,"rankedmatches")),("baselinewins",V(rank,"wins")),("baselinelosses",V(rank,"losses")),("baselinedraws",V(rank,"draws")));
    internal async Task CleanupAsync()
    {
        var attempt=Guid.NewGuid().ToString("N");bool? baselineIds=null,baselineContent=null;var attempted=false;HarnessTransactionState? transactionState=null;
        async Task Report(object value)
        {
            var json=JsonSerializer.Serialize(value);
            HarnessJournal.AtomicArtifact(Path.Combine(folder,"cleanup-attempt-"+attempt+".json"),json);
        }
        try{await JournalAsync();}
        catch(Exception original){try{await Report(new{Version=3,Verified=false,Blocked=true,CleanupAttempted=false,CommitOutcome="NOT_STARTED",ErrorType=original.GetType().FullName,RecoveryRegistry="journal-v3"});}catch{original.Data["ReportFailure"]="PRESERVE_ARTIFACTS";}throw;}
        await sync.WaitAsync();try
        {
            if(State().RecoveryBlocked)throw new InvalidOperationException("Unresolved journal blocks cleanup before database access.");
            await using var db=await E2EFixtureStore.OpenAsync(cs,true,reviewedPolicy);
            var current=await db.ReadLockedAsync();baselineIds=baseline!.Contents.Keys.All(k=>current.Any(r=>r.Key==k));baselineContent=baseline.Preserved(current);
            if(db.SchemaHash!=schema)throw new InvalidOperationException("Schema changed before cleanup.");
            attempted=true;
            var plan=ownership.Plan(E2EFixtureOwnership.Database,baseline,current);
            transactionState=Transaction("CLEANUP",plan.DeleteOrder.ToArray());
            var result=await ownership.CleanupAsync(E2EFixtureOwnership.Database,baseline,db,transactionState);
            await Report(new{Version=3,Verified=result.Committed&&result.BaselineContentPreserved&&result.DatabaseRestoredToBaseline,Result=result,ProtectedDatabasesPreserved="SEPARATE_PROTECTED_SNAPSHOT_COMPARISON"});
            if(!result.DatabaseRestoredToBaseline)throw new UnownedRowsPreservedException();
        }
        catch(UnownedRowsPreservedException){throw new InvalidOperationException("Unowned records preserved; database is not fully restored to baseline. Review registry.");}
        catch(Exception original)
        {
            try{await Report(new{Version=3,Verified=false,Blocked=true,CleanupAttempted=attempted,CommitOutcome=(transactionState?.Phase??HarnessTransactionPhase.NOT_STARTED).ToString(),ErrorType=original.GetType().FullName,
                BaselineIdsPreservedAtPreflight=baselineIds,BaselineContentPreservedAtPreflight=baselineContent,RecoveryRegistry="journal-v3"});}catch{original.Data["ReportFailure"]="PRESERVE_ARTIFACTS";}
            throw;
        }
        finally{sync.Release();}
    }
    private sealed class UnownedRowsPreservedException:Exception;
}
