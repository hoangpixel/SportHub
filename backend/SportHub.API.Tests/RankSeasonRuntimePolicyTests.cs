using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class RankSeasonRuntimePolicyTests
{
    private sealed class Host(string name):IHostEnvironment
    {
        public string EnvironmentName {get;set;}=name;
        public string ApplicationName {get;set;}="Test";
        public string ContentRootPath {get;set;}=".";
        public IFileProvider ContentRootFileProvider {get;set;}=new NullFileProvider();
    }
    private static IConfiguration Config(string mode="ControlledE2E",string database="sporthub_rs_e2e_phase143b",string? ids="42")=>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["RankSeasons:Finalization:Mode"]=mode,
            ["RankSeasons:Finalization:SeasonIds:0"]=ids,
            ["ConnectionStrings:DefaultConnection"]=$"Server=localhost;Port=3306;Database={database};User ID=test;Password=synthetic;"
        }).Build();
    [Fact] public void MissingModeDefaultsDisabled()=>Assert.False(new RankSeasonRuntimePolicy(null,null).ControlledEnabled);
    [Theory]
    [InlineData("Development", "localhost", "sporthub_dotnet", "1", "5", true)]
    [InlineData("Production", "localhost", "sporthub_dotnet", "1", "5", false)]
    [InlineData("Development", "remote.example", "arbitrary_db", "1", "5", true)]
    [InlineData("Development", "localhost", "sporthub_db", null, "5", true)]
    [InlineData("Development", "localhost", "sporthub_dotnet", "1", null, true)]
    public void LocalFinalizationAllowsAllSeasonsOnTheCurrentDatabase(
        string environment, string server, string database, string? sportId, string? seasonId, bool allowed)
    {
        var values = new Dictionary<string,string?>
        {
            ["RankSeasons:Finalization:Mode"] = RankSeasonRuntimePolicy.LocalDevelopmentMode,
            ["RankSeasons:Finalization:SportId"] = sportId,
            ["ConnectionStrings:DefaultConnection"] = $"Server={server};Port=3306;Database={database};User ID=test;Password=synthetic;"
        };
        if (seasonId is not null) values["RankSeasons:Finalization:SeasonIds:0"] = seasonId;
        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        if (!allowed)
        {
            Assert.Throws<InvalidOperationException>(() => new RankSeasonRuntimePolicy(config, new Host(environment)));
            return;
        }
        var policy = new RankSeasonRuntimePolicy(config, new Host(environment));
        var gate = new ControlledSeasonCompletionGate(null!, policy, null!);
        Assert.True(gate.Allows(5, 1));
        Assert.True(gate.Allows(6, 1));
        Assert.True(gate.Allows(5, 2));
        Assert.False(gate.Allows(0, 1));
    }
    [Fact] public void ConfiguredTargetRequiresExplicitScope()=>Assert.Contains(42,new RankSeasonRuntimePolicy(Config(),new Host("Development")).SeasonIds);
    [Theory][InlineData("true")][InlineData("1")][InlineData("Enabled")]
    public void InvalidModeNeverEnables(string value)=>Assert.Throws<InvalidOperationException>(()=>new RankSeasonRuntimePolicy(Config(mode:value),new Host("Development")));
    [Theory][InlineData("sporthub")][InlineData("sporthub_rs_e2e")][InlineData("arbitrary_database")]
    public void FormerlyRestrictedTargetsAreAccepted(string value)=>
        Assert.Equal(value,new RankSeasonRuntimePolicy(Config(database:value),new Host("Development")).Database);
    [Fact] public void ControlledModeIsRefusedInProduction()=>Assert.Throws<InvalidOperationException>(()=>new RankSeasonRuntimePolicy(Config(),new Host("Production")));
    [Fact] public void EmptyScopeRefused()=>Assert.ThrowsAny<Exception>(()=>new RankSeasonRuntimePolicy(Config(ids:null),new Host("Development")));
    [Theory][InlineData("remote.example",3306)][InlineData("localhost",3307)]
    public void RemoteServersAndDifferentPortsAreAccepted(string server,int port)
    {
        var c=new ConfigurationBuilder().AddConfiguration(Config()).AddInMemoryCollection(new Dictionary<string,string?>{
            ["ConnectionStrings:DefaultConnection"]=$"Server={server};Port={port};Database=sporthub_rs_e2e_phase143b;User ID=root;Password=synthetic;"
        }).Build();
        RankSeasonRuntimePolicy.ValidateStartup(c,new Host("Development"));
    }
    [Fact] public void ControlledSchedulerRequiresItsOwnExplicitScope()
    {
        IConfiguration C(string? scope,string database="sporthub_rs_e2e_phase143b")=>new ConfigurationBuilder().AddConfiguration(Config(database:database)).AddInMemoryCollection(new Dictionary<string,string?>{
            ["RankSeasons:LifecycleScheduler:Enabled"]="true",["RankSeasons:LifecycleScheduler:SeasonIds:0"]=scope
        }).Build();
        Assert.ThrowsAny<Exception>(()=>RankSeasonRuntimePolicy.ValidateStartup(C(null),new Host("Development")));
        RankSeasonRuntimePolicy.ValidateStartup(C("42"),new Host("Development"));
        RankSeasonRuntimePolicy.ValidateStartup(C("42","sporthub"),new Host("Development"));
        Assert.Throws<InvalidOperationException>(()=>RankSeasonRuntimePolicy.ValidateStartup(C("42"),new Host("Production")));
    }
    [Theory]
    [InlineData("LocalDevelopment", "Development", false)]
    [InlineData("Production", "Production", true)]
    public void GlobalSchedulerIgnoresLegacyScopes(string mode, string environment, bool production)
    {
        var config = new ConfigurationBuilder().AddConfiguration(Config(mode:mode, ids:"legacy"))
            .AddInMemoryCollection(new Dictionary<string,string?>
            {
                ["RankSeasons:LifecycleScheduler:Enabled"]="true",
                ["RankSeasons:LifecycleScheduler:SeasonIds:0"]="legacy",
                ["RankSeasons:Finalization:SportId"]="legacy"
            }).Build();
        RankSeasonRuntimePolicy.ValidateStartup(config,new Host(environment));
        var policy = new RankSeasonRuntimePolicy(config,new Host(environment));
        Assert.True(policy.SchedulerAllowed);
        Assert.Equal(production,policy.ProductionFinalizeEnabled);
        Assert.Empty(policy.SeasonIds);
        Assert.True(policy.Allows(6,7));
        Assert.False(policy.Allows(0,7));
    }
    [Fact] public void DisabledRefusesSchedulerEvenWhenConfigured()
    {
        var config = new ConfigurationBuilder().AddConfiguration(Config(mode:"Disabled"))
            .AddInMemoryCollection(new Dictionary<string,string?> { ["RankSeasons:LifecycleScheduler:Enabled"]="true" }).Build();
        RankSeasonRuntimePolicy.ValidateStartup(config,new Host("Production"));
        Assert.False(new RankSeasonRuntimePolicy(config,new Host("Production")).SchedulerAllowed);
    }
    [Fact] public void ProductionModeRequiresProductionEnvironment() =>
        Assert.Throws<InvalidOperationException>(()=>new RankSeasonRuntimePolicy(Config(mode:"Production"),new Host("Development")));
    [Fact] public void DuplicateOrNonpositiveScopeRefused()
    {
        var duplicate=new ConfigurationBuilder().AddConfiguration(Config()).AddInMemoryCollection(new Dictionary<string,string?>{["RankSeasons:Finalization:SeasonIds:1"]="42"}).Build();
        Assert.Throws<InvalidOperationException>(()=>new RankSeasonRuntimePolicy(duplicate,new Host("Development")));
        Assert.Throws<InvalidOperationException>(()=>new RankSeasonRuntimePolicy(Config(ids:"0"),new Host("Development")));
    }
    [Fact] public void DefaultJwtLifetimeIsUnchanged()=>Assert.Equal(TimeSpan.FromHours(2),SportHub.API.Helpers.JwtConfiguration.TokenLifetime(Config(),new Host("Production")));
    [Fact] public void JwtShortLifetimeIsLimitedToControlledE2EDevelopmentMode()
    {
        IConfiguration C(string db)=>new ConfigurationBuilder().AddConfiguration(Config(database:db)).AddInMemoryCollection(new Dictionary<string,string?>{["Jwt:E2ETtlSeconds"]="7"}).Build();
        Assert.Equal(TimeSpan.FromSeconds(7),SportHub.API.Helpers.JwtConfiguration.TokenLifetime(C("sporthub_rs_e2e_phase143b"),new Host("Development")));
        Assert.Equal(TimeSpan.FromSeconds(7),SportHub.API.Helpers.JwtConfiguration.TokenLifetime(C("sporthub"),new Host("Development")));
        Assert.Throws<InvalidOperationException>(()=>SportHub.API.Helpers.JwtConfiguration.TokenLifetime(C("sporthub_rs_e2e_phase143b"),new Host("Production")));
        var manual=new ConfigurationBuilder().AddConfiguration(Config(mode:"ControlledManualSandbox")).AddInMemoryCollection(new Dictionary<string,string?>{["Jwt:E2ETtlSeconds"]="7"}).Build();
        Assert.Throws<InvalidOperationException>(()=>SportHub.API.Helpers.JwtConfiguration.TokenLifetime(manual,new Host("Development")));
    }
    [Theory][InlineData("0")][InlineData("-1")][InlineData("abc")][InlineData("3600")]
    public void InvalidJwtLifetimeRefused(string value)
    {
        var c=new ConfigurationBuilder().AddConfiguration(Config()).AddInMemoryCollection(new Dictionary<string,string?>{["Jwt:E2ETtlSeconds"]=value}).Build();
        Assert.Throws<InvalidOperationException>(()=>SportHub.API.Helpers.JwtConfiguration.TokenLifetime(c,new Host("Development")));
    }
}
