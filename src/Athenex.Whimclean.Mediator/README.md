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
    .AddMediatorDomainEventDispatcher()
    .AddUnitOfWorkBehavior();
```

- `AddMediatorDomainEventDispatcher` registers `MediatorDomainEventDispatcher` as the scoped `IDomainEventDispatcher`. It replaces a registration of the default `ServiceProviderDomainEventDispatcher`, and a later `AddDomainEventDispatcher` call leaves it in place, so the order of the two calls does not matter. A dispatcher of your own that is already registered is kept.
- `ServiceLifetime.Scoped` is required. Mediator's default lifetime is `Singleton`, which resolves the behavior and the handlers from the root provider. The scoped `IUnitOfWork` (the DbContext) then fails scope validation in development, or is shared across requests in production.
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
    public ValueTask<Result<Guid>> Handle(
        PlaceOrder command, CancellationToken cancellationToken)
    {
        var order = Order.Place(command.CustomerId);
        context.Orders.Add(order);
        return ValueTask.FromResult<Result<Guid>>(order.Id); // no SaveChanges/Commit here
    }
}
```

The commit is skipped when the handler returns a failed `Result` (or `Result<TValue>`) or throws. Pending changes are then left unpersisted.

### Do not send a command from a command handler

A command sent from inside another command handler runs its own `UnitOfWorkBehavior` and commits first. Both handlers share the scoped DbContext, so that inner commit also saves the outer handler's pending changes. If the outer handler then returns a failed `Result`, its skipped commit no longer undoes anything.

Share the logic through a domain method or an application service that both handlers call, and keep one command per request.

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
- Handler ordering and error handling follow the mediator's configured notification publisher. The default `ForeachAwaitPublisher` runs handlers one at a time and keeps going when an asynchronous handler fails: once all have run, the failures surface together as an `AggregateException`. Only a handler that throws before returning its task stops the loop at once.
- The EF Core unit of work wraps that failure in `DomainEventDispatchException`, with the event first on `UndeliveredEvents`. The other handlers of that event may all have run, so replaying it runs them again: make handlers idempotent.
- Every `DomainEventHandler<TEvent>` in the compilation is constructed for every dispatched event, with its dependencies, before the type check skips it. Keep handler constructors cheap and resolve expensive services inside `HandleAsync` only when they are needed.

### Handlers that change data

Events are dispatched after the commit, so changes a handler makes directly to the DbContext wait for the next commit, which a request usually never makes. Send a command from the handler instead: its `UnitOfWorkBehavior` commits the change. Events raised during that commit are dispatched in turn.

### Why the notification is not generic

The Mediator source generator does not support generic messages, and it scans every referenced assembly. A generic notification in this package would break the generated code of every application that uses it.

The non-generic notification plus the filtering `DomainEventHandler<TEvent>` base keeps handlers typed without exposing an open generic message. Each handler is invoked once per dispatched event and returns synchronously when the type does not match. The cost is constructing every handler for every event, as described above.

Repository and full architecture guide: https://github.com/athene-x/Whimclean
