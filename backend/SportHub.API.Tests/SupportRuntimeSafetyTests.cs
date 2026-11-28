using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

// In-process delegate pipelines only: no WebApplication, host, listener, DB or Program execution.
public sealed class SupportRuntimeSafetyTests
{
    private const string Private = "synthetic SQL/connection credential and Support body detail";

    [Theory]
    [InlineData("/api/support/conversations")][InlineData("/api/support/conversations/1/events")]
    [InlineData("/api/staff/support/conversations")][InlineData("/api/staff/support/conversations/contact-grants")]
    [InlineData("/api/customer/conversations")][InlineData("/api/customer/conversations/1/messages")]
    [InlineData("/api/staff/conversations/assigned-to-me")][InlineData("/API/SUPPORT/conversations")]
    public async Task CanonicalAndLegacySegmentsSanitizeWithoutEndpointMetadata(string path)
    {
        var context = Context(path); var log = new SafeLog();
        Assert.Null(context.GetEndpoint());
        await new SupportExceptionMiddleware(_ => throw new InvalidOperationException(Private), log).InvokeAsync(context);
        Assert.Equal(500, context.Response.StatusCode); Assert.Equal("{\"message\":\"Support request failed.\"}", Body(context));
        Assert.DoesNotContain(Private, string.Join("\n", log.Messages)); Assert.All(log.Exceptions, Assert.Null);
        Assert.Single(log.Messages); Assert.Contains("InvalidOperationException", log.Messages[0]);
    }

