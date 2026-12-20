# Athenex.Whimclean.Application

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Application/README-TH.md)

Application-layer contracts and validated request models for .NET 10 and .NET 11 clean-architecture applications.

## Install

```shell
dotnet add package Athenex.Whimclean.Application
```

The package depends only on `Athenex.Whimclean.Domain`. It does not depend on EF Core, ASP.NET Core Identity, a database provider, or multitenancy.

## Current user

Application and infrastructure services can depend on `ICurrentUser<TUserId>` without referencing ASP.NET Core Identity:

```csharp
using Athenex.Whimclean.Application.Context;

public sealed class CreateOrderHandler(ICurrentUser<Guid> currentUser)
{
    public void Handle()
    {
        // Throws CurrentUserRequiredException when no principal is available.
        var userId = currentUser.GetRequiredUserId();
    }
}
```

- The interface exposes one member, `TryGetUserId(out TUserId userId)`.
- `GetRequiredUserId()` is an extension method in `CurrentUserExtensions`.
- The API or host implements this interface from claims, a system-user identity, or another trusted execution context.
- `StaticCurrentUser<TUserId>` is a ready-made implementation that always answers with one fixed user id, for background jobs and tests. Its constructor rejects the default value of `TUserId` (for example `Guid.Empty`), which names no user.

### Set the current user outside a request

`ICurrentUserInitializer<TUserId>` lets startup bootstrap and seeders name the user their writes are attributed to through `SetUserId`.

The ASP.NET Core package implements it together with a request-scoped `ICurrentUser<TUserId>` (`RequestCurrentUser<TUserId>`, registered by `AddLocalUserResolution<TUserId>`).

## Unit of work

Use `IUnitOfWork` at application write boundaries:

```csharp
await unitOfWork.CommitAsync(cancellationToken);
```

The EF Core infrastructure package registers its business context as this contract.

When the database reports a concurrency conflict, that package throws `PersistenceConcurrencyException` (in `Athenex.Whimclean.Application.Persistence`), so application code never depends on EF Core exception types.

`CommitAsync` also throws `CurrentUserRequiredException` when there are changes but no current user to attribute them to.

Domain events are dispatched after the save. If a handler fails, the changes are already stored and the queued events cleared: do not re-run the operation, or the changes are applied a second time. The EF Core package reports this case with `DomainEventDispatchException`, the only place the undelivered events are listed.

## Validated list queries

`ListQueryOptions` normalizes search text, materializes sort/filter collections, and enforces bounded paging:

```csharp
using Athenex.Whimclean.Application.Queries;

var options = new ListQueryOptions(
    searchTerm: "pending",
    sort: [new SortTerm("createdAt", SortDirection.Descending)],
    filters: [new FilterTerm("status", "Pending")],
    page: 1,
    size: 20);
```

The limits are constants on `ListQueryOptions`:

| Input | Limit |
| --- | --- |
| Page | Defaults to 1. |
| Size | Defaults to 10. May not exceed 100. |
| Search term | Trimmed. May not exceed 200 characters. |
| Sort terms | At most 5 per query. |
| Filters | At most 10 per query. |

`Offset` is precomputed from page and size.

Infrastructure should translate only application-approved field names and operators into database expressions. Do not dynamically execute arbitrary client field names.

### Filter terms

`FilterTerm` also supports `NotEqual`, `Contains`, `StartsWith`, `EndsWith`, and multi-value `In` comparisons (up to 25 values).

Filter values are passed through verbatim, so whitespace-significant data stays matchable.

### Filter expressions

The `filters` of the constructor are joined with `and`. A filter that needs `or` is a `FilterNode` tree:

- a `FilterTerm` is one comparison;
- a `FilterGroup` joins two or more nodes with `FilterLogic.And` or `FilterLogic.Or`.

`ListQueryOptions.WithFilter` creates options from such a tree:

```csharp
var filter = new FilterGroup(FilterLogic.And,
[
    new FilterGroup(FilterLogic.Or,
    [
        new FilterTerm("status", "Active"),
        new FilterTerm("status", "Suspended")
    ]),
    new FilterTerm("age", "18", FilterOperator.GreaterThanOrEqual)
]);

var options = ListQueryOptions.WithFilter(filter: filter, page: 1, size: 20);
```

- A group whose child has the same logic absorbs it, so `a and (b and c)` equals `a and b and c`.
- `Terms` lists every comparison under a node in source order.
- `Depth` counts its nested groups.
- `HasDisjunction` tells whether any group uses `Or`.
- An expression holds at most 20 comparisons (`MaximumFilterTerms`) and 3 levels of groups (`MaximumFilterDepth`). `WithFilter` throws `ArgumentException` beyond that.

Two properties of the options expose the filter:

