# Athenex.Whimclean.Multitenancy.Abstractions

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Multitenancy.Abstractions/README-TH.md)

Dependency-free contracts for optional multitenancy. The consuming application owns tenant management. This package defines only integration boundaries.

All types live in the `Athenex.Whimclean.Multitenancy` namespace.

## Install

```shell
dotnet add package Athenex.Whimclean.Multitenancy.Abstractions
```

Most applications install an EF or ASP.NET Core multitenancy adapter instead and receive this package transitively.

This package has no Domain, Application, EF Core, ASP.NET Core, Identity, or database-provider dependency.

## Mark tenant-owned entities

```csharp
using Athenex.Whimclean.Multitenancy;

public sealed class Order : IMultiTenant<Guid>
{
    public Guid Id { get; init; }
    public Guid TenantId { get; init; }
}
```

`IMultiTenant<TTenantId>` indicates data ownership through a read-only `TenantId`. The optional EF adapter uses it for query filtering and write validation.

## Requested tenant versus current tenant

| Contract | Represents |
| --- | --- |
| `IRequestedTenant<TTenantId>` | An untrusted tenant selected by a header, route, host, or similar request input. |
| `ICurrentTenant<TTenantId>` | The tenant established only after authorization. |

Both expose `TryGetTenantId(out TTenantId tenantId)`, which returns `false` when no tenant is present.

Keeping these contracts separate prevents request input from automatically becoming an authorized data boundary.

## Hosts without HTTP tenant resolution

`AmbientCurrentTenant<TTenantId>` is an `ICurrentTenant<TTenantId>` backed by an async-local scope. It is for hosts without HTTP tenant resolution, such as background workers or seeders.

Wrap tenant-scoped work in `using (AmbientCurrentTenant<Guid>.Begin(tenantId))`.

- Scopes nest.
- Disposing restores the previous tenant.
- The caller vouches for the tenant, because no access validation happens there.
- Disposing a scope twice has no further effect.
- `Begin` rejects the default value of `TTenantId` (for example `Guid.Empty`), which names no tenant.

The scope follows the async flow. Begin and dispose it in the same method: a scope opened inside an async method that returns the token does not reach the caller.

`Begin` works where `AmbientCurrentTenant<TTenantId>` is the registered `ICurrentTenant<TTenantId>`, and in an API host that uses `Athenex.Whimclean.Api.AspNetCore.Multitenancy` 2.3.0 or later: its HTTP tenant context falls back to the ambient scope when the request established no tenant, so a background service can use `Begin` there. Another `ICurrentTenant<TTenantId>` implementation does not see the scope unless it reads it.

## Consumer-owned access validation

Implement `ITenantAccessValidator<TUserId, TTenantId>` against the application’s own membership storage and rules:

```csharp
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

Implementations should fail closed and return `false` for unknown users or tenants.

The consumer owns:

- `Tenant` and `TenantMembership` entities
- tenant creation, suspension, and deletion
- membership invitation, roles, state, and expiry
- subscription or entitlement rules
- administrative cross-tenant authorization

## Exceptions

The package also defines two exceptions for fail-closed persistence boundaries:

| Exception | Situation |
| --- | --- |
| `CurrentTenantRequiredException` | Tenant-owned changes are about to be persisted without an established current tenant. |
| `TenantAccessViolationException` | A save would add, change or delete a record whose `TenantId` differs from the current tenant, or would change a record's `TenantId` (even to the current tenant). |

Repository and full architecture guide: https://github.com/athene-x/Whimclean
