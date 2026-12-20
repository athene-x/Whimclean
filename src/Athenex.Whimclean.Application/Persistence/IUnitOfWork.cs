namespace Athenex.Whimclean.Application.Persistence;

/// <summary>
/// Commit boundary of a business operation: everything changed within the
/// current scope is persisted as one atomic unit.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Persists all pending changes atomically and then dispatches any
    /// domain events queued on the changed aggregates. A no-op when
    /// nothing changed.
    /// </summary>
    /// <remarks>
    /// When a domain event handler fails, the changes are already saved
    /// and the queued events already cleared, so the implementation
    /// reports the failure with its own exception (the EF Core
    /// implementation throws <c>DomainEventDispatchException</c>). Do not
    /// re-run the operation then: the changes would be applied a second
    /// time. The events that were not delivered are available only on
    /// that exception.
    /// </remarks>
    /// <exception cref="PersistenceConcurrencyException">
    /// A record changed after it was loaded; reload it, reapply the
    /// change, and retry.
    /// </exception>
    /// <exception cref="Context.CurrentUserRequiredException">
    /// There are changes to save but no current user to attribute them
    /// to.
    /// </exception>
    Task CommitAsync(
        CancellationToken cancellationToken = default);
}