| Property | Value |
| --- | --- |
| `ListQueryOptions.Filter` | The whole expression, or `null` when there is none. Options built from `filters` expose them there too, joined with `and`. |
| `ListQueryOptions.Filters` | The comparisons, while the expression only uses `and`. Throws `InvalidOperationException` once the expression holds an `or`, because a flat list cannot express it. |

A query that supports `or` reads `Filter`.

### Facet queries

`FacetQueryOptions` provides the equivalent bounded input for distinct-value or facet queries. Its `limit` caps how many values a facet may return (100 by default, 1000 at most).

To compute a facet under the same filter expression as a list query, including `or`, build it with `FacetQueryOptions.WithFilter(field, searchTerm, direction, filter, limit)`. It has the same limits as `ListQueryOptions.WithFilter`, and exposes `Filter` and `Filters` the same way:

```csharp
var facet = FacetQueryOptions.WithFilter("category", options.SearchTerm, filter: options.Filter);
```

### Enum filter values

`EnumFilter` (in `Athenex.Whimclean.Application.Queries`) parses filter values into enum members by name, case-insensitively, and rejects undefined values. Numbers (`"1"`) and comma-separated lists are rejected too, so a filter never depends on the numeric values or order of the members:

- `TryParse<TEnum>` handles one value;
- `Parse<TEnum>` keeps the valid members of a list.

The API validator (`AllowEnumFilterField<TEnum>` in `Athenex.Whimclean.Api.AspNetCore`) and the persistence filter therefore agree on which names are valid.

### Active records

`WhereActive()` in `ActivatableQueryExtensions` filters an `IQueryable<T>` or `IEnumerable<T>` of `IActivatable` entities down to the active ones.

## Query-string parsing lives in the API package

The `field:operator:value` filter syntax and the `-field` sort syntax belong to the HTTP edge, so `ListQueryParser` is in `Athenex.Whimclean.Api.AspNetCore.Queries` (moved there in 2.0). It turns raw query-string values into `ListQueryOptions`:

```csharp
using Athenex.Whimclean.Api.AspNetCore.Queries;

var options = ListQueryParser.Parse(searchTerm, sort, filters, page, size);
```

The `filter` expression syntax is there too, behind `IFilterParser`. The README of the [`Athenex.Whimclean.Api.AspNetCore`](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Api.AspNetCore/README.md) package describes it in its section on filter expressions.

This package holds the parsed model only: `ListQueryOptions`, `SortTerm`, `FilterNode`, `FilterTerm`, `FilterGroup`, `FilterLogic`, `FilterOperator`, `SortDirection` and `FacetQueryOptions`.

## Pagination results

Use `OffsetPagedResult<T>` for numbered pages and `KeysetPagedResult<T, TKey>` for cursor-based navigation.

The `Map` extension in `OffsetPagedResultExtensions` projects a page's items while keeping its page number, size and totals. Use it to turn persistence projections into response models:

```csharp
using Athenex.Whimclean.Application.Pagination;

OffsetPagedResult<OrderResponse> response = page.Map(order => new OrderResponse(order.Id));
```

`KeysetPagedResultExtensions` has the same `Map` for a `KeysetPagedResult<T, TKey>`; it keeps the page size and the next key.

## Email boundary

Application code creates `EmailMessage` and depends on `IEmailSender`:

```csharp
await emailSender.SendAsync(
    new EmailMessage(
        "member@example.com",
        "Welcome",
        "Your account is ready."),
    cancellationToken);
```

The full constructor accepts multiple recipients, CC/BCC lists, `from`/`replyTo` overrides, and `EmailAttachment` files:

```csharp
var invoice = new EmailMessage(
    recipients: ["owner@example.com", "billing@example.com"],
    subject: "Invoice 2026-08",
    textBody: "Your invoice is attached.",
    bcc: ["audit@example.com"],
    replyTo: "support@example.com",
    attachments: [new EmailAttachment("invoice.pdf", pdfBytes, "application/pdf")]);
```

- A message needs at least one recipient and either a `textBody` or an `htmlBody`.
- Addresses and the subject are trimmed.
- `EmailAttachment` takes a file name, the content as `ReadOnlyMemory<byte>`, and a content type that defaults to `application/octet-stream`.

The consuming infrastructure project owns SMTP or provider-specific delivery.

## Settings left as placeholders

`ConfigurationPlaceholder.IsUnset` (namespace `Athenex.Whimclean.Application.Configuration`) tells whether a setting:

- still holds the `<set-via-user-secrets>` marker (`ConfigurationPlaceholder.Value`) committed in `appsettings.json`; or
- is missing or blank.

Infrastructure code uses it to refuse a connection string or secret nobody supplied.

`Athenex.Whimclean.Api.AspNetCore.Configuration` has a type of the same name that forwards here. Import one of the two namespaces in a file, not both.

Repository and full architecture guide: https://github.com/athene-x/Whimclean
