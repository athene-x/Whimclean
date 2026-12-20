namespace Athenex.Whimclean.Domain.Text;

/// <summary>
/// Normalizes user-entered text before it becomes part of a domain value,
/// so equal-looking input is stored the same way. The methods do not
/// restrict the character set: callers that need one (for example a slug
/// used as a DNS label) validate the result.
/// </summary>
public static class TextNormalizer
{
    private static readonly char[] SlugSeparators = [' ', '-', '_'];

    /// <summary>
    /// Trims <paramref name="value" /> and collapses every run of
    /// whitespace to a single space.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    public static string NormalizeWhitespace(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// Lower-cases <paramref name="value" /> and turns every run of
    /// whitespace, hyphens and underscores into a single hyphen, with no
    /// leading or trailing hyphen. Other characters pass through, so
    /// callers that need a strict character set validate the result. The
    /// result is empty when <paramref name="value" /> holds only
    /// whitespace, hyphens and underscores.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    public static string NormalizeSlug(string value) =>
        string.Join(
            '-',
            NormalizeWhitespace(value)
                .ToLowerInvariant()
                .Split(SlugSeparators, StringSplitOptions.RemoveEmptyEntries));
}
