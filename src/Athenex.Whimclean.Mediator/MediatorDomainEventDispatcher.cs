using Athenex.Whimclean.Domain.Events;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Mediator;

namespace Athenex.Whimclean.Mediator;

/// <summary>
/// Dispatches a domain event by wrapping it in a
/// <see cref="DomainEventNotification" /> and publishing it through
/// <see cref="IPublisher" />. Handler execution order and error behavior
/// follow the mediator's configured notification publisher.
/// </summary>
public sealed class MediatorDomainEventDispatcher(
    IPublisher publisher) : IDomainEventDispatcher
{
    /// <summary>
    /// Publishes the event as a <see cref="DomainEventNotification" />;
    /// a no-op when the mediator knows no handler for it.
    /// </summary>
    /// <remarks>
    /// Only a <see cref="MissingMessageHandlerException" /> raised for this
    /// notification is ignored. One raised by a handler, for example when
    /// it sends a message that has no handler, propagates like any other
    /// handler failure.
    /// </remarks>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="domainEvent" /> is <see langword="null" />.
    /// </exception>
    public async Task DispatchAsync(
        IDomainEvent domainEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);

        var notification = new DomainEventNotification(domainEvent);

        try
        {
            await publisher.Publish(notification, cancellationToken);
        }
        catch (MissingMessageHandlerException exception)
            when (ReferenceEquals(exception.MediatorMessage, notification))
        {
            // The dispatcher contract requires a no-op for events without
            // handlers; the source-generated mediator instead throws when
            // no DomainEventHandler<TEvent> exists in its compilation.
        }
    }
}
