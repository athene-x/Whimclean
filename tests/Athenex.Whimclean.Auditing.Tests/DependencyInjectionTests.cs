using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Domain.Results;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Athenex.Whimclean.Auditing.Tests;

public sealed class DependencyInjectionTests
{
    [Fact]
    public void AddAuditing_RegistersTheBehaviorRecorderCollectorAndNullContext()
    {
        var services = new ServiceCollection();

        services.AddAuditing<Guid, Guid>();
        services.AddAuditing<Guid, Guid>();

        Assert.Single(services, descriptor =>
            descriptor.ServiceType == typeof(IPipelineBehavior<,>) &&
            descriptor.ImplementationType == typeof(AuditCommandBehavior<,>));
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IAuditLogRecorder) &&
            descriptor.ImplementationType == typeof(AuditLogRecorder<Guid, Guid>));
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IAuditChangeCollector) &&
            descriptor.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(IAuditRequestContext) &&
            descriptor.ImplementationType == typeof(NullAuditRequestContext));
    }

    [Fact]
    public void AddAuditing_KeepsARegisteredRequestContext()
    {
        var services = new ServiceCollection();
        services.AddScoped<IAuditRequestContext>(_ => new FixedRequestContext("x"));

        services.AddAuditing<Guid, Guid>();

        Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IAuditRequestContext));
    }

    [Fact]
    public async Task AddAuditing_ResolvesABehaviorThatKeepsCommandsApart()
    {
        var services = new ServiceCollection();
        var writer = new RecordingWriter();
        services.AddSingleton<ICurrentUser<Guid>>(new FixedCurrentUser(null));
        services.AddSingleton<IAuditLogWriter<Guid, Guid>>(writer);
        services.AddAuditing<Guid, Guid>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var behavior = Assert.Single(scope.ServiceProvider
            .GetServices<IPipelineBehavior<RenameThingCommand, Result>>());
        var collector = scope.ServiceProvider.GetRequiredService<IAuditChangeCollector>();

        foreach (var field in new[] { "a", "b" })
        {
            await behavior.Handle(new RenameThingCommand(Guid.NewGuid()), (_, _) =>
            {
                collector.Add(field, 1, 2);
                return ValueTask.FromResult(Result.Success());
            }, CancellationToken.None);
        }

        Assert.Collection(
            writer.Entries,
            entry => Assert.Equal("""[{"field":"a","oldValue":1,"newValue":2}]""", entry.Changes),
            entry => Assert.Equal("""[{"field":"b","oldValue":1,"newValue":2}]""", entry.Changes));
    }
}
