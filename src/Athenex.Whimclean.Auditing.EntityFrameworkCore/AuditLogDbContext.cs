using Microsoft.EntityFrameworkCore;

namespace Athenex.Whimclean.Auditing.EntityFrameworkCore;

/// <summary>
/// Context the writer adds entries through. It maps only the audit table,
/// with the configuration the application also applies in the context
/// that owns the migration.
/// </summary>
internal sealed class AuditLogDbContext<TUserId, TTenantId, TConfiguration>(
    DbContextOptions<AuditLogDbContext<TUserId, TTenantId, TConfiguration>> options)
    : DbContext(options)
    where TUserId : struct
    where TTenantId : struct
    where TConfiguration : IEntityTypeConfiguration<AuditLog<TUserId, TTenantId>>, new()
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfiguration(new TConfiguration());
}
