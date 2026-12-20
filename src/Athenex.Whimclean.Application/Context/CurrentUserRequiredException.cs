namespace Athenex.Whimclean.Application.Context;

/// <summary>
/// Thrown when an operation that must be attributed to a user runs with
/// no authenticated current user, for example a write through an
/// auditable context. Hosts without an authenticated principal (workers,
/// seeders, migrations) avoid this by registering
/// <see cref="StaticCurrentUser{TUserId}" /> with a designated system
/// account.
/// </summary>
public sealed class CurrentUserRequiredException()
    : Exception("A current user is required for this operation.");
