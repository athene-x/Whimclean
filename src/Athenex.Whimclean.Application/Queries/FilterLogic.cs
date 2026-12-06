namespace Athenex.Whimclean.Application.Queries;

/// <summary>How the children of a <see cref="FilterGroup" /> combine.</summary>
public enum FilterLogic
{
    /// <summary>Every child must match.</summary>
    And = 0,

    /// <summary>At least one child must match.</summary>
    Or = 1
}
