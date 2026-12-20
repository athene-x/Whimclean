using System.Diagnostics.CodeAnalysis;

namespace Athenex.Whimclean.Multitenancy;

/// <summary>
/// An <see cref="ICurrentTenant{TTenantId}" /> backed by an ambient
/// async-local scope. Register it in hosts that have no HTTP tenant
/// resolution — background workers, queue consumers, seeders — and wrap
/// tenant-scoped work in <see cref="Begin" />:
/// <code>
/// using (AmbientCurrentTenant&lt;Guid&gt;.Begin(tenantId))
/// {
///     // writes here are attributed and filtered to tenantId
/// }
/// </code>
/// Scopes nest; disposing restores the previous tenant.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Begin" /> only has an effect where this class is the
/// registered <see cref="ICurrentTenant{TTenantId}" />. A background
/// service that runs inside a host whose
/// <see cref="ICurrentTenant{TTenantId}" /> comes from HTTP tenant
/// resolution does not see the scope: its reads return no tenant-owned
/// rows and its tenant-owned writes are rejected.
/// </para>
/// <para>
/// The scope follows the async flow, like any
/// <see cref="AsyncLocal{T}" />. Begin and dispose it in the same method:
/// a scope opened inside an async method that returns the token does not
/// reach the caller. Dispose nested scopes in reverse order.
/// </para>
/// </remarks>
public sealed class AmbientCurrentTenant<TTenantId> : ICurrentTenant<TTenantId>
    where TTenantId : notnull
{
    private static readonly AsyncLocal<TenantHolder?> Current = new();

    /// <summary>
    /// Retrieves the tenant of the innermost <see cref="Begin" /> scope
    /// enclosing the current async flow. Returns
    /// <see langword="false" /> — leaving <paramref name="tenantId" />
    /// default — when no scope is active.
    /// </summary>
    /// <param name="tenantId">
    /// The scoped tenant id; meaningful only when the method returns
    /// <see langword="true" />.
    /// </param>
    public bool TryGetTenantId([MaybeNullWhen(false)] out TTenantId tenantId)
    {
        var holder = Current.Value;

        if (holder is null)
        {
            tenantId = default;
            return false;
        }

        tenantId = holder.TenantId;
        return true;
    }

    /// <summary>
    /// Opens an ambient tenant scope: until the returned token is
    /// disposed, <see cref="TryGetTenantId" /> yields
    /// <paramref name="tenantId" /> within the current async flow.
    /// Scopes nest; disposing restores whatever tenant (or none) was in
    /// effect before. The caller vouches for the tenant — no access
    /// validation happens here. Disposing the token more than once has no
    /// further effect.
    /// </summary>
    /// <param name="tenantId">
    /// The tenant to establish; must not be null or the default value of
    /// <typeparamref name="TTenantId" /> (for example
    /// <see cref="Guid.Empty" />), which names no tenant.
    /// </param>
    /// <returns>A token that ends the scope when disposed.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="tenantId" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="tenantId" /> is the default value of
    /// <typeparamref name="TTenantId" />.
    /// </exception>
    public static IDisposable Begin(TTenantId tenantId)
    {
        ArgumentNullException.ThrowIfNull(tenantId);

        if (EqualityComparer<TTenantId>.Default.Equals(tenantId, default!))
        {
            throw new ArgumentException(
                "The tenant ID cannot be the default value.",
                nameof(tenantId));
        }

        var previous = Current.Value;
        Current.Value = new TenantHolder(tenantId);

        return new TenantScope(previous);
    }

    private sealed record TenantHolder(TTenantId TenantId);

    private sealed class TenantScope(TenantHolder? previous) : IDisposable
    {
        private bool disposed;

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            Current.Value = previous;
        }
    }
}
