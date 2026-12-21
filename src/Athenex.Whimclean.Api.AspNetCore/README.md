# Athenex.Whimclean.Api.AspNetCore

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Api.AspNetCore/README-TH.md)

The primary API package for Whimclean applications. It targets ASP.NET Core Minimal APIs and provides:

- one-call registration of error handling and an OpenAPI document;
- request validation with FluentValidation, applied to a route group or to individual endpoints;
- the `ListQueryRequest` contract for paginated, sortable and filterable list endpoints;
- a single error response shape for exceptions, empty status-code responses, validation failures and domain `Result` failures;
- current-user resolution from claims or from a local user table;
- health endpoints, per-caller rate limiting and validated options for the host.

Applications written with FastEndpoints install [`Athenex.Whimclean.Api.FastEndpoints`](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Api.FastEndpoints/README.md) instead. The adapter builds on this package, so both styles share the same contracts and responses.

## Contents

- [Installation](#installation)
- [Quick start](#quick-start)
- [Registration reference](#registration-reference)
- [OpenAPI](#openapi)
- [Request validation](#request-validation)
- [List endpoints](#list-endpoints)
- [Error responses](#error-responses)
- [Mapping results to HTTP](#mapping-results-to-http)
- [Current user](#current-user)
- [Operations](#operations)
- [Validated options](#validated-options)

## Installation

```shell
dotnet add package Athenex.Whimclean.Api.AspNetCore
```

The package depends on `Athenex.Whimclean.Application`, `FluentValidation` and `Microsoft.AspNetCore.OpenApi`.

## Quick start

```csharp
using Athenex.Whimclean.Api.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddMinimalApi();
builder.Services.AddApiValidatorsFromAssemblyContaining<Program>();

var app = builder.Build();

app.UseApiErrorHandling();
app.UseAuthentication();   // when authentication is configured
app.UseAuthorization();    // when authorization is configured
app.UseMinimalApi();

var api = app.MapApiGroup();
api.MapGet("orders", () => Results.Ok());

app.Run();
```

With this setup:

- every endpoint mapped on `api` lives under `/api/v1`;
- a handler argument whose type has a registered validator is validated before the handler runs;
- every failure, from a thrown exception to an empty 404, answers with the shared error body described in [Error responses](#error-responses);
- `UseApiErrorHandling()` comes first (after `UseForwardedHeaders()` when the application uses it). Error handling only covers the middleware added after it: placed after authentication, a 401 or 403 from the authorization middleware has no body and an exception from earlier middleware skips the error body. `UseMinimalApi` calls it again, which changes nothing;
- the OpenAPI document is served at `/openapi/v1.json`.

## Registration reference

| Call | Applies to | What it does |
| --- | --- | --- |
| `AddMinimalApi(configureOpenApi)` | `IServiceCollection` | Registers `AddApiErrorHandling` and an OpenAPI document. The optional delegate customizes `OpenApiOptions`. |
| `AddApiValidatorsFromAssembly(assembly, lifetime)` | `IServiceCollection` | Registers every concrete `IValidator<T>` in the assembly under its interface. Scoped by default, through `TryAdd`, so an explicit registration wins. Abstract and open generic validators are skipped. |
| `AddApiValidatorsFromAssemblyContaining<T>(lifetime)` | `IServiceCollection` | Same, for the assembly that contains `T`. |
| `AddApiErrorHandling()` | `IServiceCollection` | The error handling alone: the `IApiExceptionMapper` chain, the `ApiExceptionHandler` and ProblemDetails support. |
| `UseMinimalApi(openApiRoutePattern)` | `WebApplication` | `UseApiErrorHandling` (when not called yet) plus the OpenAPI endpoint. Pass `null` to leave the document unmapped. |
| `UseApiErrorHandling()` | `IApplicationBuilder` | Exception handling and bodies for 400, 401, 403, 404, 405, 413, 415 and 429 responses that end without one. Call it before authentication. Only the first call adds the middleware. |
| `MapApiGroup(routePrefix)` | `IEndpointRouteBuilder` | Creates the route group (default `api/v1`) with request validation applied. |
| `WithRequestValidation()` | endpoint or group | Applies request validation to endpoints mapped outside the group. |

## OpenAPI

`AddMinimalApi` registers the document. `UseMinimalApi` maps it at `/openapi/{documentName}.json`.

Customize the document through `OpenApiOptions`:

```csharp
builder.Services.AddMinimalApi(openApi =>
    openApi.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "Orders API";
        return Task.CompletedTask;
    }));
```

To expose the document only in development, leave it unmapped and map it yourself:

```csharp
app.UseMinimalApi(openApiRoutePattern: null);

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
```

## Request validation

### How it works

1. `MapApiGroup` (or `WithRequestValidation`) attaches an endpoint filter factory to the group or endpoint.
2. At startup, the factory inspects each handler once and remembers the parameters whose type has an `IValidator<T>` registered. Endpoints with no such parameter run unchanged, at no extra cost.
3. Per request, the remembered arguments are validated in parameter order. The first failure short-circuits the handler with 400 `Validation.Failed`.

### Writing a validator

A validator is an ordinary FluentValidation `AbstractValidator<T>`. `AddApiValidatorsFromAssembly` registers it. Dependencies come through the constructor.

```csharp
using FluentValidation;

public sealed record CreateOrderRequest(string CustomerId, decimal Total);

public sealed class CreateOrderRequestValidator : AbstractValidator<CreateOrderRequest>
{
    public CreateOrderRequestValidator()
    {
        RuleFor(request => request.CustomerId).NotEmpty();
        RuleFor(request => request.Total).GreaterThan(0);
    }
}

api.MapPost("orders", (CreateOrderRequest request) => Results.Created());
```

### Validation response

```json
{
  "code": "Validation.Failed",
  "description": "One or more validation errors occurred.",
  "errors": [
    { "code": "NotEmptyValidator", "description": "'Customer Id' must not be empty.", "field": "customerId" },
    { "code": "GreaterThanValidator", "description": "'Total' must be greater than '0'.", "field": "total" }
  ]
}
```

Each entry carries the FluentValidation error code, the message and the property name in camelCase. Each member of a nested path is converted and indexers stay as they are, so `Items[0].ProductName` becomes `items[0].productName`. A failure that is not tied to a property has `field: null`.

### Validating by hand

`ValidationHttpMapper` builds the same response from any FluentValidation result:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Errors;

var result = await validator.ValidateAsync(request, cancellationToken);
if (!result.IsValid)
{
    return result.ToHttpResult();   // 400 with the body above
}
```

`failures.ToApiErrorResponse()` returns the body only, for cases where the status code is set elsewhere.

## List endpoints

`ListQueryRequest` is the query-string contract shared by offset-paginated list endpoints:

| Parameter | Meaning | Default |
| --- | --- | --- |
| `searchTerm` | Free text matched by the endpoint's search fields | none |
| `sort` | Comma-separated field names, `-` prefix for descending | none |
| `filters` | Repeated `field:operator:value` entries | none |
| `filter` | One expression with `and`, `or` and parentheses, instead of `filters` | none |
| `page` | One-based page number | `1` |
| `size` | Items per page | `10` |

Syntax of `sort` and `filters`:

- `sort` is a comma-separated list of field names. A `-` prefix means descending.
- Each `filters` entry is `field:operator:value`.
- The operators are `eq`, `ne`, `gt`, `ge`, `lt`, `le`, `cn` (contains), `sw`, `ew` and `in` (comma-separated values).
- Operator codes are case-insensitive.

The `filter` expression is described under [Filter expressions](#filter-expressions).

`ListQueryParser` in `Athenex.Whimclean.Api.AspNetCore.Queries` turns these raw values into `ListQueryOptions`:

- `Parse`, `ParseSort` and `ParseFilters` throw `FormatException` on bad input.
- `TryParseFilter` and `TryParseSort` report a readable error without throwing. `ListQueryRequestValidator<TRequest>` uses them.

### Defining the request and validator

Derive a request per endpoint, derive its validator from `ListQueryRequestValidator<TRequest>`, and declare the fields the endpoint supports:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Queries;
using Athenex.Whimclean.Application.Queries;

public sealed class ListOrdersRequest : ListQueryRequest;

public sealed class ListOrdersRequestValidator : ListQueryRequestValidator<ListOrdersRequest>
{
    public ListOrdersRequestValidator()
    {
        AllowSortFields("createdAt", "total");
        AllowEnumFilterField<OrderStatus>("status");
        AllowFilterField("createdAt", FilterOperator.GreaterThanOrEqual, FilterOperator.LessThan);
    }
}
```

### Mapping the endpoint

Bind the request with `[AsParameters]`. The group's request validation runs the validator before the handler, so `ToListQueryOptions()` only ever sees valid input:

```csharp
api.MapGet("orders", async (
    [AsParameters] ListOrdersRequest request,
    IOrderQueries queries,
    CancellationToken cancellationToken) =>
    Results.Ok(await queries.ListAsync(request.ToListQueryOptions(), cancellationToken)));
```

Minimal API binding keeps each repeated `filters` value whole, so a comma-separated `in` value such as `status:in:draft,published` stays in one filter.

### Validation rules

The base validator rejects:

- malformed `sort`, `filters` and `filter` values;
- a request that sends both `filters` and `filter`;
- `page` below 1, and `size` outside 1 to `ListQueryOptions.MaximumSize`;
- more than `ListQueryOptions.MaximumFilters` filters;
- a `filter` expression longer than `ListQueryParser.MaximumFilterLength` characters;
- a `filter` expression with more than `ListQueryOptions.MaximumFilterTerms` comparisons;
- a `filter` expression nested deeper than `ListQueryOptions.MaximumFilterDepth` groups;
- an `or` in a `filter` expression that the endpoint has not allowed;
- any `filter` expression when the endpoint allows no filter field;
- a `searchTerm` longer than `ListQueryOptions.MaximumSearchLength`.

The allow-lists add endpoint-specific rules:

| Method | Effect |
| --- | --- |
| `AllowSortFields(params string[] fields)` | Only the named fields may appear in `sort`. |
| `AllowFilterField(field, params operators)` | The field may be filtered with the given operators (`Equal` and `In` when none are given) and any value. |
| `AllowFilterField(field, isValidValue, params operators)` | Same, accepting only values for which the predicate returns `true`. |
| `AllowEnumFilterField<TEnum>(field, params operators)` | Same, accepting the member names of `TEnum` case-insensitively (not their numeric values). |
| `AllowOrWithin(params string[] fields)` | A `filter` expression may join comparisons of the same field with `or`, for each field given. The fields must also be allowed with `AllowFilterField`. |
| `AllowOrAcross(params string[] fields)` | A `filter` expression may join comparisons of any of these fields with `or`, across the fields and within each. Takes at least two fields, which must also be allowed with `AllowFilterField`. |

How the allow-lists behave:

- Once any filter field is allowed, filters naming other fields are rejected.
- Without a filter field allow-list, every `filters` field passes and the query decides what an unknown field does: the loop over `ListQueryOptions.Filters` usually skips it. A `filter` expression is rejected instead, because `ApplyFilter` throws for a comparison the query does not know. An endpoint that accepts `filter` must allow its fields.
- Without `AllowSortFields`, every sort field passes and the query skips the names it does not know.
- Rejections name the offending field, operator or value, for example `Sort field 'email' is not supported.`

### Filter expressions

Repeated `filters` values are always joined with `and`. When an endpoint needs `or`, the client sends one `filter` expression instead, in a subset of the OData `$filter` grammar. A request uses one form or the other.

```
?filter=(status eq 'Active' or status eq 'Suspended') and age ge 18
```

#### Syntax

| Part | Accepted |
| --- | --- |
| Comparisons | `eq`, `ne`, `gt`, `ge`, `lt`, `le` |
| Text functions | `contains(field,'text')`, `startswith(field,'text')`, `endswith(field,'text')` |
| Logic | `and`, `or` and parentheses. `and` binds tighter than `or`. |
| Text values | Single-quoted, with `''` for a quote inside the text |
| Bare values | Numbers, `true`, `false`, GUIDs, dates (`2026-01-31`) and date-times (`2026-01-31T08:00:00Z`) |
| Rejected | `in`, `not`, `null`, arithmetic and every other function |

- Keywords are case-insensitive.
- A `+` in a date-time offset must be sent as `%2B`.
- An expression holds at most 1,000 characters, 20 comparisons and 3 levels of nested groups. `(a or b) and c` has two levels.

#### Allowing `or`

The field allow-list applies to every comparison in the expression, with the same operators and value checks as `filters`. Every `or` is rejected until the validator allows it:

```csharp
public sealed class ListMembersValidator : ListQueryRequestValidator<ListMembersRequest>
{
    public ListMembersValidator()
    {
        AllowEnumFilterField<MemberStatus>("status", FilterOperator.Equal);
        AllowFilterField("assignee", value => Guid.TryParse(value, out _), FilterOperator.Equal);
        AllowFilterField("leader", value => Guid.TryParse(value, out _), FilterOperator.Equal);

        AllowOrWithin("status");
        AllowOrAcross("assignee", "leader");
    }
}
```

With this validator:

- `status eq 'Active' or status eq 'Suspended'` passes.
- `assignee eq <id> or leader eq <id>` passes.
- `status eq 'Active' or assignee eq <id>` is rejected with `Filter cannot join 'assignee', 'status' with 'or'.`

#### Reading the expression in a query

`ToListQueryOptions()` puts the expression in `ListQueryOptions.Filter` as a tree of `FilterTerm` and `FilterGroup` nodes.

- While the expression only uses `and`, `ListQueryOptions.Filters` still lists its comparisons. A query written for `filters` handles it unchanged.
- Once it holds an `or`, `Filters` throws `InvalidOperationException` and the query must apply `Filter`. `ApplyFilter` in `Athenex.Whimclean.Infrastructure.EntityFrameworkCore` does that.

Allow `or` in the validator only for endpoints whose query reads `Filter`.

#### Accepting another syntax

The syntax sits behind `IFilterParser`. `ODataFilterParser.Instance` is the default.

To accept another syntax, implement the interface and override `GetFilterParser()` on the request class. The validator rules, `ListQueryOptions` and the query stay the same.

Outside a request:

- `ListQueryParser.Parse(searchTerm, sort, filters, filter, page, size, filterParser)` does the same parsing and throws `FormatException`.
- `TryParseFilterExpression` reports the error without throwing.

## Error responses

Every failure response uses the same body:

```json
{
  "code": "Resource.NotFound",
  "description": "The requested resource was not found.",
  "errors": null
}
```

| Condition | HTTP | Code |
| --- | ---: | --- |
| `CurrentUserRequiredException` | 401 | `Authentication.CurrentUserRequired` |
| `PersistenceConcurrencyException` | 409 | `Persistence.ConcurrentUpdate` |
| Request validation failure | 400 | `Validation.Failed` |
| Response ended with 400 and no body (for example a query value that could not be bound) | 400 | `Request.Invalid` |
| Response ended with 401 and no body | 401 | `Authentication.Unauthorized` |
| Response ended with 403 and no body | 403 | `Authorization.Forbidden` |
| Response ended with 404 and no body | 404 | `Resource.NotFound` |
| Response ended with 405 and no body (the route exists for another method) | 405 | `Request.MethodNotAllowed` |
| Response ended with 413 and no body (the body is over the server's size limit) | 413 | `Request.TooLarge` |
| Response ended with 415 and no body (the endpoint does not accept the content type) | 415 | `Request.UnsupportedMediaType` |
| Response ended with 429 and no body (the rate limiter rejected the request) | 429 | `Request.RateLimited` |
| `BadHttpRequestException`, such as a malformed JSON body when `RouteHandlerOptions.ThrowOnBadRequest` is on (the Development default) | its status code | the code of that status above, or `Request.Invalid` |
| Any other exception | 500 | `Server.UnexpectedError` |

- Unexpected exception details are logged and never returned to the client.
- A request aborted by the client produces no body and is logged at debug level.

### Adding an exception mapping

Implement `IApiExceptionMapper` and register it:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Errors;
using Microsoft.AspNetCore.Http;

public sealed class OrderApiExceptionMapper : IApiExceptionMapper
{
    public bool TryMap(Exception exception, out ApiExceptionMapping mapping)
    {
        if (exception is OrderLockedException)
        {
            mapping = new ApiExceptionMapping(
                StatusCodes.Status409Conflict,
                new ApiErrorResponse("Order.Locked", "The order is currently locked."));
            return true;
        }

        mapping = default;
        return false;
    }
}

builder.Services.AddSingleton<IApiExceptionMapper, OrderApiExceptionMapper>();
```

- Mappers are probed in registration order and the first match wins.
- The built-in `DefaultApiExceptionMapper` is registered with `TryAddEnumerable`, so additional mappers never replace it.
- `Athenex.Whimclean.Api.AspNetCore.Multitenancy` contributes its tenant mappings through the same extension point.

## Mapping results to HTTP

`ToHttpResult` turns a domain `Result` or `Error` into an `IResult` with the shared body:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Errors;

api.MapGet("orders/{id:guid}", async (Guid id, IMediator mediator) =>
{
    var result = await mediator.Send(new GetOrderQuery(id));
    return result.ToHttpResult(order => Results.Ok(order));
});
```

The status code follows `ErrorType`:

| `ErrorType` | HTTP |
| --- | ---: |
| `Validation` | 400 |
| `Unauthorized` | 401 |
| `Forbidden` | 403 |
| `NotFound` | 404 |
| `Conflict` | 409 |
| `Failure` | 500 |

## Current user

Whimclean does not store users or credentials. Authenticate with any provider that populates `HttpContext.User` (Keycloak, Microsoft Entra ID, Auth0, ASP.NET Core Identity).

Then choose how the authenticated principal becomes the `ICurrentUser<TUserId>` that the auditing write boundary consumes.

### From claims

`AddClaimsCurrentUser<TUserId>` reads the user id from a claim on the principal:

```csharp
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = "https://keycloak.example.com/realms/whimclean";
        options.Audience = "whimclean-api";
    });

builder.Services.AddClaimsCurrentUser<Guid>();
```

The default claim type is `ClaimTypes.NameIdentifier`, which JWT bearer authentication maps the `sub` claim to. When inbound claim mapping is disabled (`options.MapInboundClaims = false`), read the raw claim instead:

```csharp
builder.Services.AddClaimsCurrentUser<Guid>(options => options.ClaimType = "sub");
```

- `TUserId` must implement `IParsable<TUserId>`.
- A claim that parses to the default value, such as an empty GUID, resolves no user.
- Registration uses `TryAddScoped`, so an application-supplied `ICurrentUser<TUserId>` (for example a background-job system user) wins.

### From a local user table

When the application keeps its own user rows and the token carries only the provider's subject, resolve the local id per request:

```csharp
using Athenex.Whimclean.Api.AspNetCore;
using Athenex.Whimclean.Api.AspNetCore.Context;
using Microsoft.EntityFrameworkCore;

public sealed class LocalUserLookup(ApplicationDbContext dbContext) : ILocalUserLookup<Guid>
{
    public async ValueTask<Guid> FindByExternalSubjectAsync(string externalSubject, CancellationToken ct = default) =>
        await dbContext.Users
            .Where(user => user.ExternalSubject == externalSubject)
            .Select(user => user.Id)
            .SingleOrDefaultAsync(ct);
}

builder.Services.AddLocalUserResolution<Guid>(options => options.ClaimType = "sub");
builder.Services.AddScoped<ILocalUserLookup<Guid>, LocalUserLookup>();

app.UseApiErrorHandling();
app.UseAuthentication();
app.UseLocalUserResolution<Guid>();
```

- `AddLocalUserResolution` registers the scoped `RequestCurrentUser<TUserId>` as `ICurrentUser<TUserId>` (via `TryAddScoped`) and as `ICurrentUserInitializer<TUserId>`. A startup bootstrap can therefore attribute its writes after resolving its own user.
- The middleware reads the subject from the claim named by `ClaimsCurrentUserOptions.ClaimType` and calls the lookup.
- A default (empty) identifier means no local user. The current user stays unset and the write boundary rejects writes.
- Place the middleware after authentication and before anything that reads the current user, such as tenant resolution and authorization.

## Operations

```csharp
using Athenex.Whimclean.Api.AspNetCore.Operations;

builder.Services.AddHealthChecks()
    .AddDbContextCheck<ApplicationDbContext>(tags: [HealthCheckTags.Ready]);
builder.Services.AddRequestRateLimiting(builder.Configuration);
builder.Services.AddTrustedProxies(builder.Configuration);

app.UseForwardedHeaders();   // first, before anything reads the client address
app.UseApiErrorHandling();
app.UseAuthentication();
app.UseRateLimiter();
app.MapHealthEndpoints();
```

### Health endpoints

`MapHealthEndpoints` maps two anonymous endpoints that are exempt from rate limiting:

| Path | Behavior |
| --- | --- |
| `/health/live` | Answers as soon as the process serves requests. Runs no checks. |
| `/health/ready` | Runs the checks tagged `HealthCheckTags.Ready`. |

- Both paths can be changed through the `livePath` and `readyPath` parameters.
- `AddDbContextCheck` comes from `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`.

### Rate limiting

`AddRequestRateLimiting` adds a global fixed window per caller:

- A caller is keyed by its subject (`user:{subject}`): the `sub` claim, or `ClaimTypes.NameIdentifier` when the principal has no `sub`. JWT bearer authentication renames `sub` to that claim unless inbound claim mapping is off.
- A request without a subject, such as an anonymous one, is keyed by the remote address (`ip:{address}`).
- Rejections answer 429 with a `Retry-After` header in seconds and the `Request.RateLimited` error body.
- A connection without a remote address, such as a Unix socket behind a local proxy, has the key `ip:`, so all such anonymous callers share one window. Register `AddTrustedProxies` so the key is the forwarded client address.

| Setting (`RateLimiting` section) | Default | Meaning |
| --- | ---: | --- |
| `PermitLimit` | 300 | Requests a caller may make per window. |
| `WindowSeconds` | 60 | Window length in seconds. |

The options are checked with `RequestRateLimitOptions.Validate()` at registration. A permit limit or window that is not positive throws `InvalidOperationException` with a message naming both settings.

An overload takes a `RequestRateLimitOptions` instance instead of configuration.

Behind a reverse proxy the remote address is the proxy's, so every anonymous caller would share one window. Register the proxy as described next.

### Behind a reverse proxy

`AddTrustedProxies` tells the framework's forwarded-headers middleware which proxies to believe. Call `app.UseForwardedHeaders()` as the first middleware.

- From a trusted proxy, `X-Forwarded-For` becomes the remote address. The rate limiter uses it and the audit log records it.
- From a trusted proxy, `X-Forwarded-Proto` becomes the request scheme.
- From anyone else the headers are ignored, so a caller that reaches the application directly cannot set its own address.

| Setting (`TrustedProxies` section) | Default | Meaning |
| --- | --- | --- |
| `Addresses` | none | IP addresses of trusted proxies. |
| `Networks` | none | Networks trusted proxies connect from, in CIDR notation. |
| `ForwardLimit` | 1 | Number of proxies between the client and the application. |

```json
{
  "TrustedProxies": {
    "Networks": [ "172.18.0.0/16" ]
  }
}
```

What to list:

- A proxy on the loopback interface is always trusted, so a proxy on the same host needs no setting.
- When the proxy runs in a container, list the subnet of the Docker network it shares with the application (`docker network inspect <network>`).
- List only what the proxy uses. Every address in a trusted network can set the client address.

The options are checked with `TrustedProxyOptions.Validate()` at registration. An address or network that cannot be parsed, or a forward limit that is not positive, throws `InvalidOperationException` naming the setting.

An overload takes a `TrustedProxyOptions` instance instead of configuration.

## Validated options

`AddValidatedOptions` binds an options class to a configuration section and validates it when the host starts. A misconfigured deployment therefore fails at boot with a message naming the setting:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Configuration;

builder.Services.AddValidatedOptions<EmailOptions>(
    builder.Configuration,
    "Email",
    options => string.IsNullOrWhiteSpace(options.Host) ? "Email:Host is required." : null);
```

The validation delegate returns a failure message, or `null` when the options are valid.

### Placeholder values

`ConfigurationPlaceholder.IsUnset` recognizes the `<set-via-user-secrets>` marker (`ConfigurationPlaceholder.Value`). The marker is committed in `appsettings.json` for values that must come from user secrets or the environment. A missing or blank value also counts as unset.

The same type is in `Athenex.Whimclean.Application.Configuration`:

- It is for code outside the API layer, such as infrastructure that reads a connection string.
- The one in this package forwards to it.
- Import one of the two namespaces in a file, not both, or the name is ambiguous.

---

Repository and architecture guide: https://github.com/athene-x/Whimclean
