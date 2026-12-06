namespace Athenex.Whimclean.Application.Queries;

/// <summary>
/// Two or more filter nodes joined by one <see cref="FilterLogic" />.
/// A child group with the same logic is merged into its parent, so
/// <c>a and (b and c)</c> and <c>a and b and c</c> are the same group.
/// </summary>
public sealed record FilterGroup : FilterNode
{
    /// <summary>
    /// Creates a group of <paramref name="children" /> joined by
    /// <paramref name="logic" />.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="children" /> is <see langword="null" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="children" /> holds fewer than two nodes or a
    /// <see langword="null" /> element.
    /// </exception>
    public FilterGroup(FilterLogic logic, IEnumerable<FilterNode> children)
    {
        ArgumentNullException.ThrowIfNull(children);

        var flattened = new List<FilterNode>();

        foreach (var child in children)
        {
            if (child is null)
            {
                throw new ArgumentException(
                    "The children cannot contain a null element.",
                    nameof(children));
            }

            if (child is FilterGroup group && group.Logic == logic)
            {
                flattened.AddRange(group.Children);
            }
            else
            {
                flattened.Add(child);
            }
        }

        if (flattened.Count < 2)
        {
            throw new ArgumentException(
                "A filter group must contain at least two nodes.",
                nameof(children));
        }

        Logic = logic;
        Children = flattened.AsReadOnly();
    }

    /// <summary>How <see cref="Children" /> combine.</summary>
    public FilterLogic Logic { get; }

    /// <summary>
    /// The joined nodes, at least two; none is a group with the same
    /// <see cref="Logic" />.
    /// </summary>
    public IReadOnlyList<FilterNode> Children { get; }

    /// <inheritdoc />
    public override IEnumerable<FilterTerm> Terms =>
        Children.SelectMany(child => child.Terms);

    /// <inheritdoc />
    public override int Depth => 1 + Children.Max(child => child.Depth);

    /// <inheritdoc />
    public override bool HasDisjunction =>
        Logic == FilterLogic.Or || Children.Any(child => child.HasDisjunction);

    /// <summary>
    /// Compares by logic and child sequence, replacing the generated
    /// record equality that would compare the children list by reference.
    /// </summary>
    public bool Equals(FilterGroup? other) =>
        other is not null &&
        Logic == other.Logic &&
        Children.SequenceEqual(other.Children);

    /// <summary>
    /// Hashes the logic and child sequence, consistent with
    /// <see cref="Equals(FilterGroup)" />.
    /// </summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Logic);

        foreach (var child in Children)
        {
            hash.Add(child);
        }

        return hash.ToHashCode();
    }
}
