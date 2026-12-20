namespace Athenex.Whimclean.Domain.Events;

/// <summary>
/// The infrastructure-facing surface for collecting domain events. The
/// unit of work takes the events in <see cref="DomainEvents" /> before it
/// saves, calls <see cref="ClearDomainEvents" /> once the save succeeds,
/// and then dispatches the events it took. Events that handlers raise
/// during dispatch therefore stay queued for the next commit. Domain code
/// only raises events; it never clears them.
/// </summary>
public interface IHasDomainEvents
{
    /// <summary>
    /// The events raised on this instance and not yet cleared, in the
    /// order they were raised.
    /// </summary>
    IReadOnlyCollection<IDomainEvent> DomainEvents { get; }

    /// <summary>
    /// Empties <see cref="DomainEvents" /> once the unit of work has saved
    /// and taken the pending events for dispatch. Intended for the
    /// infrastructure only; calling it at any other time discards events
    /// that were never dispatched.
    /// </summary>
    void ClearDomainEvents();
}
