using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Athenex.Whimclean.Auditing.EntityFrameworkCore.Tests;

/// <summary>
/// The writer is exercised the way an application uses it: its own
/// context owns the table (and so the migration), the writer adds rows
/// through a separate context that maps the table the same way.
/// </summary>
public sealed class AuditLogWriterTests : IDisposable
{
    private static readonly DateTimeOffset OccurredAt =
        new(2026, 12, 11, 9, 30, 0, TimeSpan.Zero);

    private static readonly Guid ActorId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid TenantId = new("22222222-2222-2222-2222-222222222222");

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public AuditLogWriterTests()
    {
        _connection.Open();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Write_StoresTheEntryInTheTableTheApplicationContextOwns()
    {
        await using var provider = BuildProvider<AuditLogConfiguration<Guid, Guid>>();
        await CreateSchemaAsync<AuditLogConfiguration<Guid, Guid>>();
        var id = Guid.NewGuid();

        await WriteAsync(provider, AuditLog<Guid, Guid>.Create(
            id,
            OccurredAt,
            new AuditActor<Guid>(ActorId, "Somchai", AuditActorType.User),
            "Tenant.Suspend",
            new AuditTarget<Guid>("Tenant", "42", "acme", TenantId),
            AuditResult.Failed,
            errorCode: "Tenant.AlreadySuspended",
            changes: """[{"field":"status"}]""",
            reason: "Unpaid invoice",
            metadata: """{"source":"admin"}""",
            request: new AuditRequestInfo("corr-1", "203.0.113.5", "curl/8")));

        await using var application = CreateApplicationContext<AuditLogConfiguration<Guid, Guid>>();
        var stored = await application.AuditLogs.SingleAsync();

        Assert.Equal(id, stored.Id);
        Assert.Equal(OccurredAt, stored.OccurredAt);
        Assert.Equal(TenantId, stored.TenantId);
        Assert.Equal(ActorId, stored.ActorId);
        Assert.Equal("Somchai", stored.ActorName);
        Assert.Equal(AuditActorType.User, stored.ActorType);
        Assert.Equal("Tenant.Suspend", stored.Action);
        Assert.Equal("Tenant", stored.EntityType);
        Assert.Equal("42", stored.EntityId);
        Assert.Equal("acme", stored.EntityReference);
        Assert.Equal("""[{"field":"status"}]""", stored.Changes);
        Assert.Equal("Unpaid invoice", stored.Reason);
        Assert.Equal(AuditResult.Failed, stored.Result);
        Assert.Equal("Tenant.AlreadySuspended", stored.ErrorCode);
        Assert.Equal("corr-1", stored.CorrelationId);
        Assert.Equal("203.0.113.5", stored.IpAddress);
        Assert.Equal("curl/8", stored.UserAgent);
        Assert.Equal("""{"source":"admin"}""", stored.Metadata);
    }

    [Fact]
    public async Task Write_AfterAFailedWrite_StillStoresTheNextEntry()
    {
        await using var provider = BuildProvider<AuditLogConfiguration<Guid, Guid>>();
        await CreateSchemaAsync<AuditLogConfiguration<Guid, Guid>>();
        var duplicateId = Guid.NewGuid();

        // One writer for all three writes, as within one request: a
        // writer that kept its context would retry the rejected entry.
        await using var scope = provider.CreateAsyncScope();
        var writer = scope.ServiceProvider.GetRequiredService<IAuditLogWriter<Guid, Guid>>();

        await writer.WriteAsync(Entry(duplicateId));
        await Assert.ThrowsAsync<DbUpdateException>(
            async () => await writer.WriteAsync(Entry(duplicateId)));
        await writer.WriteAsync(Entry(Guid.NewGuid()));

        await using var application = CreateApplicationContext<AuditLogConfiguration<Guid, Guid>>();
        Assert.Equal(2, await application.AuditLogs.CountAsync());
    }

    [Fact]
    public async Task DefaultMapping_StoresTheEnumsAsTheirNames()
    {
        await using var provider = BuildProvider<AuditLogConfiguration<Guid, Guid>>();
        await CreateSchemaAsync<AuditLogConfiguration<Guid, Guid>>();

        await WriteAsync(provider, Entry(Guid.NewGuid()));

        Assert.Equal("Success", await ScalarAsync("""SELECT "Result" FROM "AuditLogs" """));
        Assert.Equal("System", await ScalarAsync("""SELECT "ActorType" FROM "AuditLogs" """));
    }

    [Theory]
    [InlineData(nameof(AuditLog<Guid, Guid>.ActorName), 200)]
    [InlineData(nameof(AuditLog<Guid, Guid>.Action), 100)]
    [InlineData(nameof(AuditLog<Guid, Guid>.EntityType), 100)]
    [InlineData(nameof(AuditLog<Guid, Guid>.EntityId), 100)]
    [InlineData(nameof(AuditLog<Guid, Guid>.EntityReference), 300)]
    [InlineData(nameof(AuditLog<Guid, Guid>.Reason), 1000)]
    [InlineData(nameof(AuditLog<Guid, Guid>.ErrorCode), 200)]
    [InlineData(nameof(AuditLog<Guid, Guid>.CorrelationId), 100)]
    [InlineData(nameof(AuditLog<Guid, Guid>.IpAddress), 45)]
    [InlineData(nameof(AuditLog<Guid, Guid>.UserAgent), 500)]
    public void DefaultMapping_SizesEachTextColumnToWhatTheEntityTruncatesTo(
        string property,
        int expectedLength)
    {
        using var application = CreateApplicationContext<AuditLogConfiguration<Guid, Guid>>();
        var entityType = application.Model.FindEntityType(typeof(AuditLog<Guid, Guid>))!;

        Assert.Equal(expectedLength, entityType.FindProperty(property)!.GetMaxLength());
    }

    [Fact]
    public void DefaultMapping_LeavesTheJsonDocumentsUnbounded()
    {
        using var application = CreateApplicationContext<AuditLogConfiguration<Guid, Guid>>();
        var entityType = application.Model.FindEntityType(typeof(AuditLog<Guid, Guid>))!;

        Assert.Null(entityType.FindProperty(nameof(AuditLog<Guid, Guid>.Changes))!.GetMaxLength());
        Assert.Null(entityType.FindProperty(nameof(AuditLog<Guid, Guid>.Metadata))!.GetMaxLength());
    }

    [Fact]
    public void DefaultMapping_IndexesTheUsualLookups()
    {
        using var application = CreateApplicationContext<AuditLogConfiguration<Guid, Guid>>();
        var entityType = application.Model.FindEntityType(typeof(AuditLog<Guid, Guid>))!;

        var indexes = entityType.GetIndexes()
            .Select(index => string.Join("+", index.Properties.Select(property => property.Name)))
            .Order();

        Assert.Equal(["ActorId", "EntityType+EntityId", "OccurredAt", "TenantId"], indexes);
    }

    [Fact]
    public void DefaultMapping_LeavesTheIdToTheApplication()
    {
        using var application = CreateApplicationContext<AuditLogConfiguration<Guid, Guid>>();
        var entityType = application.Model.FindEntityType(typeof(AuditLog<Guid, Guid>))!;

        var id = entityType.FindProperty(nameof(AuditLog<Guid, Guid>.Id))!;

        Assert.True(id.IsPrimaryKey());
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never, id.ValueGenerated);
    }

