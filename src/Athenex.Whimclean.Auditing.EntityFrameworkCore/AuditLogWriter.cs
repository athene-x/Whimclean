using System.Transactions;
using Microsoft.EntityFrameworkCore;

namespace Athenex.Whimclean.Auditing.EntityFrameworkCore;

/// <summary>
/// Writes each entry through a new context, so the entry commits on its
/// own connection and a failed write leaves nothing behind for the next.
/// </summary>
internal sealed class AuditLogWriter<TUserId, TTenantId, TConfiguration>(
    AuditLogDbContextFactory<TUserId, TTenantId, TConfiguration> contextFactory)
    : IAuditLogWriter<TUserId, TTenantId>
    where TUserId : struct
    where TTenantId : struct
    where TConfiguration : IEntityTypeConfiguration<AuditLog<TUserId, TTenantId>>, new()
{
    public async ValueTask WriteAsync(
        AuditLog<TUserId, TTenantId> entry,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        // Suppresses an ambient TransactionScope around the command, which
        // the writer's connection would otherwise enlist in when it opens:
        // the entry must survive the command's rollback.
        using var suppress = new TransactionScope(
            TransactionScopeOption.Suppress,
            TransactionScopeAsyncFlowOption.Enabled);
        await using var context = contextFactory.Create();

        context.Add(entry);
        await context.SaveChangesAsync(cancellationToken);
        suppress.Complete();
    }
}
