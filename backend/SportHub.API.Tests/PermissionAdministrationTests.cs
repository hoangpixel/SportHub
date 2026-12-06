using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using SportHub.API.DTOs.Role;
using SportHub.API.DTOs.User;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using Xunit;

namespace SportHub.API.Tests;

public sealed class PermissionAdministrationTests
{
    private static AppDbContext Context()=>new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    [Fact]
    public void CatalogHasExactlyAllConstantsNoDuplicatesAndEveryEndpointPolicyIsRegistered()
    {
        PermissionCatalog.Validate();
        var declared=typeof(Permissions).GetFields().Where(f=>f.IsLiteral&&f.FieldType==typeof(string)).Select(f=>(string)f.GetRawConstantValue()!).ToArray();
        Assert.Equal(47,declared.Length);Assert.Equal(declared.Length,declared.Distinct().Count());Assert.Equal(declared.Order(),Permissions.All.Order());
        foreach(var method in typeof(AdminRolesController).Assembly.GetTypes().Where(t=>typeof(ControllerBase).IsAssignableFrom(t)).SelectMany(t=>t.GetMethods()))
            foreach(var attribute in method.GetCustomAttributes<AuthorizeAttribute>())
                if(attribute.Policy!=null)Assert.True(Permissions.All.Contains(attribute.Policy)||attribute.Policy==SportHub.API.Services.TournamentRegistrationService.RegistrationPolicy,attribute.Policy);
        Assert.NotEqual(Permissions.ManageRankSeasons,Permissions.FinalizeRankSeasons);
    }
    [Fact]
    public async Task FreshAndRepeatedBootstrapGrantAdminAllPermissionsAndMatchRoleDefaults()
    {
        await using var db=Context();var roles=await RoleSeeder.SeedAsync(db);await PermissionSeeder.SeedAsync(db,roles);
        Assert.Equal(4,await db.Roles.CountAsync());Assert.Equal(47,await db.Permissions.CountAsync());
        foreach(var role in await db.Roles.ToListAsync())
        {
            var actual=await db.RolePermissions.Where(r=>r.RoleId==role.Id).Select(r=>r.Permission.Name).ToListAsync();
            Assert.Equal(DefaultRolePermissions.Matrix[role.Name].Order(),actual.Order());if(role.Name=="ADMIN") Assert.Equal(Permissions.All.Order(),actual.Order());
            else { Assert.DoesNotContain(Permissions.FinalizeRankSeasons,actual);Assert.DoesNotContain(Permissions.ManageRankSeasons,actual); }
        }
        var count=await db.RolePermissions.CountAsync();await PermissionSeeder.SeedAsync(db,roles);await PermissionSeeder.SeedAsync(db,await RoleSeeder.SeedAsync(db));
        Assert.Equal(count,await db.RolePermissions.CountAsync());Assert.Equal(47,await db.Permissions.CountAsync());
        Assert.DoesNotContain(Permissions.UpdateUserRoles,DefaultRolePermissions.Matrix["USER"]);Assert.DoesNotContain(Permissions.ManageRolePermissions,DefaultRolePermissions.Matrix["OWNER"]);
    }
    [Fact]
    public async Task BootstrapRepairsAdminGrantsAndCatalogWhilePreservingCustomGrants()
    {
        await using var db=Context();await PermissionSeeder.SeedAsync(db,await RoleSeeder.SeedAsync(db));
        var admin=await db.Roles.SingleAsync(r=>r.Name=="ADMIN");db.RolePermissions.RemoveRange(await db.RolePermissions.Where(rp=>rp.RoleId==admin.Id).ToListAsync());
        var manual=new Role{Name="MANUAL_SEASON_MANAGER"};db.Roles.Add(manual);await db.SaveChangesAsync();
        var finalize=await db.Permissions.SingleAsync(p=>p.Name==Permissions.FinalizeRankSeasons);
        db.RolePermissions.Add(new RolePermission{RoleId=manual.Id,Role=manual,PermissionId=finalize.Id,Permission=finalize});
        db.Permissions.Remove(await db.Permissions.SingleAsync(p=>p.Name==Permissions.ManageRankSeasons));await db.SaveChangesAsync();
        await PermissionSeeder.SeedAsync(db,await RoleSeeder.SeedAsync(db));
        Assert.Equal(Permissions.All.Order(),(await db.RolePermissions.Where(rp=>rp.RoleId==admin.Id).Select(rp=>rp.Permission.Name).ToListAsync()).Order());
        Assert.Single(await db.RolePermissions.Where(rp=>rp.RoleId==manual.Id&&rp.PermissionId==finalize.Id).ToListAsync());Assert.Equal(47,await db.Permissions.CountAsync());
        Assert.Empty(await db.Users.ToListAsync());
    }
    [Theory]
    [InlineData(false,false,"OWNER",401)]
    [InlineData(true,false,"OWNER",403)]
    [InlineData(true,false,"ADMIN",403)]
    [InlineData(true,true,"USER",200)]
    public async Task OfflineAuthorizationPipelineRequiresExactGrantNotRoleFallback(bool signedIn,bool grant,string role,int expected)
    {
        var services=new ServiceCollection();services.AddLogging();services.AddRouting();services.AddPermissionPolicies();services.AddAuthentication("Offline").AddScheme<AuthenticationSchemeOptions,OfflineAuthentication>("Offline",_=>{});
        await using var provider=services.BuildServiceProvider();
        var app=new ApplicationBuilder(provider);app.UseAuthentication();app.UseAuthorization();app.Run(c=>{c.Response.StatusCode=200;return Task.CompletedTask;});
        var http=new DefaultHttpContext{RequestServices=provider};
        if(signedIn)http.User=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim(ClaimTypes.NameIdentifier,"1"),new Claim(ClaimTypes.Role,role)}.Concat(grant?[new Claim("permission",Permissions.ViewRoles)]:[]),"Offline"));
        http.SetEndpoint(new Endpoint(_=>Task.CompletedTask,new EndpointMetadataCollection(new AuthorizeAttribute{Policy=Permissions.ViewRoles}),"offline"));
        await app.Build()(http);Assert.Equal(expected,http.Response.StatusCode);
    }
    [Fact]
    public async Task CurrentGrantRevocationAndSelfUserRoleElevationNeverReachAction()
    {
        await using var db=Context();await Actor(db,Permissions.UpdateUserRoles);
        var request=new UpdateUserRolesRequest{Roles=["ADMIN"]};
        var self=await Invoke(db,typeof(AdminUsersController),"UpdateRoles",1,request,Permissions.UpdateUserRoles);Assert.IsType<ForbidResult>(self);
        Assert.Null(await Invoke(db,typeof(AdminUsersController),"UpdateRoles",2,request,Permissions.UpdateUserRoles));
        db.RolePermissions.RemoveRange(db.RolePermissions);await db.SaveChangesAsync();
        Assert.IsType<ForbidResult>(await Invoke(db,typeof(AdminUsersController),"UpdateRoles",2,request,Permissions.UpdateUserRoles));
    }
    [Fact]
    public async Task CannotAddPermissionsToOwnRoleButAuthorizedOtherRoleChangeCanReachAction()
    {
        await using var db=Context();await Actor(db,Permissions.ManageRolePermissions);
        var request=new UpdateRolePermissionsRequest{Permissions=[Permissions.ManageRolePermissions,Permissions.FinalizeRankSeasons]};
        Assert.IsType<ForbidResult>(await Invoke(db,typeof(AdminRolesController),"UpdateRolePermissions",1,request,Permissions.ManageRolePermissions));
        Assert.Null(await Invoke(db,typeof(AdminRolesController),"UpdateRolePermissions",2,request,Permissions.ManageRolePermissions));
    }
    [Fact]
    public async Task RealRoleServiceAndRepositoryReplaceFullSetWithoutLosingUnchangedCustomPermission()
    {
        await using var db=Context();var role=new Role{Name="CUSTOM"};var p=new Permission{Name="CUSTOM_SAFE_PERMISSION",Description="Owner custom description"};
        role.RolePermissions.Add(new RolePermission{Role=role,Permission=p});db.Roles.Add(role);await db.SaveChangesAsync();
        await PermissionSeeder.SeedAsync(db,[]);
        var service=new SportHub.API.Services.RoleService(new RoleRepository(db),new PermissionRepository(db));
        var updated=await service.UpdateRolePermissionsAsync(role.Id,new UpdateRolePermissionsRequest{Permissions=[p.Name,Permissions.ManageRankSeasons,Permissions.FinalizeRankSeasons]});
        Assert.Equal(new[]{p.Name,Permissions.FinalizeRankSeasons,Permissions.ManageRankSeasons}.Order(),updated!.Permissions.Order());
        Assert.Equal(3,await db.RolePermissions.CountAsync());
        await Assert.ThrowsAsync<ConflictException>(()=>service.UpdateRolePermissionsAsync(role.Id,new UpdateRolePermissionsRequest{Permissions=[p.Name],ExpectedPermissions=[p.Name]}));
        Assert.Equal(3,await db.RolePermissions.CountAsync());
        var catalog=await service.GetAllPermissionsAsync();Assert.Equal("Owner custom description",catalog.Single(x=>x.Name==p.Name).Description);
        Assert.DoesNotContain("Permission:",catalog.Single(x=>x.Name==Permissions.FinalizeRankSeasons).Description!);
        await Assert.ThrowsAsync<ArgumentException>(()=>service.UpdateRolePermissionsAsync(role.Id,new UpdateRolePermissionsRequest{Permissions=["NONEXISTENT_PERMISSION"]}));
    }
    [Fact]
    public async Task StaleExpectedRoleAssignmentsReturnConflictWithoutExecutingAction()
    {
        await using var db=Context();await Actor(db,Permissions.UpdateUserRoles);
        var request=new UpdateUserRolesRequest{Roles=["ADMIN"],ExpectedRoles=["USER"]};
        Assert.IsType<ConflictObjectResult>(await Invoke(db,typeof(AdminUsersController),"UpdateRoles",2,request,Permissions.UpdateUserRoles));
    }
    [Fact]
    public async Task SupportEndpointsRequireAuthenticationAndSeparateReadFromManage()
    {
        // Policy B performs resource-aware authorization in services, rather than legacy broad endpoint policies.
        foreach (var controller in new[] { typeof(SupportChatController), typeof(SupportReadController),
            typeof(SupportAdministrationController), typeof(SupportReplyController), typeof(SupportCreationController),
            typeof(SupportContactGrantsController), typeof(SupportEventHistoryController) })
        {
            Assert.NotNull(controller.GetCustomAttribute<AuthorizeAttribute>());
            Assert.Null(controller.GetCustomAttribute<AllowAnonymousAttribute>());
            Assert.All(controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly),
                method => Assert.Null(method.GetCustomAttribute<AllowAnonymousAttribute>()));
        }
        await using var db = Context(); await Actor(db, Permissions.ViewGeneralSupport);
        (await db.Roles.SingleAsync()).Name = "STAFF";
        db.Conversations.Add(new Conversation { Id = 10, CustomerId = 100 }); await db.SaveChangesAsync();
        var policy = new SportHub.API.Services.SupportAccessPolicy(db, new FakeSupportOwnership());
        Assert.True(await policy.CanViewConversationAsync(1, 10));
        Assert.False(await policy.CanReplyConversationAsync(1, 10));
        Assert.False(await policy.CanManageConversationAsync(1, 10));
        (await db.Permissions.SingleAsync()).Name = Permissions.ManageGeneralSupport; await db.SaveChangesAsync();
        Assert.True(await policy.CanViewConversationAsync(1, 10));
        Assert.True(await policy.CanReplyConversationAsync(1, 10));
        Assert.False(await policy.CanManageConversationAsync(1, 10));
    }
    private static async Task Actor(AppDbContext db,string permission)
    {
        var p=new Permission{Id=1,Name=permission};var role=new Role{Id=1,Name="CUSTOM"};
        role.RolePermissions.Add(new RolePermission{Role=role,RoleId=1,Permission=p,PermissionId=1});
        var actor=new User{Id=1,Username="offline-actor",Status=UserStatus.Active,UserRoles=[new UserRole{Role=role,RoleId=1,UserId=1}]};
        db.Users.Add(actor);await db.SaveChangesAsync();
    }
    private static async Task<IActionResult?> Invoke(AppDbContext db,Type controller,string method,int id,object request,string permission)
    {
        var http=new DefaultHttpContext{User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,"1"),new Claim("permission",permission)],"Offline"))};
        var descriptor=new ControllerActionDescriptor{ControllerTypeInfo=controller.GetTypeInfo(),MethodInfo=controller.GetMethod(method)!};
        var action=new ActionExecutingContext(new ActionContext(http,new RouteData(),descriptor),[],new Dictionary<string,object?>{{"id",id},{"request",request}},new object());
        var called=false;
        await new AccessAdministrationGuard(db).OnActionExecutionAsync(action,()=>{called=true;return Task.FromResult(new ActionExecutedContext(action,[],action.Controller));});
        if(action.Result==null)Assert.True(called);else Assert.False(called);
        return action.Result;
    }
    private sealed class OfflineAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,ILoggerFactory logger,UrlEncoder encoder):AuthenticationHandler<AuthenticationSchemeOptions>(options,logger,encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()=>Task.FromResult(Context.User.Identity?.IsAuthenticated==true?AuthenticateResult.Success(new AuthenticationTicket(Context.User,Scheme.Name)):AuthenticateResult.NoResult());
    }
}
