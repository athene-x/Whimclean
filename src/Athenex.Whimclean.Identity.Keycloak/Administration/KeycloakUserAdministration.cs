using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Athenex.Whimclean.Domain.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Athenex.Whimclean.Identity.Keycloak.Administration;

/// <summary>
/// <see cref="IKeycloakUserAdministration" /> over the Keycloak admin
/// REST API. Failures are logged with the request path and the start of
/// the response body, never the query string that carries an email, and returned as
/// <see cref="KeycloakErrors" />; nothing from Keycloak reaches the
/// caller's response.
/// </summary>
/// <param name="httpClient">Client whose base address is the Keycloak URL.</param>
/// <param name="options">Realm and password-setup settings.</param>
/// <param name="tokenProvider">Supplies the service-account token.</param>
/// <param name="logger">Receives failed requests.</param>
public sealed class KeycloakUserAdministration(
    HttpClient httpClient,
    IOptions<KeycloakAdminOptions> options,
    KeycloakAdminTokenProvider tokenProvider,
    ILogger<KeycloakUserAdministration> logger)
    : IKeycloakUserAdministration
{
    private const string UpdatePasswordAction = "UPDATE_PASSWORD";

    private static readonly string[] PasswordSetupActions = [UpdatePasswordAction, "VERIFY_EMAIL"];

    private readonly KeycloakAdminOptions _options = options.Value;

    private const int MaximumLoggedBodyLength = 1024;

    private string UsersUrl => $"admin/realms/{Uri.EscapeDataString(_options.Realm)}/users";

    /// <inheritdoc />
    public async ValueTask<Result<KeycloakUserLookup>> FindUserByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        try
        {
            using var response = await SendAsync(
                HttpMethod.Get,
                $"{UsersUrl}?email={Uri.EscapeDataString(email)}&exact=true",
                content: null,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return await FailAsync(response, cancellationToken);
            }

            var users = await response.Content
                .ReadFromJsonAsync<List<KeycloakUserRepresentation>>(cancellationToken);
            var user = users?.FirstOrDefault();

            return user?.Id is null
                ? KeycloakUserLookup.NotFound
                : new KeycloakUserLookup(ToUser(user, email));
        }
        catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
        {
            return Fail(exception);
        }
    }

    /// <inheritdoc />
    public async ValueTask<Result<KeycloakUser>> CreateUserAsync(
        string email,
        string firstName,
        string? lastName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(firstName);

        try
        {
            var representation = new KeycloakUserRepresentation
            {
                Username = email,
                Email = email,
                FirstName = firstName,
                LastName = lastName,
                Enabled = true,
                EmailVerified = false,
                RequiredActions = PasswordSetupActions
            };

            using var response = await SendAsync(
                HttpMethod.Post,
                UsersUrl,
                () => JsonContent.Create(representation),
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                return KeycloakErrors.UserAlreadyExists;
            }

            if (!response.IsSuccessStatusCode)
            {
                return await FailAsync(response, cancellationToken);
            }

            var subject = response.Headers.Location?.Segments.LastOrDefault()?.Trim('/');

            if (string.IsNullOrWhiteSpace(subject))
            {
                logger.LogError("Keycloak created a user without a Location header.");
                return KeycloakErrors.Unavailable;
            }

            return new KeycloakUser(subject, email, firstName, lastName);
        }
        catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
        {
            return Fail(exception);
        }
    }

    /// <inheritdoc />
    public async ValueTask<Result<bool>> RequiresPasswordSetupAsync(
        string subject,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        try
        {
            using var response = await SendAsync(
                HttpMethod.Get,
                UserUrl(subject),
                content: null,
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return KeycloakErrors.UserNotFound;
            }

            if (!response.IsSuccessStatusCode)
            {
                return await FailAsync(response, cancellationToken);
            }

            var user = await response.Content
                .ReadFromJsonAsync<KeycloakUserRepresentation>(cancellationToken);

            return user?.RequiredActions?.Contains(UpdatePasswordAction) == true;
        }
        catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
        {
            return Fail(exception);
        }
    }

    /// <inheritdoc />
    public async ValueTask<Result> SendPasswordSetupEmailAsync(
        string subject,
        string? returnPath = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        if (!TryBuildPasswordSetupQuery(returnPath, out var query))
        {
            return KeycloakErrors.InvalidReturnPath;
        }

        try
        {
            using var response = await SendAsync(
                HttpMethod.Put,
                $"{UserUrl(subject)}/execute-actions-email{query}",
                () => JsonContent.Create(PasswordSetupActions),
                cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                return Result.Success();
            }

            return await FailAsync(response, cancellationToken, KeycloakErrors.PasswordSetupEmailNotSent);
        }
        catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
        {
            return Fail(exception);
        }
    }

    /// <inheritdoc />
    public ValueTask<Result> UpdateUserNameAsync(
        string subject,
        string firstName,
        string? lastName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(firstName);

        return UpdateUserAsync(
            subject,
            user =>
            {
                user["firstName"] = firstName;
                user["lastName"] = lastName ?? string.Empty;
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<Result> SetUserEnabledAsync(
        string subject,
        bool enabled,
        CancellationToken cancellationToken = default) =>
        UpdateUserAsync(subject, user => user["enabled"] = enabled, cancellationToken);

    /// <inheritdoc />
    public async ValueTask<Result> DeleteUserAsync(
        string subject,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        try
        {
            using var response = await SendAsync(
                HttpMethod.Delete,
                UserUrl(subject),
                content: null,
                cancellationToken);

            return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound
                ? Result.Success()
                : await FailAsync(response, cancellationToken);
        }
        catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
        {
            return Fail(exception);
        }
    }

    private async ValueTask<Result> UpdateUserAsync(
        string subject,
        Action<JsonObject> change,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);

        try
        {
            using var current = await SendAsync(
                HttpMethod.Get,
                UserUrl(subject),
                content: null,
                cancellationToken);

            if (current.StatusCode == HttpStatusCode.NotFound)
            {
                return KeycloakErrors.UserNotFound;
            }

            if (!current.IsSuccessStatusCode)
            {
                return await FailAsync(current, cancellationToken);
            }

            var user = await current.Content.ReadFromJsonAsync<JsonObject>(cancellationToken);

            if (user is null)
            {
                return KeycloakErrors.Unavailable;
            }

            change(user);

            using var response = await SendAsync(
                HttpMethod.Put,
                UserUrl(subject),
                () => JsonContent.Create(user),
                cancellationToken);

            return response.IsSuccessStatusCode
                ? Result.Success()
                : await FailAsync(response, cancellationToken);
        }
        catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
        {
            return Fail(exception);
        }
    }

    private string UserUrl(string subject) => $"{UsersUrl}/{Uri.EscapeDataString(subject)}";

    private bool TryBuildPasswordSetupQuery(string? returnPath, out string query)
    {
        query = string.Empty;

        // The path comes from the request, so it must stay a path: "//host",
        // "/\host" and "@host" would otherwise move the link elsewhere.
        if (returnPath is not null &&
            (!returnPath.StartsWith('/') ||
             returnPath.StartsWith("//", StringComparison.Ordinal) ||
             returnPath.Contains('\\') ||
             returnPath.Any(char.IsControl)))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(_options.PasswordSetupRedirectUrl))
        {
            return true;
        }

        var redirectUrl = returnPath is null
            ? _options.PasswordSetupRedirectUrl
            : $"{_options.PasswordSetupRedirectUrl.TrimEnd('/')}{returnPath}";

        if (returnPath is not null && !HasSameOrigin(redirectUrl, _options.PasswordSetupRedirectUrl))
        {
            return false;
        }

        query = $"?client_id={Uri.EscapeDataString(_options.PasswordSetupClientId!)}" +
                $"&redirect_uri={Uri.EscapeDataString(redirectUrl)}";
        return true;
    }

    private static bool HasSameOrigin(string url, string configuredUrl) =>
        Uri.TryCreate(url, UriKind.Absolute, out var actual) &&
        Uri.TryCreate(configuredUrl, UriKind.Absolute, out var expected) &&
        string.Equals(actual.Scheme, expected.Scheme, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(actual.Authority, expected.Authority, StringComparison.OrdinalIgnoreCase);

    private static KeycloakUser ToUser(KeycloakUserRepresentation user, string fallbackEmail)
    {
        var email = string.IsNullOrWhiteSpace(user.Email) ? fallbackEmail : user.Email;
        var firstName = string.IsNullOrWhiteSpace(user.FirstName) ? null : user.FirstName;
        var lastName = string.IsNullOrWhiteSpace(user.LastName) ? null : user.LastName;

        // The first non-blank name becomes the first name, so a user with
        // only a last name is still named.
        return (firstName, lastName) switch
        {
            (null, null) => new KeycloakUser(
                user.Id!,
                email,
                string.IsNullOrWhiteSpace(user.Username) ? email : user.Username,
                null),
            (null, _) => new KeycloakUser(user.Id!, email, lastName, null),
            _ => new KeycloakUser(user.Id!, email, firstName, lastName)
        };
    }

    // Sends with the cached service-account token. When Keycloak rejects
    // it before it expires (a restart, a rotated key or secret, a revoked
    // session), the token is dropped and the request sent once more with a
    // fresh one; the content is created per attempt because a sent request
    // cannot be reused.
    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string relativeUrl,
        Func<HttpContent>? content,
        CancellationToken cancellationToken)
    {
        var accessToken = await tokenProvider.GetAccessTokenAsync(httpClient, cancellationToken);
        var response = await SendOnceAsync(method, relativeUrl, content, accessToken, cancellationToken);

        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        response.Dispose();
        tokenProvider.Invalidate(accessToken);
        accessToken = await tokenProvider.GetAccessTokenAsync(httpClient, cancellationToken);

        return await SendOnceAsync(method, relativeUrl, content, accessToken, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendOnceAsync(
        HttpMethod method,
        string relativeUrl,
        Func<HttpContent>? content,
        string accessToken,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, relativeUrl) { Content = content?.Invoke() };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        return await httpClient.SendAsync(request, cancellationToken);
    }

    private async Task<Error> FailAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken,
        Error? error = null)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        // The path only: the query of a user search carries the email.
        logger.LogError(
            "Keycloak admin request {Method} {Path} failed with status {StatusCode}: {Body}",
            response.RequestMessage?.Method,
            response.RequestMessage?.RequestUri?.AbsolutePath,
            (int)response.StatusCode,
            body.Length > MaximumLoggedBodyLength ? body[..MaximumLoggedBodyLength] + "…" : body);

        return error ?? KeycloakErrors.Unavailable;
    }

    private Error Fail(Exception exception)
    {
        logger.LogError(exception, "Keycloak admin request failed.");

        return KeycloakErrors.Unavailable;
    }

    // The failures of talking to Keycloak, as opposed to bugs: the request
    // failed or timed out, or the answer was not the JSON expected. A
    // cancellation the caller asked for still propagates.
    private static bool IsTransportFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or JsonException ||
        (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);
}
