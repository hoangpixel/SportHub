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
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase4.Verify;

namespace SportHub.RankSeasons.Phase8.Verify;

internal static class Phase8HttpChecks
{
    public static async Task Run(string cs,string folder,MatchFixtures journal,Phase8Suite suite)
    {
        var g=await suite.Group("http");var clock=new TestClock(DateTime.UtcNow);var season=await suite.Season(g.SeasonId);
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Production"});builder.Logging.ClearProviders();builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,0));
        var key=Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?>{{"Jwt:Key",key},{"Jwt:Issuer","Phase8Fixture"},{"Jwt:Audience","Phase8Client"}});
        builder.Services.AddSingleton<TimeProvider>(clock);builder.Services.AddDbContext<AppDbContext>(o=>o.UseMySQL(cs).AddInterceptors(new FixtureCommitJournal(journal,folder)));
        builder.Services.AddRankSeasonFinalization();builder.Services.Configure<SeasonLifecycleSchedulerOptions>(o=>o.Enabled=false);builder.Services.AddScoped<IEloRatingService,EloRatingService>();
        builder.Services.AddScoped<IUserRepository,UserRepository>();builder.Services.AddScoped<JwtHelper>();builder.Services.AddScoped<CurrentAccountJwtEvents>();builder.Services.AddScoped<ApiExceptionFilter>();builder.Services.AddControllers().AddApplicationPart(typeof(RankSeasonsController).Assembly);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o=>{o.EventsType=typeof(CurrentAccountJwtEvents);o.TokenValidationParameters=new(){ValidateIssuer=true,ValidateAudience=true,ValidateLifetime=true,ValidateIssuerSigningKey=true,ValidIssuer="Phase8Fixture",ValidAudience="Phase8Client",IssuerSigningKey=new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),ValidAlgorithms=[SecurityAlgorithms.HmacSha256],ClockSkew=TimeSpan.Zero};});
        await using var app=builder.Build();app.UseAuthentication();app.UseAuthorization();app.MapControllers();await app.StartAsync();
        try
        {
            using var client=new HttpClient{BaseAddress=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single())};
            async Task<string> Token(int id,bool forged=false){using var scope=app.Services.CreateScope();var user=(await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(id))!;if(forged)user.UserRoles.Add(new(){Role=new(){Name="OWNER",RolePermissions=[new(){Permission=new(){Name=Permissions.ManageRankSeasons}}]}});return scope.ServiceProvider.GetRequiredService<JwtHelper>().GenerateToken(user);}
            async Task<(HttpStatusCode Code,string Json)> Send(HttpMethod method,string path,string? token,object? body=null)
            {using var request=new HttpRequestMessage(method,path);if(token is not null)request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);if(body is not null)request.Content=JsonContent.Create(body);using var response=await client.SendAsync(request);return(response.StatusCode,await response.Content.ReadAsStringAsync());}
            var path="/api/rank-seasons";suite.Check((await Send(HttpMethod.Get,path,null)).Code==HttpStatusCode.Unauthorized,"Anonymous list not 401.");suite.Check((await Send(HttpMethod.Get,path,"invalid.jwt")).Code==HttpStatusCode.Unauthorized,"Invalid JWT accepted.");
            suite.Check((await Send(HttpMethod.Get,path,await Token(g.UserIds[1],true))).Code==HttpStatusCode.Forbidden,"Ordinary/forged OWNER gained season administration.");
            var allowed=await Token(g.UserIds[0]);await using(var c=suite.Context())await c.Users.Where(u=>u.Id==g.UserIds[0]).ExecuteUpdateAsync(s=>s.SetProperty(u=>u.Status,UserStatus.Inactive));
            suite.Check((await Send(HttpMethod.Get,"/api/season-rankings/me",allowed)).Code==HttpStatusCode.Unauthorized,"Phase 9 inactive profile actor accepted.");
            suite.Check((await Send(HttpMethod.Get,path,allowed)).Code==HttpStatusCode.Unauthorized,"Inactive JWT actor accepted.");await using(var c=suite.Context())await c.Users.Where(u=>u.Id==g.UserIds[0]).ExecuteUpdateAsync(s=>s.SetProperty(u=>u.Status,UserStatus.Active));
            await using(var c=suite.Context()){var ids=await c.RolePermissions.Where(rp=>rp.Permission.Name==Permissions.ManageRankSeasons && rp.Role.UserRoles.Any(ur=>ur.UserId==g.UserIds[0])).Select(rp=>rp.Id).ToArrayAsync();await c.RolePermissions.Where(rp=>ids.Contains(rp.Id)).ExecuteDeleteAsync();}
            suite.Check((await Send(HttpMethod.Get,path,allowed)).Code==HttpStatusCode.Forbidden,"Revoked permission snapshot accepted.");await suite.Grant(g.UserIds[0]);
            var create=new{sportId=g.SportId,seasonNumber=2,name=journal.Parents.Prefix+"_httpCreated",startAt=season.EndAt,endAt=season.EndAt.AddDays(30)};
            var created=await Send(HttpMethod.Post,path,allowed,create);suite.Check(created.Code==HttpStatusCode.Created,"Authorized create returned "+created.Code+" "+created.Json);
            suite.Check((await Send(HttpMethod.Post,path,allowed,create)).Code==HttpStatusCode.OK,"Create retry not idempotent.");
            suite.Check((await Send(HttpMethod.Get,path+"?sportId="+g.SportId+"&category=upcoming&size=1",allowed)).Code==HttpStatusCode.OK,"Filtered list failed.");
            suite.Check((await Send(HttpMethod.Get,path+"?size=101",allowed)).Code==HttpStatusCode.BadRequest,"Unbounded page allowed.");
            suite.Check((await Send(HttpMethod.Post,path+"/"+g.SeasonId+"/activate",allowed,new{expectedVersion=1})).Code==HttpStatusCode.OK,"Manual activate HTTP failed.");
            suite.Check((await Send(HttpMethod.Post,path+"/"+g.SeasonId+"/close",allowed,new{expectedVersion=2})).Code==HttpStatusCode.Conflict,"Early close accepted.");clock.Set(season.EndAt);
            suite.Check((await Send(HttpMethod.Post,path+"/"+g.SeasonId+"/close",allowed,new{expectedVersion=2})).Code==HttpStatusCode.OK,"Manual close HTTP failed.");
            suite.Check((await Send(HttpMethod.Post,path+"/"+g.SeasonId+"/activate",allowed,new{})).Code==HttpStatusCode.Conflict,"Invalid backward activation accepted.");
            var get=await Send(HttpMethod.Get,path+"/"+g.SeasonId,allowed);using(var json=JsonDocument.Parse(get.Json))suite.Check(get.Code==HttpStatusCode.OK && json.RootElement.GetProperty("season").GetProperty("status").GetString()=="CLOSING" && json.RootElement.GetProperty("lifecycleAudits").GetProperty("total").GetInt32()==2,"Get lifecycle audit/status failed.");
            var readiness=await Send(HttpMethod.Get,path+"/"+g.SeasonId+"/readiness?size=1",allowed);suite.Check(readiness.Code==HttpStatusCode.OK && !readiness.Json.Contains("PasswordHash",StringComparison.OrdinalIgnoreCase) && !readiness.Json.Contains("@example.test",StringComparison.OrdinalIgnoreCase),"Readiness failed or exposed unnecessary PII.");
            var monitor=await Send(HttpMethod.Get,path+"/scheduler",allowed);using(var json=JsonDocument.Parse(monitor.Json))suite.Check(!json.RootElement.GetProperty("enabled").GetBoolean() && !json.RootElement.GetProperty("productionFinalizeEnabled").GetBoolean(),"HTTP monitor enabled scheduler/finalize.");
            suite.Check((await Send(HttpMethod.Get,"/api/season-rankings/me",null)).Code==HttpStatusCode.Unauthorized,"Phase 9 anonymous own history accepted.");
            suite.Check((await Send(HttpMethod.Get,"/api/season-rankings/me","invalid.jwt")).Code==HttpStatusCode.Unauthorized,"Phase 9 invalid own history accepted.");
            var expired=new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("Phase8Fixture","Phase8Client",[new Claim(ClaimTypes.NameIdentifier,g.UserIds[0].ToString()),new Claim("permission",Permissions.ManageRankSeasons)],DateTime.UtcNow.AddHours(-1),DateTime.UtcNow.AddMinutes(-5),new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),SecurityAlgorithms.HmacSha256)));
            suite.Check((await Send(HttpMethod.Get,"/api/season-rankings/me",expired)).Code==HttpStatusCode.Unauthorized && (await Send(HttpMethod.Get,path,expired)).Code==HttpStatusCode.Unauthorized,"Expired signed JWT accepted by profile/admin.");
            var own=await Send(HttpMethod.Get,"/api/season-rankings/me?sportId="+g.SportId+"&userId="+g.UserIds[0],await Token(g.UserIds[1]));
            suite.Check(own.Code==HttpStatusCode.OK && !own.Json.Contains("password",StringComparison.OrdinalIgnoreCase) && !own.Json.Contains("@example.test"),"Phase 9 own profile denied or leaked account data.");
            using(var json=JsonDocument.Parse(own.Json))suite.Check(json.RootElement.GetProperty("total").GetInt32()==0,"Arbitrary query userId impersonated another account.");
            var publicBoard=await Send(HttpMethod.Get,"/api/season-rankings/sports/"+g.SportId+"/current?size=1",null);
            using(var json=JsonDocument.Parse(publicBoard.Json))suite.Check(publicBoard.Code==HttpStatusCode.OK && json.RootElement.GetProperty("dataStatus").GetString()=="PROVISIONAL_CLOSING" && json.RootElement.GetProperty("items").GetArrayLength()==1 && !publicBoard.Json.Contains("enrollmentId"),"Phase 9 public board policy/contract failed.");
            suite.Check((await Send(HttpMethod.Get,"/api/season-rankings/seasons/"+g.SeasonId+"/leaderboard?size=101",null)).Code==HttpStatusCode.BadRequest,"Phase 9 unbounded page accepted.");
            suite.Check((await Send(HttpMethod.Get,"/api/season-rankings/seasons/2147483647/leaderboard",null)).Code==HttpStatusCode.NotFound,"Phase 9 unknown Season not 404.");
            var searchPath="/api/season-rankings/sports/"+g.SportId+"/seasons";
            var seasonSearch=await Send(HttpMethod.Get,searchPath+"?page=1&size=1&search="+Uri.EscapeDataString(season.Name),null);
            using(var json=JsonDocument.Parse(seasonSearch.Json))suite.Check(seasonSearch.Code==HttpStatusCode.OK && json.RootElement.GetProperty("total").GetInt32()==1 && json.RootElement.GetProperty("items")[0].GetProperty("id").GetInt32()==g.SeasonId,"Anonymous Season search contract changed.");
            var noMatches=await Send(HttpMethod.Get,searchPath+"?search="+Uri.EscapeDataString("' OR 1=1 --"),null);
            using(var json=JsonDocument.Parse(noMatches.Json))suite.Check(noMatches.Code==HttpStatusCode.OK && json.RootElement.GetProperty("total").GetInt32()==0,"Public search interpreted SQL-like text.");
            suite.Check((await Send(HttpMethod.Get,searchPath+"?search="+new string('x',151),null)).Code==HttpStatusCode.BadRequest,"Unbounded search accepted by HTTP.");
            suite.Check((await Send(HttpMethod.Get,searchPath+"?page=0",null)).Code==HttpStatusCode.BadRequest && (await Send(HttpMethod.Get,searchPath+"?size=101",null)).Code==HttpStatusCode.BadRequest,"Public search page bounds changed.");
            suite.Check((await Send(HttpMethod.Get,"/api/season-rankings/sports/2147483647/seasons?search=anything",null)).Code==HttpStatusCode.NotFound,"Missing Sport search not 404.");
        }
        finally{await app.StopAsync();}
    }
}
