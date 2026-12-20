# Athenex.Whimclean.Api.AspNetCore.Multitenancy

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Api.AspNetCore.Multitenancy/README-TH.md)

Tenant resolution and membership authorization for Whimclean APIs on ASP.NET Core. The package is optional.

The package does not create tenant tables, manage memberships, or decide whether Identity users are global or tenant-local. The recommended default is global authentication users plus consumer-owned tenant memberships.

## Install

```shell
dotnet add package Athenex.Whimclean.Api.AspNetCore.Multitenancy
```

The package depends on:

- `Athenex.Whimclean.Api.AspNetCore`, for consistent tenant error responses
- `Athenex.Whimclean.Multitenancy.Abstractions`, for the dependency-free multitenancy contracts

It contains no FastEndpoints code and works with FastEndpoints or Minimal APIs alike.

## Implement membership validation

The consuming application owns tenants and memberships. Implement its authorization rules through `ITenantAccessValidator<TUserId, TTenantId>`:

```csharp
using Athenex.Whimclean.Multitenancy;
using Microsoft.EntityFrameworkCore;

public sealed class TenantMembershipAccessValidator(
    AuthenticationDbContext dbContext)
    : ITenantAccessValidator<Guid, Guid>
{
    public Task<bool> HasAccessAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken = default) =>
        dbContext.TenantMemberships.AnyAsync(
            membership =>
                membership.UserId == userId &&
                membership.TenantId == tenantId &&
                membership.IsActive,
            cancellationToken);
}
```

- Include tenant state, membership expiry, suspension, or entitlement checks here when required.
- Implementations should fail closed: return `false` for unknown users or tenants.

## Register the API integration

```csharp
using Athenex.Whimclean.Api.AspNetCore;
using Athenex.Whimclean.Api.AspNetCore.Multitenancy;
using Athenex.Whimclean.Multitenancy;

builder.Services.AddMinimalApi();
builder.Services.AddAspNetCoreMultitenancy<Guid, Guid>();
builder.Services.AddHeaderTenantResolution<Guid>(options =>
    options.HeaderName = "X-Tenant-Id");
builder.Services.AddScoped<
    ITenantAccessValidator<Guid, Guid>,
    TenantMembershipAccessValidator>();
```

The first generic argument is the current-user ID type. The second is the tenant ID type.

### Services and policy

`AddAspNetCoreMultitenancy` registers:

- the scoped `TenantContext<TTenantId>`, exposed as both `IRequestedTenant<TTenantId>` and `ICurrentTenant<TTenantId>`
- the `TenantMember` authorization policy
- the membership authorization handler
- tenant exception mappings for the standard API error shape

A second call adds nothing twice. The tenant context replaces an `ICurrentTenant<TTenantId>` registered before it.

The policy name can be changed through the `policyName` parameter. `MultitenancyPolicies.TenantMember` holds the default.

Outside a request, or before the policy has run, `ICurrentTenant<TTenantId>` falls back to an `AmbientCurrentTenant<TTenantId>.Begin` scope. A background service in the API host can therefore scope its work to a tenant with `Begin`. A tenant established by the policy always takes precedence, and `IRequestedTenant<TTenantId>` never falls back.

### Header resolver

`AddHeaderTenantResolution<TTenantId>` registers `HeaderRequestedTenantResolver<TTenantId>` as the `IRequestedTenantResolver<TTenantId>`. It registers via `TryAddScoped`, so an existing resolver wins.

- The header name defaults to `X-Tenant-Id` (`HeaderTenantResolutionOptions.HeaderName`).
- The value is parsed with the invariant culture.
- Exactly one header value is required.
- A missing header resolves nothing.
- A repeated header is treated as ambiguous and resolves nothing.
- A default (empty) identifier, such as `00000000-0000-0000-0000-000000000000`, resolves nothing, so the `TenantMember` policy answers 403. The resolution middleware and the policy also skip a default identifier from a custom resolver.

## Middleware order

Authentication must establish the user before tenant membership authorization runs:

