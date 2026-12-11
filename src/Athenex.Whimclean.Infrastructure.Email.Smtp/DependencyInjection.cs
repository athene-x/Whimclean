using Athenex.Whimclean.Application.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Athenex.Whimclean.Infrastructure.Email.Smtp;

/// <summary>
/// Service registrations for SMTP email.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers <see cref="SmtpEmailSender" /> as the
    /// <see cref="IEmailSender" /> with options bound from
    /// <paramref name="sectionName" /> of
    /// <paramref name="configuration" /> and validated when the host
    /// starts, so a missing setting stops the application from starting
    /// instead of failing the first send. An existing
    /// <see cref="IEmailSender" /> wins.
    /// </summary>
    /// <returns>The same collection, for chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="configuration" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="sectionName" /> is <see langword="null" /> or
    /// whitespace.
    /// </exception>
    public static IServiceCollection AddSmtpEmailSender(
        this IServiceCollection services,
        IConfiguration configuration,
        string sectionName = SmtpEmailOptions.SectionName)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(sectionName);

        services
            .AddOptions<SmtpEmailOptions>()
            .Bind(configuration.GetSection(sectionName))
            .ValidateOnStart();

        return services.AddSmtpEmailSender(configure: null);
    }

    /// <summary>
    /// Registers <see cref="SmtpEmailSender" /> as the
    /// <see cref="IEmailSender" /> (via <c>TryAddScoped</c>, so an existing
    /// sender wins) with options from <paramref name="configure" />,
    /// validated when first resolved. To bind the options from
    /// configuration and validate them when the host starts, use the
    /// overload that takes an <see cref="IConfiguration" />.
    /// </summary>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddSmtpEmailSender(
        this IServiceCollection services,
        Action<SmtpEmailOptions>? configure = null)
    {
        var builder = services.AddOptions<SmtpEmailOptions>();

        if (configure is not null)
        {
            builder.Configure(configure);
        }

        services.TryAddEnumerable(ServiceDescriptor.Singleton<
            IValidateOptions<SmtpEmailOptions>,
            SmtpEmailOptionsValidator>());
        services.TryAddScoped<IEmailSender, SmtpEmailSender>();

        return services;
    }

    private sealed class SmtpEmailOptionsValidator : IValidateOptions<SmtpEmailOptions>
    {
        public ValidateOptionsResult Validate(string? name, SmtpEmailOptions options) =>
            options.Validate() is { } failure
                ? ValidateOptionsResult.Fail(failure)
                : ValidateOptionsResult.Success;
    }
}
