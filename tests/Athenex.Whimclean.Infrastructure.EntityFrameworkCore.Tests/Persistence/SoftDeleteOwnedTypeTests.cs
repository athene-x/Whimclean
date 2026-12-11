using Athenex.Whimclean.Application.Context;
using Athenex.Whimclean.Domain.Events;
using Athenex.Whimclean.Infrastructure.Auditing;
using Athenex.Whimclean.Infrastructure.DomainEvents;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Tests.Persistence;

/// <summary>
/// Soft deletion of owners that carry owned types. These run on SQLite
/// because the in-memory provider enforces neither NOT NULL nor the shape
/// of the UPDATE, so it cannot see an owned value being wiped.
/// </summary>
public sealed class SoftDeleteOwnedTypeTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public SoftDeleteOwnedTypeTests()
    {
        _connection.Open();

        using var context = CreateContext();
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Remove_KeepsOwnedValueStoredInRequiredColumns()
    {
        var id = Guid.NewGuid();
        await SeedAsync(new RequiredOwner(id, new Address("Bangkok", "0105")));

        await RemoveAsync<RequiredOwner>(id);

        await using var context = CreateContext();
        var owner = await context.Set<RequiredOwner>()
            .IncludeSoftDeleted()
            .SingleAsync(entity => entity.Id == id);

        Assert.True(context.IsSoftDeleted(owner));
        Assert.Equal(new Address("Bangkok", "0105"), owner.Address);
    }

    [Fact]
    public async Task Remove_KeepsOwnedValueStoredInNullableColumns()
    {
        var id = Guid.NewGuid();
        await SeedAsync(new OptionalOwner(id, new Address("Bangkok", "0105")));

        await RemoveAsync<OptionalOwner>(id);

        await using var context = CreateContext();
        var owner = await context.Set<OptionalOwner>()
            .IncludeSoftDeleted()
            .SingleAsync(entity => entity.Id == id);

        Assert.True(context.IsSoftDeleted(owner));
        Assert.Equal(new Address("Bangkok", "0105"), owner.Address);
    }

    [Fact]
    public async Task Remove_KeepsNestedOwnedValue()
    {
        var id = Guid.NewGuid();
        await SeedAsync(new NestedOwner(
            id,
            new Site("HQ", new Address("Bangkok", "0105"))));

        await RemoveAsync<NestedOwner>(id);

        await using var context = CreateContext();
        var owner = await context.Set<NestedOwner>()
            .IncludeSoftDeleted()
            .SingleAsync(entity => entity.Id == id);

        Assert.True(context.IsSoftDeleted(owner));
        Assert.Equal("HQ", owner.Site.Name);
        Assert.Equal(new Address("Bangkok", "0105"), owner.Site.Address);
    }

    [Fact]
    public async Task Remove_KeepsOwnedCollectionRows()
    {
        var id = Guid.NewGuid();
        await SeedAsync(new CollectionOwner(id, ["a@example.com", "b@example.com"]));

        await RemoveAsync<CollectionOwner>(id);

        await using var context = CreateContext();
        var owner = await context.Set<CollectionOwner>()
            .IncludeSoftDeleted()
            .SingleAsync(entity => entity.Id == id);

        Assert.True(context.IsSoftDeleted(owner));
        Assert.Equal(
            ["a@example.com", "b@example.com"],
            owner.Emails.Select(email => email.Value).Order());
    }

    [Fact]
    public async Task Remove_KeepsOwnedValueStoredAsJson()
    {
        var id = Guid.NewGuid();
        await SeedAsync(new JsonOwner(id, new Address("Bangkok", "0105")));

        await RemoveAsync<JsonOwner>(id);

        await using var context = CreateContext();
        var owner = await context.Set<JsonOwner>()
            .IncludeSoftDeleted()
            .SingleAsync(entity => entity.Id == id);

        Assert.True(context.IsSoftDeleted(owner));
        Assert.Equal(new Address("Bangkok", "0105"), owner.Address);
    }

    [Fact]
    public async Task Remove_KeepsOwnedCollectionStoredAsJson()
    {
        var id = Guid.NewGuid();
        await SeedAsync(new JsonCollectionOwner(id, ["a@example.com", "b@example.com"]));

        await RemoveAsync<JsonCollectionOwner>(id);

        await using var context = CreateContext();
        var owner = await context.Set<JsonCollectionOwner>()
            .IncludeSoftDeleted()
            .SingleAsync(entity => entity.Id == id);

        Assert.True(context.IsSoftDeleted(owner));
        Assert.Equal(
            ["a@example.com", "b@example.com"],
            owner.Emails.Select(email => email.Value).Order());
    }

    [Fact]
    public async Task Restore_ReturnsOwnerWithItsOwnedValue()
    {
        var id = Guid.NewGuid();
        await SeedAsync(new RequiredOwner(id, new Address("Bangkok", "0105")));
        await RemoveAsync<RequiredOwner>(id);

        await using (var restoreContext = CreateContext())
        {
            var deleted = await restoreContext.Set<RequiredOwner>()
                .IncludeSoftDeleted()
                .SingleAsync(entity => entity.Id == id);

            restoreContext.Restore(deleted);
            await restoreContext.SaveChangesAsync();
        }

        await using var context = CreateContext();
        var owner = await context.Set<RequiredOwner>()
            .SingleAsync(entity => entity.Id == id);

        Assert.Equal(new Address("Bangkok", "0105"), owner.Address);
    }

    [Fact]
    public async Task Remove_AfterReplacingOwnedValue_StoresTheReplacement()
    {
        var id = Guid.NewGuid();
        await SeedAsync(new RequiredOwner(id, new Address("Bangkok", "0105")));

        await using (var deleteContext = CreateContext())
        {
            var loaded = await deleteContext.Set<RequiredOwner>()
                .SingleAsync(entity => entity.Id == id);

            loaded.MoveTo(new Address("Chiang Mai", "0505"));
            deleteContext.Remove(loaded);
            await deleteContext.SaveChangesAsync();
        }

        await using var context = CreateContext();
        var owner = await context.Set<RequiredOwner>()
            .IncludeSoftDeleted()
            .SingleAsync(entity => entity.Id == id);

        Assert.True(context.IsSoftDeleted(owner));
        Assert.Equal(new Address("Chiang Mai", "0505"), owner.Address);
    }

    [Fact]
    public async Task HardDelete_RemovesOwnerRowWithItsOwnedValue()
    {
        var id = Guid.NewGuid();
        await SeedAsync(new RequiredOwner(id, new Address("Bangkok", "0105")));

        await using (var deleteContext = CreateContext())
        {
            var loaded = await deleteContext.Set<RequiredOwner>()
                .SingleAsync(entity => entity.Id == id);

            deleteContext.HardDelete(loaded);
            await deleteContext.SaveChangesAsync();
        }

        await using var context = CreateContext();

        Assert.False(await context.Set<RequiredOwner>()
            .IncludeSoftDeleted()
            .AnyAsync(entity => entity.Id == id));
    }

    private async Task SeedAsync(object entity)
    {
        await using var context = CreateContext();

        context.Add(entity);
        await context.SaveChangesAsync();
    }

    private async Task RemoveAsync<TEntity>(Guid id)
        where TEntity : class
    {
        await using var context = CreateContext();
        var entity = await context.Set<TEntity>()
            .SingleAsync(candidate => EF.Property<Guid>(candidate, "Id") == id);

        context.Remove(entity);
        await context.SaveChangesAsync();
    }

    private OwnedTypesDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<OwnedTypesDbContext>()
            .UseSqlite(_connection)
            .Options);

    private sealed class OwnedTypesDbContext(
        DbContextOptions<OwnedTypesDbContext> options)
        : AuditableDbContext<Guid, Guid?>(
            options,
            TimeProvider.System,
            new StaticCurrentUser<Guid>(Guid.NewGuid()),
            new NullableAuditActorResolver<Guid>(),
            new NoDomainEventDispatcher())
    {
        protected override void ConfigureModel(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<RequiredOwner>(builder =>
            {
                builder.HasKey(owner => owner.Id);
                builder.Property(owner => owner.Id).ValueGeneratedNever();
                builder.HasSoftDelete();
                builder.OwnsOne(owner => owner.Address);
                builder.Navigation(owner => owner.Address).IsRequired();
            });

            modelBuilder.Entity<OptionalOwner>(builder =>
            {
                builder.HasKey(owner => owner.Id);
                builder.Property(owner => owner.Id).ValueGeneratedNever();
                builder.HasSoftDelete();
                builder.OwnsOne(owner => owner.Address, address =>
                {
                    address.Property(value => value.City).IsRequired(false);
                    address.Property(value => value.TaxId).IsRequired(false);
                });
            });

            modelBuilder.Entity<NestedOwner>(builder =>
            {
                builder.HasKey(owner => owner.Id);
                builder.Property(owner => owner.Id).ValueGeneratedNever();
                builder.HasSoftDelete();
                builder.OwnsOne(owner => owner.Site, site =>
                {
                    site.OwnsOne(value => value.Address);
                    site.Navigation(value => value.Address).IsRequired();
                });
                builder.Navigation(owner => owner.Site).IsRequired();
            });

            modelBuilder.Entity<CollectionOwner>(builder =>
            {
                builder.HasKey(owner => owner.Id);
                builder.Property(owner => owner.Id).ValueGeneratedNever();
                builder.HasSoftDelete();
                builder.OwnsMany(owner => owner.Emails, emails =>
                {
                    // A single-column key, so SQLite generates it.
                    emails.Property<int>("Id");
                    emails.HasKey("Id");
                });
                builder.Navigation(owner => owner.Emails)
                    .UsePropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<JsonCollectionOwner>(builder =>
            {
                builder.HasKey(owner => owner.Id);
                builder.Property(owner => owner.Id).ValueGeneratedNever();
                builder.HasSoftDelete();
                builder.OwnsMany(owner => owner.Emails, emails => emails.ToJson());
                builder.Navigation(owner => owner.Emails)
                    .UsePropertyAccessMode(PropertyAccessMode.Field);
            });

            modelBuilder.Entity<JsonOwner>(builder =>
            {
                builder.HasKey(owner => owner.Id);
                builder.Property(owner => owner.Id).ValueGeneratedNever();
                builder.HasSoftDelete();
                builder.OwnsOne(owner => owner.Address, address => address.ToJson());
            });
        }
    }

    private sealed record Address(string City, string TaxId);

    private sealed record Email(string Value);

    private sealed class Site
    {
        private Site()
        {
        }

        public Site(string name, Address address)
        {
            Name = name;
            Address = address;
        }

        public string Name { get; private set; } = null!;
        public Address Address { get; private set; } = null!;
    }

    private sealed class RequiredOwner
    {
        private RequiredOwner()
        {
        }

        public RequiredOwner(Guid id, Address address)
        {
            Id = id;
            Address = address;
        }

        public Guid Id { get; private set; }
        public Address Address { get; private set; } = null!;

        public void MoveTo(Address address) => Address = address;
    }

    private sealed class OptionalOwner
    {
        private OptionalOwner()
        {
        }

        public OptionalOwner(Guid id, Address address)
        {
            Id = id;
            Address = address;
        }

        public Guid Id { get; private set; }
        public Address? Address { get; private set; }
    }

    private sealed class NestedOwner
    {
        private NestedOwner()
        {
        }

        public NestedOwner(Guid id, Site site)
        {
            Id = id;
            Site = site;
        }

        public Guid Id { get; private set; }
        public Site Site { get; private set; } = null!;
    }

    private sealed class CollectionOwner
    {
        private readonly List<Email> _emails = [];

        private CollectionOwner()
        {
        }

        public CollectionOwner(Guid id, IEnumerable<string> emails)
        {
            Id = id;
            _emails.AddRange(emails.Select(value => new Email(value)));
        }

        public Guid Id { get; private set; }
        public IReadOnlyCollection<Email> Emails => _emails;
    }

    private sealed class JsonCollectionOwner
    {
        private readonly List<Email> _emails = [];

        private JsonCollectionOwner()
        {
        }

        public JsonCollectionOwner(Guid id, IEnumerable<string> emails)
        {
            Id = id;
            _emails.AddRange(emails.Select(value => new Email(value)));
        }

        public Guid Id { get; private set; }
        public IReadOnlyCollection<Email> Emails => _emails;
    }

    private sealed class JsonOwner
    {
        private JsonOwner()
        {
        }

        public JsonOwner(Guid id, Address address)
        {
            Id = id;
            Address = address;
        }

        public Guid Id { get; private set; }
        public Address Address { get; private set; } = null!;
    }

    private sealed class NoDomainEventDispatcher : IDomainEventDispatcher
    {
        public Task DispatchAsync(
            IDomainEvent domainEvent,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
