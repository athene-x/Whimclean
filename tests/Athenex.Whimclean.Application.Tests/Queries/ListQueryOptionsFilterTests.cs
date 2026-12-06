using Athenex.Whimclean.Application.Queries;

namespace Athenex.Whimclean.Application.Tests.Queries;

public sealed class ListQueryOptionsFilterTests
{
    private static readonly FilterTerm A = new("a", "1");
    private static readonly FilterTerm B = new("b", "2");
    private static readonly FilterTerm C = new("c", "3");

    [Fact]
    public void Constructor_ExposesFlatFiltersAsAConjunction()
    {
        Assert.Null(new ListQueryOptions().Filter);
        Assert.Equal(A, new ListQueryOptions(filters: [A]).Filter);
        Assert.Equal(
            new FilterGroup(FilterLogic.And, [A, B]),
            new ListQueryOptions(filters: [A, B]).Filter);
    }

    [Fact]
    public void WithFilter_ExposesAConjunctionAsFlatFilters()
    {
        var options = ListQueryOptions.WithFilter(
            " x ",
            [new SortTerm("a")],
            new FilterGroup(FilterLogic.And, [A, B]),
            page: 2,
            size: 5);

        Assert.Equal("x", options.SearchTerm);
        Assert.Single(options.Sort);
        Assert.Equal([A, B], options.Filters);
        Assert.Equal(5, options.Offset);
    }

    [Fact]
    public void WithFilter_WithoutAFilter_HasNoFilters()
    {
        var options = ListQueryOptions.WithFilter();

        Assert.Null(options.Filter);
        Assert.Empty(options.Filters);
    }

    [Fact]
    public void Filters_ThrowsWhenTheFilterUsesOr()
    {
        var filter = new FilterGroup(
            FilterLogic.And,
            [new FilterGroup(FilterLogic.Or, [A, B]), C]);
        var options = ListQueryOptions.WithFilter(filter: filter);

        Assert.Equal(filter, options.Filter);
        Assert.Throws<InvalidOperationException>(() => options.Filters);
    }

    [Fact]
    public void WithFilter_RejectsTooManyComparisons()
    {
        var terms = Enumerable
            .Range(0, ListQueryOptions.MaximumFilterTerms + 1)
            .Select(index => new FilterTerm("f", index.ToString()));

        Assert.Throws<ArgumentException>(() =>
            ListQueryOptions.WithFilter(filter: new FilterGroup(FilterLogic.Or, terms)));
    }

    [Fact]
    public void WithFilter_RejectsNestingBeyondTheLimit()
    {
        FilterNode node = A;

        for (var level = 0; level <= ListQueryOptions.MaximumFilterDepth; level++)
        {
            node = new FilterGroup(level % 2 == 0 ? FilterLogic.Or : FilterLogic.And, [node, B]);
        }

        Assert.Equal(ListQueryOptions.MaximumFilterDepth + 1, node.Depth);
        Assert.Throws<ArgumentException>(() => ListQueryOptions.WithFilter(filter: node));
    }
}
