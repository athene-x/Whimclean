using Athenex.Whimclean.Application.Queries;

namespace Athenex.Whimclean.Application.Tests.Queries;

public sealed class EnumFilterTests
{
    [Theory]
    [InlineData("Active", Status.Active)]
    [InlineData("archived", Status.Archived)]
    [InlineData("  DRAFT ", Status.Draft)]
    [InlineData("_Hidden", Status._Hidden)]
    public void TryParse_WithMemberName_ReturnsMember(string value, Status expected)
    {
        Assert.True(EnumFilter.TryParse<Status>(value, out var status));
        Assert.Equal(expected, status);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("+1")]
    [InlineData("-1")]
    [InlineData(" 2 ")]
    [InlineData("Active,Draft")]
    [InlineData("Unknown")]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParse_WithoutAMemberName_ReturnsFalse(string value)
    {
        Assert.False(EnumFilter.TryParse<Status>(value, out var status));
        Assert.Equal(default, status);
    }

    [Fact]
    public void Parse_KeepsOnlyMemberNames()
    {
        var statuses = EnumFilter.Parse<Status>(["active", "1", "Archived", "nope"]);

        Assert.Equal([Status.Active, Status.Archived], statuses);
    }

    [Fact]
    public void Parse_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => EnumFilter.Parse<Status>(null!));
    }

    public enum Status
    {
        Draft = 0,
        Active = 1,
        Archived = 2,
        _Hidden = 3
    }
}