    [Fact]
    public async Task Write_UsesTheApplicationsOwnConfiguration()
    {
        await using var provider = BuildProvider<RenamedTableConfiguration>();
        await CreateSchemaAsync<RenamedTableConfiguration>();

        await WriteAsync(provider, Entry(Guid.NewGuid()));

        Assert.Equal(1L, await ScalarAsync("""SELECT COUNT(*) FROM "audit_entries" """));
    }

    [Fact]
    public async Task Write_AcceptsAConfigurationThatDoesNotDeriveFromTheDefault()
    {
        await using var provider = BuildProvider<StandaloneConfiguration>();
        await CreateSchemaAsync<StandaloneConfiguration>();

        await WriteAsync(provider, Entry(Guid.NewGuid()));

        Assert.Equal(1L, await ScalarAsync("""SELECT COUNT(*) FROM "own_audit" WHERE "Outcome" = 0"""));
    }

    [Fact]
    public async Task AddEntityFrameworkCoreAuditLog_KeepsAWriterRegisteredEarlier()
    {
        var services = new ServiceCollection();
        services.AddScoped<IAuditLogWriter<Guid, Guid>, RecordingWriter>();
        services.AddEntityFrameworkCoreAuditLog<Guid, Guid>(
            options => options.UseSqlite(_connection));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        Assert.IsType<RecordingWriter>(
            scope.ServiceProvider.GetRequiredService<IAuditLogWriter<Guid, Guid>>());
    }

    [Fact]
    public async Task AddEntityFrameworkCoreAuditLog_KeepsItsContextOutOfTheMigrationTools()
    {
        // dotnet ef lists every context whose options are a service; the
        // writer's context must not make a one-context application pass
        // --context to each command.
        await using var provider = BuildProvider<AuditLogConfiguration<Guid, Guid>>();

        Assert.Empty(provider.GetServices<DbContextOptions>());
    }

    [Fact]
    public async Task Write_LogsThroughTheApplicationsLogging()
    {
        var logging = new RecordingLoggerProvider();
        var services = new ServiceCollection();
        services.AddLogging(builder => builder
            .SetMinimumLevel(LogLevel.Debug)
            .AddProvider(logging));
        services.AddEntityFrameworkCoreAuditLog<Guid, Guid>(
            options => options.UseSqlite(_connection));
        await using var provider = services.BuildServiceProvider();
        await CreateSchemaAsync<AuditLogConfiguration<Guid, Guid>>();

        await WriteAsync(provider, Entry(Guid.NewGuid()));

        Assert.Contains("Microsoft.EntityFrameworkCore.Database.Command", logging.Categories);
    }

