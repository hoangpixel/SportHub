using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportExceptionFilterTests
{
    [Theory]
    [InlineData("authentication", 401)][InlineData("denied", 403)][InlineData("missing", 404)]
    [InlineData("validation", 400)][InlineData("conflict", 409)][InlineData("concurrency", 409)]
    [InlineData("unavailable", 503)][InlineData("uncertain", 503)]
    public void MapsOnlyKnownSupportFaultsWithoutExposingInternalMessages(string type, int status)
    {
        const string sensitive = "synthetic internal SQL/provider detail";
        Exception ex = type switch
        {
            "authentication" => new SupportAuthenticationRequiredException(), "denied" => new SupportAccessDeniedException(),
            "missing" => new KeyNotFoundException(sensitive), "validation" => new ArgumentException(sensitive),
            "conflict" => new ConflictException(sensitive), "concurrency" => new DbUpdateConcurrencyException(sensitive),
            "unavailable" => new SupportTransactionUnavailableException(new Exception(sensitive)),
            _ => new SupportCommitOutcomeUnknownException(new Exception(sensitive))
        };
        var context = Context(ex); new SupportExceptionFilter().OnException(context);
        var result = Assert.IsType<ObjectResult>(context.Result); Assert.Equal(status, result.StatusCode); Assert.True(context.ExceptionHandled);
        var json = System.Text.Json.JsonSerializer.Serialize(result.Value); Assert.DoesNotContain(sensitive, json);
        if (type == "uncertain") Assert.Contains("Do not replay", json);
    }
    [Fact]
    public void UnknownFailuresAreNotMislabeledAndExistingGlobalBehaviorIsUnchanged()
    {
        var unknown = Context(new InvalidOperationException("fixture")); new SupportExceptionFilter().OnException(unknown);
        Assert.False(unknown.ExceptionHandled); Assert.Null(unknown.Result);
        var support = Context(new SupportAccessDeniedException()); new ApiExceptionFilter().OnException(support);
        Assert.False(support.ExceptionHandled); // The old filter was not changed to handle Support globally.
        var n2 = Context(new PasswordResetFault(429)); new SupportExceptionFilter().OnException(n2);
        Assert.False(n2.ExceptionHandled);
    }
    private static ExceptionContext Context(Exception ex) => new(new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), []) { Exception = ex };
}
