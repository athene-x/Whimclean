using Athenex.Whimclean.Application.Queries;
using FluentValidation;

namespace Athenex.Whimclean.Api.AspNetCore.Queries;

/// <summary>
/// Validates the shared list query parameters so that
/// <see cref="ListQueryRequest.ToListQueryOptions" /> cannot throw, and
/// lets each endpoint declare the sort and filter fields it supports.
/// Derive a concrete validator per request type: a Minimal API registers
/// it through <c>AddApiValidatorsFromAssembly</c> and runs it with the
/// <c>WithRequestValidation</c> endpoint filter; FastEndpoints discovers
/// it as the request DTO's validator.
/// </summary>
/// <typeparam name="TRequest">Request type being validated.</typeparam>
public abstract class ListQueryRequestValidator<TRequest> : AbstractValidator<TRequest>
    where TRequest : ListQueryRequest
{
    private static readonly FilterOperator[] DefaultFilterOperators =
        [FilterOperator.Equal, FilterOperator.In];

    private readonly Dictionary<string, FilterFieldRule> _filterFields =
        new(StringComparer.Ordinal);

    private readonly List<HashSet<string>> _orFieldSets = [];

    private HashSet<string>? _sortFields;

    private const string FilterExpressionNotAllowedError =
        "This endpoint does not accept a filter expression.";

    /// <summary>
    /// Registers the rules every list request must satisfy: search term
    /// length, page and size ranges, and well-formed sort and filter
    /// values. Field allow-lists are added by the derived validator
    /// through <see cref="AllowSortFields" /> and
    /// <see cref="AllowFilterField(string, FilterOperator[])" />.
    /// </summary>
    protected ListQueryRequestValidator()
    {
        RuleFor(request => request.SearchTerm)
            .MaximumLength(ListQueryOptions.MaximumSearchLength);

        RuleFor(request => request.Page)
            .GreaterThanOrEqualTo(1);

        RuleFor(request => request.Size)
            .InclusiveBetween(1, ListQueryOptions.MaximumSize);

        RuleFor(request => request.Sort)
            .Custom((sort, context) =>
            {
                if (!ListQueryParser.TryParseSort(sort, out var terms, out var error))
                {
                    context.AddFailure(error);
                    return;
                }

                if (_sortFields is null)
                {
                    return;
                }

                foreach (var term in terms.Where(term => !_sortFields.Contains(term.Field)))
                {
                    context.AddFailure($"Sort field '{term.Field}' is not supported.");
                }
            });

        RuleFor(request => request.Filters)
            .Must(filters => filters is null || filters.Length <= ListQueryOptions.MaximumFilters)
            .WithMessage($"At most {ListQueryOptions.MaximumFilters} filters can be supplied.");

        RuleForEach(request => request.Filters)
            .Custom((filter, context) =>
            {
                if (!ListQueryParser.TryParseFilter(filter, out var term, out var error))
                {
                    context.AddFailure(error);
                    return;
                }

                ValidateTerm(term, context);
            });

        RuleFor(request => request.Filter)
            .Custom((filter, context) =>
            {
                if (string.IsNullOrWhiteSpace(filter))
                {
                    return;
                }

                var request = context.InstanceToValidate;

                if (request.Filters is { Length: > 0 })
                {
                    context.AddFailure(ListQueryParser.BothFilterFormsError);
                    return;
                }

                if (!ListQueryParser.TryParseFilterExpression(
                        filter,
                        request.GetFilterParser(),
                        out var node,
                        out var error))
                {
                    context.AddFailure(error);
                    return;
                }

                if (node is null)
                {
                    return;
                }

                // Fails closed: a query applies the expression with
                // ApplyFilter, which throws for a comparison it does not
                // know, so an endpoint must name the fields it accepts.
                if (_filterFields.Count == 0)
                {
                    context.AddFailure(FilterExpressionNotAllowedError);
                    return;
                }

                foreach (var term in node.Terms)
                {
                    ValidateTerm(term, context);
                }

                ValidateDisjunctions(node, context);
            });
    }

    private void ValidateTerm(FilterTerm term, ValidationContext<TRequest> context)
    {
        if (_filterFields.Count == 0)
        {
            return;
        }

        if (!_filterFields.TryGetValue(term.Field, out var rule))
        {
            context.AddFailure($"Filter field '{term.Field}' is not supported.");
            return;
        }

        if (!rule.Operators.Contains(term.Operator))
        {
            context.AddFailure(
                $"Filter operator '{term.Operator}' is not supported for field '{term.Field}'.");
            return;
        }

        foreach (var value in term.Values.Where(value => !rule.IsValidValue(value)))
        {
            context.AddFailure(
                $"Filter value '{value}' is not valid for field '{term.Field}'.");
        }
    }

    private void ValidateDisjunctions(FilterNode node, ValidationContext<TRequest> context)
    {
        if (node is not FilterGroup group)
        {
            return;
        }

        if (group.Logic == FilterLogic.Or)
        {
            var fields = group.Terms
                .Select(term => term.Field)
                .ToHashSet(StringComparer.Ordinal);

            if (!_orFieldSets.Exists(allowed => fields.IsSubsetOf(allowed)))
            {
                var names = string.Join(", ", fields.Order(StringComparer.Ordinal).Select(field => $"'{field}'"));
                context.AddFailure($"Filter cannot join {names} with 'or'.");
                return;
            }
        }

        foreach (var child in group.Children)
        {
            ValidateDisjunctions(child, context);
        }
    }

    /// <summary>
    /// Lets a <see cref="ListQueryRequest.Filter" /> expression join
    /// comparisons of the same field with <c>or</c>, for each of
    /// <paramref name="fields" />: <c>status eq 'A' or status eq 'B'</c>.
    /// Without a call every <c>or</c> is rejected. The fields must also be
    /// allowed with <see cref="AllowFilterField(string, FilterOperator[])" />:
    /// without an allowed field every expression is rejected. The query
    /// must then read <see cref="ListQueryOptions.Filter" /> rather than
    /// <see cref="ListQueryOptions.Filters" />.
    /// </summary>
    protected void AllowOrWithin(params string[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);

        foreach (var field in fields)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(field, nameof(fields));
            _orFieldSets.Add(new HashSet<string>(StringComparer.Ordinal) { field });
        }
    }

    /// <summary>
    /// Lets a <see cref="ListQueryRequest.Filter" /> expression join
    /// comparisons of any of <paramref name="fields" /> with <c>or</c>,
    /// across those fields and within each:
    /// <c>assignee eq 1 or leader eq 1</c>. An <c>or</c> that reaches a
    /// field outside the set is still rejected. The fields must also be
    /// allowed with <see cref="AllowFilterField(string, FilterOperator[])" />:
    /// without an allowed field every expression is rejected. The query
    /// must then read <see cref="ListQueryOptions.Filter" /> rather than
    /// <see cref="ListQueryOptions.Filters" />.
    /// </summary>
    protected void AllowOrAcross(params string[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);

        if (fields.Length < 2)
        {
            throw new ArgumentException(
                "At least two fields are required.",
                nameof(fields));
        }

        foreach (var field in fields)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(field, nameof(fields));
        }

        _orFieldSets.Add(new HashSet<string>(fields, StringComparer.Ordinal));
    }

    /// <summary>
    /// Restricts <see cref="ListQueryRequest.Sort" /> to the given field
    /// names (ordinal comparison). Without a call every field name is
    /// accepted and silently ignored by the query.
    /// </summary>
    protected void AllowSortFields(params string[] fields)
    {
        ArgumentNullException.ThrowIfNull(fields);

        _sortFields ??= new HashSet<string>(StringComparer.Ordinal);
        _sortFields.UnionWith(fields);
    }

    /// <summary>
    /// Allows <paramref name="field" /> in
    /// <see cref="ListQueryRequest.Filters" /> and
    /// <see cref="ListQueryRequest.Filter" /> with the given operators
    /// (<see cref="FilterOperator.Equal" /> and
    /// <see cref="FilterOperator.In" /> when none are given) and any
    /// value. Once any filter field is allowed, filters naming other
    /// fields are rejected. Until a field is allowed, every
    /// <see cref="ListQueryRequest.Filter" /> expression is rejected, while
    /// <see cref="ListQueryRequest.Filters" /> accepts any field.
    /// </summary>
    protected void AllowFilterField(string field, params FilterOperator[] operators) =>
        AllowFilterField(field, _ => true, operators);

    /// <summary>
    /// Allows <paramref name="field" /> in
    /// <see cref="ListQueryRequest.Filters" /> with the given operators
    /// (<see cref="FilterOperator.Equal" /> and
    /// <see cref="FilterOperator.In" /> when none are given), accepting
    /// only values for which <paramref name="isValidValue" /> returns
    /// <see langword="true" />.
    /// </summary>
    protected void AllowFilterField(
        string field,
        Func<string, bool> isValidValue,
        params FilterOperator[] operators)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        ArgumentNullException.ThrowIfNull(isValidValue);
        ArgumentNullException.ThrowIfNull(operators);

        _filterFields[field] = new FilterFieldRule(
            operators.Length == 0 ? DefaultFilterOperators : operators,
            isValidValue);
    }

    /// <summary>
    /// Allows <paramref name="field" /> with values that name a member of
    /// <typeparamref name="TEnum" /> (case-insensitive), with the given
    /// operators (<see cref="FilterOperator.Equal" /> and
    /// <see cref="FilterOperator.In" /> when none are given).
    /// </summary>
    protected void AllowEnumFilterField<TEnum>(string field, params FilterOperator[] operators)
        where TEnum : struct, Enum =>
        AllowFilterField(
            field,
            value => EnumFilter.TryParse<TEnum>(value, out _),
            operators);

    private sealed record FilterFieldRule(
        IReadOnlyCollection<FilterOperator> Operators,
        Func<string, bool> IsValidValue);
}
