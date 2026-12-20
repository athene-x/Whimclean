using Athenex.Whimclean.Api.AspNetCore.Errors;
using FluentValidation.Results;

namespace Athenex.Whimclean.Api.AspNetCore.Tests.Errors;

public sealed class ValidationHttpMapperTests
{
    [Fact]
    public void ToApiErrorResponse_RendersFailuresWithCamelCaseFields()
    {
        var failures = new[]
        {
            new ValidationFailure("SearchTerm", "Too long.") { ErrorCode = "MaximumLengthValidator" },
            new ValidationFailure("Filters[0]", "Bad filter.") { ErrorCode = "CustomValidator" },
            new ValidationFailure(string.Empty, "Whole request.") { ErrorCode = "PredicateValidator" }
        };

        var response = failures.ToApiErrorResponse();

        Assert.Equal(ValidationHttpMapper.ValidationFailedCode, response.Code);
        Assert.NotNull(response.Errors);
        Assert.Collection(
            response.Errors,
            error =>
            {
                Assert.Equal("MaximumLengthValidator", error.Code);
                Assert.Equal("Too long.", error.Description);
                Assert.Equal("searchTerm", error.Field);
            },
            error => Assert.Equal("filters[0]", error.Field),
            error => Assert.Null(error.Field));
    }

    [Theory]
    [InlineData("Address.Street", "address.street")]
    [InlineData("Items[0].ProductName", "items[0].productName")]
    [InlineData("Orders[1].Lines[2].UnitPrice", "orders[1].lines[2].unitPrice")]
    [InlineData("Values[Key.Part].Amount", "values[Key.Part].amount")]
    [InlineData("[0].Name", "[0].name")]
    public void ToApiErrorResponse_CamelCasesEachMemberOfANestedPath(string propertyName, string expectedField)
    {
        var response = new[] { new ValidationFailure(propertyName, "Invalid.") }.ToApiErrorResponse();

        Assert.NotNull(response.Errors);
        Assert.Equal(expectedField, Assert.Single(response.Errors).Field);
    }

    [Fact]
    public void ToHttpResult_RejectsValidResult()
    {
        Assert.Throws<InvalidOperationException>(() => new ValidationResult().ToHttpResult());
    }
}
