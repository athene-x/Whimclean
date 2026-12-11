using System.Diagnostics.CodeAnalysis;

namespace Athenex.Whimclean.Api.AspNetCore.Configuration;

/// <summary>
/// The marker committed in <c>appsettings.*.json</c> for values that must
/// come from user secrets or environment variables. Kept for existing
/// callers; it forwards to
/// <see cref="Application.Configuration.ConfigurationPlaceholder" />,
/// which code outside the API layer can reference too.
/// </summary>
public static class ConfigurationPlaceholder
{
    /// <summary>The marker text.</summary>
    public const string Value = Application.Configuration.ConfigurationPlaceholder.Value;

    /// <summary>
    /// Whether <paramref name="value" /> is missing, blank, or still the
    /// placeholder.
    /// </summary>
    public static bool IsUnset([NotNullWhen(false)] string? value) =>
        Application.Configuration.ConfigurationPlaceholder.IsUnset(value);
}
