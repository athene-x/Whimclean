using System.Diagnostics.CodeAnalysis;
using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Application.Persistence;
using Athenex.Whimclean.Domain.Events;
using Athenex.Whimclean.Domain.Results;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Athenex.Whimclean.Mediator;
using Mediator;
using Microsoft.Extensions.Logging;

namespace Athenex.Whimclean.Auditing.Generator.Tests;

public sealed record RenameWidget(string Name, bool FailCommit = false)
    : ICommand<Result>, IAuditedCommand
{
    public AuditDescriptor Describe() => new("Widget.Rename", "Widget");
}

public sealed class RenameWidgetHandler(FakeUnitOfWork unitOfWork)
    : ICommandHandler<RenameWidget, Result>
{
    public ValueTask<Result> Handle(RenameWidget command, CancellationToken cancellationToken)
    {
        unitOfWork.Raise(new WidgetRenamed(command.Name));
        unitOfWork.FailNextCommit = command.FailCommit;
        return ValueTask.FromResult(Result.Success());
    }
}

public sealed record TagWidget(string Tag) : ICommand<Result>, IAuditedCommand
{
    public AuditDescriptor Describe() => new("Widget.Tag", "Widget");
}

public sealed class TagWidgetHandler(FakeUnitOfWork unitOfWork)
    : ICommandHandler<TagWidget, Result>
{
    public ValueTask<Result> Handle(TagWidget command, CancellationToken cancellationToken)
    {
        unitOfWork.Raise(new WidgetTagged(command.Tag));
        return ValueTask.FromResult(Result.Success());
    }
}

public sealed record WidgetRenamed(string Name) : DomainEvent;

public sealed record WidgetTagged(string Tag) : DomainEvent;

public sealed class WidgetRenamedHandler(IAuditChangeCollector collector, ISender sender)
    : DomainEventHandler<WidgetRenamed>
{
    public const string TagOnRename = "tag-me";

    public const string FailOnRename = "fail-me";

    protected override async ValueTask HandleAsync(WidgetRenamed domainEvent, CancellationToken cancellationToken)
    {
        collector.Add("name", null, domainEvent.Name);

        if (domainEvent.Name == FailOnRename)
        {
            throw new InvalidOperationException("The handler failed.");
        }

        if (domainEvent.Name == TagOnRename)
        {
            await sender.Send(new TagWidget("tagged"), cancellationToken);
        }
    }
}

public sealed class WidgetTaggedHandler(IAuditChangeCollector collector)
    : DomainEventHandler<WidgetTagged>
{
    protected override ValueTask HandleAsync(WidgetTagged domainEvent, CancellationToken cancellationToken)
    {
        collector.Add("tag", null, domainEvent.Tag);
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Commits by dispatching the events raised since the last commit, the
/// way the EF Core unit of work does after its save.
/// </summary>
public sealed class FakeUnitOfWork(IDomainEventDispatcher dispatcher) : IUnitOfWork
{
    private readonly List<IDomainEvent> _pending = [];

    public bool FailNextCommit { get; set; }

    public void Raise(IDomainEvent domainEvent) => _pending.Add(domainEvent);

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        if (FailNextCommit)
        {
            FailNextCommit = false;
            _pending.Clear();
            throw new InvalidOperationException("The commit failed.");
        }

        var events = _pending.ToArray();
        _pending.Clear();

        for (var index = 0; index < events.Length; index++)
        {
            try
            {
                await dispatcher.DispatchAsync(events[index], CancellationToken.None);
            }
            catch (Exception exception)
            {
                throw new DomainEventDispatchException(events[index..], exception);
            }
        }
    }
}

public sealed class AnonymousUser : ICurrentUser<Guid>
{
    public bool TryGetUserId([MaybeNullWhen(false)] out Guid id)
    {
        id = default;
        return false;
    }
}

public sealed class RecordingWriter : IAuditLogWriter<Guid, Guid>
{
    public List<AuditLog<Guid, Guid>> Entries { get; } = [];

    public ValueTask WriteAsync(AuditLog<Guid, Guid> entry, CancellationToken cancellationToken = default)
    {
        Entries.Add(entry);
        return ValueTask.CompletedTask;
    }
}

public sealed class ThrowingWriter : IAuditLogWriter<Guid, Guid>
{
    public ValueTask WriteAsync(AuditLog<Guid, Guid> entry, CancellationToken cancellationToken = default) =>
        throw new TimeoutException("The audit store is down.");
}

public sealed class LogSink
{
    public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];
}

public sealed class SinkLogger<T>(LogSink sink) : ILogger<T>
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        sink.Entries.Add((logLevel, exception));
}
