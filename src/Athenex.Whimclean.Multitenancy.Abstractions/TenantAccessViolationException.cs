namespace Athenex.Whimclean.Multitenancy;

/// <summary>
/// Thrown by the EF infrastructure when a save would cross the tenant
/// boundary: adding, modifying or deleting an
/// <see cref="IMultiTenant{TTenantId}" /> record whose <c>TenantId</c>
/// differs from the established current tenant, or changing the
/// <c>TenantId</c> of an existing record (even to the current tenant).
/// The whole save is rejected.
/// </summary>
public sealed class TenantAccessViolationException()
    : Exception("A tenant-owned record cannot be changed by another tenant.");
