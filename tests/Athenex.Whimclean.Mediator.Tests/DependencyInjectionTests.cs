using Athenex.Whimclean.Application.Persistence;
using Athenex.Whimclean.Domain.Results;
using Athenex.Whimclean.Infrastructure;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Athenex.Whimclean.Mediator.Tests;

public sealed class DependencyInjectionTests
{
    [Fact]
    public void AddMediatorDomainEventDispatcher_RegistersDispatcher()
    {
        var services = new ServiceCollection();
        services.AddScoped<IPublisher, RecordingPublisher>();

        services.AddMediatorDomainEventDispatcher();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<MediatorDomainEventDispatcher>(
            scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>());
    }

    [Fact]
    public void AddMediatorDomainEventDispatcher_ReplacesTheDefaultDispatcher()
    {
        var services = new ServiceCollection();
        services.AddScoped<IPublisher, RecordingPublisher>();
        services.AddDomainEventDispatcher();

        services.AddMediatorDomainEventDispatcher();

        var descriptor = Assert.Single(
            services,
            service => service.ServiceType == typeof(IDomainEventDispatcher));
        Assert.Equal(typeof(MediatorDomainEventDispatcher), descriptor.ImplementationType);
    }

    [Fact]
    public void AddDomainEventDispatcher_AfterwardsKeepsTheMediatorDispatcher()
    {
        var services = new ServiceCollection();
        services.AddScoped<IPublisher, RecordingPublisher>();

        services.AddMediatorDomainEventDispatcher();
        services.AddDomainEventDispatcher();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<MediatorDomainEventDispatcher>(
            scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>());
    }

    [Fact]
    public void AddMediatorDomainEventDispatcher_LeavesACustomDispatcherInPlace()
    {
        var services = new ServiceCollection();
        services.AddScoped<IDomainEventDispatcher, CustomDispatcher>();

        services.AddMediatorDomainEventDispatcher();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<CustomDispatcher>(
            scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>());
    }

    [Fact]
    public void AddMediatorDomainEventDispatcher_IgnoresKeyedDispatchers()
    {
        var services = new ServiceCollection();
        services.AddScoped<IPublisher, RecordingPublisher>();
        services.AddKeyedScoped<IDomainEventDispatcher, ServiceProviderDomainEventDispatcher>("other");

        services.AddMediatorDomainEventDispatcher();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<MediatorDomainEventDispatcher>(
            scope.ServiceProvider.GetRequiredService<IDomainEventDispatcher>());
        Assert.IsType<ServiceProviderDomainEventDispatcher>(
            scope.ServiceProvider.GetRequiredKeyedService<IDomainEventDispatcher>("other"));
    }

    [Fact]
    public void AddUnitOfWorkBehavior_Twice_KeepsSingleRegistration()
    {
        var services = new ServiceCollection();
        services.AddScoped<IUnitOfWork, FakeUnitOfWork>();

        services.AddUnitOfWorkBehavior();
        services.AddUnitOfWorkBehavior();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.Single(scope.ServiceProvider
            .GetServices<IPipelineBehavior<TestCommand, Result>>());
    }

    [Fact]
    public void AddUnitOfWorkBehavior_DoesNotBindToQueries()
    {
        var services = new ServiceCollection();
        services.AddScoped<IUnitOfWork, FakeUnitOfWork>();

        services.AddUnitOfWorkBehavior();

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.Empty(scope.ServiceProvider
            .GetServices<IPipelineBehavior<TestQuery, Guid>>());
    }

    private sealed class CustomDispatcher : IDomainEventDispatcher
    {
        public Task DispatchAsync(
            Athenex.Whimclean.Domain.Events.IDomainEvent domainEvent,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
