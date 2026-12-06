namespace Athenex.Whimclean.Application.Queries;

/// <summary>
/// One node of a filter expression: either a single field comparison
/// (<see cref="FilterTerm" />) or a group of nodes joined by
/// <see cref="FilterLogic.And" /> or <see cref="FilterLogic.Or" />
/// (<see cref="FilterGroup" />).
/// </summary>
public abstract record FilterNode
{
    private protected FilterNode()
    {
    }

    /// <summary>
    /// Every field comparison under this node, in source order.
    /// </summary>
    public abstract IEnumerable<FilterTerm> Terms { get; }

    /// <summary>
    /// Number of nested groups under this node: zero for a single
    /// comparison, one for a group of comparisons.
    /// </summary>
    public abstract int Depth { get; }

    /// <summary>
    /// Whether any group under this node uses <see cref="FilterLogic.Or" />.
    /// </summary>
    public abstract bool HasDisjunction { get; }
}
