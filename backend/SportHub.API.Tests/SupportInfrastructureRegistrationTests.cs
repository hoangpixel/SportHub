using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportInfrastructureRegistrationTests
{
    [Theory]
    [InlineData(true)][InlineData(false)]
    public async Task RealRegistrationResolvesScopedGraphAndEnforcesEventsWithoutHostStartup(bool registerSupportFirst)
    {
        // Validate the real infrastructure graph without registering MVC host services.
        // No web host, IWebHostEnvironment, startup configuration, workers or seeders.
        var services = new ServiceCollection(); services.AddLogging(); services.AddOptions();
        var database = Guid.NewGuid().ToString();
        if (registerSupportFirst) services.AddSupportInfrastructure();
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(database));
        if (!registerSupportFirst) services.AddSupportInfrastructure();
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var first = provider.CreateScope(); using var second = provider.CreateScope();
        var sp = first.ServiceProvider; var db = sp.GetRequiredService<AppDbContext>();
        Assert.IsType<SupportActorContext>(sp.GetRequiredService<ISupportActorContext>());
        Assert.IsType<SupportOwnershipReaderAdapter>(sp.GetRequiredService<ISupportResourceOwnershipReader>());
        Assert.IsType<SupportAccessPolicy>(sp.GetRequiredService<ISupportAccessPolicy>());
        Assert.IsType<SupportWorkflowStore>(sp.GetRequiredService<ISupportWorkflowStore>());
        Assert.Same(sp.GetRequiredService<SupportTransaction>(), sp.GetRequiredService<SupportTransaction>());
        Assert.NotSame(sp.GetRequiredService<SupportTransaction>(), second.ServiceProvider.GetRequiredService<SupportTransaction>());
        Assert.NotNull(sp.GetRequiredService<SupportEventWriter>()); Assert.NotNull(sp.GetRequiredService<SupportExceptionFilter>());
        Assert.Same(sp.GetRequiredService<SupportEventAppendOnlyInterceptor>(), second.ServiceProvider.GetRequiredService<SupportEventAppendOnlyInterceptor>());
        Assert.DoesNotContain(sp.GetRequiredService<IOptions<MvcOptions>>().Value.Filters,
            f => f is SupportExceptionFilter); // Registered for opt-in; never a global filter.
        var entry = new SupportConversationEvent { EventType = "CREATED", NewStatus = "OPEN" };
        db.Add(entry); await db.SaveChangesAsync(); entry.Note = "rewrite";
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }
}
