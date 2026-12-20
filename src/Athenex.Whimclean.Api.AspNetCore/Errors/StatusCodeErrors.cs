using Microsoft.AspNetCore.Http;

namespace Athenex.Whimclean.Api.AspNetCore.Errors;

/// <summary>
/// The error body of each status code the framework answers without one,
/// shared by the status-code pages and the <c>BadHttpRequestException</c>
/// mapping so both give the same code for the same status.
/// </summary>
internal static class StatusCodeErrors
{
    private static readonly ApiErrorResponse BadRequest = new(
        "Request.Invalid",
        "The request is invalid.");

    public static ApiErrorResponse? For(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => BadRequest,
        StatusCodes.Status401Unauthorized => new ApiErrorResponse(
            "Authentication.Unauthorized",
            "Authentication is required to access this resource."),
        StatusCodes.Status403Forbidden => new ApiErrorResponse(
            "Authorization.Forbidden",
            "You are not allowed to access this resource."),
        StatusCodes.Status404NotFound => new ApiErrorResponse(
            "Resource.NotFound",
            "The requested resource was not found."),
        StatusCodes.Status405MethodNotAllowed => new ApiErrorResponse(
            "Request.MethodNotAllowed",
            "The HTTP method is not allowed for this resource."),
        StatusCodes.Status413PayloadTooLarge => new ApiErrorResponse(
            "Request.TooLarge",
            "The request body is too large."),
        StatusCodes.Status415UnsupportedMediaType => new ApiErrorResponse(
            "Request.UnsupportedMediaType",
            "The request content type is not supported."),
        StatusCodes.Status429TooManyRequests => new ApiErrorResponse(
            "Request.RateLimited",
            "Too many requests. Try again later."),
        _ => null
    };

    /// <summary>
    /// The body for a malformed request rejected with
    /// <paramref name="statusCode"/>: the status code's own body, or
    /// <c>"Request.Invalid"</c> for a 4xx code without one.
    /// </summary>
    public static ApiErrorResponse ForBadRequest(int statusCode) =>
        For(statusCode) ?? BadRequest;
}
