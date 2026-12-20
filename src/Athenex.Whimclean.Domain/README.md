# Athenex.Whimclean.Domain

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Domain/README-TH.md)

Small, dependency-free domain building blocks for .NET 10 and .NET 11 applications.

## Install

```shell
dotnet add package Athenex.Whimclean.Domain
```

## Aggregate roots and domain events

Derive aggregate roots from `AggregateRoot<TId>` and raise events inside domain behavior:

```csharp
using Athenex.Whimclean.Domain.Entities;
using Athenex.Whimclean.Domain.Events;

public sealed record OrderSubmitted(Guid OrderId) : DomainEvent;

public sealed class Order : AggregateRoot<Guid>
{
    public Order(Guid id) : base(id)
    {
    }

    public void Submit()
    {
        RaiseDomainEvent(new OrderSubmitted(Id));
    }
}
```

- `Entity<TId>` rejects a default-valued id in its constructor.
- `Entity<TId>` compares entities by runtime type and `Id`. Two entities whose id is still the default are never equal.
- `DomainEvent` is an abstract record that gives every event a version 7 `EventId`.

The unit of work takes the pending `DomainEvents` before it saves, calls `ClearDomainEvents()` once the save succeeds, and then dispatches the events it took. Events that handlers raise during dispatch stay on the aggregate for the next commit.

`ClearDomainEvents()` is implemented explicitly on `IHasDomainEvents`, so it is reachable only through that interface and stays off the aggregate's public surface.

## Operation results

Use `Result` or `Result<TValue>` for expected domain and application failures:

```csharp
using Athenex.Whimclean.Domain.Results;

Result<Guid> CreateOrder(bool valid) => valid
    ? Result<Guid>.Success(Guid.NewGuid())
    : Result<Guid>.Failure(
        Error.Validation("Order.Invalid", "The order is invalid."));
```

Each error factory sets the matching `ErrorType`:

| Factory | Meaning |
| --- | --- |
| `Error.Failure` | An unexpected or unclassified fault, when no more specific factory applies. |
| `Error.Validation` | The input was malformed or violated a business rule. |
| `Error.NotFound` | The requested resource does not exist or is not visible to the caller. |
| `Error.Conflict` | The operation clashes with the current state of the system. |
| `Error.Unauthorized` | The caller lacks a valid identity. |
| `Error.Forbidden` | The caller's identity is known but they are not permitted to perform the operation. |

Read and combine results as follows:

- Check `IsSuccess` or `IsFailure` before reading `Result<TValue>.Value`, which throws on a failed result.
- Values and errors convert implicitly to results. C# applies no user-defined conversion from an interface type, so when the expression's type is an interface (for example a variable typed `IReadOnlyList<T>`), write `Result<IReadOnlyList<T>>.Success(items)`.
- `Match`, `Map` and `Bind` chain results without unwrapping them. A failure skips every later step and keeps its error.

`Map` and `Bind` work on both result types and between them: `Result.Map(() => value)` produces a value after a step that has none, and `Result<TValue>.Bind(value => Result)` runs a step that returns no value. Each has an `Async` form that takes a `Task`-returning step, and the same members extend `Task<Result>` and `Task<Result<TValue>>`, so an asynchronous chain needs a single `await`:

```csharp
Task<Result<OrderDto>> Submit(Guid id) =>
    LoadOrderAsync(id)                          // Task<Result<Order>>
        .Bind(order => order.Submit())          // Order.Submit returns Result
        .MapAsync(() => SaveAsync(id));         // Task<OrderDto>
```

## Behaviors

`IActivatable` (an `IsActive` flag, in `Athenex.Whimclean.Domain.Behaviors`) marks records an operator can switch on and off:

```csharp
using Athenex.Whimclean.Domain.Behaviors;

public sealed class MenuItem : IActivatable
{
    public bool IsActive { get; private set; } = true;

    public void Deactivate() => IsActive = false;
}
```

Inactive rows stay visible unless a query opts in with `WhereActive()` from the Application package.

## Persistence concerns are not in this package

Since 2.0, audit stamps and soft deletion are shadow properties. `AuditableDbContext` in [`Athenex.Whimclean.Infrastructure.EntityFrameworkCore`](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Infrastructure.EntityFrameworkCore/README.md) manages them.

An entity type opts into them in the EF model configuration (`ConfigureModel`), so aggregates declare no persistence fields:

| Concern | Shadow properties | Opt in with |
| --- | --- | --- |
| Audit stamps | `CreatedAt`, `CreatedBy`, `UpdatedAt`, `UpdatedBy` | `HasAuditStamps()` |
| Soft deletion | `IsDeleted`, `DeletedAt`, `DeletedBy` | `HasSoftDelete()` |

An aggregate that needs a value such as `CreatedAt` for a business rule may declare that property itself. The context then stamps the declared property instead of adding a shadow one.

This package contains no EF Core, ASP.NET Core, Identity, PostgreSQL, or multitenancy dependency.

## Text normalization

`TextNormalizer` in `Athenex.Whimclean.Domain.Text` is a static helper:

| Method | What it does |
| --- | --- |
| `NormalizeWhitespace` | Trims and collapses runs of whitespace into single spaces. |
| `NormalizeText` | Removes invisible characters that pasted text often carries (soft hyphen, zero-width space, word joiner, byte order mark), applies Unicode normalization form C, then normalizes whitespace. Use it before storing or comparing names. Form C orders a Thai below-base vowel and a tone mark, but Thai text that looks the same can still differ: an above-base vowel and a tone mark typed in the other order, or sara am (`ำ`) against nikhahit followed by sara aa (`ํา`). |
| `NormalizeSlug` | Additionally lower-cases the value and turns whitespace, hyphens and underscores into single hyphens, with none at either end. Other characters pass through and the result can be empty, so validate it against the character set you need (for example before using it as a DNS label). |

Repository and full architecture guide: <https://github.com/athene-x/Whimclean>
