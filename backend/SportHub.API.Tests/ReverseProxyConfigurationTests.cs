using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class ReverseProxyConfigurationTests
{
    [Fact]
    public void ExplicitProxyTrustsOneHopAndDoesNotTrustForwardedHost()
    {
        var options = new ForwardedHeadersOptions();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["ReverseProxy:KnownProxies:0"] = "172.30.89.10"
        }).Build();
        ReverseProxyConfiguration.Configure(options, config);
        Assert.Equal("172.30.89.10", Assert.Single(options.KnownProxies).ToString());
        Assert.Empty(options.KnownIPNetworks);
        Assert.Equal(1, options.ForwardLimit);
        Assert.Equal(ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, options.ForwardedHeaders);
    }

    [Fact]
    public void MissingProxyConfigurationDoesNotEnableForwardedHeaders()
    {
        var options = new ForwardedHeadersOptions();
        ReverseProxyConfiguration.Configure(options, new ConfigurationBuilder().Build());
        Assert.Equal(ForwardedHeaders.None, options.ForwardedHeaders);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("0.0.0.0/0")]
    [InlineData("caddy")]
    public void BroadOrInvalidProxyTrustIsRejected(string value)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["ReverseProxy:KnownProxies:0"] = value
        }).Build();
        Assert.Throws<InvalidOperationException>(() => ReverseProxyConfiguration.Configure(new(), config));
    }
}
