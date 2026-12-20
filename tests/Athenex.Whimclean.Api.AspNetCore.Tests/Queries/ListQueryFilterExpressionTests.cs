using System.Diagnostics.CodeAnalysis;
using Athenex.Whimclean.Api.AspNetCore.Queries;
using Athenex.Whimclean.Application.Queries;

namespace Athenex.Whimclean.Api.AspNetCore.Tests.Queries;

public sealed class ListQueryFilterExpressionTests
{
    private enum Status
    {
        Active,
        Suspended
    }

    private class ListThingsRequest : ListQueryRequest;

    private sealed class PipeRequest : ListThingsRequest
    {
        protected override IFilterParser GetFilterParser() => new PipeParser();
    }

    private sealed class PipeParser : IFilterParser
    {
        public bool TryParse(
            string? filter,
            out FilterNode? node,
            [NotNullWhen(false)] out string? error)
        {
            error = null;
            node = new FilterGroup(
                FilterLogic.Or,
                filter!.Split('|').Select(value => new FilterTerm("status", value)));
            return true;
        }
    }

    private sealed class OpenValidator : ListQueryRequestValidator<ListThingsRequest>;

    private sealed class AgeOnlyValidator : ListQueryRequestValidator<ListThingsRequest>
    {
        public AgeOnlyValidator() => AllowFilterField("age", FilterOperator.GreaterThanOrEqual);
    }

    private sealed class RestrictedValidator : ListQueryRequestValidator<ListThingsRequest>
    {
        public RestrictedValidator()
        {
            AllowEnumFilterField<Status>("status", FilterOperator.Equal);
            AllowFilterField("role", FilterValues, FilterOperator.Equal);
            AllowFilterField("assignee", FilterValues, FilterOperator.Equal);
            AllowFilterField("leader", FilterValues, FilterOperator.Equal);
            AllowFilterField("age", FilterOperator.GreaterThanOrEqual);
            AllowOrWithin("status");
            AllowOrAcross("assignee", "leader");
        }

        private static bool FilterValues(string value) => Guid.TryParse(value, out _);
    }

    private const string Id = "6f1c3f6e-2a59-4a8e-9a43-0d0b7a2a1a11";

    private static IReadOnlyList<string> Errors(
        ListQueryRequestValidator<ListThingsRequest> validator,
        ListThingsRequest request) =>
        validator.Validate(request).Errors.Select(failure => failure.ErrorMessage).ToList();

    [Fact]
    public void ToListQueryOptions_ParsesTheExpression()
    {
        var options = new ListThingsRequest
        {
            SearchTerm = " x ",
            Sort = "-name",
            Filter = "(status eq 'Active' or status eq 'Suspended') and age ge 18",
            Page = 2,
            Size = 5
        }.ToListQueryOptions();

        Assert.Equal("x", options.SearchTerm);
        Assert.Equal(5, options.Offset);
        Assert.Equal(
            new FilterGroup(
                FilterLogic.And,
                [
                    new FilterGroup(
                        FilterLogic.Or,
                        [new FilterTerm("status", "Active"), new FilterTerm("status", "Suspended")]),
                    new FilterTerm("age", "18", FilterOperator.GreaterThanOrEqual)
                ]),
            options.Filter);
    }

    [Fact]
    public void ToListQueryOptions_KeepsAConjunctionReadableAsFlatFilters()
    {
        var options = new ListThingsRequest { Filter = "status eq 'Active' and age ge 18" }
            .ToListQueryOptions();

        Assert.Equal(
            [new FilterTerm("status", "Active"), new FilterTerm("age", "18", FilterOperator.GreaterThanOrEqual)],
            options.Filters);
    }

    [Fact]
    public void ToListQueryOptions_WithoutAnExpression_ReadsTheOldFilters()
    {
        var options = new ListThingsRequest { Filters = ["status:eq:Active"], Filter = " " }
            .ToListQueryOptions();

        Assert.Equal([new FilterTerm("status", "Active")], options.Filters);
    }

    [Fact]
    public void ToListQueryOptions_RejectsBothForms()
    {
        var request = new ListThingsRequest
        {
            Filters = ["status:eq:Active"],
            Filter = "age ge 18"
        };

        Assert.Throws<FormatException>(() => request.ToListQueryOptions());
        Assert.Contains("Supply either 'filter' or 'filters', not both.", Errors(new OpenValidator(), request));
    }

    [Fact]
    public void ToListQueryOptions_UsesTheParserOfTheRequest()
    {
        var options = new PipeRequest { Filter = "a|b" }.ToListQueryOptions();

        Assert.Equal(
            new FilterGroup(FilterLogic.Or, [new FilterTerm("status", "a"), new FilterTerm("status", "b")]),
            options.Filter);
    }

