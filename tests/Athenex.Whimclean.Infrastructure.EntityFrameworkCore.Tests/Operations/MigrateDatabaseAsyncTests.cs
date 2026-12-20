using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Operations;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Tests.Operations;

public sealed class MigrateDatabaseAsyncTests
{
    [Fact]
    public async Task MigrateDatabaseAsync_AppliesPendingMigrationsOnce()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var services = new ServiceCollection();
        services.AddDbContext<MigrationTestDbContext>(options => options
            .UseSqlite(connection)
            // The test migration has no model snapshot.
            .ConfigureWarnings(warnings =>
                warnings.Ignore(RelationalEventId.PendingModelChangesWarning)));
        await using var serviceProvider = services.BuildServiceProvider();

        Assert.Equal(1, await serviceProvider.MigrateDatabaseAsync<MigrationTestDbContext>());
        Assert.Equal(0, await serviceProvider.MigrateDatabaseAsync<MigrationTestDbContext>());

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name = 'Items'";
        Assert.Equal(1L, await command.ExecuteScalarAsync());
    }
}

internal sealed class MigrationTestDbContext(DbContextOptions<MigrationTestDbContext> options)
    : DbContext(options);

[DbContext(typeof(MigrationTestDbContext))]
[Migration("20260101000000_CreateItems")]
internal sealed class CreateItemsMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.CreateTable(
            name: "Items",
            columns: table => new { Id = table.Column<int>(nullable: false) },
            constraints: table => table.PrimaryKey("PK_Items", item => item.Id));
}
