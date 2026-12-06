using System.Linq.Expressions;
using Athenex.Whimclean.Application.Queries;
using Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Queries;
using Microsoft.EntityFrameworkCore;

namespace Athenex.Whimclean.Infrastructure.EntityFrameworkCore.PostgreSQL.Tests.Queries;

public sealed class FilterPredicateTranslationTests
{
    private enum Status
    {
        Active,
        Suspended
    }

    private sealed class Person
    {
        public Guid Id { get; set; }

        public Status Status { get; set; }

        public Guid RoleId { get; set; }

        public int Age { get; set; }
    }

    private sealed class PeopleContext : DbContext
    {
        public DbSet<Person> People => Set<Person>();

        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
            optionsBuilder.UseNpgsql("Host=unused");
    }

    private static Expression<Func<Person, bool>>? PredicateFor(FilterTerm term) =>
        (term.Field, term.Operator) switch
        {
            ("status", FilterOperator.Equal) when EnumFilter.TryParse<Status>(term.Value, out var status) =>
                person => person.Status == status,
            ("role", FilterOperator.Equal) when Guid.TryParse(term.Value, out var roleId) =>
                person => person.RoleId == roleId,
            ("age", FilterOperator.GreaterThanOrEqual) when int.TryParse(term.Value, out var age) =>
                person => person.Age >= age,
            _ => null
        };

    [Fact]
    public void ApplyFilter_TranslatesNestedGroupsToSql()
    {
        var filter = new FilterGroup(
            FilterLogic.And,
            [
                new FilterGroup(
                    FilterLogic.Or,
                    [new FilterTerm("status", "Active"), new FilterTerm("status", "Suspended")]),
                new FilterTerm("role", "6f1c3f6e-2a59-4a8e-9a43-0d0b7a2a1a11"),
                new FilterTerm("age", "18", FilterOperator.GreaterThanOrEqual)
            ]);

        using var context = new PeopleContext();

        var sql = context.People.ApplyFilter(filter, PredicateFor).ToQueryString();

        Assert.Contains("WHERE", sql);
        Assert.Contains(" OR ", sql);
        Assert.Equal(2, sql.Split(" AND ").Length - 1);
        Assert.Contains("\"Status\" = @", sql);
        Assert.Contains("\"RoleId\" = @", sql);
        Assert.Contains("\"Age\" >= @", sql);
    }
}