    [Theory]
    [InlineData("/api/supportive/conversations")][InlineData("/api/staff/support-tools")]
    [InlineData("/api/customer/conversations-export")][InlineData("/api/staff/conversationsBackup")]
    [InlineData("/api/auth/google")][InlineData("/api/users/me")][InlineData("/api/admin/rank-seasons")]
    public async Task SimilarPrefixesAndUnrelatedEndpointsAreUntouched(string path)
    {
        var context = Context(path); var failure = new InvalidOperationException(Private); var log = new SafeLog();
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SupportExceptionMiddleware(_ => throw failure, log).InvokeAsync(context)));
        Assert.Equal("", Body(context)); Assert.Empty(log.Messages);
    }

    [Theory]
    [InlineData("authentication", 401)][InlineData("denied", 403)][InlineData("missing", 404)]
    [InlineData("validation", 400)][InlineData("conflict", 409)][InlineData("concurrency", 409)]
    [InlineData("unavailable", 503)][InlineData("uncertain", 503)]
    public async Task KnownFaultResponsesExactlyMatchTheExistingSupportFilter(string kind, int status)
    {
        var error = Fault(kind); var context = Context();
        var filter = new ExceptionContext(new ActionContext(context, new RouteData(), new ActionDescriptor()), []) { Exception = error };
        new SupportExceptionFilter().OnException(filter);
        var expected = Assert.IsType<ObjectResult>(filter.Result);
        await new SupportExceptionMiddleware(_ => throw error, new SafeLog()).InvokeAsync(context);
        Assert.Equal(status, context.Response.StatusCode);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(expected.Value), Body(context));
        Assert.DoesNotContain(Private, Body(context));
        if (kind == "uncertain") Assert.Contains("Do not replay", Body(context));
    }

    [Theory]
    [InlineData("auth")][InlineData("controller")][InlineData("result")]
    public async Task ActualMiddlewareOrderProtectsAuthControllerAndResultFailures(string stage)
    {
        var log = new SafeLog(); using var services = Services(log); var calls = new List<string>();
        var app = new ApplicationBuilder(services);
        app.UseMiddleware<DatabaseConflictMiddleware>(); app.UseMiddleware<SupportExceptionMiddleware>();
        foreach (var name in new[] { "auth", "controller", "result" })
            app.Use(next => async context => { calls.Add(name); if (stage == name) throw new InvalidOperationException(Private); await next(context); });
        app.Run(_ => Task.CompletedTask);
        var context = Context(); context.RequestServices = services;
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(new AuthorizeAttribute()), "fixture"));
        await app.Build()(context);
        Assert.Equal(500, context.Response.StatusCode); Assert.DoesNotContain(Private, Body(context));
        Assert.Equal(stage, calls.Last()); Assert.Single(log.Messages);
    }

    [Theory]
    [InlineData(true, false)][InlineData(true, true)][InlineData(false, false)][InlineData(false, true)]
    public async Task Unexpected1062CannotReachGlobal409ForSupportButOtherApisKeep409(bool support, bool wrapped)
    {
        var error = SupportRecordingDb.Mysql(1062);
        Exception failure = wrapped ? new DbUpdateException(Private, error) : error;
        using var services = Services(new SafeLog());
        var app = new ApplicationBuilder(services);
        app.UseMiddleware<DatabaseConflictMiddleware>(); app.UseMiddleware<SupportExceptionMiddleware>();
        app.Run(_ => throw failure);
        var context = Context(support ? "/api/staff/support/conversations/contact-grants" : "/api/auth/fixture");
        context.RequestServices = services;
        await app.Build()(context);
        Assert.Equal(support ? 500 : 409, context.Response.StatusCode);
        Assert.DoesNotContain(error.Message, Body(context)); Assert.DoesNotContain(Private, Body(context));
    }

    [Theory]
    [InlineData("PRIMARY")][InlineData("IX_Other")]
    public async Task UnrecognizedDuplicateKeyDetailsCannotEscape(string key)
    {
        var ctor = typeof(MySql.Data.MySqlClient.MySqlException).GetConstructor(
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic,
            null, [typeof(string), typeof(int)], null)!;
        var error = (Exception)ctor.Invoke([$"{Private} for key '{key}'", 1062]);
        var context = Context(); await new SupportExceptionMiddleware(_ => throw error, new SafeLog()).InvokeAsync(context);
        Assert.Equal(500, context.Response.StatusCode); Assert.DoesNotContain(key, Body(context)); Assert.DoesNotContain(Private, Body(context));
    }

    [Theory]
    [InlineData(false)][InlineData(true)]
    public async Task UnsafeOutcomesContaining1062Remain503AndNeverUnwrapInto409(bool uncertain)
    {
        var provider = SupportRecordingDb.Mysql(1062);
        Exception failure = uncertain ? new SupportCommitOutcomeUnknownException(provider) : new SupportTransactionUnavailableException(provider);
        var context = Context(); var invocations = 0;
        await new SupportExceptionMiddleware(_ => { invocations++; throw failure; }, new SafeLog()).InvokeAsync(context);
        Assert.Equal(503, context.Response.StatusCode); Assert.Equal(1, invocations);
        Assert.DoesNotContain(provider.Message, Body(context));
    }

    [Theory]
    [InlineData(false)][InlineData(true)]
    public async Task StartedResponseIsAbortedWithoutSecondWriteOrGlobalConflict(bool provider)
    {
        var context = Context(); var feature = new StartedResponse(); context.Features.Set<IHttpResponseFeature>(feature);
        var life = new Lifetime(); context.Features.Set<IHttpRequestLifetimeFeature>(life);
        using var services = Services(new SafeLog()); context.RequestServices = services;
        var app = new ApplicationBuilder(services);
        app.UseMiddleware<DatabaseConflictMiddleware>(); app.UseMiddleware<SupportExceptionMiddleware>();
        app.Run(_ => throw (provider ? SupportRecordingDb.Mysql(1062) : new InvalidOperationException(Private)));
        await app.Build()(context);
        Assert.True(life.Aborted); Assert.Equal(202, context.Response.StatusCode); Assert.Equal(0, feature.Body.Length);
        Assert.Equal("", Body(context));
    }

    [Theory]
    [InlineData(false)][InlineData(true)]
    public async Task DisconnectedClientDoesNotGetFalse500OrReplay(bool cancellationException)
    {
        var context = Context(); var life = new Lifetime { RequestAborted = new CancellationToken(true) };
        context.Features.Set<IHttpRequestLifetimeFeature>(life); var calls = 0;
        await new SupportExceptionMiddleware(_ => { calls++; throw (cancellationException
            ? new OperationCanceledException(life.RequestAborted) : new InvalidOperationException(Private)); }, new SafeLog()).InvokeAsync(context);
        Assert.True(life.Aborted); Assert.NotEqual(500, context.Response.StatusCode); Assert.Equal("", Body(context)); Assert.Equal(1, calls);
    }

    [Fact]
    public async Task NonClientCancellationIsUnexpectedAndSanitized()
    {
        var context = Context(); await new SupportExceptionMiddleware(_ => throw new OperationCanceledException(Private), new SafeLog()).InvokeAsync(context);
        Assert.Equal(500, context.Response.StatusCode); Assert.DoesNotContain(Private, Body(context));
    }

    [Fact]
    public async Task LoggingFailureCannotBypassSanitization()
    {
        var context = Context(); await new SupportExceptionMiddleware(_ => throw new InvalidOperationException(Private), new SafeLog { Throw = true }).InvokeAsync(context);
        Assert.Equal(500, context.Response.StatusCode); Assert.DoesNotContain(Private, Body(context));
    }

    [Theory]
    [InlineData(200)][InlineData(201)][InlineData(204)][InlineData(400)]
    [InlineData(401)][InlineData(403)][InlineData(409)][InlineData(503)]
    public async Task ExistingCompletedResponsesIncludingAuthChallengeAreNotRewritten(int status)
    {
        var context = Context(); var log = new SafeLog();
        await new SupportExceptionMiddleware(async c =>
        {
            c.Response.StatusCode = status; c.Response.Headers["X-Fixture"] = "preserved";
            if (status == 401) c.Response.Headers.WWWAuthenticate = "Bearer";
            if (status != 204) await c.Response.WriteAsync("existing safe response");
        }, log).InvokeAsync(context);
        Assert.Equal(status, context.Response.StatusCode); Assert.Equal("preserved", context.Response.Headers["X-Fixture"]);
        Assert.Equal(status == 204 ? "" : "existing safe response", Body(context)); Assert.Empty(log.Messages);
        if (status == 401) Assert.Equal("Bearer", context.Response.Headers.WWWAuthenticate);
    }

    [Fact]
    public async Task FailureWritingSanitizedResponseAbortsRatherThanEscapingToOuterHandler()
    {
        var context = Context(); context.Response.Body = new FailingStream();
        var life = new Lifetime(); context.Features.Set<IHttpRequestLifetimeFeature>(life);
        await new SupportExceptionMiddleware(_ => throw new InvalidOperationException(Private), new SafeLog()).InvokeAsync(context);
        Assert.True(life.Aborted); Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public async Task SupportTextInQueryCannotExpandTheBoundary()
    {
        var context = Context("/api/users/me"); context.Request.QueryString = new QueryString("?next=/api/support/conversations");
        var failure = new InvalidOperationException(Private);
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new SupportExceptionMiddleware(_ => throw failure, new SafeLog()).InvokeAsync(context)));
    }

    [Fact]
    public void ProgramWiresBoundaryBeforeAuthenticationInsideGlobalHandlerAndFatalBootstrapBeforeRun()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "backend/SportHub.API/SportHub.API/Program.cs"))) root = root.Parent;
        Assert.NotNull(root);
        var source = File.ReadAllText(Path.Combine(root!.FullName, "backend/SportHub.API/SportHub.API/Program.cs"));
        var global = source.IndexOf("app.UseMiddleware<DatabaseConflictMiddleware>();", StringComparison.Ordinal);
        var support = source.IndexOf("app.UseMiddleware<SupportExceptionMiddleware>();", StringComparison.Ordinal);
        var auth = source.IndexOf("app.UseAuthentication();", StringComparison.Ordinal);
        Assert.True(global >= 0 && global < support && support < auth);
        var bootstrap = source.IndexOf("await PermissionBootstrap.RunAsync(async () =>", StringComparison.Ordinal);
        Assert.True(bootstrap > support && bootstrap < source.IndexOf("app.Run();", StringComparison.Ordinal));
        var callback = source[bootstrap..source.IndexOf("}, app.Logger);", bootstrap, StringComparison.Ordinal)];
        Assert.Contains("await using var seedTransaction", callback); Assert.Contains("await seedTransaction.CommitAsync();", callback);
        Assert.DoesNotContain("IsDevelopment()", callback); Assert.DoesNotContain("catch", callback);
    }

    private static Exception Fault(string kind) => kind switch
    {
        "authentication" => new SupportAuthenticationRequiredException(), "denied" => new SupportAccessDeniedException(),
        "missing" => new KeyNotFoundException(Private), "validation" => new ArgumentException(Private),
        "conflict" => new ConflictException(Private), "concurrency" => new DbUpdateConcurrencyException(Private),
        "unavailable" => new SupportTransactionUnavailableException(new Exception(Private)),
        _ => new SupportCommitOutcomeUnknownException(new Exception(Private))
    };
    private static DefaultHttpContext Context(string path = "/api/support/conversations")
    { var context = new DefaultHttpContext(); context.Request.Path = path; context.Response.Body = new MemoryStream(); return context; }
    private static string Body(HttpContext context) => System.Text.Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
    private static ServiceProvider Services(SafeLog log) => new ServiceCollection().AddSingleton<ILogger<SupportExceptionMiddleware>>(log).BuildServiceProvider();
    private sealed class Lifetime : IHttpRequestLifetimeFeature
    { public CancellationToken RequestAborted { get; set; } public bool Aborted; public void Abort() => Aborted = true; }
    private sealed class StartedResponse : HttpResponseFeature
    { public StartedResponse() { StatusCode = 202; Body = new MemoryStream(); } public override bool HasStarted => true; }
    private sealed class FailingStream : MemoryStream
    {
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default) =>
            ValueTask.FromException(new IOException(Private));
    }
    private sealed class SafeLog : ILogger<SupportExceptionMiddleware>
    {
        public readonly List<string> Messages = []; public readonly List<Exception?> Exceptions = []; public bool Throw;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { if (Throw) throw new InvalidOperationException("logging fixture"); Messages.Add(formatter(state, exception)); Exceptions.Add(exception); }
    }
}
