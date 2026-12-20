using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Domain.Events;
using Athenex.Whimclean.Infrastructure.Auditing;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Tests.Persistence;

/// <summary>
/// A soft delete keeps the principal's row, so it must not cascade to the
/// dependents, whether or not they are tracked. Runs on SQLite so foreign
/// keys and real deletes are enforced.
/// </summary>
public sealed class SoftDeleteCascadeTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public SoftDeleteCascadeTests()
    {
        _connection.Open();

        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Remove_KeepsTrackedDependents()
    {
        var id = await SeedAsync();

        await using (var context = CreateContext())
        {
            var order = await context.Orders.Include(o => o.Lines).Include(o => o.Notes).SingleAsync();
            context.Remove(order);
            await context.SaveChangesAsync();
        }

        await using var verification = CreateContext();
        Assert.True(verification.IsSoftDeleted(
            await verification.Orders.IncludeSoftDeleted().SingleAsync(o => o.Id == id)));
        Assert.Equal(2, await verification.Lines.CountAsync());
        Assert.Equal(1, await verification.Notes.CountAsync());
    }

    [Fact]
    public async Task Remove_StillDeletesADependentRemovedExplicitly()
    {
        await SeedAsync();

        await using (var context = CreateContext())
        {
            var order = await context.Orders.Include(o => o.Lines).SingleAsync();
            context.Remove(order);
            context.Remove(order.Lines[0]);
            await context.SaveChangesAsync();
        }

        await using var verification = CreateContext();
        Assert.Equal(1, await verification.Lines.CountAsync());
    }

    [Fact]
    public async Task Restore_ReturnsThePrincipalWithItsDependents()
    {
        var id = await SeedAsync();

        await using (var context = CreateContext())
        {
            var order = await context.Orders.Include(o => o.Lines).SingleAsync();
            context.Remove(order);
            await context.SaveChangesAsync();
        }

        await using (var context = CreateContext())
        {
            var order = await context.Orders.IncludeSoftDeleted().SingleAsync(o => o.Id == id);
            context.Restore(order);
            await context.SaveChangesAsync();
        }

        await using var verification = CreateContext();
        var restored = await verification.Orders.Include(o => o.Lines).SingleAsync();
        Assert.Equal(2, restored.Lines.Count);
    }

    [Fact]
    public async Task HardDelete_StillCascadesToTrackedDependents()
    {
        await SeedAsync();

        await using (var context = CreateContext())
        {
            var order = await context.Orders.Include(o => o.Lines).SingleAsync();
            context.HardDelete(order);
            await context.SaveChangesAsync();
        }

        await using var verification = CreateContext();
        Assert.False(await verification.Orders.IncludeSoftDeleted().AnyAsync());
        Assert.Equal(0, await verification.Lines.CountAsync());
    }

    [Fact]
    public async Task HardDelete_LetsTheValidationHooksSeeTheCascadedDeletes()
    {
        await SeedAsync();

        await using var context = CreateContext();
        var order = await context.Orders.Include(o => o.Lines).SingleAsync();
        context.HardDelete(order);
        await context.SaveChangesAsync();

        Assert.Equal(2, context.DeletedLinesSeenByValidation);
    }

    private async Task<Guid> SeedAsync()
    {
        await using var context = CreateContext();
        var order = new Order { Id = Guid.NewGuid() };
        order.Lines.Add(new OrderLine { Id = Guid.NewGuid() });
        order.Lines.Add(new OrderLine { Id = Guid.NewGuid() });
        order.Notes.Add(new OrderNote { Id = Guid.NewGuid() });
        context.Add(order);
        await context.SaveChangesAsync();
        return order.Id;
    }

    private CascadeDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<CascadeDbContext>()
            .UseSqlite(_connection)
            .Options);

    private sealed class CascadeDbContext(DbContextOptions<CascadeDbContext> options)
        : AuditableDbContext<Guid, Guid?>(
            options,
            TimeProvider.System,
            new StaticCurrentUser<Guid>(Guid.NewGuid()),
            new NullableAuditActorResolver<Guid>(),
            new NoDomainEventDispatcher())
    {
        public DbSet<Order> Orders => Set<Order>();
        public DbSet<OrderLine> Lines => Set<OrderLine>();
        public DbSet<OrderNote> Notes => Set<OrderNote>();

        public int DeletedLinesSeenByValidation { get; private set; }

        protected override void ValidateApplicationWrites() =>
            DeletedLinesSeenByValidation = ChangeTracker.Entries<OrderLine>()
                .Count(entry => entry.State == EntityState.Deleted);

        protected override void ConfigureModel(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Order>(builder =>
            {
                builder.Property(order => order.Id).ValueGeneratedNever();
                builder.HasSoftDelete();
                builder.HasMany(order => order.Lines).WithOne().HasForeignKey(line => line.OrderId);
                builder.HasMany(order => order.Notes).WithOne().HasForeignKey(note => note.OrderId);
            });

            modelBuilder.Entity<OrderLine>(builder =>
                builder.Property(line => line.Id).ValueGeneratedNever());

            // A soft-deletable dependent: a soft delete of the order must
            // not soft-delete it either.
            modelBuilder.Entity<OrderNote>(builder =>
            {
                builder.Property(note => note.Id).ValueGeneratedNever();
                builder.HasSoftDelete();
            });
        }
    }

    private sealed class Order
    {
        public Guid Id { get; set; }
        public List<OrderLine> Lines { get; } = [];
        public List<OrderNote> Notes { get; } = [];
    }

    private sealed class OrderLine
    {
        public Guid Id { get; set; }
        public Guid OrderId { get; set; }
    }

    private sealed class OrderNote
    {
        public Guid Id { get; set; }
        public Guid OrderId { get; set; }
    }

    private sealed class NoDomainEventDispatcher : IDomainEventDispatcher
    {
        public Task DispatchAsync(IDomainEvent domainEvent, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
