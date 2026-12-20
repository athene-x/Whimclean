namespace Athenex.Whimclean.Auditing;

/// <summary>
/// Registered per scope. Domain event handlers add the field changes, the
/// entity reference and the tenant they know about; the audit behavior
/// reads them after the command commits. The default
/// <see cref="AuditChangeCollector" /> keeps what each audited command
/// reports apart from other commands in the same scope; a custom
/// implementation is responsible for that itself.
/// </summary>
public interface IAuditChangeCollector
{
    /// <summary>Changes added so far, in order.</summary>
    IReadOnlyList<AuditChange> Changes { get; }

    /// <summary>Entity reference set by a handler, if any.</summary>
    string? EntityReference { get; }

    /// <summary>
    /// Tenant set by a handler, if any; of the registered tenant
    /// identifier type.
    /// </summary>
    object? TenantId { get; }

    /// <summary>Records that <paramref name="field" /> changed.</summary>
    /// <remarks>
    /// Pass scalar values such as strings, numbers, dates and identifiers,
    /// never secrets. The values are serialized as JSON by their runtime
    /// type after the command commits; an entity with navigation
    /// properties can fail the serialization or store more than intended.
    /// </remarks>
    void Add(string field, object? oldValue, object? newValue);

    /// <summary>Sets the entity reference for the entry.</summary>
    void SetEntityReference(string reference);

    /// <summary>Sets the tenant for the entry.</summary>
    void SetTenantId(object tenantId);
}
