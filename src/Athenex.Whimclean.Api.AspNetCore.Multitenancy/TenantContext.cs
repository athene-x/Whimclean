using Athenex.Whimclean.Multitenancy;

namespace Athenex.Whimclean.Api.AspNetCore.Multitenancy;

/// <summary>
/// Per-request scoped holder for the two distinct tenant notions of a
/// request: the requested tenant — an unverified claim taken from the
/// transport — and the current tenant, which exists only after tenant
/// access has been validated. Keeping the two behind separate interfaces
/// (<see cref="IRequestedTenant{TTenantId}"/> versus
/// <see cref="ICurrentTenant{TTenantId}"/>) is the security boundary:
/// consumers of the current tenant never see an unvalidated value.
/// </summary>
/// <typeparam name="TTenantId">Type of the tenant identifier.</typeparam>
public sealed class TenantContext<TTenantId> :
    IRequestedTenant<TTenantId>,
    ICurrentTenant<TTenantId>
    where TTenantId : notnull
{
    private static readonly AmbientCurrentTenant<TTenantId> Ambient = new();

    private TTenantId? requestedTenantId;
    private TTenantId? currentTenantId;

    private bool HasRequestedTenant { get; set; }
    private bool HasCurrentTenant { get; set; }

    /// <summary>
    /// Gets the tenant the request claims to target, as recorded by
    /// <see cref="TenantResolutionMiddleware{TTenantId}"/>. This value is
    /// unverified — it says nothing about whether the caller may access
    /// that tenant.
    /// </summary>
    /// <param name="tenantId">
    /// The requested tenant identifier when one was recorded; otherwise
    /// undefined.
    /// </param>
    /// <returns>
    /// <see langword="true"/> if a requested tenant was recorded for this
    /// request; otherwise <see langword="false"/>.
    /// </returns>
    public bool TryGetRequestedTenantId(out TTenantId tenantId)
    {
        tenantId = requestedTenantId!;
        return HasRequestedTenant;
    }

    bool IRequestedTenant<TTenantId>.TryGetTenantId(
        out TTenantId tenantId) =>
        TryGetRequestedTenantId(out tenantId);

    /// <summary>
    /// Gets the established current tenant. A request's tenant is only
    /// available after the caller's access to the requested tenant has
    /// been validated (see
    /// <see cref="TenantMemberAuthorizationHandler{TUserId, TTenantId}"/>),
    /// so it is always safe to act on. Without one, the tenant of an
    /// enclosing <see cref="AmbientCurrentTenant{TTenantId}.Begin"/> scope
    /// applies, so a background service in the API host can scope its
    /// work to a tenant; code opening that scope vouches for the tenant.
    /// A request's tenant takes precedence over an ambient scope. The
    /// requested tenant never falls back.
    /// </summary>
    /// <param name="tenantId">
    /// The current tenant identifier when one has been established or an
    /// ambient scope is active; otherwise undefined.
    /// </param>
    /// <returns>
    /// <see langword="true"/> if a current tenant has been established for
    /// this request or an ambient tenant scope is active; otherwise
    /// <see langword="false"/>.
    /// </returns>
    public bool TryGetTenantId(out TTenantId tenantId)
    {
        if (HasCurrentTenant)
        {
            tenantId = currentTenantId!;
            return true;
        }

        if (Ambient.TryGetTenantId(out var ambientTenantId))
        {
            tenantId = ambientTenantId;
            return true;
        }

        tenantId = default!;
        return false;
    }

    internal void SetRequestedTenant(TTenantId tenantId)
    {
        ThrowIfDefault(tenantId);
        requestedTenantId = tenantId;
        HasRequestedTenant = true;
    }

    internal void EstablishCurrentTenant(TTenantId tenantId)
    {
        ThrowIfDefault(tenantId);
        currentTenantId = tenantId;
        HasCurrentTenant = true;
    }

    // The callers skip a default identifier; reaching here with one is a
    // bug that would otherwise scope the request to no tenant.
    private static void ThrowIfDefault(TTenantId tenantId)
    {
        if (EqualityComparer<TTenantId>.Default.Equals(tenantId, default!))
        {
            throw new ArgumentException(
                "The tenant ID cannot be the default value.",
                nameof(tenantId));
        }
    }
}
