# Athenex.Whimclean.Mediator

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Mediator/README-TH.md)

Optional integration with [Mediator](https://github.com/martinothamar/Mediator) (the source-generated `martinothamar/Mediator`, not MediatR). It provides:

- a pipeline behavior that commits the unit of work after each command;
- a dispatcher that delivers domain events as mediator notifications.

The package depends only on `Mediator.Abstractions` (plus `Athenex.Whimclean.Application` and `Athenex.Whimclean.Infrastructure`). The consuming application supplies the source generator.

## Install

```shell
dotnet add package Athenex.Whimclean.Mediator
dotnet add package Mediator.SourceGenerator
```

`Mediator.SourceGenerator` must be referenced by the application project, or by the project whose compilation contains the handlers. The generator emits `AddMediator` and the dispatch code there.

## Register

```csharp
using Athenex.Whimclean.Mediator;

builder.Services.AddMediator(options =>
{
    options.ServiceLifetime = ServiceLifetime.Scoped;
});

builder.Services
    .AddMediatorDomainEventDispatcher() // before any default-dispatcher registration
    .AddUnitOfWorkBehavior();

// e.g. AddPostgreSqlUnitOfWork<AppDbContext>(...) afterwards; its
// TryAdd of the default dispatcher then yields to the mediator one.
```

- `AddMediatorDomainEventDispatcher` registers `MediatorDomainEventDispatcher` as a scoped `IDomainEventDispatcher` with TryAdd semantics, so call it **before** whatever registers the default `ServiceProviderDomainEventDispatcher` (typically the unit-of-work registration).
- `AddUnitOfWorkBehavior` adds the open generic `UnitOfWorkBehavior<,>` as a scoped `IPipelineBehavior<,>` with TryAddEnumerable, so calling it twice registers the behavior once.

## Commands commit the unit of work

`UnitOfWorkBehavior<TMessage, TResponse>` binds to every message implementing `ICommand<TResponse>`. Queries and notifications are untouched.

The handler mutates aggregates and returns. The behavior calls `IUnitOfWork.CommitAsync` afterwards, so one command spans exactly one commit and handlers never save:

```csharp
using Athenex.Whimclean.Domain.Results;
using Mediator;

public sealed record PlaceOrder(Guid CustomerId) : ICommand<Result<Guid>>;

public sealed class PlaceOrderHandler(AppDbContext context)
    : ICommandHandler<PlaceOrder, Result<Guid>>
{
    public async ValueTask<Result<Guid>> Handle(
        PlaceOrder command, CancellationToken cancellationToken)
    {
        var order = Order.Place(command.CustomerId);
        context.Orders.Add(order);
        return order.Id; // no SaveChanges/Commit here
    }
}
```

The commit is skipped when the handler returns a failed `Result` (or `Result<TValue>`) or throws. Pending changes are then left unpersisted.

## Domain events as notifications

Domain events cannot implement `INotification` themselves, because the domain layer takes no mediator dependency. `MediatorDomainEventDispatcher` therefore wraps each event in a `DomainEventNotification` and publishes it through `IPublisher`.

Handlers derive from `DomainEventHandler<TEvent>`, which receives every notification and forwards only events of its `TEvent` type:

```csharp
using Athenex.Whimclean.Application.Email;
using Athenex.Whimclean.Mediator;

public sealed class OrderPlacedHandler(IEmailSender emailSender)
    : DomainEventHandler<OrderPlaced>
{
    protected override async ValueTask HandleAsync(
        OrderPlaced domainEvent,
        CancellationToken cancellationToken)
    {
        await emailSender.SendAsync(
            new EmailMessage(
                "member@example.com",
                "Order confirmed",
                $"Order {domainEvent.OrderId} has been placed."),
            cancellationToken);
    }
}
```

### Dispatch behavior

- The source generator discovers `DomainEventHandler<TEvent>` subclasses like any other `INotificationHandler` and registers them.
- Events are dispatched after a successful commit, exactly like the built-in pipeline (see the [`Athenex.Whimclean.Infrastructure` README](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Infrastructure/README.md)).
- An event with no matching handler is a no-op: the dispatcher ignores the mediator's `MissingMessageHandlerException` for its own notification. The same exception raised inside a handler, for example when the handler sends a message nobody handles, propagates.
- Handler ordering and error aggregation follow the mediator's configured notification publisher. With the default publisher, handlers run sequentially and the first failure propagates.

### Why the notification is not generic

The Mediator source generator does not support generic messages, and it scans every referenced assembly.

Versions before 1.2.0 shipped `DomainEventNotification<TEvent>`. That made the generated `Mediator.g.cs` fail to compile (`CS0246: The type or namespace name 'TEvent' could not be found`) in every project that referenced this package and ran the generator.

The non-generic notification plus the filtering `DomainEventHandler<TEvent>` base keeps handlers typed without exposing an open generic message. Each handler is invoked once per dispatched event and returns synchronously when the type does not match. The cost is a type check.

### Migrating from 1.1.0

- Replace `INotificationHandler<DomainEventNotification<TEvent>>` with `DomainEventHandler<TEvent>`.
- Rename `Handle` to `HandleAsync`.
- Make it `protected override`.
- Take `TEvent` directly instead of `notification.DomainEvent`.

Repository and full architecture guide: https://github.com/athene-x/Whimclean
