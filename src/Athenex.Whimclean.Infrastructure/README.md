# Athenex.Whimclean.Infrastructure

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Infrastructure/README-TH.md)

Provider-neutral infrastructure building blocks used by the Whimclean EF Core integration:

- audit actor resolution;
- the in-process domain-event pipeline;
- deterministic seed identifiers.

This package deliberately does not select MediatR, EF Core, a database provider, Identity, or multitenancy.

## Install

```shell
dotnet add package Athenex.Whimclean.Infrastructure
```

## Audit actor resolution

`IAuditActorResolver<TUserId, TActor>` (in `Athenex.Whimclean.Infrastructure.Auditing`) converts the authenticated user identifier into the representation stored by audit columns.

For a `Guid` user ID stored in nullable `Guid?` audit properties:

```csharp
using Athenex.Whimclean.Infrastructure;

services.AddNullableAuditActorResolver<Guid>();
```

When the types are identical and non-nullable:

```csharp
services.AddIdentityAuditActorResolver<Guid>();
```

Both helpers register a singleton with TryAdd semantics:

- `NullableAuditActorResolver<TUserId>` requires a value type;
- `IdentityAuditActorResolver<TActor>` returns the id unchanged.

Implement the interface yourself when audit actors require mapping to a name, service account, or value object:

```csharp
using Athenex.Whimclean.Infrastructure.Auditing;

services.AddSingleton<
    IAuditActorResolver<Guid, ActorStamp>,
    ActorStampResolver>();
```

## Domain-event pipeline

The package ships an in-process pipeline in `Athenex.Whimclean.Infrastructure.DomainEvents`. `IDomainEventDispatcher` delivers each committed event to every `IDomainEventHandler<TEvent>` registered for its runtime type.

The unit of work invokes the dispatcher after a successful commit, so a handler failure never rolls the persisted changes back.

### Register

```csharp
using Athenex.Whimclean.Infrastructure;

services.AddDomainEventDispatcher();
services.AddDomainEventHandler<OrderPlaced, SendConfirmationEmail>();
services.AddDomainEventHandler<OrderPlaced, ReserveStock>();
```

- `AddDomainEventDispatcher` registers `ServiceProviderDomainEventDispatcher` as a scoped service with TryAdd semantics.
- `AddDomainEventHandler` registers the handler as scoped with TryAddEnumerable, so several handlers may react to one event while duplicate registrations collapse to one.
- Handlers run one at a time in registration order. The first one that throws stops the dispatch, and the handlers after it do not run.
- Register each handler for the concrete event type. The container applies no variance, so a handler for a base type or for `IDomainEvent` compiles but is never invoked.

### Write a handler

```csharp
using Athenex.Whimclean.Application.Email;
using Athenex.Whimclean.Infrastructure.DomainEvents;

public sealed class SendConfirmationEmail(IEmailSender emailSender)
    : IDomainEventHandler<OrderPlaced>
{
    public Task HandleAsync(
        OrderPlaced domainEvent,
        CancellationToken cancellationToken = default) =>
        emailSender.SendAsync(
            new EmailMessage(
                "member@example.com",
                "Order confirmed",
                $"Order {domainEvent.OrderId} has been placed."),
            cancellationToken);
}
```

### Dispatch failures

When a handler throws after the commit succeeded, the save surfaces a `DomainEventDispatchException`.

- The save must not be retried: the data is already persisted.
- The events whose delivery did not complete are on `UndeliveredEvents`, ready to be handled or replayed. The failing event comes first, then any never attempted.
- The failing event may already have reached the handlers registered before the one that threw. Replaying it through the dispatcher runs them again: make handlers idempotent, or replay only to the handlers that did not run.

The EF Core unit of work dispatches in this way:

- It clears each aggregate's events before dispatching, so events raised by a handler during dispatch survive for the next commit.
- It dispatches with `CancellationToken.None`, so a cancelled request cannot abort delivery for changes that are already persisted.

### Bridging to a mediator

The default dispatcher is replaceable. Register your own `IDomainEventDispatcher` to bridge into a mediator or message dispatcher. Register it before or instead of `AddDomainEventDispatcher`: TryAdd leaves it in place.

The example below targets a MediatR-style `IMediator` whose `Publish` accepts any object:

```csharp
using Athenex.Whimclean.Domain.Events;
using Athenex.Whimclean.Infrastructure.DomainEvents;

public sealed class MediatorDomainEventDispatcher(IMediator mediator)
    : IDomainEventDispatcher
{
    public Task DispatchAsync(
        IDomainEvent domainEvent,
        CancellationToken cancellationToken = default) =>
        mediator.Publish(domainEvent, cancellationToken);
}
```

```csharp
services.AddScoped<IDomainEventDispatcher, MediatorDomainEventDispatcher>();
```

For the source-generated `martinothamar/Mediator`, the `Athenex.Whimclean.Mediator` package already ships this bridge as `AddMediatorDomainEventDispatcher()`. See [its README](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Mediator/README.md).

## Deterministic seed identifiers

`DeterministicGuid.Create(parentId, key)` (in `Athenex.Whimclean.Infrastructure.Seeding`) derives a stable identifier from a parent id and a key by hashing them with SHA-256. Seeded rows such as system roles therefore get the same id in every environment, and seeders stay idempotent.

```csharp
using Athenex.Whimclean.Infrastructure.Seeding;

var ownerRoleId = DeterministicGuid.Create(tenantId, "owner");
```

The `Create(key)` overload uses `Guid.Empty` as the parent for top-level seed rows.

- The algorithm is fixed, because stored ids depend on it.
- The key is hashed exactly as given: it is case-sensitive and is not trimmed or normalized, so `"owner"` and `"Owner"` give different ids.
- The result is not an RFC 9562 UUID: no version or variant bits are set.

Repository and full architecture guide: https://github.com/athene-x/Whimclean
