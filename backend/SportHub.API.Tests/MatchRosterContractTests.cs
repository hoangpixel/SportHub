using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Controllers;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class MatchRosterContractTests
{
    [Fact] public void StartRosterIsGetAndUsesSameExplicitPermissionAsStart()
    {
        var method=typeof(TournamentBracketController).GetMethod(nameof(TournamentBracketController.StartRoster))!;
        Assert.Single(method.GetCustomAttributes(typeof(HttpGetAttribute),false));
        var policy=Assert.Single(method.GetCustomAttributes(typeof(AuthorizeAttribute),false).Cast<AuthorizeAttribute>());
        Assert.Equal(Permissions.ManageMatches,policy.Policy);
        Assert.Empty(method.GetCustomAttributes(typeof(AllowAnonymousAttribute),false));
    }
    [Fact] public void WorkerCreationReceiptCarriesExactAuditIdWithoutChangingDefaultScope()
    {
        var receipt=new SeasonTickItem(3,4,"ACTIVATE","Transitioned",true,5,2);
        Assert.Equal(5,receipt.AuditId);Assert.Equal(2,receipt.Version);
        Assert.False(new SeasonLifecycleSchedulerOptions().Enabled);
    }
}
