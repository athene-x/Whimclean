using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Domain.Events;
using Athenex.Whimclean.Infrastructure.Auditing;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Tests.Persistence;

/// <summary>
/// The base constructor sets <c>ChangeTracker.CascadeDeleteTiming</c>,
/// which makes EF Core configure the context and build its model while
/// the context is being constructed.
/// </summary>
public sealed class ContextConstructionTests
{
    [Fact]
    public void ConfigureModel_SeesPrimaryConstructorParameters()
    {
        using var context = new SchemaDbContext("sales");

        Assert.Equal("sales", context.Model.GetDefaultSchema());
    }

    [Fact]
    public void Constructor_BuildsTheModel()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => new FailingModelDbContext());

        Assert.Equal(FailingModelDbContext.Message, exception.Message);
    }

    private static DbContextOptions CreateOptions() =>
        new DbContextOptionsBuilder()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

    private sealed class SchemaDbContext(string schema)
        : AuditableDbContext<Guid, Guid?>(
            CreateOptions(),
            TimeProvider.System,
            new StaticCurrentUser<Guid>(Guid.NewGuid()),
            new NullableAuditActorResolver<Guid>(),
            new NoDomainEventDispatcher())
    {
        protected override void ConfigureModel(ModelBuilder modelBuilder)
        {
            modelBuilder.HasDefaultSchema(schema);
            modelBuilder.Entity<Item>();
        }
    }

    private sealed class FailingModelDbContext()
        : AuditableDbContext<Guid, Guid?>(
            CreateOptions(),
            TimeProvider.System,
            new StaticCurrentUser<Guid>(Guid.NewGuid()),
            new NullableAuditActorResolver<Guid>(),
            new NoDomainEventDispatcher())
    {
        public const string Message = "ConfigureModel ran.";

        protected override void ConfigureModel(ModelBuilder modelBuilder) =>
            throw new InvalidOperationException(Message);
    }

    private sealed class Item
    {
        public Guid Id { get; init; }
    }

    private sealed class NoDomainEventDispatcher : IDomainEventDispatcher
    {
        public Task DispatchAsync(
            IDomainEvent domainEvent,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
