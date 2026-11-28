using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportMailUrlTests
{
    [Theory]
    [InlineData("http://localhost:5173")]
    [InlineData("http://LOCALHOST:5173/support")]
    [InlineData("http://127.0.0.1:5173")]
    [InlineData("http://127.0.0.2:5173")]
    [InlineData("http://[::1]:5173")]
    [InlineData("http://[::ffff:127.0.0.1]:5173")]
    public void DevelopmentAllowsExactLoopbackWithoutChangingLink(string address)
    {
        Assert.True(SupportSmtpTransport.TryFrontendBaseUrl(address, new Environment("Development"), out var uri));
        Assert.Equal(new Uri(address).AbsoluteUri, uri!.AbsoluteUri);
        Assert.Contains(uri.AbsoluteUri, SupportSmtpTransport.Template(2, uri));
    }
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Testing")]
    [InlineData("")]
    [InlineData(null)]
    public void EveryNonDevelopmentEnvironmentRejectsHttpEvenLoopback(string? name)
    {
        foreach (var address in new[] { "http://localhost:5173", "http://127.0.0.1:5173", "http://[::1]:5173" })
            Assert.False(SupportSmtpTransport.TryFrontendBaseUrl(address, name is null ? null : new Environment(name), out _));
    }
    [Theory]
    [InlineData("http://localhost.example.com:5173")]
    [InlineData("http://notlocalhost:5173")]
    [InlineData("http://localhost.:5173")]
    [InlineData("http://localhost@evil.example:5173")]
    [InlineData("http://evil.example/localhost")]
    [InlineData("http://127.0.0.1.evil.example:5173")]
    [InlineData("http://192.168.1.1:5173")]
    [InlineData("http://0.0.0.0:5173")]
    [InlineData("http://[::]:5173")]
    [InlineData("http://[::ffff:192.168.1.1]:5173")]
    [InlineData("http://[2001:db8::1]:5173")]
    [InlineData("http://localhost:5173/?next=https://evil.example")]
    [InlineData("http://localhost:5173/#section")]
    [InlineData("http://user:password@localhost:5173")]
    [InlineData("ftp://localhost/support")]
    [InlineData("//localhost:5173")]
    [InlineData("not-a-url")]
    [InlineData("")]
    [InlineData(null)]
    public void DevelopmentRejectsMisleadingHostsNonLoopbackAndUnsafeUrlParts(string? address) =>
        Assert.False(SupportSmtpTransport.TryFrontendBaseUrl(address, new Environment("Development"), out _));
    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void HttpsContractRemainsIntact(string name)
    {
        var env = new Environment(name);
        Assert.True(SupportSmtpTransport.TryFrontendBaseUrl("https://sporthub.example/support", env, out _));
        foreach (var bad in new[] { "https://user:password@sporthub.example", "https://sporthub.example/?q=test", "https://sporthub.example/#fragment" })
            Assert.False(SupportSmtpTransport.TryFrontendBaseUrl(bad, env, out _));
    }
    [Fact]
    public async Task DevelopmentLoopbackDoesNotEnableDisabledMailOrInvokeSmtp()
    {
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
            ["SupportEmail:Enabled"]="false", ["SupportEmail:FrontendBaseUrl"]="http://localhost:5173" }).Build();
        var sender=new SupportSmtpTransport(config,new Environment("Development"));
        Assert.Equal(SupportMailOutcome.SafeToRetry, await sender.SendAsync("unused@example.invalid",2,default));
    }
    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "OfflineTests";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
