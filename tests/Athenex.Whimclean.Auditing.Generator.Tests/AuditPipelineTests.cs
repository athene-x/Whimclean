using Athenex.Whimclean.Infrastructure.DomainEvents;
using Athenex.Whimclean.Mediator;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Athenex.Whimclean.Auditing.Generator.Tests;

public sealed class AuditPipelineTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FailingCommit_IsRecordedAsFailed_WhateverTheRegistrationOrder(bool auditingFirst)
    {
        using var provider = BuildProvider(auditingFirst);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sender.Send(new RenameWidget("renamed", FailCommit: true)).AsTask());

        var entry = Assert.Single(provider.GetRequiredService<RecordingWriter>().Entries);
        Assert.Equal(AuditResult.Failed, entry.Result);
        Assert.Equal(nameof(InvalidOperationException), entry.ErrorCode);
        Assert.Null(entry.Changes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Commit_RecordsTheChangesItsEventsReported_WhateverTheRegistrationOrder(bool auditingFirst)
    {
        using var provider = BuildProvider(auditingFirst);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        await sender.Send(new RenameWidget("renamed"));

        var entry = Assert.Single(provider.GetRequiredService<RecordingWriter>().Entries);
        Assert.Equal(AuditResult.Success, entry.Result);
        Assert.Equal("""[{"field":"name","oldValue":null,"newValue":"renamed"}]""", entry.Changes);
    }

    [Fact]
    public async Task CommandsInOneScope_AreRecordedWithTheirOwnChanges()
    {
        using var provider = BuildProvider(auditingFirst: true);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        await sender.Send(new RenameWidget("first"));
        await sender.Send(new RenameWidget("second"));

        Assert.Collection(
            provider.GetRequiredService<RecordingWriter>().Entries,
            entry => Assert.Equal("""[{"field":"name","oldValue":null,"newValue":"first"}]""", entry.Changes),
            entry => Assert.Equal("""[{"field":"name","oldValue":null,"newValue":"second"}]""", entry.Changes));
    }

    [Fact]
    public async Task CommandSentFromAnEventHandler_IsRecordedWithItsOwnChanges()
    {
        using var provider = BuildProvider(auditingFirst: true);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        await sender.Send(new RenameWidget(WidgetRenamedHandler.TagOnRename));

        Assert.Collection(
            provider.GetRequiredService<RecordingWriter>().Entries,
            entry =>
            {
                Assert.Equal("Widget.Tag", entry.Action);
                Assert.Equal("""[{"field":"tag","oldValue":null,"newValue":"tagged"}]""", entry.Changes);
            },
            entry =>
            {
                Assert.Equal("Widget.Rename", entry.Action);
                Assert.Equal(
                    $$"""[{"field":"name","oldValue":null,"newValue":"{{WidgetRenamedHandler.TagOnRename}}"}]""",
                    entry.Changes);
            });
    }

    [Fact]
    public async Task DispatchFailureAfterTheCommit_IsRecordedAsSuccessWithItsErrorCode()
    {
        using var provider = BuildProvider(auditingFirst: true);
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        await Assert.ThrowsAsync<DomainEventDispatchException>(() =>
            sender.Send(new RenameWidget(WidgetRenamedHandler.FailOnRename)).AsTask());

        var entry = Assert.Single(provider.GetRequiredService<RecordingWriter>().Entries);
        Assert.Equal(AuditResult.Success, entry.Result);
        Assert.Equal(nameof(DomainEventDispatchException), entry.ErrorCode);
        Assert.Equal(
            $$"""[{"field":"name","oldValue":null,"newValue":"{{WidgetRenamedHandler.FailOnRename}}"}]""",
            entry.Changes);
    }

    [Fact]
    public async Task FailingAuditWrite_KeepsTheCommandsExceptionAndIsLogged()
    {
        using var provider = BuildProvider(auditingFirst: true, services =>
        {
            services.AddSingleton<IAuditLogWriter<Guid, Guid>, ThrowingWriter>();
            services.AddSingleton<LogSink>();
            services.AddSingleton(typeof(ILogger<>), typeof(SinkLogger<>));
        });
        using var scope = provider.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            sender.Send(new RenameWidget("renamed", FailCommit: true)).AsTask());

        var entry = Assert.Single(provider.GetRequiredService<LogSink>().Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.IsType<TimeoutException>(entry.Exception);
    }

    internal static ServiceProvider BuildProvider(bool auditingFirst, Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddMediator(options =>
            options.ServiceLifetime = ServiceLifetime.Scoped);

        if (auditingFirst)
        {
            services.AddAuditing<Guid, Guid>();
        }

        services
            .AddMediatorDomainEventDispatcher()
            .AddUnitOfWorkBehavior();

        if (!auditingFirst)
        {
            services.AddAuditing<Guid, Guid>();
        }

        services.AddScoped<FakeUnitOfWork>();
        services.AddScoped<Athenex.Whimclean.Application.Persistence.IUnitOfWork>(serviceProvider =>
            serviceProvider.GetRequiredService<FakeUnitOfWork>());
        services.AddSingleton<Athenex.Whimclean.Application.Context.ICurrentUser<Guid>, AnonymousUser>();
        services.AddSingleton<RecordingWriter>();
        services.AddSingleton<IAuditLogWriter<Guid, Guid>>(serviceProvider =>
            serviceProvider.GetRequiredService<RecordingWriter>());
        configure?.Invoke(services);

        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
    }
}
