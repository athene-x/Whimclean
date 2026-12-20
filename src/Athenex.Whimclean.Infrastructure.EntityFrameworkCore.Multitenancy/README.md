# Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Multitenancy

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Multitenancy/README-TH.md)

Optional, provider-neutral EF Core tenant isolation built on `AuditableDbContext`. This package does not resolve tenants, manage memberships, or depend on PostgreSQL or Identity.

## Install

```shell
dotnet add package Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Multitenancy
```

- Install a database provider separately, such as `Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL`.
- The package references the provider-neutral EF Core package and `Athenex.Whimclean.Multitenancy.Abstractions`.

## Create a tenant-aware context

```csharp
using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Infrastructure.Auditing;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Multitenancy.Persistence;
using Athenex.Whimclean.Multitenancy;
using Microsoft.EntityFrameworkCore;

public sealed class ApplicationDbContext(
    DbContextOptions<ApplicationDbContext> options,
    TimeProvider timeProvider,
    ICurrentUser<Guid> currentUser,
    IAuditActorResolver<Guid, Guid?> auditActorResolver,
    IDomainEventDispatcher domainEventDispatcher,
    ICurrentTenant<Guid> currentTenant)
    : MultiTenantDbContext<Guid, Guid?, Guid>(
        options,
        timeProvider,
        currentUser,
        auditActorResolver,
        domainEventDispatcher,
        currentTenant)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(ApplicationDbContext).Assembly);
    }
}
```

`MultiTenantDbContext<TUserId, TActor, TTenantId>` seals `ConfigureAdditionalInfrastructureModel` and `ValidateInfrastructureWrites` to install the tenant filter and write validation. `ConfigureModel` and `ValidateApplicationWrites` remain available to the application.

Tenant-owned entities implement `IMultiTenant<TTenantId>`:

```csharp
public sealed class Order : IMultiTenant<Guid>
{
    public Guid Id { get; init; }
    public Guid TenantId { get; init; }
}
```

## Register the context

This package adds no registration method of its own. Use the one of your provider.

PostgreSQL:

```csharp
services.AddPostgreSqlUnitOfWork<ApplicationDbContext>(connectionString);
```

Another EF provider:

```csharp
services.AddEntityFrameworkCoreUnitOfWork<ApplicationDbContext>((_, options) =>
    options.UseSqlServer(connectionString));
```

Register an `ICurrentTenant<Guid>` implementation:

- The ASP.NET Core multitenancy adapter supplies one through `AddAspNetCoreMultitenancy<TUserId, TTenantId>` after membership authorization.
- Non-HTTP hosts can register `AmbientCurrentTenant<TTenantId>` from the abstractions package.

## Enforcement behavior

**Reads**

- Root `IMultiTenant<TTenantId>` entity types receive the named `TenantFilter` (`QueryFilterNames.Tenant`). Owned types are skipped.
- Implement `IMultiTenant<TTenantId>` on the root of an inheritance hierarchy. A derived type whose root does not implement it fails when the model is built.
- A current tenant identifier equal to `default` (`Guid.Empty`, `0`, `null`) counts as no tenant: reads return nothing and writes throw `CurrentTenantRequiredException`.
- Queries return no tenant-owned records when there is no authorized current tenant. The filter requires an established tenant and a matching `TenantId`, so it fails closed.

**Writes**

- Added, modified, and deleted tenant-owned records require a current tenant. Otherwise the save throws `CurrentTenantRequiredException`.
- Saves that touch no tenant-owned entity are not checked.
- An added record whose `TenantId` differs from the current tenant causes `TenantAccessViolationException`.
- A modified or deleted record must match the current tenant twice: by the `TenantId` it was loaded or attached with, and by its current `TenantId`. A record moved into or out of the current tenant fails, even when it is then deleted.
- Tenant reassignment is never a valid write.
- A disconnected update (`Update(entity)`) passes when both values match the current tenant.
- The check reads the values the change tracker holds, not the stored row. `TenantId` is therefore also a concurrency token: an update or delete matches the stored row on the `TenantId` the entity was loaded or attached with. An entity attached with a forged `TenantId` reaches no row, and the save throws `PersistenceConcurrencyException`.
- The concurrency token changes no column, so it needs no migration operation. The model snapshot may change with your next migration.
- The context validates but never assigns or rewrites `TenantId`.

**Inherited behavior**

- Audit stamps, current-user enforcement, soft deletion (`HasAuditStamps()` and `HasSoftDelete()` in `ConfigureModel`), concurrency translation, and domain-event behavior remain inherited from `AuditableDbContext`.

## What is not checked

- `ExecuteUpdate` and `ExecuteDelete` apply the tenant filter to their `WHERE` clause, so without a current tenant they change nothing. They skip write validation: an `ExecuteUpdate` can set `TenantId`, and with the tenant filter disabled it reaches every tenant.
- `ExecuteSql`, and `SqlQuery` over an unmapped type, apply no filter. `FromSql` on a `DbSet` keeps it.
- Database-side cascades (`ON DELETE CASCADE`) and foreign keys that point to a row of another tenant are not checked.
- An entity type that does not implement `IMultiTenant<TTenantId>` gets no filter and no write check, even when its parent does. Implement the interface on every entity type that holds tenant data.

## Administrative queries

An explicitly authorized administrative query can disable only the tenant filter:

```csharp
var acrossTenants = dbContext.Orders
    .IgnoreQueryFilters([QueryFilterNames.Tenant]);
```

- Disabling a filter is not authorization. Keep cross-tenant operations behind a separate administrative use case and policy.
- `IncludeSoftDeleted()` keeps the tenant filter active.
- Bare `IgnoreQueryFilters()` drops both filters.

Repository and full architecture guide: https://github.com/athene-x/Whimclean
