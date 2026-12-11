using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Athenex.Whimclean.Auditing.EntityFrameworkCore;

/// <summary>
/// Service registrations for storing the audit log with EF Core.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers the EF Core <see cref="IAuditLogWriter{TUserId, TTenantId}" />
    /// with the default <see cref="AuditLogConfiguration{TUserId, TTenantId}" />
    /// mapping; see
    /// <see cref="AddEntityFrameworkCoreAuditLog{TUserId, TTenantId, TConfiguration}" />.
    /// </summary>
    /// <typeparam name="TUserId">Type of the local user identifier.</typeparam>
    /// <typeparam name="TTenantId">Type of the tenant identifier.</typeparam>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddEntityFrameworkCoreAuditLog<TUserId, TTenantId>(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder> configureDbContext)
        where TUserId : struct
        where TTenantId : struct =>
        services.AddEntityFrameworkCoreAuditLog<
            TUserId,
            TTenantId,
            AuditLogConfiguration<TUserId, TTenantId>>(configureDbContext);

    /// <summary>
    /// Registers the EF Core <see cref="IAuditLogWriter{TUserId, TTenantId}" />.
    /// Each entry is added through a new context created from
    /// <paramref name="configureDbContext" />, so it commits on its own
    /// connection, outside the command's unit of work. The writer maps
    /// the table with <typeparamref name="TConfiguration" />; apply the
    /// same configuration in the context that owns the migration. The
    /// writer's context stays out of the container, so the EF Core tools
    /// do not list it. A writer registered earlier wins.
    /// </summary>
    /// <typeparam name="TUserId">Type of the local user identifier.</typeparam>
    /// <typeparam name="TTenantId">Type of the tenant identifier.</typeparam>
    /// <typeparam name="TConfiguration">
    /// The table mapping: <see cref="AuditLogConfiguration{TUserId, TTenantId}" />,
    /// a class derived from it, or the application's own configuration.
    /// </typeparam>
    /// <param name="services">The collection to add the writer to.</param>
    /// <param name="configureDbContext">
    /// Selects the database provider and connection, for example
    /// <c>options => options.UseNpgsql(connectionString)</c>.
    /// </param>
    /// <returns>The same collection, for chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="configureDbContext" /> is <see langword="null" />.
    /// </exception>
    public static IServiceCollection AddEntityFrameworkCoreAuditLog<TUserId, TTenantId, TConfiguration>(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder> configureDbContext)
        where TUserId : struct
        where TTenantId : struct
        where TConfiguration : IEntityTypeConfiguration<AuditLog<TUserId, TTenantId>>, new()
    {
        ArgumentNullException.ThrowIfNull(configureDbContext);

        services.TryAddSingleton(provider =>
        {
            var options = new DbContextOptionsBuilder<AuditLogDbContext<TUserId, TTenantId, TConfiguration>>();

            // Lets the context log through the application's logging.
            options.UseApplicationServiceProvider(provider);
            configureDbContext(options);

            return new AuditLogDbContextFactory<TUserId, TTenantId, TConfiguration>(options.Options);
        });
        services.TryAddScoped<
            IAuditLogWriter<TUserId, TTenantId>,
            AuditLogWriter<TUserId, TTenantId, TConfiguration>>();

        return services;
    }
}