```csharp
app.UseApiErrorHandling();
app.UseAuthentication();
app.UseTenantResolution<Guid>();
app.UseAuthorization();
app.UseMinimalApi();
```

A FastEndpoints application registers `AddFastEndpointsApi` and calls `UseFastEndpointsApi` in the same positions.

The resolver only records a requested tenant. `ICurrentTenant<Guid>` remains empty until the authenticated user passes the access validator.

## Protect tenant endpoints

```csharp
using Athenex.Whimclean.Api.AspNetCore;
using Athenex.Whimclean.Api.AspNetCore.Multitenancy;

var tenantApi = app.MapApiGroup()
    .RequireAuthorization(MultitenancyPolicies.TenantMember);

tenantApi.MapGet("orders", () => Results.Ok());
```

A FastEndpoints endpoint applies the same policy with `Policies(MultitenancyPolicies.TenantMember)` in its `Configure` method.

Tenant-aware EF contexts resolved during the endpoint receive the authorized `ICurrentTenant<TTenantId>` from the same request scope.

## Use a route, host, or claim resolver

Replace the header resolver by implementing `IRequestedTenantResolver<TTenantId>`:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Multitenancy;
using Microsoft.AspNetCore.Http;

public sealed class RouteTenantResolver
    : IRequestedTenantResolver<Guid>
{
    public bool TryResolve(HttpContext context, out Guid tenantId) =>
        Guid.TryParse(
            context.Request.RouteValues["tenantId"]?.ToString(),
            out tenantId);
}

services.AddScoped<IRequestedTenantResolver<Guid>, RouteTenantResolver>();
```

Do not call `AddHeaderTenantResolution` when a custom resolver is the only desired source.

## Resolve the tenant from a slug

Deployments that serve each tenant from a path (`/acme/...`) or hostname forward the slug in a header. The API maps it to the tenant id:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Multitenancy;
using Microsoft.EntityFrameworkCore;

public sealed class TenantSlugLookup(ApplicationDbContext dbContext) : ITenantSlugLookup<Guid>
{
    public async ValueTask<Guid> FindBySlugAsync(string slug, CancellationToken ct = default) =>
        await dbContext.Tenants
            .Where(tenant => tenant.Slug == slug)
            .Select(tenant => tenant.Id)
            .SingleOrDefaultAsync(ct);
}

builder.Services.AddAspNetCoreMultitenancy<Guid, Guid>();
builder.Services.AddHeaderTenantResolution<Guid>();          // optional: X-Tenant-Id still works
builder.Services.AddSlugTenantResolution();                  // X-Tenant-Slug
builder.Services.AddScoped<ITenantSlugLookup<Guid>, TenantSlugLookup>();

app.UseApiErrorHandling();
app.UseAuthentication();
app.UseTenantResolution<Guid>();
app.UseSlugTenantResolution<Guid>();
app.UseAuthorization();
```

`AddSlugTenantResolution` is not generic. It only registers `SlugTenantResolutionOptions` (header name, default `X-Tenant-Slug`). The tenant id type is given to `UseSlugTenantResolution<TTenantId>` and `ITenantSlugLookup<TTenantId>`.

- The slug arrives trimmed and lower-cased.
- The slug middleware records nothing when a tenant was already resolved, so an explicit id header wins.
- A default (empty) identifier means no such tenant.
- As with the id header, exactly one slug header value is required. A repeated header resolves nothing.
- Like the header resolver, the slug middleware only records a claim. Membership is still validated by the `TenantMember` policy.

## Error responses

| Condition | HTTP | Code |
| --- | ---: | --- |
| `CurrentTenantRequiredException` | 403 | `Tenancy.CurrentTenantRequired` |
| `TenantAccessViolationException` | 403 | `Tenancy.AccessDenied` |
| A missing or rejected requested tenant, which fails the `TenantMember` policy | 403 | `Authorization.Forbidden`, the standard 403 body |

Repository and full architecture guide: https://github.com/athene-x/Whimclean
