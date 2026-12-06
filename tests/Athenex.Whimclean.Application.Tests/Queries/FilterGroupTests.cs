using Athenex.Whimclean.Application.Queries;

namespace Athenex.Whimclean.Application.Tests.Queries;

public sealed class FilterGroupTests
{
    private static readonly FilterTerm A = new("a", "1");
    private static readonly FilterTerm B = new("b", "2");
    private static readonly FilterTerm C = new("c", "3");

    [Fact]
    public void Term_IsALeaf()
    {
        Assert.Equal([A], A.Terms);
        Assert.Equal(0, A.Depth);
        Assert.False(A.HasDisjunction);
    }

    [Fact]
    public void Group_MergesChildGroupsWithTheSameLogic()
    {
        var group = new FilterGroup(
            FilterLogic.And,
            [A, new FilterGroup(FilterLogic.And, [B, C])]);

        Assert.Equal([A, B, C], group.Children);
        Assert.Equal(1, group.Depth);
        Assert.False(group.HasDisjunction);
    }

    [Fact]
    public void Group_KeepsChildGroupsWithOtherLogic()
    {
        var or = new FilterGroup(FilterLogic.Or, [A, B]);
        var group = new FilterGroup(FilterLogic.And, [or, C]);

        Assert.Equal([or, C], group.Children);
        Assert.Equal([A, B, C], group.Terms);
        Assert.Equal(2, group.Depth);
        Assert.True(group.HasDisjunction);
    }

    [Fact]
    public void Group_ComparesByLogicAndChildren()
    {
        Assert.Equal(
            new FilterGroup(FilterLogic.Or, [A, B]),
            new FilterGroup(FilterLogic.Or, [new FilterTerm("a", "1"), new FilterTerm("b", "2")]));
        Assert.Equal(
            new FilterGroup(FilterLogic.Or, [A, B]).GetHashCode(),
            new FilterGroup(FilterLogic.Or, [A, B]).GetHashCode());
        Assert.NotEqual(
            new FilterGroup(FilterLogic.Or, [A, B]),
            new FilterGroup(FilterLogic.And, [A, B]));
        Assert.NotEqual(
            new FilterGroup(FilterLogic.Or, [A, B]),
            new FilterGroup(FilterLogic.Or, [B, A]));
    }

    [Fact]
    public void Group_RejectsFewerThanTwoNodesAndNulls()
    {
        Assert.Throws<ArgumentNullException>(() => new FilterGroup(FilterLogic.And, null!));
        Assert.Throws<ArgumentException>(() => new FilterGroup(FilterLogic.And, []));
        Assert.Throws<ArgumentException>(() => new FilterGroup(FilterLogic.And, [A]));
        Assert.Throws<ArgumentException>(() => new FilterGroup(FilterLogic.And, [A, null!]));
    }
}
