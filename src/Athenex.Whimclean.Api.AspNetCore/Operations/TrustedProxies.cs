using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using IPNetwork = System.Net.IPNetwork;

namespace Athenex.Whimclean.Api.AspNetCore.Operations;

/// <summary>
/// Makes the application see the real client behind a reverse proxy.
/// Without it every request appears to come from the proxy, so
/// anonymous callers share one rate-limit partition and audit entries
/// record the proxy's address. Only the proxies named in
/// <see cref="TrustedProxyOptions" /> are believed; a caller that reaches
/// the application any other way cannot set its own address.
/// </summary>
public static class TrustedProxies
{
    /// <summary>
    /// Configures <see cref="ForwardedHeadersOptions" /> from the
    /// <c>TrustedProxies</c> section of
    /// <paramref name="configuration" />: <c>X-Forwarded-For</c> and
    /// <c>X-Forwarded-Proto</c> are applied when the request comes from a
    /// listed address or network. A proxy on the loopback interface is
    /// always trusted, so nothing needs configuring when the proxy runs
    /// on the same host. Pair with <c>app.UseForwardedHeaders()</c> as the
    /// first middleware.
    /// </summary>
    /// <returns>The same collection, for chaining.</returns>
    /// <exception cref="InvalidOperationException">
    /// An address or network cannot be parsed, or the forward limit is
    /// not positive.
    /// </exception>
    public static IServiceCollection AddTrustedProxies(
        this IServiceCollection services,
        IConfiguration configuration,
        string sectionName = TrustedProxyOptions.SectionName)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var options = configuration.GetSection(sectionName).Get<TrustedProxyOptions>()
            ?? new TrustedProxyOptions();

        return services.AddTrustedProxies(options);
    }

    /// <summary>
    /// Configures <see cref="ForwardedHeadersOptions" /> with the given
    /// options; see
    /// <see cref="AddTrustedProxies(IServiceCollection, IConfiguration, string)" />.
    /// </summary>
    /// <returns>The same collection, for chaining.</returns>
    /// <exception cref="InvalidOperationException">
    /// An address or network cannot be parsed, or the forward limit is
    /// not positive.
    /// </exception>
    public static IServiceCollection AddTrustedProxies(
        this IServiceCollection services,
        TrustedProxyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Validate() is { } failure)
        {
            throw new InvalidOperationException(failure);
        }

        var addresses = options.Addresses.Select(IPAddress.Parse).ToArray();
        var networks = options.Networks.Select(network => IPNetwork.Parse(network)).ToArray();

        return services.Configure<ForwardedHeadersOptions>(forwarded =>
        {
            forwarded.ForwardedHeaders =
                ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            forwarded.ForwardLimit = options.ForwardLimit;

            // The loopback entries the framework trusts by default stay.
            foreach (var address in addresses)
            {
                forwarded.KnownProxies.Add(address);
            }

            foreach (var network in networks)
            {
                forwarded.KnownIPNetworks.Add(network);
            }
        });
    }
}
