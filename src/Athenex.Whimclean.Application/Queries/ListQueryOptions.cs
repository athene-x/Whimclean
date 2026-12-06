namespace Athenex.Whimclean.Application.Queries;

/// <summary>
/// Validated, normalized input for an offset-paginated list query: a
/// trimmed search term, capped sort and filter terms, and a precomputed
/// <see cref="Offset" />. Construct it at the boundary so query handlers
/// can trust every value without re-validating.
/// </summary>
public sealed class ListQueryOptions
{
    /// <summary>Page requested when the caller specifies none.</summary>
    public const int DefaultPage = 1;

    /// <summary>Page size used when the caller specifies none.</summary>
    public const int DefaultSize = 10;

    /// <summary>Largest accepted page size.</summary>
    public const int MaximumSize = 100;

    /// <summary>
    /// Longest accepted search term, in characters after trimming.
    /// </summary>
    public const int MaximumSearchLength = 200;

    /// <summary>Largest accepted number of sort terms per query.</summary>
    public const int MaximumSortTerms = 5;

    /// <summary>Largest accepted number of filters per query.</summary>
    public const int MaximumFilters = 10;

    /// <summary>
    /// Largest accepted number of field comparisons in a
    /// <see cref="Filter" /> expression.
    /// </summary>
    public const int MaximumFilterTerms = 20;

    /// <summary>
    /// Deepest accepted nesting of groups in a <see cref="Filter" />
    /// expression; <c>(a or b) and c</c> has a depth of two.
    /// </summary>
    public const int MaximumFilterDepth = 3;

    private readonly IReadOnlyList<FilterTerm> _filters;

    /// <summary>
    /// Validates and normalizes the raw input: the search term is trimmed
    /// (blank becomes <see langword="null" />), sort and filter sequences
    /// are materialized, and <see cref="Offset" /> is precomputed.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="page" /> or <paramref name="size" /> is less than 1,
    /// <paramref name="size" /> exceeds <see cref="MaximumSize" />, or the
    /// page's offset would overflow the supported pagination range.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The trimmed search term exceeds
    /// <see cref="MaximumSearchLength" /> characters, more than
    /// <see cref="MaximumSortTerms" /> sort terms were supplied, more than
    /// <see cref="MaximumFilters" /> filters were supplied, or a sort or
    /// filter sequence contains a <see langword="null" /> element.
    /// </exception>
    public ListQueryOptions(
        string? searchTerm = null,
        IEnumerable<SortTerm>? sort = null,
        IEnumerable<FilterTerm>? filters = null,
        int page = DefaultPage,
        int size = DefaultSize)
        : this(searchTerm, sort, Conjunction(filters), page, size)
    {
    }

    private ListQueryOptions(
        string? searchTerm,
        IEnumerable<SortTerm>? sort,
        FilterNode? filter,
        int page,
        int size)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, MaximumSize);

        var normalizedSearchTerm = QueryValidation.NormalizeSearchTerm(
            searchTerm,
            nameof(searchTerm));

        var materializedSort = QueryValidation.MaterializeTerms(
            sort,
            MaximumSortTerms,
            "sort terms",
            nameof(sort));

        var offset = ((long)page - 1) * size;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(page),
                "The requested page exceeds the supported pagination range.");
        }

        SearchTerm = normalizedSearchTerm;
        Sort = Array.AsReadOnly(materializedSort);
        Filter = filter;
        _filters = filter is null || filter.HasDisjunction
            ? []
            : Array.AsReadOnly(filter.Terms.ToArray());
        Page = page;
        Size = size;
        Offset = (int)offset;
    }

    /// <summary>
    /// Creates options whose filter is an expression of comparisons
    /// joined by <see cref="FilterLogic.And" /> and
    /// <see cref="FilterLogic.Or" />, normalizing the other values as the
    /// constructor does.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="page" /> or <paramref name="size" /> is less than 1,
    /// <paramref name="size" /> exceeds <see cref="MaximumSize" />, or the
    /// page's offset would overflow the supported pagination range.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// The trimmed search term exceeds
    /// <see cref="MaximumSearchLength" /> characters, more than
    /// <see cref="MaximumSortTerms" /> sort terms were supplied, a sort
    /// sequence contains a <see langword="null" /> element, or
    /// <paramref name="filter" /> holds more than
    /// <see cref="MaximumFilterTerms" /> comparisons or nests deeper than
    /// <see cref="MaximumFilterDepth" />.
    /// </exception>
    public static ListQueryOptions WithFilter(
        string? searchTerm = null,
        IEnumerable<SortTerm>? sort = null,
        FilterNode? filter = null,
        int page = DefaultPage,
        int size = DefaultSize)
    {
        if (filter is not null)
        {
            if (filter.Terms.Count() > MaximumFilterTerms)
            {
                throw new ArgumentException(
                    $"A filter cannot contain more than {MaximumFilterTerms} comparisons.",
                    nameof(filter));
            }

            if (filter.Depth > MaximumFilterDepth)
            {
                throw new ArgumentException(
                    $"A filter cannot nest groups deeper than {MaximumFilterDepth} levels.",
                    nameof(filter));
            }
        }

        return new ListQueryOptions(searchTerm, sort, filter, page, size);
    }

    private static FilterNode? Conjunction(IEnumerable<FilterTerm>? filters)
    {
        var terms = QueryValidation.MaterializeTerms(
            filters,
            MaximumFilters,
            "filters",
            nameof(filters));

        return terms.Length switch
        {
            0 => null,
            1 => terms[0],
            _ => new FilterGroup(FilterLogic.And, terms)
        };
    }

    /// <summary>
    /// Trimmed free-text search term, or <see langword="null" /> when the
    /// caller supplied none (or only whitespace).
    /// </summary>
    public string? SearchTerm { get; }

    /// <summary>
    /// Read-only ordering terms, applied in sequence; at most
    /// <see cref="MaximumSortTerms" />, empty when none were supplied.
    /// </summary>
    public IReadOnlyList<SortTerm> Sort { get; }

    /// <summary>
    /// The whole filter expression, or <see langword="null" /> when the
    /// caller supplied none. A query that supports
    /// <see cref="FilterLogic.Or" /> reads this instead of
    /// <see cref="Filters" />.
    /// </summary>
    public FilterNode? Filter { get; }

    /// <summary>
    /// Read-only filters, all of which a record must satisfy; empty when
    /// none were supplied. Holds every comparison of
    /// <see cref="Filter" /> when that expression only uses
    /// <see cref="FilterLogic.And" />.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// <see cref="Filter" /> uses <see cref="FilterLogic.Or" />, which a
    /// flat list cannot express; read <see cref="Filter" /> instead.
    /// </exception>
    public IReadOnlyList<FilterTerm> Filters =>
        Filter is { HasDisjunction: true }
            ? throw new InvalidOperationException(
                "The filter uses 'or' and cannot be read as a flat list. " +
                "Read Filter and apply it as an expression instead.")
            : _filters;

    /// <summary>One-based requested page; always at least 1.</summary>
    public int Page { get; }

    /// <summary>
    /// Requested page size; between 1 and <see cref="MaximumSize" />.
    /// </summary>
    public int Size { get; }

    /// <summary>
    /// Precomputed number of records to skip:
    /// (<see cref="Page" /> - 1) * <see cref="Size" />.
    /// </summary>
    public int Offset { get; }
}