    [Fact]
    public async Task Write_StaysOutOfAnAmbientTransactionScope()
    {
        var interceptor = new AmbientTransactionRecorder();
        var services = new ServiceCollection();
        services.AddEntityFrameworkCoreAuditLog<Guid, Guid>(
            options => options.UseSqlite(_connection).AddInterceptors(interceptor));
        await using var provider = services.BuildServiceProvider();
        await CreateSchemaAsync<AuditLogConfiguration<Guid, Guid>>();

        using (new System.Transactions.TransactionScope(
                   System.Transactions.TransactionScopeAsyncFlowOption.Enabled))
        {
            await WriteAsync(provider, Entry(Guid.NewGuid()));
            Assert.NotNull(System.Transactions.Transaction.Current);
        }

        Assert.True(interceptor.Saved);
        Assert.False(interceptor.SawAmbientTransaction);
    }

    private sealed class AmbientTransactionRecorder : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        public bool Saved { get; private set; }

        public bool SawAmbientTransaction { get; private set; }

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Saved = true;
            SawAmbientTransaction |= System.Transactions.Transaction.Current is not null;
            return ValueTask.FromResult(result);
        }
    }

    private static AuditLog<Guid, Guid> Entry(Guid id) =>
        AuditLog<Guid, Guid>.Create(
            id,
            OccurredAt,
            AuditActor<Guid>.System,
            "Tenant.Suspend",
            new AuditTarget<Guid>("Tenant"),
            AuditResult.Success);

    private static async Task WriteAsync(
        ServiceProvider provider,
        AuditLog<Guid, Guid> entry)
    {
        await using var scope = provider.CreateAsyncScope();
        var writer = scope.ServiceProvider.GetRequiredService<IAuditLogWriter<Guid, Guid>>();

        await writer.WriteAsync(entry);
    }

    private ServiceProvider BuildProvider<TConfiguration>()
        where TConfiguration : IEntityTypeConfiguration<AuditLog<Guid, Guid>>, new()
    {
        var services = new ServiceCollection();
        services.AddEntityFrameworkCoreAuditLog<Guid, Guid, TConfiguration>(
            options => options.UseSqlite(_connection));

        return services.BuildServiceProvider();
    }

    private async Task CreateSchemaAsync<TConfiguration>()
        where TConfiguration : IEntityTypeConfiguration<AuditLog<Guid, Guid>>, new()
    {
        await using var application = CreateApplicationContext<TConfiguration>();
        await application.Database.EnsureCreatedAsync();
    }

    private ApplicationContext<TConfiguration> CreateApplicationContext<TConfiguration>()
        where TConfiguration : IEntityTypeConfiguration<AuditLog<Guid, Guid>>, new() =>
        new(new DbContextOptionsBuilder<ApplicationContext<TConfiguration>>()
            .UseSqlite(_connection)
            .Options);

    private async Task<object?> ScalarAsync(string sql)
    {
        await using var command = _connection.CreateCommand();
        command.CommandText = sql;

        return await command.ExecuteScalarAsync();
    }

    /// <summary>
    /// Stands for the application's main context: it applies the
    /// configuration and owns the schema.
    /// </summary>
    private sealed class ApplicationContext<TConfiguration>(
        DbContextOptions<ApplicationContext<TConfiguration>> options)
        : DbContext(options)
        where TConfiguration : IEntityTypeConfiguration<AuditLog<Guid, Guid>>, new()
    {
        public DbSet<AuditLog<Guid, Guid>> AuditLogs => Set<AuditLog<Guid, Guid>>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.ApplyConfiguration(new TConfiguration());
    }

    private sealed class RenamedTableConfiguration : AuditLogConfiguration<Guid, Guid>
    {
        public override void Configure(EntityTypeBuilder<AuditLog<Guid, Guid>> builder)
        {
            base.Configure(builder);
            builder.ToTable("audit_entries");
        }
    }

    /// <summary>
    /// A mapping the application wrote before this package existed.
    /// </summary>
    private sealed class StandaloneConfiguration : IEntityTypeConfiguration<AuditLog<Guid, Guid>>
    {
        public void Configure(EntityTypeBuilder<AuditLog<Guid, Guid>> builder)
        {
            builder.ToTable("own_audit");
            builder.HasKey(entry => entry.Id);
            builder.Property(entry => entry.Result).HasColumnName("Outcome");
        }
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        public ConcurrentDictionary<string, bool> Seen { get; } = new();

        public ICollection<string> Categories => Seen.Keys;

        public ILogger CreateLogger(string categoryName) => new Recorder(categoryName, Seen);

        public void Dispose()
        {
        }

        private sealed class Recorder(string category, ConcurrentDictionary<string, bool> seen) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                seen[category] = true;
        }
    }

    private sealed class RecordingWriter : IAuditLogWriter<Guid, Guid>
    {
        public ValueTask WriteAsync(
            AuditLog<Guid, Guid> entry,
            CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
    }
}
