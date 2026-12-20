using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Application.Persistence;
using Athenex.Whimclean.Domain.Entities;
using Athenex.Whimclean.Domain.Events;
using Athenex.Whimclean.Infrastructure.Auditing;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Multitenancy.Persistence;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Persistence;
using Athenex.Whimclean.Multitenancy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Multitenancy.Tests.Persistence;

public sealed class MultiTenantDbContextTests
{
    [Fact]
    public async Task QueryFilter_ReturnsOnlyCurrentTenantRecords()
    {
        var databaseRoot = new InMemoryDatabaseRoot();
        var tenantOneId = Guid.NewGuid();
        var tenantTwoId = Guid.NewGuid();

        await using (var tenantOneContext = CreateContext(
                         databaseRoot,
                         tenantOneId))
        {
            tenantOneContext.Aggregates.Add(
                new TenantAggregate(Guid.NewGuid(), tenantOneId));
            await tenantOneContext.SaveChangesAsync();
        }

        await using (var tenantTwoContext = CreateContext(
                         databaseRoot,
                         tenantTwoId))
        {
            tenantTwoContext.Aggregates.Add(
                new TenantAggregate(Guid.NewGuid(), tenantTwoId));
            await tenantTwoContext.SaveChangesAsync();
        }

        await using var queryContext = CreateContext(
            databaseRoot,
            tenantOneId);

        var records = await queryContext.Aggregates.ToArrayAsync();

        var record = Assert.Single(records);
        Assert.Equal(tenantOneId, record.TenantId);
    }

    [Fact]
    public async Task QueryFilter_WithoutCurrentTenant_ReturnsNoRecords()
    {
        var databaseRoot = new InMemoryDatabaseRoot();
        var tenantId = Guid.NewGuid();

        await using (var seedContext = CreateContext(databaseRoot, tenantId))
        {
            seedContext.Aggregates.Add(
                new TenantAggregate(Guid.NewGuid(), tenantId));
            await seedContext.SaveChangesAsync();
        }

        await using var queryContext = CreateContext(
            databaseRoot,
            tenantId: null);

        var records = await queryContext.Aggregates.ToArrayAsync();

        Assert.Empty(records);
    }

    [Fact]
    public async Task NamedQueryFilters_CanBeDisabledIndependently()
    {
        var databaseRoot = new InMemoryDatabaseRoot();
        var tenantOneId = Guid.NewGuid();
        var tenantTwoId = Guid.NewGuid();

        await using (var tenantOneContext = CreateContext(
                         databaseRoot,
                         tenantOneId))
        {
            var deleted = new TenantAggregate(Guid.NewGuid(), tenantOneId);
            tenantOneContext.Aggregates.AddRange(
                new TenantAggregate(Guid.NewGuid(), tenantOneId),
                deleted);
            await tenantOneContext.SaveChangesAsync();
            tenantOneContext.Aggregates.Remove(deleted);
            await tenantOneContext.SaveChangesAsync();
        }

        await using (var tenantTwoContext = CreateContext(
                         databaseRoot,
                         tenantTwoId))
        {
            tenantTwoContext.Aggregates.Add(
                new TenantAggregate(Guid.NewGuid(), tenantTwoId));
            await tenantTwoContext.SaveChangesAsync();
        }

        await using var queryContext = CreateContext(
            databaseRoot,
            tenantOneId);

        var includingDeleted = await queryContext.Aggregates
            .IgnoreQueryFilters(["SoftDeleteFilter"])
            .ToArrayAsync();
        var acrossTenants = await queryContext.Aggregates
            .IgnoreQueryFilters(["TenantFilter"])
            .ToArrayAsync();

        Assert.Equal(2, includingDeleted.Length);
        Assert.All(
            includingDeleted,
            aggregate => Assert.Equal(tenantOneId, aggregate.TenantId));
        Assert.Equal(2, acrossTenants.Length);
        Assert.All(acrossTenants, aggregate => Assert.False(queryContext.IsSoftDeleted(aggregate)));
    }

