using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Athenex.Whimclean.Auditing.EntityFrameworkCore;

/// <summary>
/// Table mapping of <see cref="AuditLog{TUserId, TTenantId}" />: the
/// <c>AuditLogs</c> table, text columns sized to the lengths the entity
/// truncates to, the actor type and result stored as their names, and
/// indexes for the usual lookups (by time, tenant, actor and entity).
/// Apply it in the context that owns the migration, and derive from it
/// to change the mapping, for example to store the JSON documents in a
/// provider-specific column type. Register the same configuration type
/// with <c>AddEntityFrameworkCoreAuditLog</c> so the writer maps the
/// table the same way.
/// </summary>
/// <typeparam name="TUserId">Type of the local user identifier.</typeparam>
/// <typeparam name="TTenantId">Type of the tenant identifier.</typeparam>
public class AuditLogConfiguration<TUserId, TTenantId>
    : IEntityTypeConfiguration<AuditLog<TUserId, TTenantId>>
    where TUserId : struct
    where TTenantId : struct
{
    /// <summary>
    /// Stored length of the <see cref="AuditLog{TUserId, TTenantId}.ActorType" />
    /// and <see cref="AuditLog{TUserId, TTenantId}.Result" /> names.
    /// </summary>
    public const int EnumNameLength = 20;

    /// <summary>
    /// Applies the default mapping. Call the base implementation first
    /// when overriding, then change what differs.
    /// </summary>
    public virtual void Configure(EntityTypeBuilder<AuditLog<TUserId, TTenantId>> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("AuditLogs");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id)
            .ValueGeneratedNever();

        builder.Property(entry => entry.ActorName)
            .HasMaxLength(AuditLog<TUserId, TTenantId>.MaximumActorNameLength)
            .IsRequired();
        builder.Property(entry => entry.ActorType)
            .HasConversion<string>()
            .HasMaxLength(EnumNameLength)
            .IsRequired();
        builder.Property(entry => entry.Action)
            .HasMaxLength(AuditLog<TUserId, TTenantId>.MaximumActionLength)
            .IsRequired();
        builder.Property(entry => entry.EntityType)
            .HasMaxLength(AuditLog<TUserId, TTenantId>.MaximumEntityTypeLength)
            .IsRequired();
        builder.Property(entry => entry.EntityId)
            .HasMaxLength(AuditLog<TUserId, TTenantId>.MaximumEntityIdLength);
        builder.Property(entry => entry.EntityReference)
            .HasMaxLength(AuditLog<TUserId, TTenantId>.MaximumEntityReferenceLength);
        builder.Property(entry => entry.Reason)
            .HasMaxLength(AuditLog<TUserId, TTenantId>.MaximumReasonLength);
        builder.Property(entry => entry.Result)
            .HasConversion<string>()
            .HasMaxLength(EnumNameLength)
            .IsRequired();
        builder.Property(entry => entry.ErrorCode)
            .HasMaxLength(AuditLog<TUserId, TTenantId>.MaximumErrorCodeLength);
        builder.Property(entry => entry.CorrelationId)
            .HasMaxLength(AuditLog<TUserId, TTenantId>.MaximumCorrelationIdLength);
        builder.Property(entry => entry.IpAddress)
            .HasMaxLength(AuditLog<TUserId, TTenantId>.MaximumIpAddressLength);
        builder.Property(entry => entry.UserAgent)
            .HasMaxLength(AuditLog<TUserId, TTenantId>.MaximumUserAgentLength);

        builder.HasIndex(entry => entry.OccurredAt);
        builder.HasIndex(entry => entry.TenantId);
        builder.HasIndex(entry => entry.ActorId);
        builder.HasIndex(entry => new { entry.EntityType, entry.EntityId });
    }
}
