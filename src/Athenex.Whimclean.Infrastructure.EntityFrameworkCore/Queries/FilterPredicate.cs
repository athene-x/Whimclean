using System.Linq.Expressions;
using Athenex.Whimclean.Application.Queries;

namespace Athenex.Whimclean.Infrastructure.EntityFrameworkCore.Queries;

/// <summary>
/// Composes a store-translatable predicate from a
/// <see cref="FilterNode" /> expression, joining the predicate of each
/// comparison with <c>&amp;&amp;</c> and <c>||</c> as its groups say.
/// </summary>
public static class FilterPredicate
{
    /// <summary>
    /// Builds one predicate for <paramref name="filter" />, asking
    /// <paramref name="predicateFor" /> for the predicate of each
    /// comparison. The predicates are inlined over a single parameter, so
    /// the result contains no invocation nodes and translates like a
    /// hand-written lambda.
    /// </summary>
    /// <param name="filter">The expression to translate.</param>
    /// <param name="predicateFor">
    /// Returns the predicate of one comparison, or
    /// <see langword="null" /> when the query does not know its field,
    /// operator or value.
    /// </param>
    /// <exception cref="ArgumentNullException">
    /// Any argument is <see langword="null" />.
    /// </exception>
    /// <exception cref="NotSupportedException">
    /// <paramref name="predicateFor" /> returned <see langword="null" />
    /// for a comparison. Dropping it would change what an <c>or</c>
    /// matches, so the request validator must reject it first.
    /// </exception>
    public static Expression<Func<T, bool>> Build<T>(
        FilterNode filter,
        Func<FilterTerm, Expression<Func<T, bool>>?> predicateFor)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(predicateFor);

        var parameter = Expression.Parameter(typeof(T), "entity");

        return Expression.Lambda<Func<T, bool>>(
            BuildBody(filter, predicateFor, parameter),
            parameter);
    }

    private static Expression BuildBody<T>(
        FilterNode node,
        Func<FilterTerm, Expression<Func<T, bool>>?> predicateFor,
        ParameterExpression parameter)
    {
        if (node is FilterTerm term)
        {
            var predicate = predicateFor(term) ?? throw new NotSupportedException(
                $"The query does not support filter '{term.Field}' with operator " +
                $"'{term.Operator}' and value '{term.Value}'.");

            return new ParameterReplacer(predicate.Parameters[0], parameter).Visit(predicate.Body);
        }

        var group = (FilterGroup)node;

        return group.Children
            .Select(child => BuildBody(child, predicateFor, parameter))
            .Aggregate(group.Logic == FilterLogic.Or
                ? Expression.OrElse
                : (Func<Expression, Expression, Expression>)Expression.AndAlso);
    }

    private sealed class ParameterReplacer(ParameterExpression source, ParameterExpression target)
        : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == source ? target : base.VisitParameter(node);
    }
}
