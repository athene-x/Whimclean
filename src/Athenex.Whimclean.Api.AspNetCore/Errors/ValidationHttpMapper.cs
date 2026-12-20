using System.Text;
using System.Text.Json;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;

namespace Athenex.Whimclean.Api.AspNetCore.Errors;

/// <summary>
/// Maps FluentValidation failures to the shared
/// <see cref="ApiErrorResponse"/> body, so Minimal API validation, the
/// FastEndpoints adapter, and hand-written validation all answer with the
/// same 400 shape.
/// </summary>
public static class ValidationHttpMapper
{
    /// <summary>
    /// Error code carried by every validation failure response.
    /// </summary>
    public const string ValidationFailedCode = "Validation.Failed";

    /// <summary>
    /// Builds the <c>"Validation.Failed"</c> response: one
    /// <see cref="ApiErrorDetail"/> per failure, carrying the failure's
    /// error code, message, and the offending property name in camelCase,
    /// each member of a nested path converted on its own
    /// (<c>Items[0].ProductName</c> becomes <c>items[0].productName</c>),
    /// or <see langword="null"/> when the failure is not tied to a
    /// property.
    /// </summary>
    /// <param name="failures">The validation failures to render.</param>
    /// <returns>The error body describing the failures.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="failures"/> is <see langword="null"/>.
    /// </exception>
    public static ApiErrorResponse ToApiErrorResponse(
        this IEnumerable<ValidationFailure> failures)
    {
        ArgumentNullException.ThrowIfNull(failures);

        return new ApiErrorResponse(
            ValidationFailedCode,
            "One or more validation errors occurred.",
            failures
                .Select(failure => new ApiErrorDetail(
                    failure.ErrorCode,
                    failure.ErrorMessage,
                    string.IsNullOrEmpty(failure.PropertyName)
                        ? null
                        : ToFieldName(failure.PropertyName)))
                .ToArray());
    }

    // Camel-cases each member of a property path and leaves indexers, keys
    // included, as they are: "Items[0].ProductName" becomes
    // "items[0].productName".
    private static string ToFieldName(string propertyName)
    {
        var builder = new StringBuilder(propertyName.Length);
        var depth = 0;
        var memberStart = 0;

        for (var index = 0; index <= propertyName.Length; index++)
        {
            var character = index < propertyName.Length ? propertyName[index] : '.';

            if (depth == 0 && character is '.' or '[')
            {
                builder.Append(JsonNamingPolicy.CamelCase.ConvertName(
                    propertyName[memberStart..index]));
                memberStart = index + 1;

                if (index < propertyName.Length)
                {
                    builder.Append(character);
                }
            }
            else if (depth > 0)
            {
                builder.Append(character);
                memberStart = index + 1;
            }

            if (character == '[')
            {
                depth++;
            }
            else if (character == ']' && depth > 0)
            {
                depth--;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Produces the 400 JSON response for a failed validation.
    /// </summary>
    /// <param name="result">The validation outcome to translate.</param>
    /// <returns>
    /// A 400 <see cref="IResult"/> whose body is the
    /// <see cref="ApiErrorResponse"/> built by
    /// <see cref="ToApiErrorResponse"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="result"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="result"/> is valid; a success cannot be mapped to
    /// an error response.
    /// </exception>
    public static IResult ToHttpResult(this ValidationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.IsValid)
        {
            throw new InvalidOperationException(
                "A valid result cannot be mapped to an error response.");
        }

        return Results.Json(
            result.Errors.ToApiErrorResponse(),
            statusCode: StatusCodes.Status400BadRequest);
    }
}
