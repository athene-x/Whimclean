using System.Net;

namespace Athenex.Whimclean.Api.AspNetCore.Operations;

/// <summary>
/// The reverse proxies whose <c>X-Forwarded-*</c> headers the application
/// believes; see <see cref="TrustedProxies" />.
/// </summary>
public sealed class TrustedProxyOptions
{
    /// <summary>Configuration section the options bind from.</summary>
    public const string SectionName = "TrustedProxies";

    /// <summary>
    /// IP addresses of trusted proxies, such as <c>10.0.0.5</c>.
    /// </summary>
    public string[] Addresses { get; set; } = [];

    /// <summary>
    /// Networks trusted proxies connect from, in CIDR notation, such as
    /// the subnet of the Docker network the proxy shares with the
    /// application (<c>172.18.0.0/16</c>).
    /// </summary>
    public string[] Networks { get; set; } = [];

    /// <summary>
    /// How many proxies stand between the client and the application.
    /// Defaults to 1. Each one must be trusted for its entry to count.
    /// </summary>
    public int ForwardLimit { get; set; } = 1;

    /// <summary>
    /// Returns a message naming the first invalid setting, or
    /// <see langword="null" /> when the options are valid.
    /// </summary>
    public string? Validate()
    {
        foreach (var address in Addresses)
        {
            if (!IPAddress.TryParse(address, out _))
            {
                return $"{SectionName}:{nameof(Addresses)} contains '{address}', " +
                       "which is not an IP address.";
            }
        }

        foreach (var network in Networks)
        {
            if (network is null ||
                !network.Contains('/', StringComparison.Ordinal) ||
                !IPNetwork.TryParse(network, out _))
            {
                return $"{SectionName}:{nameof(Networks)} contains '{network}', " +
                       "which is not a network in CIDR notation such as 172.18.0.0/16.";
            }
        }

        return ForwardLimit <= 0
            ? $"{SectionName}:{nameof(ForwardLimit)} must be greater than zero."
            : null;
    }
}
