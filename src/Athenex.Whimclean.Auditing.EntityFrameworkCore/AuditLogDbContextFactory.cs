using Microsoft.EntityFrameworkCore;

namespace Athenex.Whimclean.Auditing.EntityFrameworkCore;

/// <summary>
/// Creates the writer's contexts. It holds the context options itself
/// instead of registering them as a service, so the EF Core tools, which
/// list every context whose options they find in the container, keep
/// seeing only the application's own contexts.
/// </summary>
internal sealed class AuditLogDbContextFactory<TUserId, TTenantId, TConfiguration>(
    DbContextOptions<AuditLogDbContext<TUserId, TTenantId, TConfiguration>> options)
    where TUserId : struct
    where TTenantId : struct
    where TConfiguration : IEntityTypeConfiguration<AuditLog<TUserId, TTenantId>>, new()
{
    public AuditLogDbContext<TUserId, TTenantId, TConfiguration> Create() => new(options);
}
