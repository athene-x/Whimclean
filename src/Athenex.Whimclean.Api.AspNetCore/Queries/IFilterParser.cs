using System.Diagnostics.CodeAnalysis;
using Athenex.Whimclean.Application.Queries;

namespace Athenex.Whimclean.Api.AspNetCore.Queries;

/// <summary>
/// Turns the raw <c>filter</c> query value into a
/// <see cref="FilterNode" /> expression. The wire syntax lives behind
/// this interface, so the application and infrastructure layers only
/// ever see the expression. <see cref="ODataFilterParser" /> is the
/// default.
/// </summary>
public interface IFilterParser
{
    /// <summary>
    /// Attempts to parse <paramref name="filter" />, returning a
    /// human-readable <paramref name="error" /> on failure. Blank input
    /// succeeds with a <see langword="null" /> <paramref name="node" />.
    /// </summary>
    bool TryParse(
        string? filter,
        out FilterNode? node,
        [NotNullWhen(false)] out string? error);
}
