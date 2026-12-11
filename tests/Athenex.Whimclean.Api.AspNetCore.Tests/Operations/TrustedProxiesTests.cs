using System.Net;
using Athenex.Whimclean.Api.AspNetCore.Operations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Athenex.Whimclean.Api.AspNetCore.Tests.Operations;

public sealed class TrustedProxiesTests
{
    [Theory]
    // The proxy is inside the trusted network: its header is believed.
    [InlineData("172.18.0.5", "203.0.113.5", "ip:203.0.113.5")]
    [InlineData("::ffff:172.18.0.5", "203.0.113.5", "ip:203.0.113.5")]
    // Only the entry the proxy added counts; the client could have sent the rest.
    [InlineData("172.18.0.5", "198.51.100.9, 203.0.113.5", "ip:203.0.113.5")]
    // Callers outside the trusted network cannot set their own address,
    // even from another private range.
    [InlineData("8.8.8.8", "203.0.113.5", "ip:8.8.8.8")]
    [InlineData("10.0.0.9", "203.0.113.5", "ip:10.0.0.9")]
    public async Task RateLimitPartition_UsesTheForwardedAddressOnlyFromATrustedNetwork(
        string remoteAddress,
        string forwardedFor,
        string expectedPartition)
    {
        var context = await ForwardAsync(
            new TrustedProxyOptions { Networks = ["172.18.0.0/16"] },
            remoteAddress,
            forwardedFor);

        Assert.Equal(expectedPartition, PartitionKey(context));
    }

    [Theory]
    [InlineData("10.0.0.5", "ip:203.0.113.5")]
    [InlineData("10.0.0.6", "ip:10.0.0.6")]
    public async Task RateLimitPartition_TrustsAnExactProxyAddress(
        string remoteAddress,
        string expectedPartition)
    {
        var context = await ForwardAsync(
            new TrustedProxyOptions { Addresses = ["10.0.0.5"] },
            remoteAddress,
            "203.0.113.5");

        Assert.Equal(expectedPartition, PartitionKey(context));
    }

    [Theory]
    [InlineData("127.0.0.1", "ip:203.0.113.5")]
    [InlineData("172.18.0.5", "ip:172.18.0.5")]
    public async Task WithNothingConfigured_OnlyALoopbackProxyIsTrusted(
        string remoteAddress,
        string expectedPartition)
    {
        var context = await ForwardAsync(
            new TrustedProxyOptions(),
            remoteAddress,
            "203.0.113.5");

        Assert.Equal(expectedPartition, PartitionKey(context));
    }

    [Theory]
    [InlineData("172.18.0.5", "https")]
    [InlineData("8.8.8.8", "http")]
    public async Task Scheme_FollowsTheForwardedProtocolOnlyFromATrustedProxy(
        string remoteAddress,
        string expectedScheme)
    {
        var context = await ForwardAsync(
            new TrustedProxyOptions { Networks = ["172.18.0.0/16"] },
            remoteAddress,
            "203.0.113.5",
            forwardedProto: "https");

        Assert.Equal(expectedScheme, context.Request.Scheme);
    }

    [Fact]
    public async Task ForwardLimit_AllowsAChainOfTrustedProxies()
    {
        var context = await ForwardAsync(
            new TrustedProxyOptions
            {
                Networks = ["172.18.0.0/16", "10.0.0.0/24"],
                ForwardLimit = 2
            },
            "172.18.0.5",
            "203.0.113.5, 10.0.0.7");

        Assert.Equal("ip:203.0.113.5", PartitionKey(context));
    }

    [Fact]
    public async Task AddTrustedProxies_BindsTheConfigurationSection()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["TrustedProxies:Networks:0"] = "172.18.0.0/16"
            })
            .Build();
        var services = new ServiceCollection();

        services.AddTrustedProxies(configuration);

        var context = await ForwardAsync(services, "172.18.0.5", "203.0.113.5", forwardedProto: null);
        Assert.Equal("ip:203.0.113.5", PartitionKey(context));
    }

    [Theory]
    [InlineData("not-an-address", null, 1, "TrustedProxies:Addresses", "not-an-address")]
    [InlineData(null, "172.18.0.0/40", 1, "TrustedProxies:Networks", "172.18.0.0/40")]
    [InlineData(null, "172.18.0.0", 1, "TrustedProxies:Networks", "172.18.0.0")]
    [InlineData(null, null, 0, "TrustedProxies:ForwardLimit", "greater than zero")]
    public void AddTrustedProxies_RejectsInvalidSettings(
        string? address,
        string? network,
        int forwardLimit,
        string expectedSetting,
        string expectedDetail)
    {
        var options = new TrustedProxyOptions
        {
            Addresses = address is null ? [] : [address],
            Networks = network is null ? [] : [network],
            ForwardLimit = forwardLimit
        };

        var exception = Assert.Throws<InvalidOperationException>(
            () => new ServiceCollection().AddTrustedProxies(options));

        Assert.Contains(expectedSetting, exception.Message);
        Assert.Contains(expectedDetail, exception.Message);
    }

    private static string PartitionKey(HttpContext context) =>
        RequestRateLimiting.PartitionKey(context)
            .Replace("::ffff:", string.Empty, StringComparison.Ordinal);

    private static Task<HttpContext> ForwardAsync(
        TrustedProxyOptions options,
        string remoteAddress,
        string forwardedFor,
        string? forwardedProto = null)
    {
        var services = new ServiceCollection();
        services.AddTrustedProxies(options);

        return ForwardAsync(services, remoteAddress, forwardedFor, forwardedProto);
    }

    private static async Task<HttpContext> ForwardAsync(
        IServiceCollection services,
        string remoteAddress,
        string forwardedFor,
        string? forwardedProto)
    {
        using var provider = services.BuildServiceProvider();
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);
        context.Request.Scheme = "http";
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;

        if (forwardedProto is not null)
        {
            context.Request.Headers["X-Forwarded-Proto"] = forwardedProto;
        }

        // The middleware app.UseForwardedHeaders() adds to the pipeline.
        var middleware = new ForwardedHeadersMiddleware(
            _ => Task.CompletedTask,
            NullLoggerFactory.Instance,
            provider.GetRequiredService<IOptions<ForwardedHeadersOptions>>());

        await middleware.Invoke(context);

        return context;
    }
}
