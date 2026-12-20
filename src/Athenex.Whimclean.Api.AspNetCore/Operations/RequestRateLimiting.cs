using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Athenex.Whimclean.Api.AspNetCore.Operations;

/// <summary>
/// A global fixed-window rate limit partitioned per caller: by the
/// authenticated subject when there is one, otherwise by remote address.
/// </summary>
public static class RequestRateLimiting
{
    /// <summary>
    /// Claim type the partition key is taken from for authenticated
    /// callers. When the principal has no such claim,
    /// <see cref="ClaimTypes.NameIdentifier" /> is read instead: JWT
    /// bearer authentication renames <c>sub</c> to it unless inbound
    /// claim mapping is off.
    /// </summary>
    public const string SubjectClaimType = "sub";

    /// <summary>
    /// Registers the limiter from the <c>RateLimiting</c> section of
    /// <paramref name="configuration" /> (defaults apply when the section
    /// is absent). Pair with <c>app.UseRateLimiter()</c> after
    /// authentication so the partition sees the subject.
    /// </summary>
    /// <returns>The same collection, for chaining.</returns>
    /// <exception cref="InvalidOperationException">
    /// The permit limit or window is not positive.
    /// </exception>
    public static IServiceCollection AddRequestRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration,
        string sectionName = RequestRateLimitOptions.SectionName)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var options = configuration.GetSection(sectionName).Get<RequestRateLimitOptions>()
            ?? new RequestRateLimitOptions();

        return services.AddRequestRateLimiting(options);
    }

    /// <summary>
    /// Registers the limiter with the given options. Pair with
    /// <c>app.UseRateLimiter()</c> after authentication so the partition
    /// sees the subject. A rejected request answers 429 with a
    /// <c>Retry-After</c> header in seconds, and with the
    /// <c>"Request.RateLimited"</c> error body when
    /// <c>UseApiErrorHandling</c> runs before the limiter.
    /// </summary>
    /// <returns>The same collection, for chaining.</returns>
    /// <exception cref="InvalidOperationException">
    /// The permit limit or window is not positive.
    /// </exception>
    public static IServiceCollection AddRequestRateLimiting(
        this IServiceCollection services,
        RequestRateLimitOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.Validate() is { } failure)
        {
            throw new InvalidOperationException(failure);
        }

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = (context, _) =>
            {
                // Only a header: the empty 429 then gets the shared error
                // body from the status-code pages.
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((long)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                }

                return ValueTask.CompletedTask;
            };
            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
                httpContext => RateLimitPartition.GetFixedWindowLimiter(
                    PartitionKey(httpContext),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = options.PermitLimit,
                        Window = TimeSpan.FromSeconds(options.WindowSeconds)
                    }));
        });

        return services;
    }

    /// <summary>
    /// The key a request is limited under: <c>user:{subject}</c> for a
    /// caller whose principal carries a subject, otherwise
    /// <c>ip:{address}</c>. The subject is the <c>sub</c> claim, or
    /// <see cref="ClaimTypes.NameIdentifier" /> when there is none.
    /// </summary>
    public static string PartitionKey(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var subject = Subject(httpContext.User, SubjectClaimType)
            ?? Subject(httpContext.User, ClaimTypes.NameIdentifier);

        return subject is null
            ? $"ip:{httpContext.Connection.RemoteIpAddress}"
            : $"user:{subject}";
    }

    private static string? Subject(ClaimsPrincipal user, string claimType)
    {
        var value = user.FindFirst(claimType)?.Value;

        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
