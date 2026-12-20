using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL.Queries;
using Microsoft.EntityFrameworkCore;

namespace Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL.Tests.Queries;

public sealed class PostgreSqlSearchQueryableExtensionsTests
{
    private sealed record Person(string Name, string? Email);

    private sealed class Customer
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = "";

        public string? Email { get; set; }
    }

    private sealed class CustomerContext : DbContext
    {
        public DbSet<Customer> Customers => Set<Customer>();

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
            optionsBuilder.UseNpgsql("Host=unused");
    }

    [Fact]
    public void SearchILike_TranslatesToAParameterizedILikeWithAnEscapeClause()
    {
        using var context = new CustomerContext();

        var sql = context.Customers
            .SearchILike("50%", customer => customer.Name, customer => customer.Email)
            .ToQueryString();

        // ToQueryString lists the parameter values first; the statement
        // itself must reference the pattern only as a parameter.
        var statement = sql[sql.IndexOf("SELECT", StringComparison.Ordinal)..];

        Assert.Equal(2, statement.Split(" ILIKE @").Length - 1);
        Assert.Equal(2, statement.Split(@" ESCAPE '\'").Length - 1);
        Assert.Contains(" OR ", statement);
        Assert.DoesNotContain("50", statement);
        Assert.Contains(@"'%50\%%'", sql);
    }

    [Fact]
    public void SearchILike_BuildsAnILikePredicatePerField()
    {
        var query = new[] { new Person("a", null) }.AsQueryable();

        var expression = query
            .SearchILike("50%", person => person.Name, person => person.Email)
            .Expression
            .ToString();

        Assert.Equal(2, expression.Split("ILike").Length - 1);
        Assert.Contains("OrElse", expression);

        // The pattern is captured, not inlined, so the provider sends it as
        // a parameter and reuses the compiled query across search terms.
        Assert.DoesNotContain("%50", expression);
    }

    [Fact]
    public void SearchILike_WithNullTerm_LeavesQueryUnchanged()
    {
        var query = new[] { new Person("a", null) }.AsQueryable();

        Assert.Same(query, query.SearchILike(null, person => person.Name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("example")]
    public void SearchILike_WithoutFields_ThrowsWhateverTheTerm(string? searchTerm)
    {
        var query = new[] { new Person("a", null) }.AsQueryable();

        Assert.Throws<ArgumentException>(() => query.SearchILike(searchTerm));
    }
}
