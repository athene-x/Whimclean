using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Athenex.Whimclean.Auditing;

/// <summary>
/// Service registrations for the audit log.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers the audit pipeline: the
    /// <see cref="AuditCommandBehavior{TMessage, TResponse}" /> as a scoped
    /// open-generic pipeline behavior, the scoped
    /// <see cref="AuditChangeCollector" /> and
    /// <see cref="AuditLogRecorder{TUserId, TTenantId}" />, a
    /// <see cref="NullAuditRequestContext" /> unless one is registered,
    /// and <see cref="TimeProvider.System" /> unless one is registered.
    /// The behavior is placed ahead of every pipeline behavior already
    /// registered, so it wraps the unit of work and the other behaviors
    /// whatever order the calls come in. Register an
    /// <see cref="IAuditLogWriter{TUserId, TTenantId}" /> separately.
    /// </summary>
    /// <remarks>
    /// Mediator runs behaviors in registration order, the first one
    /// outermost. A behavior registered after this call still runs inside
    /// the audit behavior; one inserted ahead of it by hand does not.
    /// </remarks>
    /// <typeparam name="TUserId">Type of the local user identifier.</typeparam>
    /// <typeparam name="TTenantId">Type of the tenant identifier.</typeparam>
    /// <returns>The same collection, for chaining.</returns>
    public static IServiceCollection AddAuditing<TUserId, TTenantId>(
        this IServiceCollection services)
        where TUserId : struct
        where TTenantId : struct
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<IAuditRequestContext, NullAuditRequestContext>();
        services.TryAddScoped<IAuditChangeCollector, AuditChangeCollector>();
        services.TryAddScoped<IAuditLogRecorder, AuditLogRecorder<TUserId, TTenantId>>();
        AddOutermostBehavior(services);

        return services;
    }

    private static void AddOutermostBehavior(IServiceCollection services)
    {
        var first = -1;

        for (var index = 0; index < services.Count; index++)
        {
            var descriptor = services[index];

            if (!IsPipelineBehavior(descriptor.ServiceType))
            {
                continue;
            }

            if (!descriptor.IsKeyedService &&
                descriptor.ImplementationType == typeof(AuditCommandBehavior<,>))
            {
                return;
            }

            if (first < 0)
            {
                first = index;
            }
        }

        var audit = ServiceDescriptor.Scoped(
            typeof(IPipelineBehavior<,>),
            typeof(AuditCommandBehavior<,>));

        if (first < 0)
        {
            services.Add(audit);
        }
        else
        {
            services.Insert(first, audit);
        }
    }

    private static bool IsPipelineBehavior(Type serviceType) =>
        serviceType == typeof(IPipelineBehavior<,>) ||
        (serviceType.IsGenericType &&
            serviceType.GetGenericTypeDefinition() == typeof(IPipelineBehavior<,>));
}
