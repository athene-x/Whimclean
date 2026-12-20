# Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL/README-TH.md)

The PostgreSQL/Npgsql provider adapter for the provider-neutral EF Core package, `Athenex.Whimclean.Infrastructure.EntityFrameworkCore`. This package contains no tenant model, membership management, or API behavior.

## Install

```shell
dotnet add package Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL
```

The package supplies `Npgsql.EntityFrameworkCore.PostgreSQL` and depends on the provider-neutral EF Core package.

## Register a business context

Use `AddPostgreSqlUnitOfWork` when the context implements `IUnitOfWork`, such as a context derived from `AuditableDbContext` or `MultiTenantDbContext`:

```csharp
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL;

services.AddPostgreSqlUnitOfWork<ApplicationDbContext>(
    connectionString,
    postgreSql => postgreSql.MigrationsAssembly(
        "MyApp.Migrations.PostgreSQL"));
```

- This calls `UseNpgsql` with the connection string.
- It registers both `ApplicationDbContext` and `IUnitOfWork` with scoped lifetimes.
- The second argument is an optional `Action<NpgsqlDbContextOptionsBuilder>`.
- A null or whitespace connection string throws `ArgumentException`.

## Register an ordinary EF context

Use `AddPostgreSqlContext` for a framework-owned context that must not become the application unit of work, such as a separate reporting or integration context:

```csharp
services.AddPostgreSqlContext<ReportingDbContext>(
    reportingConnectionString,
    postgreSql => postgreSql.MigrationsAssembly(
        "MyApp.Reporting.Migrations.PostgreSQL"));
```

Only the DbContext is registered. Nothing else is.

## Npgsql options

The `configurePostgreSql` argument of both methods receives the Npgsql options builder, so provider settings go there. For example, map a CLR enum to a PostgreSQL enum type, or configure the data source that the context creates:

```csharp
services.AddPostgreSqlUnitOfWork<ApplicationDbContext>(
    connectionString,
    postgreSql => postgreSql
        .MapEnum<OrderStatus>("order_status")
        .ConfigureDataSource(dataSource => dataSource.EnableDynamicJson()));
```

## Case-insensitive search

`SearchILike` narrows a query to rows where any of the given string members contains the search term:

```csharp
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL.Queries;

query = query.SearchILike(options.SearchTerm, user => user.Email, user => user.DisplayName);
```

- It uses `EF.Functions.ILike`, with `%`, `_` and `\` escaped through `LikePattern`.
- A null term leaves the query unchanged.
- The pattern is sent as a query parameter.
- An empty field list throws `ArgumentException`, with or without a search term.
- Only a null term is skipped. An empty term becomes the pattern `%%`, which still drops rows where every field is null, and a whitespace term searches for that whitespace. Pass `ListQueryOptions.SearchTerm`, which already turns empty and whitespace input into null and trims the rest.

A pattern that starts with `%` cannot use a B-tree index, so on a large table every search scans the table. A trigram GIN index from the `pg_trgm` extension serves `ILIKE '%term%'`. Add one per searched column:

```csharp
// In OnModelCreating or ConfigureModel
modelBuilder.HasPostgresExtension("pg_trgm");

// In the entity configuration
builder.HasIndex(user => user.Email)
    .HasMethod("gin")
    .HasOperators("gin_trgm_ops");
```

Terms shorter than three characters gain little from a trigram index.

## Context separation

Multiple contexts may share one PostgreSQL database. By default every context records its migrations in the same `__EFMigrationsHistory` table, so their applied-migration lists mix. Give each context its own history table and its own migrations assembly:

```csharp
services.AddPostgreSqlUnitOfWork<ApplicationDbContext>(
    connectionString,
    postgreSql => postgreSql
        .MigrationsAssembly("MyApp.Migrations.PostgreSQL")
        .MigrationsHistoryTable("__EFMigrationsHistory", "app"));

services.AddPostgreSqlContext<ReportingDbContext>(
    connectionString,
    postgreSql => postgreSql
        .MigrationsAssembly("MyApp.Reporting.Migrations.PostgreSQL")
        .MigrationsHistoryTable("__EFMigrationsHistory", "reporting"));
```

Pass `--context` to every `dotnet ef` command, so each migration is added to and applied from the right context.

Whimclean never runs migrations on its own. The EF Core package applies them only when the application is started with the `--migrate` switch handled by `DatabaseMigration`.

Multitenancy is provider-neutral. A tenant-aware context still uses `AddPostgreSqlUnitOfWork`. Install the separate EF multitenancy package to derive that context from `MultiTenantDbContext`.

Repository and full architecture guide: https://github.com/athene-x/Whimclean
