using Athenex.Whimclean.Application.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL.Tests;

public sealed class DependencyInjectionTests
{
    [Fact]
    public void AddPostgreSqlContext_RegistersContextWithoutUnitOfWork()
    {
        var services = new ServiceCollection();
        services.AddPostgreSqlContext<PlainDbContext>(
            "Host=localhost;Database=test;Username=test;Password=test");

        using var serviceProvider = services.BuildServiceProvider();
        using var scope = serviceProvider.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<PlainDbContext>();

        Assert.Equal(
            "Npgsql.EntityFrameworkCore.PostgreSQL",
            context.Database.ProviderName);
        Assert.Null(scope.ServiceProvider.GetService<IUnitOfWork>());
    }

    [Fact]
    public void AddPostgreSqlUnitOfWork_RegistersNpgsqlContextAndUnitOfWork()
    {
        var services = new ServiceCollection();
        services.AddPostgreSqlUnitOfWork<TestDbContext>(
            "Host=localhost;Database=test;Username=test;Password=test");

        using var serviceProvider = services.BuildServiceProvider();
        using var scope = serviceProvider.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<TestDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        Assert.Equal(
            "Npgsql.EntityFrameworkCore.PostgreSQL",
            context.Database.ProviderName);
        Assert.Same(context, unitOfWork);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddPostgreSqlContext_WithoutConnectionString_Throws(string? connectionString)
    {
        var services = new ServiceCollection();

        Assert.ThrowsAny<ArgumentException>(() =>
            services.AddPostgreSqlContext<PlainDbContext>(connectionString!));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddPostgreSqlUnitOfWork_WithoutConnectionString_Throws(string? connectionString)
    {
        var services = new ServiceCollection();

        Assert.ThrowsAny<ArgumentException>(() =>
            services.AddPostgreSqlUnitOfWork<TestDbContext>(connectionString!));
    }

    [Fact]
    public void AddPostgreSqlContext_AppliesThePostgreSqlOptions()
    {
        var services = new ServiceCollection();
        services.AddPostgreSqlContext<PlainDbContext>(
            "Host=localhost;Database=test",
            postgreSql => postgreSql.MigrationsAssembly("Reporting.Migrations"));

        Assert.Equal("Reporting.Migrations", MigrationsAssemblyOf<PlainDbContext>(services));
    }

    [Fact]
    public void AddPostgreSqlUnitOfWork_AppliesThePostgreSqlOptions()
    {
        var services = new ServiceCollection();
        services.AddPostgreSqlUnitOfWork<TestDbContext>(
            "Host=localhost;Database=test",
            postgreSql => postgreSql.MigrationsAssembly("App.Migrations"));

        Assert.Equal("App.Migrations", MigrationsAssemblyOf<TestDbContext>(services));
    }

    private static string? MigrationsAssemblyOf<TContext>(IServiceCollection services)
        where TContext : DbContext
    {
        using var serviceProvider = services.BuildServiceProvider();
        using var scope = serviceProvider.CreateScope();

        var options = scope.ServiceProvider
            .GetRequiredService<TContext>()
            .GetService<IDbContextOptions>();

        return RelationalOptionsExtension.Extract(options).MigrationsAssembly;
    }

    private sealed class TestDbContext(
        DbContextOptions<TestDbContext> options)
        : DbContext(options), IUnitOfWork
    {
        public Task CommitAsync(
            CancellationToken cancellationToken = default) =>
            SaveChangesAsync(cancellationToken);
    }

    private sealed class PlainDbContext(
        DbContextOptions<PlainDbContext> options)
        : DbContext(options);
}
