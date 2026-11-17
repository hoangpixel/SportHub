using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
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
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services;

namespace SportHub.RankSeasons.Phase8.Verify;

internal static class Phase10HttpPerformance
{
    public static async Task<IReadOnlyList<object>> Run(string cs,Phase8Suite suite,int actor,int sportId,int closedId)
    {
        await suite.Grant(actor); // Exact owned fixture account only; cleanup journals every grant ID.
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{EnvironmentName="Production"});builder.Logging.ClearProviders();builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,0));
        var key=Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?>{{"Jwt:Key",key},{"Jwt:Issuer","Phase10Benchmark"},{"Jwt:Audience","Phase10Client"}});
        builder.Services.AddDbContext<AppDbContext>(o=>o.UseMySQL(cs));builder.Services.AddRankSeasonFinalization();builder.Services.Configure<SeasonLifecycleSchedulerOptions>(o=>o.Enabled=false);
        builder.Services.AddScoped<IUserRepository,UserRepository>();builder.Services.AddScoped<JwtHelper>();builder.Services.AddScoped<CurrentAccountJwtEvents>();builder.Services.AddScoped<ApiExceptionFilter>();builder.Services.AddControllers().AddApplicationPart(typeof(SeasonRankingsController).Assembly);
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o=>{o.EventsType=typeof(CurrentAccountJwtEvents);o.TokenValidationParameters=new(){ValidateIssuer=true,ValidateAudience=true,ValidateLifetime=true,ValidateIssuerSigningKey=true,ValidIssuer="Phase10Benchmark",ValidAudience="Phase10Client",IssuerSigningKey=new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),ValidAlgorithms=[SecurityAlgorithms.HmacSha256],ClockSkew=TimeSpan.Zero};});
        await using var app=builder.Build();app.UseAuthentication();app.UseAuthorization();app.MapControllers();await app.StartAsync();
        try
        {
            using var client=new HttpClient{BaseAddress=new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single())};
            using(var scope=app.Services.CreateScope())client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",scope.ServiceProvider.GetRequiredService<JwtHelper>().GenerateToken((await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetByIdAsync(actor))!));
            var results=new List<object>();
            foreach(var (name,path) in new[]{("current",$"/api/season-rankings/sports/{sportId}/current"),("closed_page4",$"/api/season-rankings/seasons/{closedId}/leaderboard?page=4"),("own_history","/api/season-rankings/me"),("admin_list",$"/api/rank-seasons?sportId={sportId}"),("readiness_sport",$"/api/rank-seasons/readiness?sportId={sportId}"),("readiness_global","/api/rank-seasons/readiness")})
            {
                using(var warm=await client.GetAsync(path))warm.EnsureSuccessStatusCode();
                var samples=new List<object>();
                for(var i=0;i<5;i++)
                {
                    var watch=Stopwatch.StartNew();using var response=await client.GetAsync(path,HttpCompletionOption.ResponseHeadersRead);var headers=watch.Elapsed.TotalMilliseconds;
                    var bytes=await response.Content.ReadAsByteArrayAsync();watch.Stop();response.EnsureSuccessStatusCode();samples.Add(new{TimeToHeadersMilliseconds=headers,TotalMilliseconds=watch.Elapsed.TotalMilliseconds,PayloadBytes=bytes.Length,Status=(int)response.StatusCode});
                }
                results.Add(new{Name=name,Samples=samples});Console.WriteLine("HTTP MEASURED "+name);
            }
            return results;
        }
        finally{await app.StopAsync();}
    }
}
