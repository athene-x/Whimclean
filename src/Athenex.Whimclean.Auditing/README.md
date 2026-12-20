# Athenex.Whimclean.Auditing

[ภาษาไทย](https://github.com/athene-x/Whimclean/blob/main/src/Athenex.Whimclean.Auditing/README-TH.md)

An audit log for applications built on Mediator. Every command marked as audited is recorded with its actor, target, outcome and the field changes its domain events reported. It is recorded whether it succeeded, failed or threw.

Entries are written outside the command's unit of work, so a failed attempt still leaves a trace while its own changes roll back.

## Install

```shell
dotnet add package Athenex.Whimclean.Auditing
dotnet add package Athenex.Whimclean.Auditing.AspNetCore            # in the API host
dotnet add package Athenex.Whimclean.Auditing.EntityFrameworkCore   # EF Core storage
```

The package depends on `Athenex.Whimclean.Application`, `Athenex.Whimclean.Domain`, `Athenex.Whimclean.Infrastructure`, `Mediator.Abstractions` and `Microsoft.Extensions.Logging.Abstractions`. The application supplies the Mediator source generator, as it does for `Athenex.Whimclean.Mediator`.

## Register

```csharp
using Athenex.Whimclean.Auditing;
using Athenex.Whimclean.Auditing.AspNetCore;
using Athenex.Whimclean.Auditing.EntityFrameworkCore;
using Athenex.Whimclean.Mediator;
using Microsoft.EntityFrameworkCore;

services
    .AddAuditing<Guid, Guid>()
    .AddMediatorDomainEventDispatcher()
    .AddUnitOfWorkBehavior();
services.AddEntityFrameworkCoreAuditLog<Guid, Guid>(   // Athenex.Whimclean.Auditing.EntityFrameworkCore
    options => options.UseNpgsql(connectionString));
services.AddHttpAuditRequestContext();                 // Athenex.Whimclean.Auditing.AspNetCore
```

- Mediator runs behaviors in registration order, the first one outermost. The audit behavior has to wrap the unit of work to see the committed outcome, so `AddAuditing` places it ahead of every pipeline behavior already registered, whichever is called first.
- Other behaviors, such as validation, therefore run inside the audit behavior too. A command rejected by one of them is recorded as `Failed`.
- A behavior registered after `AddAuditing` also runs inside it. Only a behavior inserted at the front of the collection by hand ends up outside it.
- The `IAuditLogWriter<TUserId, TTenantId>` is registered separately, by `AddEntityFrameworkCoreAuditLog` or by the application. The example uses the EF Core package. A hand-written writer, as in "Implement the writer" below, is registered with `services.AddScoped<IAuditLogWriter<Guid, Guid>, AuditLogWriter>()` instead.

`AddAuditing<TUserId, TTenantId>` takes two type arguments: the local user id and the tenant id. Both are value types. It registers each of these unless one is already registered:

- the scoped `AuditCommandBehavior<,>`, `AuditChangeCollector` and `AuditLogRecorder<TUserId, TTenantId>`;
- `TimeProvider.System` and a `NullAuditRequestContext`.

## Mark commands as audited

```csharp
using Athenex.Whimclean.Auditing;
using Mediator;

public sealed record SuspendTenantCommand(Guid TenantId, string Reason)
    : ICommand<Result>, IAuditedCommand
{
    public AuditDescriptor Describe() => new(
        Action: "Tenant.Suspend",
        EntityType: "Tenant",
        EntityId: TenantId.ToString(),
        TenantId: TenantId,
        Reason: Reason);
}
```

`AuditDescriptor` takes these values:

| Value | Required | Meaning |
| --- | --- | --- |
| `Action` | required | The command, such as `Tenant.Suspend`. |
| `EntityType` | required | Kind of entity acted on. |
| `EntityId` | optional | Identifier of the entity acted on, as text. |
| `EntityReference` | optional | Human-readable handle of the entity. |
| `TenantId` | optional | The tenant the action concerns. |
| `Reason` | optional | Reason the caller gave. |
| `Metadata` | optional | A dictionary serialized as a JSON object. |

- A command that creates an entity leaves `EntityId` null. The behavior fills it from a successful `Result<TValue>` whose value is a `Guid`, a string or a primitive such as a number. Numbers are formatted with the invariant culture, so `1.5` never becomes `1,5`.
- `TenantId` must be of the tenant id type registered with `AddAuditing`. A value of another type is ignored.

## Report changes from domain events

Handlers derived from `DomainEventHandler<TEvent>` (package `Athenex.Whimclean.Mediator`) add what they know to the scoped collector. The entry picks it up after the command commits:

```csharp
using Athenex.Whimclean.Auditing;
using Athenex.Whimclean.Mediator;

public sealed class TenantRenamedAuditHandler(IAuditChangeCollector collector)
    : DomainEventHandler<TenantRenamed>
{
    protected override ValueTask HandleAsync(TenantRenamed domainEvent, CancellationToken cancellationToken)
    {
        collector.Add("name", domainEvent.OldName, domainEvent.NewName);
        collector.SetEntityReference(domainEvent.Slug);
        return ValueTask.CompletedTask;
    }
}
```

`IAuditChangeCollector` offers:

| Member | What it does |
| --- | --- |
| `Add(field, oldValue, newValue)` | Records that `field` changed. |
| `SetEntityReference(reference)` | Sets the entity reference for the entry. |
| `SetTenantId(tenantId)` | Sets the tenant for the entry. |

Values the descriptor already names win over the collector's.

Pass scalar values to `Add`: strings, numbers, dates and identifiers. The values are serialized as JSON by their runtime type after the command commits. An entity with navigation properties can fail that serialization, which then fails the request, or store far more than intended. Never pass secrets such as passwords, tokens or keys; record that they changed, with masked values.

Each audited command collects into a frame of its own in the default `AuditChangeCollector`. An entry holds only what was reported while its command ran:

- Several audited commands sent in one scope, such as a worker that processes a batch, each get their own changes.
- An audited command sent from a domain event handler is recorded with its own changes, and the command that raised the event keeps the rest.
- A value set before the command was sent, outside any audited command, is not picked up.

A custom `IAuditChangeCollector` has to keep commands apart itself.

## Implement the writer

With EF Core, `Athenex.Whimclean.Auditing.EntityFrameworkCore` supplies the writer and the table mapping. Call `AddEntityFrameworkCoreAuditLog<Guid, Guid>(options => ...)` and skip this section.

Write one for any other store. The entry must commit on its own connection. A `DbContext` factory does that, and the application's main context maps and migrates the table:

```csharp
using Athenex.Whimclean.Auditing;
using Microsoft.EntityFrameworkCore;

public sealed class AuditLogWriter(IDbContextFactory<AuditLogDbContext> factory)
    : IAuditLogWriter<Guid, Guid>
{
    public async ValueTask WriteAsync(AuditLog<Guid, Guid> entry, CancellationToken cancellationToken = default)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        context.Add(entry);
        await context.SaveChangesAsync(cancellationToken);
    }
}
```

Map `Changes` and `Metadata` to a JSON column. `AuditJson` produces the JSON documents with web defaults (camelCase) and keeps nulls, so a change to `null` stays visible.

Give the text columns the `AuditLog<,>.Maximum…Length` sizes. The entity trims and truncates to those, so writes never fail on length. It never cuts between the two halves of a surrogate pair, such as an emoji, so a truncated value can be one char shorter than the limit:

| Constant | Length |
| --- | --- |
| `MaximumActorNameLength` | 200 |
| `MaximumActionLength` | 100 |
| `MaximumEntityTypeLength` | 100 |
| `MaximumEntityIdLength` | 100 |
| `MaximumEntityReferenceLength` | 300 |
| `MaximumReasonLength` | 1000 |
| `MaximumErrorCodeLength` | 200 |
| `MaximumCorrelationIdLength` | 100 |
| `MaximumIpAddressLength` | 45 |
| `MaximumUserAgentLength` | 500 |

## What an entry holds

| Field | Source |
| --- | --- |
| `Id`, `OccurredAt` | A version 7 `Guid` and the `TimeProvider` clock, normalized to UTC. |
| `ActorId`, `ActorName`, `ActorType` | `ICurrentUser<TUserId>` and the request context's actor name, falling back to the user id as text. `system` when neither knows the caller. |
| `Action`, `EntityType`, `EntityId`, `EntityReference`, `TenantId`, `Reason`, `Metadata` | The descriptor, completed by the collector. |
| `Result`, `ErrorCode` | `AuditResult.Success`, or `AuditResult.Failed` with the failed `Result`'s error code or the exception type name. A success with `DomainEventDispatchException` as its error code was committed, but its domain events were not all delivered. |
| `Changes` | The collector's changes as a JSON array, on success only. |
| `CorrelationId`, `IpAddress`, `UserAgent` | The request context. |

## Behavior

- The audit write itself is not cancellable. An outcome that happened is always recorded.
- An exception from the handler is recorded and then rethrown.
- A `DomainEventDispatchException` means the save committed and only an event handler failed afterwards. It is recorded as `Success` with the collected changes and `DomainEventDispatchException` as the error code, then rethrown. The response is lost, so a creating command's `EntityId` stays empty unless the descriptor names it.
- That classification relies on the save being the commit. If the application wraps the save in a database transaction of its own and rolls it back after the exception, the entry still says `Success`.
- If the command throws and the audit write fails too, the command's own exception is rethrown, so the caller still maps it to the right response. The write failure is logged as an error through `ILogger<AuditCommandBehavior<TMessage, TResponse>>`. Without logging registered it is dropped.
- If the command succeeds and the audit write fails, the write failure is thrown and the request fails, although the data is already committed. The audit log is treated as required: a change must not go unrecorded without the caller knowing. Catch it at the endpoint if a missing entry is acceptable.
- Outside an HTTP request the `NullAuditRequestContext` stays in place. An entry whose caller is unknown is attributed to `system`.

Repository and full architecture guide: https://github.com/athene-x/Whimclean
