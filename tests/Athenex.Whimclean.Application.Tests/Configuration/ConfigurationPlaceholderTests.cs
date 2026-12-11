using Athenex.Whimclean.Application.Configuration;

namespace Athenex.Whimclean.Application.Tests.Configuration;

public sealed class ConfigurationPlaceholderTests
{
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("<set-via-user-secrets>", true)]
    [InlineData("Host=db;Password=<set-via-user-secrets>", true)]
    [InlineData("Host=db;Password=secret", false)]
    public void IsUnset_DetectsMissingBlankAndPlaceholderValues(string? value, bool expected)
    {
        Assert.Equal(expected, ConfigurationPlaceholder.IsUnset(value));
    }
}
