using Athenex.Whimclean.Application.Pagination;

namespace Athenex.Whimclean.Application.Tests.Pagination;

public sealed class KeysetPagedResultExtensionsTests
{
    [Fact]
    public void Map_KeepsSizeAndNextKey()
    {
        var page = new KeysetPagedResult<int, string>([1, 2], 2, "cursor");

        var mapped = page.Map(item => $"#{item}");

        Assert.Equal(["#1", "#2"], mapped.Items);
        Assert.Equal(2, mapped.Size);
        Assert.True(mapped.HasNextPage);
        Assert.Equal("cursor", mapped.NextKey);
    }

    [Fact]
    public void Map_OfFinalPage_StaysFinal()
    {
        var page = new KeysetPagedResult<int, string>([1], 10);

        var mapped = page.Map(item => item * 2);

        Assert.Equal([2], mapped.Items);
        Assert.False(mapped.HasNextPage);
        Assert.Throws<InvalidOperationException>(() => mapped.NextKey);
    }

    [Fact]
    public void Map_RejectsNullArguments()
    {
        var page = new KeysetPagedResult<int, string>([1], 10);

        Assert.Throws<ArgumentNullException>(
            () => ((KeysetPagedResult<int, string>)null!).Map(item => item));
        Assert.Throws<ArgumentNullException>(
            () => page.Map<int, string, int>(null!));
    }
}
