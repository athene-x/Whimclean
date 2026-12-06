using System.Linq.Expressions;
using Athenex.Whimclean.Application.Queries;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Queries;

namespace Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Tests.Queries;

public sealed class FilterPredicateTests
{
    private sealed record Person(string Name, string Status, int Age);

    private static readonly Person[] People =
    [
        new("Ann", "Active", 30),
        new("Bo", "Suspended", 17),
        new("Chai", "Removed", 45),
        new("Dee", "Active", 16)
    ];

    private static Expression<Func<Person, bool>>? PredicateFor(FilterTerm term) =>
        (term.Field, term.Operator) switch
        {
            ("status", FilterOperator.Equal) => person => person.Status == term.Value,
            ("age", FilterOperator.GreaterThanOrEqual) when int.TryParse(term.Value, out var age) =>
                person => person.Age >= age,
            ("name", FilterOperator.Equal) => person => person.Name == term.Value,
            _ => null
        };

    private static string[] Names(FilterNode? filter) =>
        People.AsQueryable().ApplyFilter(filter, PredicateFor).Select(person => person.Name).ToArray();

    private static FilterTerm Status(string value) => new("status", value);

    private static FilterTerm Adult => new("age", "18", FilterOperator.GreaterThanOrEqual);

    [Fact]
    public void ApplyFilter_WithoutAFilter_LeavesTheQueryUnchanged()
    {
        var query = People.AsQueryable();

        Assert.Same(query, query.ApplyFilter(null, PredicateFor));
    }

    [Fact]
    public void ApplyFilter_AppliesASingleComparison()
    {
        Assert.Equal(["Ann", "Dee"], Names(Status("Active")));
    }

    [Fact]
    public void ApplyFilter_JoinsAnAndGroup()
    {
        Assert.Equal(["Ann"], Names(new FilterGroup(FilterLogic.And, [Status("Active"), Adult])));
    }

    [Fact]
    public void ApplyFilter_JoinsAnOrGroup()
    {
        Assert.Equal(
            ["Ann", "Bo", "Dee"],
            Names(new FilterGroup(FilterLogic.Or, [Status("Active"), Status("Suspended")])));
    }

    [Fact]
    public void ApplyFilter_RespectsNesting()
    {
        var activeOrSuspended = new FilterGroup(FilterLogic.Or, [Status("Active"), Status("Suspended")]);

        Assert.Equal(["Ann"], Names(new FilterGroup(FilterLogic.And, [activeOrSuspended, Adult])));
        Assert.Equal(
            ["Ann", "Bo"],
            Names(new FilterGroup(
                FilterLogic.Or,
                [new FilterGroup(FilterLogic.And, [Status("Active"), Adult]), Status("Suspended")])));
    }

    [Fact]
    public void Build_UsesOneParameterAndNoInvocations()
    {
        var predicate = FilterPredicate.Build<Person>(
            new FilterGroup(FilterLogic.Or, [Status("Active"), Status("Suspended")]),
            PredicateFor);

        var text = predicate.ToString();

        Assert.StartsWith("entity => ", text);
        Assert.Contains("OrElse", text);
        Assert.DoesNotContain("Invoke", text);
        Assert.DoesNotContain("person", text);
    }

    [Fact]
    public void Build_ThrowsForAComparisonTheQueryDoesNotKnow()
    {
        var filter = new FilterGroup(FilterLogic.Or, [Status("Active"), new FilterTerm("unknown", "1")]);

        var exception = Assert.Throws<NotSupportedException>(() =>
            FilterPredicate.Build<Person>(filter, PredicateFor));

        Assert.Contains("'unknown'", exception.Message);
        Assert.Throws<NotSupportedException>(() =>
            FilterPredicate.Build<Person>(new FilterTerm("age", "x", FilterOperator.GreaterThanOrEqual), PredicateFor));
    }

    [Fact]
    public void Build_RejectsNullArguments()
    {
        Assert.Throws<ArgumentNullException>(() => FilterPredicate.Build<Person>(null!, PredicateFor));
        Assert.Throws<ArgumentNullException>(() => FilterPredicate.Build<Person>(Status("Active"), null!));
    }
}
