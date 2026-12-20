# Athenex.Whimclean.Infrastructure.EntityFrameworkCore

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Infrastructure.EntityFrameworkCore/README-TH.md)

Provider-neutral EF Core persistence for audit stamping, soft deletion, concurrency translation, domain-event dispatch, and unit-of-work registration. Audit and soft-delete properties are shadow properties, so the domain model declares none of them.

## Install

```shell
dotnet add package Athenex.Whimclean.Infrastructure.EntityFrameworkCore
dotnet add package Microsoft.EntityFrameworkCore.SqlServer # example provider
```

- The package references `Microsoft.EntityFrameworkCore` and `Microsoft.EntityFrameworkCore.Relational`. Add a provider yourself.
- When PostgreSQL is the target database, use the PostgreSQL adapter instead of referencing Npgsql directly.
- This base package contains no PostgreSQL, Identity, FastEndpoints, or multitenancy dependency.

## Create the business context

```csharp
using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Infrastructure.Auditing;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Persistence;
using Microsoft.EntityFrameworkCore;

public sealed class ApplicationDbContext(
    DbContextOptions<ApplicationDbContext> options,
    TimeProvider timeProvider,
    ICurrentUser<Guid> currentUser,
    IAuditActorResolver<Guid, Guid?> auditActorResolver,
    IDomainEventDispatcher domainEventDispatcher)
    : AuditableDbContext<Guid, Guid?>(
        options,
        timeProvider,
        currentUser,
        auditActorResolver,
        domainEventDispatcher)
{
    public DbSet<Order> Orders => Set<Order>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(ApplicationDbContext).Assembly);

        modelBuilder.Entity<Order>(builder =>
        {
            builder.HasAuditStamps();
            builder.HasSoftDelete();
        });
    }
}
```

The type parameters:

- `TUserId` is the trusted current-user identifier.
- `TActor` is the value stored in the actor columns. It may be nullable.

`OnModelCreating` is sealed. It runs in this order:

1. `ConfigureModel` runs first.
2. The context then adds the audit-stamp and soft-delete properties with the soft-delete query filters.
3. `ConfigureAdditionalInfrastructureModel` runs last. It is the hook the multitenancy context uses.

