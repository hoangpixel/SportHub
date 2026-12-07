using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace SportHub.API.Helpers;

public static class ReverseProxyConfiguration
{
    public static void Configure(ForwardedHeadersOptions options, IConfiguration configuration)
    {
        var proxies = configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [];
        if (proxies.Length == 0)
        {
            return; // Local/direct hosting retains its existing behavior.
        }
        var parsed = proxies
            .Select(value => IPAddress.TryParse(value, out var ip) ? ip
            : throw new InvalidOperationException("ReverseProxy:KnownProxies must contain explicit IP addresses."))
            .ToArray();
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Clear();
        foreach (var ip in parsed)
        {
            options.KnownProxies.Add(ip);
        }
    }
}
