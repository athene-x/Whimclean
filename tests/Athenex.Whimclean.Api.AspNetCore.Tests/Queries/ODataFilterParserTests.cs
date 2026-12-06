using Athenex.Whimclean.Api.AspNetCore.Queries;
using Athenex.Whimclean.Application.Queries;

namespace Athenex.Whimclean.Api.AspNetCore.Tests.Queries;

public sealed class ODataFilterParserTests
{
    private static FilterNode? Parse(string? filter)
    {
        Assert.True(ODataFilterParser.Instance.TryParse(filter, out var node, out var error), error);
        return node;
    }

    private static string Error(string filter)
    {
        Assert.False(ODataFilterParser.Instance.TryParse(filter, out var node, out var error));
        Assert.Null(node);
        return error!;
    }

    private static FilterGroup And(params FilterNode[] children) => new(FilterLogic.And, children);

    private static FilterGroup Or(params FilterNode[] children) => new(FilterLogic.Or, children);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankInput_HasNoFilter(string? filter)
    {
        Assert.Null(Parse(filter));
    }

    [Theory]
    [InlineData("eq", FilterOperator.Equal)]
    [InlineData("ne", FilterOperator.NotEqual)]
    [InlineData("gt", FilterOperator.GreaterThan)]
    [InlineData("ge", FilterOperator.GreaterThanOrEqual)]
    [InlineData("lt", FilterOperator.LessThan)]
    [InlineData("le", FilterOperator.LessThanOrEqual)]
    [InlineData("EQ", FilterOperator.Equal)]
    public void Comparison_MapsTheOperator(string code, FilterOperator expected)
    {
        Assert.Equal(new FilterTerm("age", "18", expected), Parse($"age {code} 18"));
    }

    [Theory]
    [InlineData("contains(name,'ab')", FilterOperator.Contains)]
    [InlineData("startswith(name, 'ab')", FilterOperator.StartsWith)]
    [InlineData("EndsWith( name , 'ab' )", FilterOperator.EndsWith)]
    public void Function_MapsToATextOperator(string filter, FilterOperator expected)
    {
        Assert.Equal(new FilterTerm("name", "ab", expected), Parse(filter));
    }

    [Theory]
    [InlineData("status eq 'Active'", "Active")]
    [InlineData("name eq 'O''Brien'", "O'Brien")]
    [InlineData("name eq 'a and b or (c)'", "a and b or (c)")]
    [InlineData("name eq ' padded '", " padded ")]
    [InlineData("name eq 'a|b:c,d'", "a|b:c,d")]
    [InlineData("age eq 18", "18")]
    [InlineData("balance eq -12.50", "-12.50")]
    [InlineData("active eq true", "true")]
    [InlineData("active eq FALSE", "FALSE")]
    [InlineData("id eq 6f1c3f6e-2a59-4a8e-9a43-0d0b7a2a1a11", "6f1c3f6e-2a59-4a8e-9a43-0d0b7a2a1a11")]
    [InlineData("due eq 2026-01-31", "2026-01-31")]
    [InlineData("at ge 2026-01-31T08:00:00Z", "2026-01-31T08:00:00Z")]
    [InlineData("at ge 2026-01-31T08:00:00+07:00", "2026-01-31T08:00:00+07:00")]
    public void Value_IsKeptAsWritten(string filter, string expected)
    {
        var term = Assert.IsType<FilterTerm>(Parse(filter));

        Assert.Equal(expected, term.Value);
    }

    [Fact]
    public void And_BindsTighterThanOr()
    {
        var a = new FilterTerm("a", "1");
        var b = new FilterTerm("b", "2");
        var c = new FilterTerm("c", "3");

        Assert.Equal(Or(a, And(b, c)), Parse("a eq 1 or b eq 2 and c eq 3"));
        Assert.Equal(Or(And(a, b), c), Parse("a eq 1 and b eq 2 or c eq 3"));
    }

    [Fact]
    public void Parentheses_OverridePrecedence()
    {
        var a = new FilterTerm("a", "1");
        var b = new FilterTerm("b", "2");
        var c = new FilterTerm("c", "3");

        Assert.Equal(And(Or(a, b), c), Parse("(a eq 1 or b eq 2) and c eq 3"));
        Assert.Equal(And(a, Or(b, c)), Parse("a eq 1 AND (b eq 2 OR c eq 3)"));
    }

    [Fact]
    public void RedundantParenthesesAndChains_Flatten()
    {
        var a = new FilterTerm("a", "1");
        var b = new FilterTerm("b", "2");
        var c = new FilterTerm("c", "3");

        Assert.Equal(a, Parse("((a eq 1))"));
        Assert.Equal(And(a, b, c), Parse("a eq 1 and (b eq 2 and c eq 3)"));
        Assert.Equal(Or(a, b, c), Parse("(a eq 1 or b eq 2) or c eq 3"));
    }

    [Fact]
    public void KeywordsCanBeFieldNames()
    {
        Assert.Equal(
            new FilterGroup(
                FilterLogic.And,
                [new FilterTerm("or", "1"), new FilterTerm("eq", "2")]),
            Parse("or eq 1 and eq eq 2"));
    }

    [Theory]
    [InlineData("status in ('a','b')", "'in' is not supported")]
    [InlineData("not (a eq 1)", "'not' is not supported")]
    [InlineData("not a eq 1", "'not' is not supported")]
    [InlineData("a eq null", "'null' is not supported")]
    [InlineData("a has 1", "unknown operator 'has'")]
    [InlineData("tolower(a) eq 'x'", "function 'tolower' is not supported")]
    [InlineData("a eq Active", "must be written in single quotes")]
    [InlineData("a eq 'open", "missing its closing quote")]
    [InlineData("a eq ''", "a value cannot be empty")]
    [InlineData("contains(a,'')", "a value cannot be empty")]
    [InlineData("contains(a,1)", "needs a quoted text value")]
    [InlineData("contains(a 'x')", "expected ','")]
    [InlineData("a eq", "expected a value but found the end of the filter")]
    [InlineData("a", "expected a comparison operator but found the end of the filter")]
    [InlineData("a eq 1 and", "expected a field name but found the end of the filter")]
    [InlineData("a eq 1 b eq 2", "unexpected 'b'")]
    [InlineData("(a eq 1", "expected ')'")]
    [InlineData("a eq 1)", "unexpected ')'")]
    [InlineData("()", "expected a field name but found ')'")]
    [InlineData("a.b eq 1", "expected a field name but found 'a.b'")]
    [InlineData("1a eq 1", "expected a field name but found '1a'")]
    [InlineData("'a' eq 1", "expected a field name but found 'a'")]
    [InlineData("a add 1 eq 2", "unknown operator 'add'")]
    public void InvalidInput_ReportsTheProblem(string filter, string expected)
    {
        Assert.Contains(expected, Error(filter));
    }

    [Fact]
    public void Error_NamesThePosition()
    {
        Assert.StartsWith("Filter is invalid at position 10:", Error("a eq 1 or"));
        Assert.StartsWith("Filter is invalid at position 3:", Error("a xx 1"));
    }
}