The base constructor sets `ChangeTracker.CascadeDeleteTiming` (see [Soft delete](#soft-delete)), which makes EF Core configure the context and build the model while the context is being constructed:

- Before the body of your constructor runs, `OnConfiguring` and `ConfigureModel` have already run. Do not read fields assigned in a constructor body there.
- Pass such values through `DbContextOptions` (the registration methods below do this) or as primary constructor parameters, as in the example above. Both are available in time.
- An error in the model surfaces when the context is constructed, not at the first query.

Override `ValidateApplicationWrites` to inspect tracked changes before audit stamping. Throw to abort the commit.

## Register with any EF Core provider

```csharp
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore;

services.AddSingleton(TimeProvider.System);
services.AddScoped<ICurrentUser<Guid>, HttpCurrentUser>();
services.AddNullableAuditActorResolver<Guid>();
services.AddDomainEventDispatcher();

services.AddEntityFrameworkCoreUnitOfWork<ApplicationDbContext>((_, options) =>
    options.UseSqlServer(connectionString));
```

Pick the registration method by the role of the context:

| Method | Use |
| --- | --- |
| `AddEntityFrameworkCoreUnitOfWork<TContext>` | Requires `IUnitOfWork` and registers the scoped context as that interface. |
| `AddEntityFrameworkCoreContext<TContext>` | For framework-owned contexts that should not become the application unit of work. It registers only the DbContext. |

In ASP.NET Core applications, `Athenex.Whimclean.Api.AspNetCore` supplies a claims-based `ICurrentUser<TUserId>` via `AddClaimsCurrentUser<TUserId>`.

## Audit stamps and soft deletion

Both are opt-in per entity type. Configure them in `ConfigureModel` with the `EntityTypeBuilder` extensions in `Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Persistence`:

| Call | Shadow properties added | Behavior |
| --- | --- | --- |
| `builder.HasAuditStamps()` | `CreatedAt` (`DateTimeOffset`), `CreatedBy` (`TActor`), `UpdatedAt` (`DateTimeOffset?`), `UpdatedBy` (nullable `TActor`) | Stamps `CreatedAt`/`CreatedBy` on insert and `UpdatedAt`/`UpdatedBy` on update, from `TimeProvider` and `IAuditActorResolver`. |
| `builder.HasSoftDelete()` | `IsDeleted` (`bool`), `DeletedAt` (`DateTimeOffset?`), `DeletedBy` (nullable `TActor`) | `Remove` becomes a soft delete. The query filter named `SoftDeleteFilter` (`QueryFilterNames.SoftDelete`) hides deleted rows. |

The property names are the constants in `AuditStampNames` and `SoftDeleteNames`. The annotations behind the calls are in `PersistenceAnnotations` (`Whimclean:AuditStamps`, `Whimclean:SoftDelete`).

Nullability of the actor properties:

- `CreatedBy` is required when `TActor` is a non-nullable value type such as `Guid`.
- `CreatedBy` is nullable otherwise. This includes every reference type such as `string`, because nullable reference annotations are not visible at runtime.
- The update and delete actors are always nullable.

Where the calls apply:

- Owned types are skipped.
- Both calls must be made on the root entity type of an inheritance hierarchy, because EF Core allows query filters on root types only.
- When the entity already declares a CLR property with the same name and type, the context stamps that property instead of adding a shadow one. An aggregate may therefore expose `CreatedAt` when a business rule needs it.

Read a shadow value in a query by name with `EF.Property`. Configure its column in `ConfigureModel` if the defaults do not fit; the context reuses a property that already exists instead of adding one:

```csharp
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Persistence;
using Microsoft.EntityFrameworkCore;

var newest = await dbContext.Orders
    .OrderByDescending(order => EF.Property<DateTimeOffset>(order, AuditStampNames.CreatedAt))
    .FirstAsync();

builder.Property<DateTimeOffset>(AuditStampNames.CreatedAt).HasColumnName("created_at");
```

### Soft delete

```csharp
dbContext.Orders.Remove(order);          // kept as a row: IsDeleted = true, DeletedAt/DeletedBy stamped
await dbContext.CommitAsync();

var deleted = await dbContext.Orders.IncludeSoftDeleted().SingleAsync(o => o.Id == id);
dbContext.Restore(deleted);              // IsDeleted = false; the save clears DeletedAt/DeletedBy
await dbContext.CommitAsync();

dbContext.HardDelete(order);             // deletes the row for real; reserve for authorized purges
await dbContext.CommitAsync();

var hidden = dbContext.IsSoftDeleted(order);
```

The context members for soft deletion:

| Member | Effect |
| --- | --- |
| `Remove` | Keeps the row. Sets `IsDeleted` and stamps `DeletedAt`/`DeletedBy`. |
| `Restore` | Clears `IsDeleted`. The save clears `DeletedAt`/`DeletedBy`. Throws `InvalidOperationException` for entity types without `HasSoftDelete()`. |
| `HardDelete` | Deletes the row for real. Reserve it for authorized purges. |
| `IsSoftDeleted(entity)` | Whether a tracked soft-deletable entity is currently marked as deleted. |

A soft delete on a type that also has audit stamps updates `UpdatedAt`/`UpdatedBy` as well.

A soft delete does not cascade. The row stays in the table, so database cascades never fire, and the context sets `ChangeTracker.CascadeDeleteTiming` to `OnSaveChanges` so EF Core does not cascade either:

- Dependents stay untouched and visible, whether or not they were loaded, so `Restore` brings the principal back with all of them.
- To delete dependents too, `Remove` each of them yourself. A soft-deletable dependent is then soft-deleted, any other is deleted.
- `HardDelete` and the `Remove` of a type without `HasSoftDelete()` still cascade to tracked dependents, at save time. The cascade runs before `ValidateInfrastructureWrites` and `ValidateApplicationWrites`, so both hooks see the cascaded deletes. Database cascades of rows that are not loaded stay out of their sight.
- Owned types (`OwnsOne`, `OwnsMany`, with or without `ToJson`) are part of their owner and are kept with the soft-deleted row.

To import rows that are already deleted, add them with `Add` and set `dbContext.Entry(row).Property(SoftDeleteNames.IsDeleted).CurrentValue = true` before saving. When the row has no `DeletedAt`, that save writes `DeletedAt`/`DeletedBy`. When the import supplies `DeletedAt`, the save keeps the supplied delete stamps, so an import preserves history.

## Persistence behavior

**Current user**

- Every added, modified, or deleted record requires a current user. Otherwise the save throws `CurrentUserRequiredException`.
- Background work should supply an explicit system user, for example `StaticCurrentUser<TUserId>` from `Athenex.Whimclean.Application.Context`.

**Saving**

- Audit stamps and soft-delete marks are written to the properties described above from `TimeProvider` and `IAuditActorResolver`. `DeletedAt`/`DeletedBy` are written when the `IsDeleted` flag changes during a modification, and cleared on restore.
- `Remove` of an entity type configured with `HasSoftDelete()` is converted into a soft delete at save time. Only the soft-delete flag and the stamps count as modified. `HardDelete` bypasses the conversion.
- `DbUpdateConcurrencyException` becomes `PersistenceConcurrencyException`.
- Synchronous `SaveChanges` is intentionally unsupported. Use `SaveChangesAsync` or `IUnitOfWork.CommitAsync`.

**Domain events**

- Aggregate domain events are snapshotted before the save, cleared from the aggregates once the save succeeds, and then dispatched with `CancellationToken.None`.
- A failing handler throws `DomainEventDispatchException` with the undelivered events in `UndeliveredEvents`. Do not retry the save. The first undelivered event may already have reached the handlers registered before the failing one.
- Events are dispatched right after the save, not after a transaction you opened around it (`Database.BeginTransactionAsync`). Inside such a transaction the handlers run before the data is committed, and a rollback does not undo what they did.
- `SaveChangesAsync(acceptAllChangesOnSuccess: false)` still clears and dispatches the events, so saving the same changes again dispatches nothing.
- Direct post-save event dispatch is in-process only. For an outbox or atomic message-delivery guarantee, implement that application-specific pattern in the consuming context.

## Administrative queries

EF Core 10 named filters allow a specifically authorized query to disable only soft deletion:

```csharp
var includingDeleted = dbContext.Orders
    .IgnoreQueryFilters(["SoftDeleteFilter"]);
```

`IncludeSoftDeleted()` from `Athenex.Whimclean.Infrastructure.EntityFrameworkCore` does the same by name. Prefer either over bare `IgnoreQueryFilters()`, which would also drop tenant isolation.

## List queries

The helpers in `Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Queries` turn a `ListQueryOptions` into a query that reads as filter, search, count, order, page, project:

```csharp
using Athenex.Whimclean.Application.Pagination;
using Athenex.Whimclean.Application.Queries;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Queries;
using Microsoft.EntityFrameworkCore;

private static readonly SortFields<Tenant> Sort = new()
{
    { "slug", tenant => tenant.Slug },
    { "name", tenant => tenant.Name },
    { "status", tenant => tenant.Status }
};

public async ValueTask<OffsetPagedResult<TenantResponse>> ListAsync(ListQueryOptions options, CancellationToken ct)
{
    var query = dbContext.Tenants.AsNoTracking();

    foreach (var filter in options.Filters)
    {
        query = (filter.Field, filter.Operator) switch
        {
            ("status", FilterOperator.Equal) when EnumFilter.TryParse<TenantStatus>(filter.Value, out var status) =>
                query.Where(tenant => tenant.Status == status),
            ("status", FilterOperator.In) => ApplyStatusIn(query, EnumFilter.Parse<TenantStatus>(filter.Values)),
            _ => query
        };
    }

    query = query.SearchLike(options.SearchTerm, tenant => tenant.Slug, tenant => tenant.Name);

    var total = await query.LongCountAsync(ct);
    var items = await Sort
        .Order(query, options.Sort, tenant => tenant.Name, tenant => tenant.Id)
        .Page(options)
        .Select(tenant => new TenantResponse(tenant.Id, tenant.Slug, tenant.Name, tenant.Status))
        .ToListAsync(ct);

    return items.ToPage(options, total);
}
```

| Helper | What it does |
| --- | --- |
| `SortFields<T>` | Maps the sort names an endpoint accepts to key selectors. Applies the terms in sequence and skips unknown names. |
| `Order` | The overload with a default key and tie-breaker never returns null and keeps pages stable. |
| `SearchLike` | Matches any of the given string members with `EF.Functions.Like`. Escapes `%`, `_` and `\` in the term through `LikePattern`. |
| `Search` | Takes your own predicate builder, which receives the escaped contains pattern. Use it when a search needs more than LIKE. |
| `SearchPredicate.AnyMatch` | Composes a multi-field predicate over any matching function. |
| `Page` | Applies `Offset` and `Size` to an ordered query. |
| `ToPage` | Wraps the materialized items with the page number, size and total. |
| `EnumFilter` | Comes from the Application package. Parses filter values into enum members, skipping unknown names the validator has already rejected. |

Three more points about `SearchLike`:

- The pattern is sent as a query parameter, so the compiled query is reused across search terms.
- Only a null term is skipped. An empty term becomes the pattern `%%`, which still drops rows where every field is null, and a whitespace term searches for that whitespace. Pass `ListQueryOptions.SearchTerm`, which already turns empty and whitespace input into null and trims the rest.
- Case sensitivity follows the column collation. The PostgreSQL package adds a case-insensitive `SearchILike`.

### Filters with `or`

The loop over `options.Filters` narrows the query once per comparison, which can only express `and`.

When the endpoint allows `or` in its `filter` expression, `options.Filters` throws for such a request. Apply `options.Filter` with `ApplyFilter` instead, and return the predicate of one comparison at a time:

```csharp
query = query.ApplyFilter(options.Filter, term => (term.Field, term.Operator) switch
{
    ("status", FilterOperator.Equal) when EnumFilter.TryParse<MemberStatus>(term.Value, out var status)
        => member => member.Status == status,
    ("assignee", FilterOperator.Equal) when Guid.TryParse(term.Value, out var id)
        => member => member.AssigneeId == id,
    _ => null
});
```

- `ApplyFilter` joins the predicates with `&&` and `||` as the expression's groups say and adds one `Where`. A `null` filter leaves the query untouched.
- It also handles requests that use `filters` or an `and`-only expression, so it replaces the loop instead of sitting beside it.
- When the function returns `null` for a comparison, `ApplyFilter` throws `NotSupportedException`. Dropping one side of an `or` would return rows the client did not ask for.
- Keep the validator's allow-list in step with the fields and operators the function knows.
- `FilterPredicate.Build` returns the composed `Expression<Func<T, bool>>` when you need the predicate itself. The predicates are inlined over one parameter, so the result translates like a hand-written lambda.

## Apply migrations from the application image

```csharp
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Operations;

var app = builder.Build();

if (DatabaseMigration.IsRequested(args))
{
    await app.Services.MigrateDatabaseAsync<ApplicationDbContext>();
    return;
}
```

A deployment then runs the same container once with `--migrate` before starting it, instead of shipping the EF tooling to the server.

- The switch is `DatabaseMigration.CommandLineSwitch`, matched case-insensitively.
- Pending migrations are logged by name when the application has logging registered.
- `MigrateDatabaseAsync` returns how many were applied.

Repository and full architecture guide: https://github.com/athene-x/Whimclean
