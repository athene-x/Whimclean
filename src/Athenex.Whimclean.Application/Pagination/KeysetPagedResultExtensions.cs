namespace Athenex.Whimclean.Application.Pagination;

/// <summary>
/// Projection helpers for <see cref="KeysetPagedResult{T, TKey}" />.
/// </summary>
public static class KeysetPagedResultExtensions
{
    /// <summary>
    /// Projects every item of the page with <paramref name="map" />,
    /// keeping the page size and, when there is a next page, its key;
    /// typically used to turn persistence projections into API response
    /// models.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="page" /> or <paramref name="map" /> is
    /// <see langword="null" />.
    /// </exception>
    public static KeysetPagedResult<TResult, TKey> Map<T, TKey, TResult>(
        this KeysetPagedResult<T, TKey> page,
        Func<T, TResult> map)
        where T : notnull
        where TKey : notnull
        where TResult : notnull
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(map);

        var items = page.Items.Select(map);

        return page.HasNextPage
            ? new KeysetPagedResult<TResult, TKey>(items, page.Size, page.NextKey)
            : new KeysetPagedResult<TResult, TKey>(items, page.Size);
    }
}
