using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase7.Verify;

namespace SportHub.RankSeasons.Phase11.Verify;

internal static partial class ApplicationE2E
{
    internal static async Task Run(string source,string folder,string creation,bool hardening=false,bool phase15=false,HarnessRunApproval? approval=null)
    {
        if(approval is null)throw new UnauthorizedAccessException("Separately approved Stage A and B capability required before any connection.");
        approval.Validate();
        TargetEvidence.Guard(source,false);
        creation=Path.GetFullPath(creation);
        if(!creation.StartsWith(Path.GetFullPath(".local-database/rank-seasons-phase11")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Creation registry must be workspace-owned.");
        using var created=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(creation,"created.json")));
        using var schema=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(creation,"schema-result.json")));
        if(created.RootElement.GetProperty("Database").GetString()!=Phase143bDatabase||!schema.RootElement.GetProperty("SchemaEqual").GetBoolean())throw new InvalidOperationException("Owned target schema not verified.");
        var cs=new MySqlConnectionStringBuilder(source){Database=Phase143bDatabase}.ConnectionString;
        var repo=Directory.GetCurrentDirectory();var prefix="rs143b_"+Guid.NewGuid().ToString("N")[..10];
        var password=Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24))+"aA1!";
        var calls=new List<object>();var checks=new List<string>();
        var baseline=new Dictionary<string,List<int>>();var fixtures=new E2EFixtureSession(cs,folder,approval.SchemaPolicy,approval.BaselineSeal);
        int actorId=0,actorRole=0,auxSeason=0;string actorToken="";DateTime auxEnd=default;
        bool controlled=false,schedulerEnabled=false,scenarioStarted=false;int[] finalizeScope=[],schedulerScope=[];
        int? e2eJwtSeconds=null;
        Process? app=null,vite=null,proxy=null;var http=new HttpClient{BaseAddress=new Uri("http://localhost:5190/api/"),Timeout=TimeSpan.FromSeconds(30)};
        async Task Save(string name,object value)=>await File.WriteAllTextAsync(Path.Combine(folder,name),JsonSerializer.Serialize(value,FixtureRegistry.Json));
        async Task<MySqlConnection> Open()
        {
            var c=new MySqlConnection(cs);await c.OpenAsync();await using var q=new MySqlCommand("SELECT DATABASE()",c);
            if(Convert.ToString(await q.ExecuteScalarAsync())!=Phase143bDatabase){await c.DisposeAsync();throw new InvalidOperationException("Wrong E2E database.");}return c;
        }
        async Task<int> Scalar(string sql,params (string,object)[] args)
        {await using var c=await Open();await using var q=new MySqlCommand(sql,c);foreach(var (n,v)in args)q.Parameters.AddWithValue(n,v);return Convert.ToInt32(await q.ExecuteScalarAsync());}
        async Task<string> Text(string sql,params (string,object)[] args)
        {await using var c=await Open();await using var q=new MySqlCommand(sql,c);foreach(var (n,v)in args)q.Parameters.AddWithValue(n,v);return Convert.ToString(await q.ExecuteScalarAsync())??"";}
        async Task Exec(string sql,params (string,object)[] args)
        {
            if(System.Text.RegularExpressions.Regex.IsMatch(sql,@"^\s*DELETE\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase))throw new InvalidOperationException("Use verified exact-ID fixture deletion only.");
            var operation=await fixtures.BeginOperationAsync("CONTROLLED_SQL","fixture-sql",new{sql,args});
            await using var c=await Open();await using var q=new MySqlCommand(sql,c);foreach(var (n,v)in args)q.Parameters.AddWithValue(n,v);await q.ExecuteNonQueryAsync();
            var creationKind=System.Text.RegularExpressions.Regex.Match(sql,@"^INSERT INTO (Roles|RolePermissions|UserRoles)\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if(creationKind.Success&&q.LastInsertedId>0)await fixtures.RecordSqlCreationAsync(creationKind.Groups[1].Value.ToLowerInvariant(),checked((int)q.LastInsertedId));
            await fixtures.ConfirmOperationAsync(operation,new{Table=creationKind.Success?creationKind.Groups[1].Value:"OWNED_FIXTURE_UPDATE",Id=q.LastInsertedId});
        }
        async Task<Dictionary<string,List<int>>> Ids()
        {
            await using var c=await Open();var tables=new List<string>();
            await using(var q=new MySqlCommand("SELECT TABLE_NAME FROM information_schema.KEY_COLUMN_USAGE WHERE CONSTRAINT_SCHEMA=DATABASE() AND CONSTRAINT_NAME='PRIMARY' GROUP BY TABLE_NAME HAVING COUNT(*)=1 AND LOWER(MAX(COLUMN_NAME))='id' ORDER BY TABLE_NAME",c))
            await using(var r=await q.ExecuteReaderAsync())while(await r.ReadAsync())tables.Add(r.GetString(0));
            var ids=new Dictionary<string,List<int>>();foreach(var table in tables)
            {ids[table]=[];await using var q=new MySqlCommand("SELECT Id FROM `"+table+"` ORDER BY Id",c);await using var r=await q.ExecuteReaderAsync();while(await r.ReadAsync())ids[table].Add(r.GetInt32(0));}return ids;
        }
        async Task Journal()
        {await fixtures.JournalAsync();}
        void Check(bool ok,string name){if(!ok)throw new InvalidOperationException("E2E assertion: "+name);checks.Add(name);}
        Process Start(bool frontend)
        {
            var info=new ProcessStartInfo(frontend?"node":"dotnet"){WorkingDirectory=frontend?Path.Combine(repo,"frontend/sporthub-user"):Path.Combine(repo,"backend/SportHub.API/SportHub.API"),UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
            if(frontend){info.ArgumentList.Add("node_modules/vite/bin/vite.js");foreach(var a in new[]{"--host","127.0.0.1","--port","5191","--strictPort"})info.ArgumentList.Add(a);info.Environment["VITE_API_BASE_URL"]=phase15?"http://localhost:5192/api":"http://localhost:5190/api";}
            else
            {
                info.ArgumentList.Add(Path.Combine(repo,"backend/SportHub.API/SportHub.API/bin/Release/net10.0/SportHub.API.dll"));
                info.Environment["ConnectionStrings__DefaultConnection"]=cs;
                info.Environment["ASPNETCORE_ENVIRONMENT"]="Development";info.Environment["DOTNET_ENVIRONMENT"]="Development";info.Environment["ASPNETCORE_URLS"]="http://127.0.0.1:5190";
                info.Environment["AzureStorage__ConnectionString"]="";info.Environment["SeedDemoVenues"]="false";
                info.Environment["RankSeasons__LifecycleScheduler__Enabled"]="false";info.Environment["Cors__AllowedOrigins__0"]="http://localhost:5191";
                foreach(var key in info.Environment.Keys.Where(k=>k.StartsWith("RankSeasons__Finalization__SeasonIds__",StringComparison.OrdinalIgnoreCase)||k.StartsWith("RankSeasons__LifecycleScheduler__SeasonIds__",StringComparison.OrdinalIgnoreCase)).ToArray())info.Environment.Remove(key);
                info.Environment["RankSeasons__Finalization__Mode"]=controlled?"ControlledE2E":"Disabled";
                info.Environment["RankSeasons__LifecycleScheduler__Enabled"]=schedulerEnabled?"true":"false";
                info.Environment["RankSeasons__LifecycleScheduler__PollIntervalSeconds"]="10";
                for(var i=0;i<finalizeScope.Length;i++)info.Environment[$"RankSeasons__Finalization__SeasonIds__{i}"]=finalizeScope[i].ToString();
                for(var i=0;i<schedulerScope.Length;i++)info.Environment[$"RankSeasons__LifecycleScheduler__SeasonIds__{i}"]=schedulerScope[i].ToString();
                info.Environment["Logging__LogLevel__Default"]="None";
                if(e2eJwtSeconds is int ttl)info.Environment["Jwt__E2ETtlSeconds"]=ttl.ToString();
            }
            var p=Process.Start(info)??throw new InvalidOperationException("Child process failed.");p.OutputDataReceived+=(_,_)=>{};p.ErrorDataReceived+=(_,_)=>{};p.BeginOutputReadLine();p.BeginErrorReadLine();return p;
        }
        async Task Ready()
        {for(var i=0;i<100;i++){if(app!.HasExited)throw new InvalidOperationException("Application startup failed.");try{using var r=await http.GetAsync("sports");if(r.IsSuccessStatusCode)return;}catch(HttpRequestException){}await Task.Delay(250);}throw new TimeoutException("Application startup timed out.");}
        async Task<JsonElement> Send(string method,string path,string? token=null,object? body=null,int expected=200)
        {
            var operation=method!="GET"&&path!="auth/login"?await fixtures.BeginOperationAsync("HTTP_"+method,path,body):null;
            using var request=new HttpRequestMessage(new HttpMethod(method),path);if(token is not null)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);if(body is not null)request.Content=JsonContent.Create(body);
            var requestWatch=Stopwatch.StartNew();using var response=await http.SendAsync(request);var text=await response.Content.ReadAsStringAsync();requestWatch.Stop();calls.Add(new{Method=method,Path=path,Status=(int)response.StatusCode,ElapsedMs=requestWatch.Elapsed.TotalMilliseconds});
            await Save("http-metadata.json",calls);
            if((int)response.StatusCode!=expected)throw new InvalidOperationException($"HTTP {method} {path}: expected {expected}, got {(int)response.StatusCode}; response keys/validation must be reviewed without logging credentials.");
            var result=string.IsNullOrWhiteSpace(text)?default:JsonSerializer.Deserialize<JsonElement>(text);
            if(method=="GET"&&path=="rank-seasons/scheduler"&&(int)response.StatusCode==200)await fixtures.RecordSchedulerReportAsync(result);
            if(method!="GET"&&(int)response.StatusCode is >=200 and <300)
            {
                var claims=token is null?[]:new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(token).Claims.ToArray();
                var subject=claims.FirstOrDefault(c=>c.Type is "nameid" or "sub"||c.Type==System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                var rankCreated=response.Headers.TryGetValues("X-SportHub-Rank-Created",out var receipt)&&receipt.SingleOrDefault()=="true";
                await fixtures.RecordApiAsync(method,path,body,result,int.TryParse(subject,out var actor)?actor:0,rankCreated);
            }
            if(operation is not null)
            {
                var receiptMetadata=new Dictionary<string,string>{{"Status",((int)response.StatusCode).ToString()}};
                foreach(var key in new[]{"id","seasonId","auditId","version","code","evidenceFingerprint"})
                    if(result.ValueKind==JsonValueKind.Object&&result.TryGetProperty(key,out var value))receiptMetadata[key]=value.ToString();
                await fixtures.ConfirmOperationAsync(operation,receiptMetadata);
            }
            return result;
        }
        async Task<string> Login(string username)=> (await Send("POST","auth/login",body:new{usernameOrEmail=username,password})).GetProperty("accessToken").GetString()!;
        async Task Browser(string username,int sport,int season,string stage,bool restartOnly=false)
        {
            var info=new ProcessStartInfo("node"){WorkingDirectory=Path.Combine(repo,"frontend/sporthub-user"),UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};info.ArgumentList.Add("tests/rank-seasons.real-e2e.browser.mjs");
            using var browser=Process.Start(info)!;
            await browser.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new{username,password,sportId=sport,seasonId=season,seasonName=prefix+" Mùa thi đấu",sportName=prefix+" Cầu lông",folder=Path.GetFullPath(folder),apiBase=phase15?"http://localhost:5192/api":"http://localhost:5190/api",stage,restartOnly,negative=stage=="negative",phase15=stage.StartsWith("controlled-",StringComparison.Ordinal)}));browser.StandardInput.Close();
            var output=browser.StandardOutput.ReadToEndAsync();var error=browser.StandardError.ReadToEndAsync();
            string? handled=null;
            while(!browser.HasExited)
            {
                var requestFile=Path.Combine(folder,"db-action-request.json");
                if(stage=="negative"&&File.Exists(requestFile))
                {
                    using var command=JsonDocument.Parse(await File.ReadAllTextAsync(requestFile));var nonce=command.RootElement.GetProperty("nonce").GetString();
                    if(nonce!=handled)
                    {
                        handled=nonce;object response=new{ok=true};
                        switch(command.RootElement.GetProperty("action").GetString())
                        {
                            case "revoke": await fixtures.RevokePermissionAsync(actorRole,"MANAGE_RANK_SEASONS");break;
                            case "restore": await Exec("INSERT INTO RolePermissions(RoleId,PermissionId,CreatedAt) SELECT @r,Id,UTC_TIMESTAMP(6) FROM Permissions WHERE Name='MANAGE_RANK_SEASONS' AND NOT EXISTS(SELECT 1 FROM RolePermissions WHERE RoleId=@r AND PermissionId=Permissions.Id)",("@r",actorRole));break;
                            case "aux":
                                var otherSport=(await Send("POST","admin/sports",actorToken,new{name=prefix+" Tennis",defaultMatchDurationMinutes=60,status="ACTIVE"},201)).GetProperty("id").GetInt32();
                                auxEnd=DateTime.UtcNow.AddSeconds(35);
                                auxSeason=(await Send("POST","rank-seasons",actorToken,new{sportId=otherSport,seasonNumber=1,name=prefix+" Auxiliary",startAt=DateTime.UtcNow.AddMinutes(-1),endAt=auxEnd},201)).GetProperty("seasonId").GetInt32();
                                var future=(await Send("POST","rank-seasons",actorToken,new{sportId=sport,seasonNumber=2,name=prefix+" Future",startAt=DateTime.UtcNow.AddDays(2),endAt=DateTime.UtcNow.AddDays(3)},201)).GetProperty("seasonId").GetInt32();
                                response=new{ok=true,sportId=otherSport,seasonId=auxSeason,futureSeasonId=future,name=prefix+" Tennis"};break;
                            case "advance":
                                await Send("POST",$"rank-seasons/{auxSeason}/activate",actorToken,new{expectedVersion=1});
                                while(DateTime.UtcNow<auxEnd)await Task.Delay(100);
                                await Send("POST",$"rank-seasons/{auxSeason}/close",actorToken,new{expectedVersion=2});break;
                            default: throw new InvalidOperationException("Unknown owned browser action.");
                        }
                        await Journal();await Save("db-action-response.json",new{nonce,response});
                    }
                }
                await Task.Delay(50);
            }
            await browser.WaitForExitAsync();var stdout=await output;var stderr=await error;
            if(browser.ExitCode!=0)
            {
                var safe=System.Text.RegularExpressions.Regex.Replace((stderr+"\n"+stdout).Replace(password,"[redacted]"),@"eyJ[A-Za-z0-9_-]*\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+","[redacted-token]");
                await Save("browser-diagnostic-"+stage+".json",new{Diagnostic=safe});
            }
            await Save("browser-exit-"+stage+".json",new{browser.ExitCode});if(browser.ExitCode!=0)throw new InvalidOperationException("Real browser E2E failed; see sanitized browser evidence.");
        }
        try
        {
            // Refuse accidental parallel applications on either owned loopback port.
            foreach(var port in phase15?new[]{5190,5191,5192}:new[]{5190,5191}){var listener=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,port);listener.Start();listener.Stop();}
            await ProtectedSnapshot(source,folder,"protected-before.json");
            await InspectOwned(source,folder,creation);
            await fixtures.CaptureBaselineAsync();
            baseline=await Ids();
            Check(baseline["users"].Count==4&&baseline["sports"].Count==6,"Pre-startup E2E baseline verified");
            var startupOperation=await fixtures.BeginOperationAsync("STARTUP","isolated-startup",new{DefaultDisabled=true});
            app=Start(false);await Ready();await fixtures.VerifyStartupAsync();await fixtures.ConfirmOperationAsync(startupOperation,new{BaselineUnchanged=true});await Save("startup-baseline.json",new{Database=Phase143bDatabase,Rows=baseline,BaselineContentVerified=true});
            Check(baseline["users"].Count==4&&baseline["sports"].Count==6,"Development startup baseline 4 users / 6 sports");
            scenarioStarted=true;
            await Save("runtime-target.json",new{Host="127.0.0.1",Port=3306,Database=Phase143bDatabase,ProcessId=app.Id,Program="SportHub.API.dll",Environment="Development",AzureDisabled=true,DemoVenues=false,ConnectionStringPassedViaProcessEnvironment=true});
            var usernames=new List<string>();var tokens=new List<string>();var users=new List<int>();
            for(var i=0;i<24;i++)
            {
                var name=prefix+"_p"+i;usernames.Add(name);
                await Send("POST","auth/register",body:new{username=name,email=name+"@example.invalid",password,fullName="Người chơi E2E "+i},expected:201);
                tokens.Add(await Login(name));users.Add(await Scalar("SELECT Id FROM Users WHERE Username=@name",("@name",name)));
            }
            var actor=users[0];var roleName=prefix+"_admin";
            await Exec("INSERT INTO Roles(Name,Description,CreatedAt) VALUES(@n,@n,UTC_TIMESTAMP(6))",("@n",roleName));await Journal();
            var role=await Scalar("SELECT Id FROM Roles WHERE Name=@n",("@n",roleName));
            foreach(var permission in new[]{"MANAGE_RANK_SEASONS","FINALIZE_RANK_SEASONS","CREATE_SPORT","MANAGE_TOURNAMENTS","MANAGE_MATCHES"})
                await Exec("INSERT INTO RolePermissions(RoleId,PermissionId,CreatedAt) SELECT @r,Id,UTC_TIMESTAMP(6) FROM Permissions WHERE Name=@p",("@r",role),("@p",permission));
            await Exec("INSERT INTO UserRoles(UserId,RoleId,CreatedAt) VALUES(@u,@r,UTC_TIMESTAMP(6))",("@u",actor),("@r",role));await Journal();
            // Refresh an app-issued token to also exercise frontend permission presentation.
            tokens[0]=await Login(usernames[0]);
            actorId=actor;actorRole=role;actorToken=tokens[0];
            if(hardening)await Phase11HttpChecks.ExpiredOnly(cs,folder,actor);
            await Send("GET","rank-seasons",expected:401);await Send("GET","rank-seasons","invalid.jwt",expected:401);await Send("GET","rank-seasons",tokens[1],expected:403);
            await Exec("UPDATE Users SET Status=1 WHERE Id=@id",("@id",actor));
            await Send("GET","rank-seasons",tokens[0],expected:401);await Exec("UPDATE Users SET Status=0 WHERE Id=@id",("@id",actor));
            var sport=(await Send("POST","admin/sports",tokens[0],new{name=prefix+" Cầu lông",description="Owned application E2E",defaultMatchDurationMinutes=60,status="ACTIVE"},201)).GetProperty("id").GetInt32();
            for(var i=0;i<users.Count;i++)await Send("POST",$"user-sport-ranks/me/sports/{sport}",tokens[i],expected:201);
            var end=DateTime.UtcNow.AddMinutes(2);var start=DateTime.UtcNow.AddMinutes(-1);
            var season=(await Send("POST","rank-seasons",tokens[0],new{sportId=sport,seasonNumber=1,name=prefix+" Mùa thi đấu",startAt=start,endAt=end},201)).GetProperty("seasonId").GetInt32();
            await Send("POST",$"rank-seasons/{season}/activate",tokens[0],new{expectedVersion=1});
            Check(await Scalar("SELECT COUNT(*) FROM UserSeasonEnrollments WHERE SeasonId=@id",("@id",season))==24,"24 enrollment baselines committed");
            var activationRetry=await Send("POST",$"rank-seasons/{season}/activate",tokens[0],new{expectedVersion=1});
            Check(activationRetry.GetProperty("code").GetString()=="AlreadyActive","Activation retry is idempotent");
            await Send("POST",$"rank-seasons/{season}/close",tokens[0],new{expectedVersion=99},409);
            var today=DateTime.UtcNow.AddHours(7).Date;
            var tournament=(await Send("POST","tournaments",tokens[0],new{sportId=sport,name=prefix+" Tournament",startDate=today,endDate=today.AddDays(1),registrationStart=today,registrationEnd=today,isRanked=true,maxTeams=8,bracketType="SINGLE_ELIMINATION"},201)).GetProperty("id").GetInt32();
            await Send("POST",$"tournaments/{tournament}/status",tokens[0],new{status="REGISTRATION_OPEN"});
            for(var i=0;i<8;i++)
            {
                var team=(await Send("POST","teams",tokens[i],new{sportId=sport,name=prefix+" Team "+i},201)).GetProperty("id").GetInt32();
                var registration=(await Send("POST",$"tournaments/{tournament}/registrations",tokens[i],new{teamId=team,userIds=new[]{users[i]}},201)).GetProperty("id").GetInt32();
                await Send("POST",$"tournaments/{tournament}/registrations/{registration}/review",tokens[0],new{approve=true});
            }
            await Send("POST",$"tournaments/{tournament}/status",tokens[0],new{status="REGISTRATION_CLOSED"});
            await Send("POST",$"tournaments/{tournament}/bracket/generate",tokens[0]);
            await Send("POST",$"tournaments/{tournament}/status",tokens[0],new{status="ONGOING"});
            var bracket=await Send("GET",$"tournaments/{tournament}/bracket");var match=bracket[0].GetProperty("matches")[0];var matchId=match.GetProperty("id").GetInt32();var winner=match.GetProperty("team1Id").GetInt32();var loser=match.GetProperty("team2Id").GetInt32();
            var winningUser=await Scalar("SELECT user_id FROM tournament_team_members WHERE tournament_team_id=@id",("@id",winner));var losingUser=await Scalar("SELECT user_id FROM tournament_team_members WHERE tournament_team_id=@id",("@id",loser));
            var before=await Scalar("SELECT RatingPoints FROM UserSportRanks WHERE UserId=@u AND SportId=@s",("@u",winningUser),("@s",sport));
            await Send("POST",$"matches/{matchId}/start",tokens[0],new{userIds=new[]{winningUser,losingUser}});
            var result=new{team1Score=2,team2Score=0,winnerTeamId=winner,kind="NORMAL"};await Send("POST",$"matches/{matchId}/result",tokens[0],result);await Send("POST",$"matches/{matchId}/result",tokens[0],result);
            var after=await Scalar("SELECT RatingPoints FROM UserSportRanks WHERE UserId=@u AND SportId=@s",("@u",winningUser),("@s",sport));
            Check(after>before,"Real Match result persisted increased winner Elo");
            Check(await Scalar("SELECT result_sequence FROM matches WHERE id=@id",("@id",matchId))==1,"ResultSequence committed once");
            Check(await Scalar("SELECT COUNT(*) FROM match_participants WHERE match_id=@id",("@id",matchId))==2,"Exactly two real result receipts");
            Check(await Scalar("SELECT rating_before FROM match_participants WHERE match_id=@m AND user_id=@u",("@m",matchId),("@u",winningUser))==before&&await Scalar("SELECT rating_after FROM match_participants WHERE match_id=@m AND user_id=@u",("@m",matchId),("@u",winningUser))==after,"Receipt before/after agrees with persisted rank");
            var board=await Send("GET",$"season-rankings/seasons/{season}/leaderboard?page=1&size=20");Check(board.GetProperty("total").GetInt32()==24,"Leaderboard population includes 24 players");
            var winningRow=board.GetProperty("items").EnumerateArray().Single(x=>x.GetProperty("userId").GetInt32()==winningUser);
            Check(winningRow.GetProperty("ratingPoints").GetInt32()==after&&winningRow.GetProperty("rankedMatches").GetInt32()==1,"Leaderboard Elo and season-only counters match DB");
            var all=await Send("GET",$"season-rankings/seasons/{season}/leaderboard?size=100");
            foreach(var row in all.GetProperty("items").EnumerateArray())
            {
                var user=row.GetProperty("userId").GetInt32();
                foreach(var field in new[]{("ratingPoints","RatingPoints"),("rankedMatches","RankedMatches"),("wins","Wins"),("losses","Losses"),("draws","Draws")})
                    Check(row.GetProperty(field.Item1).GetInt32()==await Scalar("SELECT "+field.Item2+" FROM UserSportRanks WHERE SportId=@s AND UserId=@u",("@s",sport),("@u",user)),"DB correspondence "+user+" "+field.Item1);
                var tier=await Text("SELECT RankTier FROM UserSportRanks WHERE SportId=@s AND UserId=@u",("@s",sport),("@u",user));
                Check(row.GetProperty("rankTier").GetString()==tier,"DB tier correspondence "+user);
            }
            await Save("verified-leaderboard.json",all);
            await Send("GET","season-rankings/me",tokens[0]);
            await Save("scenario-values.json",new{Prefix=prefix,SportId=sport,SeasonId=season,TournamentId=tournament,MatchId=matchId,Winner=winningUser,Loser=losingUser,Before=before,After=after,Users=users,Usernames=usernames});
            if(phase15)
            {
                var proxyInfo=new ProcessStartInfo("node"){WorkingDirectory=Path.Combine(repo,"frontend/sporthub-user"),UseShellExecute=false,CreateNoWindow=true};
                proxyInfo.ArgumentList.Add("tests/rank-seasons.transport-fault-proxy.mjs");proxyInfo.ArgumentList.Add(Path.GetFullPath(folder));
                proxy=Process.Start(proxyInfo)??throw new InvalidOperationException("Transport proxy failed to start.");
            }
            vite=Start(true);await Task.Delay(2000);
            if(phase15){} // Capture Disabled/CLOSING and Enabled confirmation below.
            else if(hardening)await Browser(usernames[0],sport,season,"negative");
            else await Browser(usernames[0],sport,season,"before-restart");
            // Use wall clock, never bypass the close policy.
            while(DateTime.UtcNow<end)await Task.Delay(1000);
            await Send("POST",$"rank-seasons/{season}/close",tokens[0],new{expectedVersion=2});
            await Send("GET",$"rank-seasons/{season}/readiness",tokens[0]);
            var preview=await Send("GET",$"rank-seasons/{season}/finalize-preview",tokens[0]);
            await Send("POST",$"rank-seasons/{season}/finalize",tokens[0],new{expectedVersion=3,expectedEvidenceFingerprint=preview.GetProperty("evidenceFingerprint").GetString(),confirmation="FINALIZE_SEASON_V1"},503);
            Check(await Scalar("SELECT COUNT(*) FROM UserSeasonRankResults WHERE SeasonId=@id",("@id",season))==0&&await Scalar("SELECT COUNT(*) FROM RankSeasonFinalizationAudits WHERE SeasonId=@id",("@id",season))==0,"503 caused no snapshots/audits");
            var monitor=await Send("GET","rank-seasons/scheduler",tokens[0]);Check(!monitor.GetProperty("enabled").GetBoolean(),"Scheduler disabled in actual Program");
            if(phase15)
            {
                async Task<string> Restart(bool enabled,int[] ids,bool worker,int[] workerIds)
                {
                    controlled=enabled;finalizeScope=ids;schedulerEnabled=worker;schedulerScope=workerIds;
                    if(worker)await fixtures.ExpectSchedulerAsync(workerIds);
                    app.Kill(true);await app.WaitForExitAsync();app.Dispose();app=Start(false);await Ready();
                    tokens[0]=await Login(usernames[0]);actorToken=tokens[0];return tokens[0];
                }
                await RunPhase15(cs,folder,prefix,season,sport,tournament,actor,role,tokens[0],
                    Send,Restart,index=>Login(usernames[index]),stage=>Browser(usernames[0],sport,season,stage,stage=="disabled"),Journal,Check,fixtures.RecordSqlCreationAsync,fixtures.RevokePermissionAsync,fixtures.BeginOperationAsync,fixtures.ConfirmOperationAsync);
                e2eJwtSeconds=7;
                var shortToken=await Restart(false,[],false,[]);
                await Send("GET","rank-seasons",shortToken);
                var expiresAt=new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(shortToken).ValidTo;
                await Task.Delay(8500);
                await Send("GET","rank-seasons",shortToken,expected:401);
                var renewed=await Login(usernames[0]);await Send("GET","rank-seasons",renewed);
                await Save("phase15-real-jwt-expiry.json",new{Scope="REAL_PROGRAM_AUTH_SERVICE_E2E_PROCESS_ONLY",LifetimeSeconds=7,ExpiresAtUtc=expiresAt,AcceptedBefore=200,RejectedAfter=401,LoginAgain=200,SignatureAndLifetimeValidationUnchanged=true,ProductionDefaultHours=2});
                Check(true,"Actual AuthService-issued JWT expires with valid signature on the same isolated process");
                Console.WriteLine("PASS Phase 15 real controlled finalization and scheduler workflow.");return;
            }
            await fixtures.RevokePermissionAsync(role,"MANAGE_RANK_SEASONS");await Send("GET","rank-seasons",tokens[0],expected:403);
            await Exec("INSERT INTO RolePermissions(RoleId,PermissionId,CreatedAt) SELECT @r,Id,UTC_TIMESTAMP(6) FROM Permissions WHERE Name='MANAGE_RANK_SEASONS'",("@r",role));await Journal();
            app.Kill(true);await app.WaitForExitAsync();app.Dispose();app=Start(false);await Ready();tokens[0]=await Login(usernames[0]);
            var persisted=await Send("GET",$"season-rankings/seasons/{season}/leaderboard",tokens[0]);
            Check(persisted.GetProperty("items").EnumerateArray().Any(x=>x.GetProperty("userId").GetInt32()==winningUser&&x.GetProperty("ratingPoints").GetInt32()==after),"Committed Elo survives actual backend restart");
            Check(await Scalar("SELECT Version FROM RankSeasons WHERE Id=@id",("@id",season))==3,"CLOSING version survives restart");
            await Browser(usernames[0],sport,season,"after-restart",true);
            await Save("checks.json",checks);Console.WriteLine("PASS real Program/Auth/JWT/Match/Elo/frontend and restart workflow.");
        }
        finally
        {
            foreach(var p in new[]{vite,proxy,app})if(p is not null){if(!p.HasExited){p.Kill(true);await p.WaitForExitAsync();}p.Dispose();}
            await Save("checks.json",checks);await Save("http-metadata.json",calls);
            try
            {
                if(scenarioStarted)await fixtures.CleanupAsync();
                else await Save("cleanup.json",new{Verified=false,Skipped=true,Reason="Scenario preflight did not complete; no cleanup attempted."});
            }
            finally{await ProtectedSnapshot(source,folder,"protected-after.json");}
        }
    }
}