    [Fact]
    public async Task IncludeSoftDeleted_RevealsDeletedButKeepsTenantIsolation()
    {
        var databaseRoot = new InMemoryDatabaseRoot();
        var tenantOneId = Guid.NewGuid();
        var tenantTwoId = Guid.NewGuid();

        await using (var tenantOneContext = CreateContext(
                         databaseRoot,
                         tenantOneId))
        {
            var deleted = new TenantAggregate(Guid.NewGuid(), tenantOneId);
            tenantOneContext.Aggregates.AddRange(
                new TenantAggregate(Guid.NewGuid(), tenantOneId),
                deleted);
            await tenantOneContext.SaveChangesAsync();
            tenantOneContext.Aggregates.Remove(deleted);
            await tenantOneContext.SaveChangesAsync();
        }

        await using (var tenantTwoContext = CreateContext(
                         databaseRoot,
                         tenantTwoId))
        {
            tenantTwoContext.Aggregates.Add(
                new TenantAggregate(Guid.NewGuid(), tenantTwoId));
            await tenantTwoContext.SaveChangesAsync();
        }

        await using var queryContext = CreateContext(
            databaseRoot,
            tenantOneId);

        var records = await queryContext.Aggregates
            .IncludeSoftDeleted()
            .ToArrayAsync();

        Assert.Equal(2, records.Length);
        Assert.All(
            records,
            aggregate => Assert.Equal(tenantOneId, aggregate.TenantId));
        Assert.Contains(records, aggregate => queryContext.IsSoftDeleted(aggregate));
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsCrossTenantWrite()
    {
        await using var context = CreateContext(
            new InMemoryDatabaseRoot(),
            Guid.NewGuid());

        context.Aggregates.Add(
            new TenantAggregate(Guid.NewGuid(), Guid.NewGuid()));

        var exception = await Assert.ThrowsAsync<TenantAccessViolationException>(
            () => context.SaveChangesAsync());

        Assert.Contains("another tenant", exception.Message);
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsReassignmentIntoTheCurrentTenant()
    {
        var databaseRoot = new InMemoryDatabaseRoot();
        var tenantOneId = Guid.NewGuid();
        var tenantTwoId = Guid.NewGuid();

        await using (var seedContext = CreateContext(databaseRoot, tenantOneId))
        {
            seedContext.Aggregates.Add(
                new TenantAggregate(Guid.NewGuid(), tenantOneId));
            await seedContext.SaveChangesAsync();
        }

        await using var capturingContext = CreateContext(
            databaseRoot,
            tenantTwoId);

        // Reach the foreign row the way an administrative query would,
        // then try to capture it by rewriting TenantId to the current
        // tenant — the current-value check alone would let this through.
        var foreignAggregate = await capturingContext.Aggregates
            .IgnoreQueryFilters(["TenantFilter"])
            .SingleAsync();
        foreignAggregate.MoveToTenant(tenantTwoId);

        await Assert.ThrowsAsync<TenantAccessViolationException>(
            () => capturingContext.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_WithoutCurrentTenant_RejectsWrite()
    {
        await using var context = CreateContext(
            new InMemoryDatabaseRoot(),
            tenantId: null);

        context.Aggregates.Add(
            new TenantAggregate(Guid.NewGuid(), Guid.NewGuid()));

        var exception = await Assert.ThrowsAsync<CurrentTenantRequiredException>(
            () => context.SaveChangesAsync());

        Assert.Contains("current tenant", exception.Message);
    }

    [Fact]
    public async Task SaveChangesAsync_UpdatesAndDeletesCurrentTenantRecords()
    {
        var databaseRoot = new InMemoryDatabaseRoot();
        var tenantId = Guid.NewGuid();
        var aggregate = new TenantAggregate(Guid.NewGuid(), tenantId);
        var record = new PlainRecord(Guid.NewGuid(), tenantId);

        await using (var seedContext = CreateContext(databaseRoot, tenantId))
        {
            seedContext.Aggregates.Add(aggregate);
            seedContext.Records.Add(record);
            await seedContext.SaveChangesAsync();
        }

        await using (var context = CreateContext(databaseRoot, tenantId))
        {
            var loaded = await context.Aggregates.SingleAsync();
            loaded.Rename("renamed");
            context.Records.Remove(await context.Records.SingleAsync());
            await context.SaveChangesAsync();
        }

        await using var queryContext = CreateContext(databaseRoot, tenantId);

        Assert.Equal("renamed", (await queryContext.Aggregates.SingleAsync()).Name);
        Assert.Empty(await queryContext.Records.ToArrayAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsModifyingAForeignRecord()
    {
        var (databaseRoot, _, tenantTwoId) = await SeedTenantOneAsync();
        await using var context = CreateContext(databaseRoot, tenantTwoId);

        var foreign = await context.Aggregates
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .SingleAsync();
        foreign.Rename("captured");

        await Assert.ThrowsAsync<TenantAccessViolationException>(
            () => context.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsSoftDeletingAForeignRecord()
    {
        var (databaseRoot, _, tenantTwoId) = await SeedTenantOneAsync();
        await using var context = CreateContext(databaseRoot, tenantTwoId);

        context.Aggregates.Remove(await context.Aggregates
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .SingleAsync());

        await Assert.ThrowsAsync<TenantAccessViolationException>(
            () => context.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsHardDeletingAForeignRecordMovedIntoTheCurrentTenant()
    {
        var (databaseRoot, _, tenantTwoId) = await SeedTenantOneAsync();
        await using var context = CreateContext(databaseRoot, tenantTwoId);

        var foreign = await context.Aggregates
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .SingleAsync();
        foreign.MoveToTenant(tenantTwoId);
        context.HardDelete(foreign);

        await Assert.ThrowsAsync<TenantAccessViolationException>(
            () => context.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsDeletingAForeignRecordMovedIntoTheCurrentTenant()
    {
        var (databaseRoot, _, tenantTwoId) = await SeedTenantOneAsync();
        await using var context = CreateContext(databaseRoot, tenantTwoId);

        var foreign = await context.Records
            .IgnoreQueryFilters([QueryFilterNames.Tenant])
            .SingleAsync();
        foreign.TenantId = tenantTwoId;
        context.Records.Remove(foreign);

        await Assert.ThrowsAsync<TenantAccessViolationException>(
            () => context.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsMovingARecordOutOfTheCurrentTenant()
    {
        var (databaseRoot, tenantOneId, _) = await SeedTenantOneAsync();
        await using var context = CreateContext(databaseRoot, tenantOneId);

        var record = await context.Aggregates.SingleAsync();
        record.MoveToTenant(Guid.NewGuid());

        await Assert.ThrowsAsync<TenantAccessViolationException>(
            () => context.SaveChangesAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_AcceptsADisconnectedUpdateInTheCurrentTenant()
    {
        var (databaseRoot, tenantOneId, _) = await SeedTenantOneAsync();
        Guid recordId;

        await using (var readContext = CreateContext(databaseRoot, tenantOneId))
        {
            recordId = (await readContext.Records.SingleAsync()).Id;
        }

        await using (var context = CreateContext(databaseRoot, tenantOneId))
        {
            // Update marks every property, TenantId included, as modified.
            context.Records.Update(
                new PlainRecord(recordId, tenantOneId) { Name = "updated" });
            await context.SaveChangesAsync();
        }

        await using var queryContext = CreateContext(databaseRoot, tenantOneId);

        Assert.Equal("updated", (await queryContext.Records.SingleAsync()).Name);
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsCascadingToAForeignTrackedDependent()
    {
        var databaseRoot = new InMemoryDatabaseRoot();
        var tenantOneId = Guid.NewGuid();
        var tenantTwoId = Guid.NewGuid();
        var parentId = Guid.NewGuid();

        await using (var seedContext = CreateContext(databaseRoot, tenantOneId))
        {
            seedContext.Parents.Add(new TenantParent(parentId, tenantOneId));
            await seedContext.SaveChangesAsync();
        }

        await using (var foreignContext = CreateContext(databaseRoot, tenantTwoId))
        {
            foreignContext.Children.Add(
                new TenantChild(Guid.NewGuid(), tenantTwoId, parentId));
            await foreignContext.SaveChangesAsync();
        }

        await using (var context = CreateContext(databaseRoot, tenantOneId))
        {
            var parent = await context.Parents.SingleAsync();
            await context.Children
                .IgnoreQueryFilters([QueryFilterNames.Tenant])
                .LoadAsync();
            context.Parents.Remove(parent);

            await Assert.ThrowsAsync<TenantAccessViolationException>(
                () => context.SaveChangesAsync());
        }

        await using var verification = CreateContext(databaseRoot, tenantTwoId);
        Assert.Single(await verification.Children.ToArrayAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_WithoutCurrentTenant_AcceptsNonTenantWrites()
    {
        await using var context = CreateContext(
            new InMemoryDatabaseRoot(),
            tenantId: null);

        context.Settings.Add(new GlobalSetting { Id = Guid.NewGuid() });

        Assert.Equal(1, await context.SaveChangesAsync());
    }

    [Fact]
    public async Task QueryFilter_FollowsTheCurrentTenantAtQueryTime()
    {
        var (databaseRoot, tenantOneId, tenantTwoId) = await SeedTenantOneAsync();
        var currentTenant = new FixedCurrentTenant(tenantOneId);
        await using var context = CreateContext(databaseRoot, currentTenant);

        var asTenantOne = await context.Aggregates.CountAsync();
        currentTenant.TenantId = tenantTwoId;
        var asTenantTwo = await context.Aggregates.CountAsync();
        currentTenant.TenantId = null;
        var withoutTenant = await context.Aggregates.CountAsync();

        Assert.Equal(1, asTenantOne);
        Assert.Equal(0, asTenantTwo);
        Assert.Equal(0, withoutTenant);
    }

    [Fact]
    public void QueryFilter_IsNotInstalledOnOwnedTypes()
    {
        using var context = CreateContext(new InMemoryDatabaseRoot(), Guid.NewGuid());

        var owner = context.Model.FindEntityType(typeof(TenantAggregate))!;
        var owned = context.Model.FindEntityType(typeof(TenantNote))!;

        Assert.NotNull(owner.FindDeclaredQueryFilter(QueryFilterNames.Tenant));
        Assert.Null(owned.FindDeclaredQueryFilter(QueryFilterNames.Tenant));
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsDeletingAStubWithAForgedTenantId()
    {
        using var connection = await OpenSqliteAsync();
        var (tenantOneId, recordId, _) = await SeedSqliteAsync(connection);

        await using (var context = CreateSqliteContext(connection, Guid.NewGuid()))
        {
            // The forged TenantId passes the write check, but the DELETE
            // also matches on it and so reaches no row.
            context.Records.Remove(
                new PlainRecord(recordId, context.CurrentTenantId));

            await Assert.ThrowsAsync<PersistenceConcurrencyException>(
                () => context.SaveChangesAsync());
        }

        await using var verification = CreateSqliteContext(connection, tenantOneId);
        Assert.Single(await verification.Records.ToArrayAsync());
    }

    [Fact]
    public async Task SaveChangesAsync_RejectsSoftDeletingAStubWithAForgedTenantId()
    {
        using var connection = await OpenSqliteAsync();
        var (tenantOneId, _, aggregateId) = await SeedSqliteAsync(connection);

        await using (var context = CreateSqliteContext(connection, Guid.NewGuid()))
        {
            context.Aggregates.Remove(
                new TenantAggregate(aggregateId, context.CurrentTenantId));

            await Assert.ThrowsAsync<PersistenceConcurrencyException>(
                () => context.SaveChangesAsync());
        }

        await using var verification = CreateSqliteContext(connection, tenantOneId);
        Assert.Single(await verification.Aggregates.ToArrayAsync());
    }

    [Fact]
    public void Model_MakesTenantIdAConcurrencyTokenOnRootTypesOnly()
    {
        using var context = CreateContext(new InMemoryDatabaseRoot(), Guid.NewGuid());

        Assert.True(TenantIdProperty(context, typeof(TenantAggregate)).IsConcurrencyToken);
        Assert.True(TenantIdProperty(context, typeof(PlainRecord)).IsConcurrencyToken);
        Assert.False(TenantIdProperty(context, typeof(TenantNote)).IsConcurrencyToken);
    }

    [Fact]
    public async Task SaveChangesAsync_WithDefaultTenantId_RejectsWrite()
    {
        await using var context = CreateContext(
            new InMemoryDatabaseRoot(),
            Guid.Empty);

        context.Records.Add(new PlainRecord(Guid.NewGuid(), Guid.Empty));

        Assert.False(context.HasCurrentTenant);
        await Assert.ThrowsAsync<CurrentTenantRequiredException>(
            () => context.SaveChangesAsync());
    }

    [Fact]
    public void Model_RejectsMultiTenantDerivedTypeOfANonTenantRoot()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
        {
            using var context = new DerivedTenantDbContext();
            return context.Model;
        });

        Assert.Contains("root", exception.Message);
        Assert.Contains(nameof(TenantDog), exception.Message);
    }

    private static Microsoft.EntityFrameworkCore.Metadata.IProperty TenantIdProperty(
        DbContext context,
        Type entityType) =>
        context.Model.FindEntityType(entityType)!
            .FindProperty(nameof(IMultiTenant<Guid>.TenantId))!;

    private static async Task<SqliteConnection> OpenSqliteAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<(Guid TenantOneId, Guid RecordId, Guid AggregateId)>
        SeedSqliteAsync(SqliteConnection connection)
    {
        var tenantOneId = Guid.NewGuid();
        var record = new PlainRecord(Guid.NewGuid(), tenantOneId);
        var aggregate = new TenantAggregate(Guid.NewGuid(), tenantOneId);

        await using var seedContext = CreateSqliteContext(connection, tenantOneId);
        await seedContext.Database.EnsureCreatedAsync();
        seedContext.Records.Add(record);
        seedContext.Aggregates.Add(aggregate);
        await seedContext.SaveChangesAsync();

        return (tenantOneId, record.Id, aggregate.Id);
    }

    private static TestMultiTenantDbContext CreateSqliteContext(
        SqliteConnection connection,
        Guid tenantId) =>
        CreateContext(
            new DbContextOptionsBuilder<TestMultiTenantDbContext>()
                .UseSqlite(connection)
                .Options,
            new FixedCurrentTenant(tenantId));

    private static async Task<(InMemoryDatabaseRoot Root, Guid TenantOneId, Guid TenantTwoId)>
        SeedTenantOneAsync()
    {
        var databaseRoot = new InMemoryDatabaseRoot();
        var tenantOneId = Guid.NewGuid();

        await using var seedContext = CreateContext(databaseRoot, tenantOneId);
        seedContext.Aggregates.Add(new TenantAggregate(Guid.NewGuid(), tenantOneId));
        seedContext.Records.Add(new PlainRecord(Guid.NewGuid(), tenantOneId));
        await seedContext.SaveChangesAsync();

        return (databaseRoot, tenantOneId, Guid.NewGuid());
    }

    private static TestMultiTenantDbContext CreateContext(
        InMemoryDatabaseRoot databaseRoot,
        Guid? tenantId) =>
        CreateContext(databaseRoot, new FixedCurrentTenant(tenantId));

    private static TestMultiTenantDbContext CreateContext(
        InMemoryDatabaseRoot databaseRoot,
        ICurrentTenant<Guid> currentTenant) =>
        CreateContext(
            new DbContextOptionsBuilder<TestMultiTenantDbContext>()
                .UseInMemoryDatabase("multi-tenant-tests", databaseRoot)
                .Options,
            currentTenant);

    private static TestMultiTenantDbContext CreateContext(
        DbContextOptions<TestMultiTenantDbContext> options,
        ICurrentTenant<Guid> currentTenant)
    {
        return new TestMultiTenantDbContext(
            options,
            TimeProvider.System,
            new FixedCurrentUser(Guid.NewGuid()),
            new NullableAuditActorResolver<Guid>(),
            new NoOpDomainEventDispatcher(),
            currentTenant);
    }

    private sealed class TestMultiTenantDbContext(
        DbContextOptions<TestMultiTenantDbContext> options,
        TimeProvider timeProvider,
        ICurrentUser<Guid> currentUser,
        IAuditActorResolver<Guid, Guid?> auditActorResolver,
        IDomainEventDispatcher domainEventDispatcher,
        ICurrentTenant<Guid> currentTenant)
        : MultiTenantDbContext<Guid, Guid?, Guid>(
            options,
            timeProvider,
            currentUser,
            auditActorResolver,
            domainEventDispatcher,
            currentTenant)
    {
        public DbSet<TenantAggregate> Aggregates => Set<TenantAggregate>();

        public DbSet<PlainRecord> Records => Set<PlainRecord>();

        public DbSet<GlobalSetting> Settings => Set<GlobalSetting>();

        public DbSet<TenantParent> Parents => Set<TenantParent>();

        public DbSet<TenantChild> Children => Set<TenantChild>();

        protected override void ConfigureModel(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<TenantAggregate>(builder =>
            {
                builder.HasKey(aggregate => aggregate.Id);
                builder.Ignore(aggregate => aggregate.DomainEvents);
                builder.OwnsOne(aggregate => aggregate.Note);
                builder.HasAuditStamps();
                builder.HasSoftDelete();
            });
            modelBuilder.Entity<PlainRecord>();
            modelBuilder.Entity<GlobalSetting>();
            modelBuilder.Entity<TenantParent>()
                .HasMany(parent => parent.Children)
                .WithOne()
                .HasForeignKey(child => child.ParentId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }

    private sealed class DerivedTenantDbContext()
        : MultiTenantDbContext<Guid, Guid?, Guid>(
            new DbContextOptionsBuilder<DerivedTenantDbContext>()
                .UseInMemoryDatabase("derived-tenant-tests")
                .Options,
            TimeProvider.System,
            new FixedCurrentUser(Guid.NewGuid()),
            new NullableAuditActorResolver<Guid>(),
            new NoOpDomainEventDispatcher(),
            new FixedCurrentTenant(Guid.NewGuid()))
    {
        protected override void ConfigureModel(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Animal>();
            modelBuilder.Entity<TenantDog>();
        }
    }

    private class Animal
    {
        public Guid Id { get; init; }
    }

    private sealed class TenantDog : Animal, IMultiTenant<Guid>
    {
        public Guid TenantId { get; init; }
    }

    private sealed class TenantAggregate : AggregateRoot<Guid>,
        IMultiTenant<Guid>
    {
        private TenantAggregate()
        {
        }

        public TenantAggregate(Guid id, Guid tenantId) : base(id)
        {
            TenantId = tenantId;
        }

        public Guid TenantId { get; private set; }

        public string? Name { get; private set; }

        public TenantNote? Note { get; private set; }

        public void MoveToTenant(Guid tenantId) => TenantId = tenantId;

        public void Rename(string name) => Name = name;
    }

    private sealed class TenantNote : IMultiTenant<Guid>
    {
        public Guid TenantId { get; set; }

        public string? Text { get; set; }
    }

    private sealed class PlainRecord(Guid id, Guid tenantId) : IMultiTenant<Guid>
    {
        public Guid Id { get; init; } = id;

        public Guid TenantId { get; set; } = tenantId;

        public string? Name { get; set; }
    }

    private sealed class TenantParent(Guid id, Guid tenantId) : IMultiTenant<Guid>
    {
        public Guid Id { get; init; } = id;

        public Guid TenantId { get; init; } = tenantId;

        public List<TenantChild> Children { get; } = [];
    }

    private sealed class TenantChild(Guid id, Guid tenantId, Guid parentId)
        : IMultiTenant<Guid>
    {
        public Guid Id { get; init; } = id;

        public Guid TenantId { get; init; } = tenantId;

        public Guid ParentId { get; init; } = parentId;
    }

    private sealed class GlobalSetting
    {
        public Guid Id { get; init; }
    }

    private sealed class FixedCurrentUser(Guid userId) : ICurrentUser<Guid>
    {
        public bool TryGetUserId(out Guid resolvedUserId)
        {
            resolvedUserId = userId;
            return true;
        }
    }

    private sealed class FixedCurrentTenant(Guid? tenantId)
        : ICurrentTenant<Guid>
    {
        public Guid? TenantId { get; set; } = tenantId;

        public bool TryGetTenantId(out Guid resolvedTenantId)
        {
            if (TenantId is Guid value)
            {
                resolvedTenantId = value;
                return true;
            }

            resolvedTenantId = default;
            return false;
        }
    }

    private sealed class NoOpDomainEventDispatcher : IDomainEventDispatcher
    {
        public Task DispatchAsync(
            IDomainEvent domainEvent,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
