# Athenex.Whimclean.Identity.Keycloak

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Identity.Keycloak/README-TH.md)

Keycloak integration for Whimclean APIs. It provides:

- JWT bearer authentication with the claim conventions Keycloak tokens use;
- an admin API client for provisioning users with a service account.

## Install

```shell
dotnet add package Athenex.Whimclean.Identity.Keycloak
```

## Authenticate API calls

```csharp
using Athenex.Whimclean.Api.AspNetCore;
using Athenex.Whimclean.Identity.Keycloak;

builder.Services.AddKeycloakAuthentication(builder.Configuration);
builder.Services.AddClaimsCurrentUser<Guid>(options => options.ClaimType = "sub");
```

`AddKeycloakAuthentication(configuration)` binds `KeycloakOptions` from the `Keycloak` section. A different section name can be passed. The other overload takes a `KeycloakOptions` instance.

```json
{
  "Keycloak": {
    "Authority": "https://auth.example.com/realms/app",
    "Audience": "app-api",
    "MetadataAddress": "http://keycloak:8080/realms/app/.well-known/openid-configuration",
    "RequireHttpsMetadata": true
  }
}
```

`AddKeycloakAuthentication(configuration)` throws `InvalidOperationException` when the section is missing or invalid.

### Authentication options

| Setting | Default | Meaning |
| --- | --- | --- |
| `Authority` | none | Public realm URL. Must be an absolute `http` or `https` URL. |
| `Audience` | none | Required. Client id tokens must carry in their audience. |
| `MetadataAddress` | `{Authority}/.well-known/openid-configuration` | Optional. Discovery document address when the API reaches Keycloak through an internal hostname that differs from `Authority`. Must be an absolute `http` or `https` URL when set. |
| `RequireHttpsMetadata` | `true` | Whether discovery must use HTTPS. |
| `NameClaimType` | `preferred_username` | Claim used as the principal's name. |
| `RoleClaimType` | `roles` | Claim used for roles. |
| `RequireAccessTokenType` | `true` | Rejects a token whose `typ` claim is present and is not `Bearer`, such as an ID token (`typ: ID`) issued to a client that is also the audience. A token without `typ` is accepted. |

### What the registration does

The registration:

- turns inbound claim mapping off, so `sub` stays `sub`;
- pins the valid issuer to `Authority`, even when discovery runs against an internal `MetadataAddress`;
- validates the audience;
- rejects tokens whose `typ` claim is not `Bearer` (see `RequireAccessTokenType`), wrapping any `OnTokenValidated` event the application sets;
- takes the name from `preferred_username` and roles from `roles`, both configurable through `NameClaimType` and `RoleClaimType`;
- registers authorization services.

When the local user id lives in your own table, use `AddLocalUserResolution<Guid>` from `Athenex.Whimclean.Api.AspNetCore` instead of the claims current user.

## Provision users

```csharp
builder.Services.AddKeycloakAdministration(builder.Configuration);
```

`AddKeycloakAdministration(configuration)` binds `KeycloakAdminOptions` from the `KeycloakAdmin` section. A different section name can be passed. The other overload takes an `Action<KeycloakAdminOptions>`.

```json
{
  "KeycloakAdmin": {
    "BaseUrl": "http://keycloak:8080",
    "Realm": "app",
    "ClientId": "app-api",
    "ClientSecret": "<set-via-user-secrets>",
    "PasswordSetupClientId": "app-web",
    "PasswordSetupRedirectUrl": "https://app.example.com/"
  }
}
```

The client needs the `manage-users` and `view-users` service-account roles.

### Administration options

Options are validated at startup:

| Setting | Rule | Meaning |
| --- | --- | --- |
| `BaseUrl` | Must be an absolute `http` or `https` URL | Keycloak base URL as the API reaches it. |
| `Realm` | Required | Realm whose users are managed. |
| `ClientId` | Required | Confidential client with the `manage-users` and `view-users` service-account roles. |
| `ClientSecret` | Required | Secret of `ClientId`. |
| `PasswordSetupClientId` | Required when `PasswordSetupRedirectUrl` is set | Public client the password-setup email's link signs in through. |
| `PasswordSetupRedirectUrl` | When set, must be an absolute URL: `https://` or an app's own scheme such as `myapp://auth`, not a file path | Where Keycloak sends the user after they set their password. |

### User operations

`IKeycloakUserAdministration` offers:

| Method | What it does |
| --- | --- |
| `FindUserByEmailAsync` | Exact email match. Returns `Result<KeycloakUserLookup>`, with `KeycloakUserLookup.NotFound` when none. |
| `CreateUserAsync` | Creates an enabled user named by email, with the `VERIFY_EMAIL` and `UPDATE_PASSWORD` required actions. Returns the `KeycloakUser`, or `UserAlreadyExists` on a conflict. |
| `RequiresPasswordSetupAsync` | Whether `UPDATE_PASSWORD` is still pending. |
| `SendPasswordSetupEmailAsync` | Sends the actions email, redirecting to `PasswordSetupRedirectUrl` plus an optional path when that URL is configured. The path must start with a single `/`; one that could move the link to another host, such as `//evil.example` or `@evil.example`, returns `InvalidReturnPath`. |
| `UpdateUserNameAsync`, `SetUserEnabledAsync` | Read-modify-write of the user representation. |
| `DeleteUserAsync` | Succeeds when the user is already gone. |

`KeycloakUser` carries:

| Member | Value |
| --- | --- |
| `Subject` | The `sub` of the user's tokens. |
| `Email` | Email address. |
| `FirstName` | First name. A user with only a last name gets it as `FirstName`. A user Keycloak has no names for is given the user name as `FirstName`, or the email when the user name is blank. |
| `LastName` | Last name, if any. |

### Errors

Every call returns a `Result` with one of the `KeycloakErrors` instead of throwing:

| Error | Meaning |
| --- | --- |
| `Unavailable` | The API failed, timed out, could not be reached or answered with something other than the expected JSON. |
| `UserAlreadyExists` | A user with the email already exists. |
| `UserNotFound` | The user no longer exists. |
| `PasswordSetupEmailNotSent` | The password setup email could not be sent. |
| `InvalidReturnPath` | The return path of `SendPasswordSetupEmailAsync` is not a path starting with a single `/`. A validation error, so it maps to 400. |

### Behavior

- Keycloak's response bodies are logged, cut to 1,024 characters, and never returned to callers. The log names the request path without its query string, so a searched email is not logged.
- The service-account token is obtained with the client credentials grant.
- The singleton `KeycloakAdminTokenProvider` caches the token and refreshes it thirty seconds before expiry.
- When Keycloak rejects the cached token with 401 before it expires (a restart, a rotated key or client secret), the token is dropped and the request is sent once more with a new one.
- A cancellation requested through the caller's token still throws `OperationCanceledException`.

Repository and full architecture guide: https://github.com/athene-x/Whimclean
