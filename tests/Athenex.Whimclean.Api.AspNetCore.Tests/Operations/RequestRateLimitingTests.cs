using System.Net;
using System.Security.Claims;
using Athenex.Whimclean.Api.AspNetCore.Operations;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Athenex.Whimclean.Api.AspNetCore.Tests.Operations;

public sealed class RequestRateLimitingTests
{
    [Fact]
    public void PartitionKey_UsesSubjectWhenAuthenticatedOtherwiseAddress()
    {
        var authenticated = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "abc")], "test"))
        };
        var anonymous = new DefaultHttpContext();
        anonymous.Connection.RemoteIpAddress = IPAddress.Loopback;

        Assert.Equal("user:abc", RequestRateLimiting.PartitionKey(authenticated));
        Assert.Equal("ip:127.0.0.1", RequestRateLimiting.PartitionKey(anonymous));
    }

    [Fact]
    public void PartitionKey_UsesTheSubjectJwtBearerRenamedToNameIdentifier()
    {
        // JWT bearer's default claim mapping turns "sub" into
        // ClaimTypes.NameIdentifier; such a caller is still a user, not
        // an address shared with everyone behind the same NAT.
        var mapped = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "abc")], "test"))
        };
        mapped.Connection.RemoteIpAddress = IPAddress.Loopback;

        Assert.Equal("user:abc", RequestRateLimiting.PartitionKey(mapped));
    }

    [Fact]
    public void PartitionKey_PrefersTheRawSubjectOverTheMappedOne()
    {
        var both = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "mapped"), new Claim("sub", "raw")], "test"))
        };

        Assert.Equal("user:raw", RequestRateLimiting.PartitionKey(both));
    }

    [Fact]
    public void PartitionKey_WithBlankSubjects_FallsBackToTheAddress()
    {
        var blank = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("sub", " "), new Claim(ClaimTypes.NameIdentifier, "")], "test"))
        };
        blank.Connection.RemoteIpAddress = IPAddress.Loopback;

        Assert.Equal("ip:127.0.0.1", RequestRateLimiting.PartitionKey(blank));
    }

    [Fact]
    public void AddRequestRateLimiting_BindsTheConfigurationSection()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["RateLimiting:PermitLimit"] = "5",
                ["RateLimiting:WindowSeconds"] = "1"
            })
            .Build();
        var services = new ServiceCollection();

        services.AddRequestRateLimiting(configuration);

        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IConfigureOptions<RateLimiterOptions>));
    }

    [Fact]
    public void AddRequestRateLimiting_RejectsNonPositiveLimits()
    {
        var services = new ServiceCollection();

        Assert.Throws<InvalidOperationException>(() =>
            services.AddRequestRateLimiting(new RequestRateLimitOptions { PermitLimit = 0 }));
        Assert.Throws<InvalidOperationException>(() =>
            services.AddRequestRateLimiting(new RequestRateLimitOptions { WindowSeconds = -1 }));
    }
}
