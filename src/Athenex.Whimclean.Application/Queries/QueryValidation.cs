namespace Athenex.Whimclean.Application.Queries;

/// <summary>
/// Shared boundary validation for <see cref="ListQueryOptions" /> and
/// <see cref="FacetQueryOptions" />, keeping their normalization and
/// filter rules identical.
/// </summary>
internal static class QueryValidation
{
    internal static string? NormalizeSearchTerm(
        string? searchTerm,
        string parameterName)
    {
        var normalized = string.IsNullOrWhiteSpace(searchTerm)
            ? null
            : searchTerm.Trim();

        if (normalized?.Length > ListQueryOptions.MaximumSearchLength)
        {
            throw new ArgumentException(
                $"The search term cannot exceed " +
                $"{ListQueryOptions.MaximumSearchLength} characters.",
                parameterName);
        }

        return normalized;
    }

    internal static FilterNode? Conjunction(
        IEnumerable<FilterTerm>? filters,
        string parameterName)
    {
        var terms = MaterializeTerms(
            filters,
            ListQueryOptions.MaximumFilters,
            "filters",
            parameterName);

        return terms.Length switch
        {
            0 => null,
            1 => terms[0],
            _ => new FilterGroup(FilterLogic.And, terms)
        };
    }

    internal static void ValidateFilterExpression(
        FilterNode? filter,
        string parameterName)
    {
        if (filter is null)
        {
            return;
        }

        if (filter.Terms.Count() > ListQueryOptions.MaximumFilterTerms)
        {
            throw new ArgumentException(
                $"A filter cannot contain more than {ListQueryOptions.MaximumFilterTerms} comparisons.",
                parameterName);
        }

        if (filter.Depth > ListQueryOptions.MaximumFilterDepth)
        {
            throw new ArgumentException(
                $"A filter cannot nest groups deeper than {ListQueryOptions.MaximumFilterDepth} levels.",
                parameterName);
        }
    }

    internal static IReadOnlyList<FilterTerm> FlattenConjunction(FilterNode? filter) =>
        filter is null || filter.HasDisjunction
            ? []
            : Array.AsReadOnly(filter.Terms.ToArray());

    internal static InvalidOperationException DisjunctionAsList() =>
        new("The filter uses 'or' and cannot be read as a flat list. " +
            "Read Filter and apply it as an expression instead.");

    internal static T[] MaterializeTerms<T>(
        IEnumerable<T>? terms,
        int maximum,
        string description,
        string parameterName)
        where T : class
    {
        var materialized = terms?.ToArray() ?? [];

        if (materialized.Length > maximum)
        {
            throw new ArgumentException(
                $"A query cannot contain more than {maximum} {description}.",
                parameterName);
        }

        if (Array.Exists(materialized, term => term is null))
        {
            throw new ArgumentException(
                $"The {description} cannot contain a null element.",
                parameterName);
        }

        return materialized;
    }
}
