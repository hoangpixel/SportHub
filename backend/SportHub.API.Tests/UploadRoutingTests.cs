using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SportHub.API.Controllers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class UploadRoutingTests
{
    [Fact]
    public async Task ImageUploadRegistersEachPostRouteExactlyOnce()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.Services.AddControllers().AddApplicationPart(typeof(UploadController).Assembly);
        await using var app = builder.Build();
        app.MapControllers();

        var paths = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerTypeInfo.AsType()
                == typeof(UploadController))
            .Where(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("POST") == true)
            .Select(endpoint => endpoint.RoutePattern.RawText?.TrimEnd('/').ToLowerInvariant())
            .OrderBy(path => path)
            .ToArray();

        Assert.Equal(new[] { "api/upload", "api/upload/image" }, paths);
    }
}
