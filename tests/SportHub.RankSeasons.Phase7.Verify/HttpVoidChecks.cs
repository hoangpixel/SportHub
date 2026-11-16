using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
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

namespace SportHub.RankSeasons.Phase7.Verify;

internal static class HttpVoidChecks
{
    public static async Task Run(string cs,string folder,MatchFixtures journal,Phase7Suite suite,Action<bool,string> check)
    {
        var g=await suite.Group("http",past:true,extra:1);var actor=g.UserIds[0];var ordinary=g.UserIds[1];
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Production"});
        builder.Logging.ClearProviders();builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,0));
        var key=Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?>{{"Jwt:Key",key},{"Jwt:Issuer","Phase7Fixture"},{"Jwt:Audience","Phase7FixtureClient"}});
        builder.Services.AddDbContext<AppDbContext>(o=>o.UseMySQL(cs).AddInterceptors(new FixtureCommitJournal(journal,folder)));
        builder.Services.AddRankSeasonFinalization();builder.Services.AddScoped<IEloRatingService,EloRatingService>();
        builder.Services.Configure<SeasonLifecycleSchedulerOptions>(o=>o.Enabled=false); // Verification host never runs a global scheduler.
        builder.Services.AddScoped<IUserRepository,UserRepository>();builder.Services.AddScoped<JwtHelper>();builder.Services.AddScoped<CurrentAccountJwtEvents>();builder.Services.AddScoped<ApiExceptionFilter>();
        builder.Services.AddControllers().AddApplicationPart(typeof(RankSeasonsController).Assembly);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o=>
        {
            o.EventsType=typeof(CurrentAccountJwtEvents);
            o.TokenValidationParameters=new(){ValidateIssuer=true,ValidateAudience=true,ValidateLifetime=true,ValidateIssuerSigningKey=true,
                ValidIssuer="Phase7Fixture",ValidAudience="Phase7FixtureClient",IssuerSigningKey=new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
                ValidAlgorithms=[SecurityAlgorithms.HmacSha256],ClockSkew=TimeSpan.Zero};
        });
        await using var app=builder.Build();app.UseAuthentication();app.UseAuthorization();app.MapControllers();await app.StartAsync();
        try
        {
            using var client=new HttpClient{BaseAddress=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single())};
            async Task<string> Token(int id,bool forged=false)
            {
                using var scope=app.Services.CreateScope();var user=(await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(id))!;
                if(forged)user.UserRoles.Add(new(){Role=new(){Name="OWNER",RolePermissions=[new(){Permission=new(){Name=Permissions.ManageRankSeasons}}]}});
                return scope.ServiceProvider.GetRequiredService<JwtHelper>().GenerateToken(user);
            }
            async Task<HttpStatusCode> Post(string? token,string reason="HTTP fixture")
            {using var request=new HttpRequestMessage(HttpMethod.Post,$"/api/rank-seasons/{g.SeasonId}/void"){Content=JsonContent.Create(new{reason})};if(token is not null)request.Headers.Authorization=new("Bearer",token);using var response=await client.SendAsync(request);return response.StatusCode;}
            check(await Post(null)==HttpStatusCode.Unauthorized,"Anonymous VOID was not 401.");
            check(await Post("invalid.fixture.token")==HttpStatusCode.Unauthorized,"Invalid JWT accepted.");
            var regular=await Token(ordinary,true);check(await Post(regular)==HttpStatusCode.Forbidden,"Forged OWNER/permission claims bypassed current DB authorization.");
            var allowed=await Token(actor);await using(var c=suite.Context())await c.Users.Where(u=>u.Id==actor).ExecuteUpdateAsync(s=>s.SetProperty(u=>u.Status,UserStatus.Inactive));
            check(await Post(allowed)==HttpStatusCode.Unauthorized,"Inactive actor accepted by JWT events.");
            await using(var c=suite.Context())await c.Users.Where(u=>u.Id==actor).ExecuteUpdateAsync(s=>s.SetProperty(u=>u.Status,UserStatus.Active));
            await using(var c=suite.Context())
            {
                var grants=await c.RolePermissions.Where(rp=>rp.Permission.Name==Permissions.ManageRankSeasons && rp.Role.UserRoles.Any(ur=>ur.UserId==actor)).Select(rp=>rp.Id).ToArrayAsync();
                await c.RolePermissions.Where(rp=>grants.Contains(rp.Id)).ExecuteDeleteAsync();
            }
            check(await Post(allowed)==HttpStatusCode.Forbidden,"Revoked permission in a still-valid JWT was accepted.");
            await suite.Grant(actor,"httpRegrant");
            var blank=await Post(allowed,"   ");check(blank==HttpStatusCode.BadRequest,"Blank reason response was "+blank+", expected 400.");
            check(await Post(allowed)==HttpStatusCode.OK,"Authorized manager could not VOID via HTTP.");
            check(await Post(allowed,"retry changed reason")==HttpStatusCode.OK,"HTTP retry failed.");
            using var get=new HttpRequestMessage(HttpMethod.Get,$"/api/rank-seasons/{g.SeasonId}");get.Headers.Authorization=new AuthenticationHeaderValue("Bearer",allowed);
            using var response=await client.SendAsync(get);var json=await response.Content.ReadAsStringAsync();
            check(response.StatusCode==HttpStatusCode.OK && json.Contains("VOIDED",StringComparison.Ordinal) && json.Contains("HTTP fixture",StringComparison.Ordinal),"Admin historical VOID read is incomplete.");
            await using(var c=suite.Context())check(await c.RankSeasonVoidAudits.CountAsync(a=>a.SeasonId==g.SeasonId)==1,"HTTP retry duplicated audit.");
        }
        finally{await app.StopAsync();}
    }
}
