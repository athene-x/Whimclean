using Athenex.Whimclean.Domain.Text;

namespace Athenex.Whimclean.Domain.Tests.Text;

public sealed class TextNormalizerTests
{
    [Theory]
    [InlineData("  Acme   Corp \t Ltd ", "Acme Corp Ltd")]
    [InlineData("single", "single")]
    [InlineData("   ", "")]
    [InlineData("a\r\nb\u00A0\u00A0c", "a b c")]
    public void NormalizeWhitespace_TrimsAndCollapses(string input, string expected)
    {
        Assert.Equal(expected, TextNormalizer.NormalizeWhitespace(input));
    }

    [Theory]
    [InlineData("  Acme   Corp ", "acme-corp")]
    [InlineData("my__slug--here", "my-slug-here")]
    [InlineData("-leading and trailing-", "leading-and-trailing")]
    [InlineData("Ünïcode Name", "ünïcode-name")]
    [InlineData(" -_- ", "")]
    public void NormalizeSlug_LowercasesAndHyphenates(string input, string expected)
    {
        Assert.Equal(expected, TextNormalizer.NormalizeSlug(input));
    }

    [Theory]
    [InlineData("  Acme   Corp ", "Acme Corp")]
    [InlineData("\u0E0A\u0E37\u0E48\u0E2D\u200B\u0E2A\u0E01\u0E38\u0E25", "\u0E0A\u0E37\u0E48\u0E2D\u0E2A\u0E01\u0E38\u0E25")]
    [InlineData("\uFEFFAcme\u00AD Corp\u2060", "Acme Corp")]
    [InlineData("Cafe\u0301", "Caf\u00E9")]
    [InlineData("\u0E01\u0E48\u0E38", "\u0E01\u0E38\u0E48")]
    [InlineData("\u200B \u200B", "")]
    public void NormalizeText_RemovesInvisibleCharactersAndComposes(string input, string expected)
    {
        Assert.Equal(expected, TextNormalizer.NormalizeText(input));
    }

    [Fact]
    public void NormalizeText_KeepsZeroWidthJoiners()
    {
        const string family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";

        Assert.Equal(family, TextNormalizer.NormalizeText(family));
        Assert.Equal("a\u200Cb", TextNormalizer.NormalizeText("a\u200Cb"));
    }

    [Theory]
    // Sara am against nikhahit + sara aa: equal only under form KC.
    [InlineData("\u0E01\u0E33", "\u0E01\u0E4D\u0E32")]
    // Sara i and mai ek in either order: above-base vowels do not reorder.
    [InlineData("\u0E01\u0E34\u0E48", "\u0E01\u0E48\u0E34")]
    public void NormalizeText_LeavesSomeThaiLookAlikesUnequal(string first, string second)
    {
        Assert.NotEqual(
            TextNormalizer.NormalizeText(first),
            TextNormalizer.NormalizeText(second));
    }

    [Fact]
    public void NormalizeText_WithUnpairedSurrogate_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => TextNormalizer.NormalizeText("a\uD800b"));
    }

    [Fact]
    public void NormalizeSlug_OfNormalizedText_DropsInvisibleCharacters()
    {
        Assert.Equal(
            "acme-corp",
            TextNormalizer.NormalizeSlug(TextNormalizer.NormalizeText("Acme\u200B Corp")));
    }

    [Fact]
    public void Normalize_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => TextNormalizer.NormalizeWhitespace(null!));
        Assert.Throws<ArgumentNullException>(() => TextNormalizer.NormalizeSlug(null!));
        Assert.Throws<ArgumentNullException>(() => TextNormalizer.NormalizeText(null!));
    }
}
