using System.Buffers;
using System.Text;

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

    // Invisible characters that carry no meaning in a stored name and
    // often arrive with pasted text: soft hyphen, zero-width space, word
    // joiner and zero-width no-break space (byte order mark). The
    // zero-width joiner and non-joiner are kept: they change how emoji
    // and some scripts render.
    private static readonly SearchValues<char> InvisibleCharacters =
        SearchValues.Create("\u00AD\u200B\u2060\uFEFF");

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
    /// Prepares text such as a name for storage and comparison: removes
    /// invisible characters (soft hyphen U+00AD, zero-width space U+200B,
    /// word joiner U+2060 and zero-width no-break space U+FEFF), applies
    /// Unicode normalization form C, then trims and collapses whitespace
    /// as <see cref="NormalizeWhitespace" /> does.
    /// </summary>
    /// <remarks>
    /// Form C makes a letter typed with a combining accent equal to its
    /// precomposed form, and puts a Thai below-base vowel and a tone mark
    /// in one order. Other Thai input that looks the same stays unequal:
    /// an above-base vowel and a tone mark typed in either order (for
    /// example sara i then mai ek, or mai ek then sara i), and sara am
    /// (U+0E33) against nikhahit followed by sara aa (U+0E4D U+0E32).
    /// Pass the result to <see cref="NormalizeSlug" /> to build a slug
    /// from pasted text.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="value" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="value" /> contains an unpaired surrogate, so it is
    /// not valid Unicode text.
    /// </exception>
    public static string NormalizeText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        var visible = value.AsSpan().ContainsAny(InvisibleCharacters)
            ? RemoveInvisibleCharacters(value)
            : value;

        return NormalizeWhitespace(visible.Normalize(NormalizationForm.FormC));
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

    private static string RemoveInvisibleCharacters(string value)
    {
        var builder = new StringBuilder(value.Length);

        foreach (var character in value)
        {
            if (!InvisibleCharacters.Contains(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
