using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase4.Verify;

namespace SportHub.RankSeasons.Phase11.Verify;

internal static class Phase11HttpChecks
{
    // Explicit test-host scope; never substitutes for a login-issued expired application token.
    public static async Task ExpiredOnly(string cs,string folder,int ownedActor)
    {
        var target=new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(cs);
        if(target.Database!=ApplicationE2E.Phase143bDatabase||target.Port!=3306||!new[]{"localhost","127.0.0.1","::1"}.Contains(target.Server))throw new InvalidOperationException("Wrong expiration host target.");
        var key=RandomNumberGenerator.GetBytes(64);var signing=new SigningCredentials(new SymmetricSecurityKey(key),SecurityAlgorithms.HmacSha256);
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Production"});builder.Logging.ClearProviders();builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,0));
        builder.Services.AddDbContext<AppDbContext>(o=>o.UseMySQL(cs));builder.Services.AddScoped<IUserRepository,UserRepository>();builder.Services.AddScoped<JwtHelper>();builder.Services.AddScoped<CurrentAccountJwtEvents>();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?>{{"Jwt:Key",Convert.ToBase64String(key)}});
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o=>{o.EventsType=typeof(CurrentAccountJwtEvents);o.TokenValidationParameters=new(){ValidateIssuer=true,ValidateAudience=true,ValidateLifetime=true,ValidateIssuerSigningKey=true,ValidIssuer="ExpirationTestHost",ValidAudience="ExpirationTestClient",IssuerSigningKey=new SymmetricSecurityKey(key),ValidAlgorithms=[SecurityAlgorithms.HmacSha256],ClockSkew=TimeSpan.Zero};});builder.Services.AddAuthorization();
        await using var app=builder.Build();app.UseAuthentication();app.UseAuthorization();app.MapGet("/expired-check",()=>Microsoft.AspNetCore.Http.Results.Ok()).RequireAuthorization();await app.StartAsync();
        try
        {
            using var scope=app.Services.CreateScope();var helper=scope.ServiceProvider.GetRequiredService<JwtHelper>();var user=await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(ownedActor)??throw new InvalidOperationException("Owned actor missing.");
            var claims=new[]{new Claim(ClaimTypes.NameIdentifier,user.Id.ToString()),new Claim("credential_version",helper.CredentialVersion(user))};
            string Token(bool expired)=>new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("ExpirationTestHost","ExpirationTestClient",claims,DateTime.UtcNow.AddHours(-1),expired?DateTime.UtcNow.AddMinutes(-1):DateTime.UtcNow.AddMinutes(5),signing));
            var expired=Token(true);var parts=expired.Split('.');var signature=HMACSHA256.HashData(key,Encoding.ASCII.GetBytes(parts[0]+"."+parts[1]));
            if(!CryptographicOperations.FixedTimeEquals(signature,Base64UrlEncoder.DecodeBytes(parts[2])))throw new InvalidOperationException("Expired token signature invalid.");
            using var client=new HttpClient{BaseAddress=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single())};
            async Task<int> Status(string token){using var request=new HttpRequestMessage(HttpMethod.Get,"/expired-check");request.Headers.Authorization=new("Bearer",token);using var response=await client.SendAsync(request);return(int)response.StatusCode;}
            var valid=await Status(Token(false));var rejected=await Status(expired);
            await File.WriteAllTextAsync(Path.Combine(folder,"jwt-expiration-test-host.json"),JsonSerializer.Serialize(new{Scope="TEST_HOST_ONLY",SignatureVerified=true,ValidateLifetime=true,ClockSkewSeconds=0,ValidStatus=valid,ExpiredStatus=rejected,RealApplicationExpiration="NOT_EXECUTED_FIXED_2H"},FixtureRegistry.Json));
            if(valid!=200||rejected!=401)throw new InvalidOperationException("Expiration host failed.");
        }
        finally{await app.StopAsync();}
    }
    public static async Task Run(string cs,string folder,MatchFixtures journal,Phase11Suite suite)
    {
        var timings=new List<object>();
        var f=await suite.Create("http");var preview=await suite.Preview(f);var clock=await suite.Ended(f.Group.SeasonId);
        var managerOnly=f.Group.UserIds[^1];await suite.Grant(managerOnly,Permissions.ManageRankSeasons);
        foreach(var controlled in new[]{false,true})
        {
            var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Production"});
            builder.Logging.ClearProviders();builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,0));
            var key=Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?>{{"Jwt:Key",key},{"Jwt:Issuer","Phase11Fixture"},{"Jwt:Audience","Phase11Client"},{"EnableFinalize","true"},{"RankSeasons:EnableFinalize","true"}});
            builder.Services.AddSingleton<TimeProvider>(clock);builder.Services.AddDbContext<AppDbContext>(o=>o.UseMySQL(cs).AddInterceptors(new FixtureCommitJournal(journal,folder)));
            builder.Services.AddRankSeasonFinalization();builder.Services.Configure<SeasonLifecycleSchedulerOptions>(o=>o.Enabled=false);builder.Services.AddScoped<IEloRatingService,EloRatingService>();
            if(controlled)
            {
                builder.Services.RemoveAll<ISeasonMatchCompletionGate>();
                builder.Services.AddScoped<ISeasonMatchCompletionGate>(p=>new OwnedCandidateGate(journal,p.GetRequiredService<MatchEvidenceCompletionGate>()));
            }
            builder.Services.AddScoped<IUserRepository,UserRepository>();builder.Services.AddScoped<JwtHelper>();builder.Services.AddScoped<CurrentAccountJwtEvents>();builder.Services.AddScoped<ApiExceptionFilter>();
            builder.Services.AddControllers().AddApplicationPart(typeof(RankSeasonFinalizationController).Assembly);
            builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o=>{
                o.EventsType=typeof(CurrentAccountJwtEvents);o.TokenValidationParameters=new(){ValidateIssuer=true,ValidateAudience=true,ValidateLifetime=true,ValidateIssuerSigningKey=true,ValidIssuer="Phase11Fixture",ValidAudience="Phase11Client",IssuerSigningKey=new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),ValidAlgorithms=[SecurityAlgorithms.HmacSha256],ClockSkew=TimeSpan.Zero};});
            await using var app=builder.Build();app.UseAuthentication();app.UseAuthorization();app.MapControllers();await app.StartAsync();
            try
            {
                using var client=new HttpClient{BaseAddress=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single())};
                async Task<string> Token(int id,bool forged=false)
                {
                    using var scope=app.Services.CreateScope();var user=(await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(id))!;
                    if(forged)user.UserRoles.Add(new(){Role=new(){Name="OWNER",RolePermissions=[new(){Permission=new(){Name=Permissions.ManageRankSeasons}},new(){Permission=new(){Name=Permissions.FinalizeRankSeasons}}]}});
                    return scope.ServiceProvider.GetRequiredService<JwtHelper>().GenerateToken(user);
                }
                async Task<(HttpStatusCode Code,string Json)> Send(HttpMethod method,string path,string? token,object? body=null)
                {
                    using var request=new HttpRequestMessage(method,path);if(token is not null)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
                    request.Headers.Add("X-Enable-Finalize","true");if(body is not null)request.Content=JsonContent.Create(body);
                    var timer=System.Diagnostics.Stopwatch.StartNew();using var response=await client.SendAsync(request);var json=await response.Content.ReadAsStringAsync();timer.Stop();
                    timings.Add(new{Method=method.Method,Route=path.Contains("finalize-preview")?"finalize-preview":"finalize",Status=(int)response.StatusCode,ControlledHost=controlled,ElapsedMs=timer.Elapsed.TotalMilliseconds,PayloadBytes=Encoding.UTF8.GetByteCount(json)});
                    return(response.StatusCode,json);
                }
                var path=$"/api/rank-seasons/{f.Group.SeasonId}";var body=new{expectedVersion=preview.Version,expectedEvidenceFingerprint=preview.EvidenceFingerprint,confirmation=SeasonFinalizationCommand.Acknowledgement};
                var actorToken=await Token(f.Actor);var forged=await Token(f.Selected[0],true);
                var managerToken=await Token(managerOnly);
                suite.Check((await Send(HttpMethod.Get,path+"/finalize-preview",managerToken)).Code==HttpStatusCode.OK&&
                    (await Send(HttpMethod.Post,path+"/finalize",managerToken,body)).Code==HttpStatusCode.Forbidden,"MANAGE permission alone gained finalization rights or lost preview.");
                foreach(var route in new[]{"/finalize-preview","/finalize"})
                {
                    var method=route=="/finalize"?HttpMethod.Post:HttpMethod.Get;
                    suite.Check((await Send(method,path+route,null,method==HttpMethod.Post?body:null)).Code==HttpStatusCode.Unauthorized,"Anonymous finalization API accepted.");
                    suite.Check((await Send(method,path+route,"invalid.jwt",method==HttpMethod.Post?body:null)).Code==HttpStatusCode.Unauthorized,"Invalid JWT accepted.");
                    suite.Check((await Send(method,path+route,forged,method==HttpMethod.Post?body:null)).Code==HttpStatusCode.Forbidden,"Forged OWNER/permission authorized.");
                }
                var expired=new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("Phase11Fixture","Phase11Client",[new Claim(ClaimTypes.NameIdentifier,f.Actor.ToString())],DateTime.UtcNow.AddHours(-1),DateTime.UtcNow.AddMinutes(-1),new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),SecurityAlgorithms.HmacSha256)));
                suite.Check((await Send(HttpMethod.Post,path+"/finalize",expired,body)).Code==HttpStatusCode.Unauthorized,"Expired token accepted.");
                await using(var c=suite.Context())await c.Users.Where(u=>u.Id==f.Actor).ExecuteUpdateAsync(s=>s.SetProperty(u=>u.Status,UserStatus.Inactive));
                suite.Check((await Send(HttpMethod.Post,path+"/finalize",actorToken,body)).Code==HttpStatusCode.Unauthorized,"Inactive actor accepted.");
                await using(var c=suite.Context())await c.Users.Where(u=>u.Id==f.Actor).ExecuteUpdateAsync(s=>s.SetProperty(u=>u.Status,UserStatus.Active));
                var get=await Send(HttpMethod.Get,path+"/finalize-preview?size=1",actorToken);
                using(var json=JsonDocument.Parse(get.Json))suite.Check(get.Code==HttpStatusCode.OK&&json.RootElement.GetProperty("candidateGatePassed").GetBoolean()&&json.RootElement.GetProperty("items").GetArrayLength()==1&&!get.Json.Contains("@example.test"),"Preview HTTP contract/PII failed.");
                suite.Check((await Send(HttpMethod.Get,path+"/finalize-preview?size=101",actorToken)).Code==HttpStatusCode.BadRequest,"Preview unbounded page.");
                suite.Check((await Send(HttpMethod.Post,path+"/finalize",actorToken,new{expectedVersion=0,expectedEvidenceFingerprint="invalid",confirmation="yes"})).Code==HttpStatusCode.BadRequest,"Invalid command accepted.");
                if(!controlled)
                {
                    var result=await Send(HttpMethod.Post,path+"/finalize?EnableFinalize=true",actorToken,body);
                    suite.Check(result.Code==HttpStatusCode.ServiceUnavailable&&result.Json.Contains("PRODUCTION_FINALIZE_UNAVAILABLE"),"Default DI/config/header bypassed unavailable gate.");
                    await using var c=suite.Context();suite.Check(!await c.RankSeasonFinalizationAudits.AnyAsync(a=>a.SeasonId==f.Group.SeasonId)&&!await c.UserSeasonRankResults.AnyAsync(a=>a.SeasonId==f.Group.SeasonId),"Production attempt mutated audit/snapshots.");
                }
                else
                {
                    suite.Check((await Send(HttpMethod.Post,path+"/finalize",actorToken,body with { expectedVersion=preview.Version+1 })).Code==HttpStatusCode.Conflict,"HTTP stale version not 409.");
                    suite.Check((await Send(HttpMethod.Post,path+"/finalize",actorToken,body with { expectedEvidenceFingerprint=new string('0',64) })).Code==HttpStatusCode.Conflict,"HTTP stale fingerprint not 409.");
                    var success=await Send(HttpMethod.Post,path+"/finalize",actorToken,body);suite.Check(success.Code==HttpStatusCode.OK&&success.Json.Contains("Finalized"),"Controlled HTTP finalization failed: "+success.Json);
                    var retry=await Send(HttpMethod.Post,path+"/finalize",actorToken,body);suite.Check(retry.Code==HttpStatusCode.OK&&retry.Json.Contains("AlreadyFinalized"),"HTTP retry not idempotent.");
                    await suite.Revoke(f.Actor);
                    suite.Check((await Send(HttpMethod.Post,path+"/finalize",actorToken,body)).Code==HttpStatusCode.Forbidden,"Revoked current DB permission accepted old JWT.");
                    suite.Check((await Send(HttpMethod.Get,path+"/finalize-preview",actorToken)).Code==HttpStatusCode.OK,"Distinct preview permission removed with finalize grant.");
                }
            }
            finally{await app.StopAsync();}
        }
        await suite.PermissionRaces();
        await System.IO.File.WriteAllTextAsync(System.IO.Path.Combine(folder,"phase13-http-latency.json"),JsonSerializer.Serialize(timings,FixtureRegistry.Json));
    }
}
