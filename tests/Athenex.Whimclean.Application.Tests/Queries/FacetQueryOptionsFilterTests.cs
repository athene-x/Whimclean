using Athenex.Whimclean.Application.Queries;

namespace Athenex.Whimclean.Application.Tests.Queries;

public sealed class FacetQueryOptionsFilterTests
{
    private static readonly FilterTerm A = new("a", "1");
    private static readonly FilterTerm B = new("b", "2");
    private static readonly FilterTerm C = new("c", "3");

    [Fact]
    public void Constructor_ExposesFlatFiltersAsAConjunction()
    {
        var options = new FacetQueryOptions("category", filters: [A, B]);

        Assert.Equal(new FilterGroup(FilterLogic.And, [A, B]), options.Filter);
        Assert.Equal([A, B], options.Filters);
    }

    [Fact]
    public void Constructor_WithoutFilters_HasNoFilter()
    {
        var options = new FacetQueryOptions("category");

        Assert.Null(options.Filter);
        Assert.Empty(options.Filters);
    }

    [Fact]
    public void WithFilter_KeepsADisjunctionAndRefusesTheFlatList()
    {
        var filter = new FilterGroup(
            FilterLogic.And,
            [new FilterGroup(FilterLogic.Or, [A, B]), C]);

        var options = FacetQueryOptions.WithFilter(" category ", " term ", SortDirection.Descending, filter, 5);

        Assert.Equal("category", options.Field);
        Assert.Equal("term", options.SearchTerm);
        Assert.Equal(SortDirection.Descending, options.Direction);
        Assert.Equal(5, options.Limit);
        Assert.Same(filter, options.Filter);
        Assert.Throws<InvalidOperationException>(() => options.Filters);
    }

    [Fact]
    public void WithFilter_OfConjunction_ExposesFlatFilters()
    {
        var options = FacetQueryOptions.WithFilter(
            "category",
            filter: new FilterGroup(FilterLogic.And, [A, B]));

        Assert.Equal([A, B], options.Filters);
    }

    [Fact]
    public void WithFilter_WithTooManyComparisons_ThrowsArgumentException()
    {
        var filter = new FilterGroup(
            FilterLogic.Or,
            Enumerable.Range(0, ListQueryOptions.MaximumFilterTerms + 1)
                .Select(index => new FilterTerm("f", index.ToString())));

        Assert.Throws<ArgumentException>(
            () => FacetQueryOptions.WithFilter("category", filter: filter));
    }

    [Fact]
    public void WithFilter_NestedTooDeep_ThrowsArgumentException()
    {
        FilterNode filter = A;
        var logic = FilterLogic.And;

        for (var depth = 0; depth <= ListQueryOptions.MaximumFilterDepth; depth++)
        {
            filter = new FilterGroup(logic, [filter, new FilterTerm("d", depth.ToString())]);
            logic = logic == FilterLogic.And ? FilterLogic.Or : FilterLogic.And;
        }

        Assert.Throws<ArgumentException>(
            () => FacetQueryOptions.WithFilter("category", filter: filter));
    }

    [Fact]
    public void WithFilter_ValidatesFieldAndLimit()
    {
        Assert.ThrowsAny<ArgumentException>(() => FacetQueryOptions.WithFilter(" "));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => FacetQueryOptions.WithFilter("category", limit: FacetQueryOptions.MaximumLimit + 1));
    }
}
