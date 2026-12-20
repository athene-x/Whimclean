namespace Athenex.Whimclean.Application.Queries;

/// <summary>
/// Validated, normalized input for computing the distinct values (a facet)
/// of one field under the same search and filter constraints as a list
/// query. Limits mirror <see cref="ListQueryOptions" />; the number of
/// values returned is bounded by <see cref="Limit" />. Build it with
/// <see cref="WithFilter" /> to pass the same filter expression a list
/// query uses, including <see cref="FilterLogic.Or" />.
/// </summary>
public sealed class FacetQueryOptions
{
    /// <summary>
    /// Number of facet values returned when the caller specifies no limit.
    /// </summary>
    public const int DefaultLimit = 100;

    /// <summary>Largest accepted facet value limit.</summary>
    public const int MaximumLimit = 1000;

    private readonly IReadOnlyList<FilterTerm> _filters;

    /// <summary>
    /// Validates and normalizes the raw input: field and search term are
    /// trimmed, a blank search term becomes <see langword="null" />, and
    /// filters are materialized.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="field" /> is <see langword="null" /> or whitespace,
    /// the trimmed search term exceeds
    /// <see cref="ListQueryOptions.MaximumSearchLength" /> characters, more
    /// than <see cref="ListQueryOptions.MaximumFilters" /> filters were
    /// supplied, or <paramref name="filters" /> contains a
    /// <see langword="null" /> element.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="limit" /> is less than 1 or exceeds
    /// <see cref="MaximumLimit" />.
    /// </exception>
    public FacetQueryOptions(
        string field,
        string? searchTerm = null,
        SortDirection direction = SortDirection.Ascending,
        IEnumerable<FilterTerm>? filters = null,
        int limit = DefaultLimit)
        : this(
            field,
            searchTerm,
            direction,
            QueryValidation.Conjunction(filters, nameof(filters)),
            limit)
    {
    }

    private FacetQueryOptions(
        string field,
        string? searchTerm,
        SortDirection direction,
        FilterNode? filter,
        int limit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, MaximumLimit);

        Field = field.Trim();
        SearchTerm = QueryValidation.NormalizeSearchTerm(
            searchTerm,
            nameof(searchTerm));
        Filter = filter;
        _filters = QueryValidation.FlattenConjunction(filter);
        Direction = direction;
        Limit = limit;
    }

    /// <summary>
    /// Creates options whose filter is an expression of comparisons
    /// joined by <see cref="FilterLogic.And" /> and
    /// <see cref="FilterLogic.Or" />, with the same limits as
    /// <see cref="ListQueryOptions.WithFilter" />, normalizing the other
    /// values as the constructor does.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// <paramref name="field" /> is <see langword="null" /> or whitespace,
    /// the trimmed search term exceeds
    /// <see cref="ListQueryOptions.MaximumSearchLength" /> characters, or
    /// <paramref name="filter" /> holds more than
    /// <see cref="ListQueryOptions.MaximumFilterTerms" /> comparisons or
    /// nests deeper than <see cref="ListQueryOptions.MaximumFilterDepth" />.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="limit" /> is less than 1 or exceeds
    /// <see cref="MaximumLimit" />.
    /// </exception>
    public static FacetQueryOptions WithFilter(
        string field,
        string? searchTerm = null,
        SortDirection direction = SortDirection.Ascending,
        FilterNode? filter = null,
        int limit = DefaultLimit)
    {
        QueryValidation.ValidateFilterExpression(filter, nameof(filter));

        return new FacetQueryOptions(field, searchTerm, direction, filter, limit);
    }

    /// <summary>
    /// Trimmed name of the field whose distinct values are requested.
    /// </summary>
    public string Field { get; }

    /// <summary>
    /// Trimmed search text constraining the records the facet is computed
    /// over, or <see langword="null" /> when none was supplied.
    /// </summary>
    public string? SearchTerm { get; }

    /// <summary>
    /// The whole filter expression constraining the records the facet is
    /// computed over, or <see langword="null" /> when none was supplied.
    /// A query that supports <see cref="FilterLogic.Or" /> reads this
    /// instead of <see cref="Filters" />.
    /// </summary>
    public FilterNode? Filter { get; }

    /// <summary>
    /// Read-only filters constraining the records the facet is computed
    /// over, all of which a record must satisfy; empty when none were
    /// supplied. Holds every comparison of <see cref="Filter" /> when
    /// that expression only uses <see cref="FilterLogic.And" />.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// <see cref="Filter" /> uses <see cref="FilterLogic.Or" />, which a
    /// flat list cannot express; read <see cref="Filter" /> instead.
    /// </exception>
    public IReadOnlyList<FilterTerm> Filters =>
        Filter is { HasDisjunction: true }
            ? throw QueryValidation.DisjunctionAsList()
            : _filters;

    /// <summary>
    /// Order the facet values are returned in; ascending by default.
    /// </summary>
    public SortDirection Direction { get; }

    /// <summary>
    /// Largest number of distinct values the query may return; between 1
    /// and <see cref="MaximumLimit" />, <see cref="DefaultLimit" /> unless
    /// specified otherwise.
    /// </summary>
    public int Limit { get; }
}