    [Fact]
    public void Validator_ReportsSyntaxErrors()
    {
        var errors = Errors(new OpenValidator(), new ListThingsRequest { Filter = "status eq Active" });

        Assert.Contains("must be written in single quotes", Assert.Single(errors));
        Assert.Throws<FormatException>(() =>
            new ListThingsRequest { Filter = "status eq Active" }.ToListQueryOptions());
    }

    [Fact]
    public void Validator_EnforcesTheLimits()
    {
        var tooLong = "a eq '" + new string('x', ListQueryParser.MaximumFilterLength) + "'";
        var tooMany = string.Join(
            " and ",
            Enumerable.Range(0, ListQueryOptions.MaximumFilterTerms + 1).Select(index => $"a eq {index}"));
        var tooDeep = "(((a eq 1 or b eq 2) and c eq 3) or d eq 4) and e eq 5";
        var deepest = "((a eq 1 or b eq 2) and c eq 3) or d eq 4";

        Assert.Contains("cannot exceed", Assert.Single(Errors(new OpenValidator(), new() { Filter = tooLong })));
        Assert.Contains("more than 20 comparisons", Assert.Single(Errors(new OpenValidator(), new() { Filter = tooMany })));
        Assert.Contains("deeper than 3 levels", Assert.Single(Errors(new OpenValidator(), new() { Filter = tooDeep })));
        Assert.DoesNotContain(
            Errors(new OpenValidator(), new() { Filter = deepest }),
            error => error.Contains("deeper"));
    }

    [Fact]
    public void Validator_RejectsOrUnlessAllowed()
    {
        var errors = Errors(new AgeOnlyValidator(), new() { Filter = "age ge 1 or age ge 2" });

        Assert.Equal(["Filter cannot join 'age' with 'or'."], errors);
        Assert.Empty(Errors(new AgeOnlyValidator(), new() { Filter = "age ge 1 and age ge 2" }));
    }

    [Theory]
    [InlineData("a eq 1")]
    [InlineData("a eq 1 and b eq 2")]
    [InlineData("a eq 1 or a eq 2")]
    public void Validator_WithoutAllowedFields_RejectsEveryFilterExpression(string filter)
    {
        Assert.Equal(
            ["This endpoint does not accept a filter expression."],
            Errors(new OpenValidator(), new() { Filter = filter }));
    }

    [Fact]
    public void Validator_WithoutAllowedFields_StillAcceptsRepeatedFilters()
    {
        Assert.Empty(Errors(new OpenValidator(), new() { Filters = ["a:eq:1", "b:eq:2"] }));
    }

    [Theory]
    [InlineData("status eq 'Active' or status eq 'Suspended'")]
    [InlineData("(status eq 'active' or status eq 'SUSPENDED') and role eq " + Id)]
    [InlineData("assignee eq " + Id + " or leader eq " + Id)]
    [InlineData("assignee eq " + Id + " or assignee eq " + Id)]
    [InlineData("(assignee eq " + Id + " or leader eq " + Id + ") and (status eq 'Active' or status eq 'Suspended')")]
    public void RestrictedValidator_AcceptsAllowedExpressions(string filter)
    {
        Assert.Empty(Errors(new RestrictedValidator(), new() { Filter = filter }));
    }

    [Theory]
    [InlineData("role eq " + Id + " or role eq " + Id, "Filter cannot join 'role' with 'or'.")]
    [InlineData("status eq 'Active' or role eq " + Id, "Filter cannot join 'role', 'status' with 'or'.")]
    [InlineData("assignee eq " + Id + " or leader eq " + Id + " or status eq 'Active'", "Filter cannot join 'assignee', 'leader', 'status' with 'or'.")]
    [InlineData("(status eq 'Active' and role eq " + Id + ") or status eq 'Suspended'", "Filter cannot join 'role', 'status' with 'or'.")]
    [InlineData("status eq 'Gone'", "Filter value 'Gone' is not valid for field 'status'.")]
    [InlineData("status ne 'Active'", "Filter operator 'NotEqual' is not supported for field 'status'.")]
    [InlineData("other eq 1", "Filter field 'other' is not supported.")]
    [InlineData("role eq 'abc'", "Filter value 'abc' is not valid for field 'role'.")]
    public void RestrictedValidator_RejectsEverythingElse(string filter, string expected)
    {
        Assert.Equal([expected], Errors(new RestrictedValidator(), new() { Filter = filter }));
    }
}
