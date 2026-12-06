using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Athenex.Whimclean.Application.Queries;

namespace Athenex.Whimclean.Api.AspNetCore.Queries;

/// <summary>
/// Parses a subset of the OData <c>$filter</c> grammar:
/// <para>
/// Comparisons <c>field eq value</c> with <c>eq</c>, <c>ne</c>,
/// <c>gt</c>, <c>ge</c>, <c>lt</c> and <c>le</c>; the functions
/// <c>contains(field,'text')</c>, <c>startswith(field,'text')</c> and
/// <c>endswith(field,'text')</c>; <c>and</c>, <c>or</c> and parentheses,
/// where <c>and</c> binds tighter than <c>or</c>.
/// </para>
/// <para>
/// Text values are single-quoted, with <c>''</c> for a quote inside the
/// text. Numbers, <c>true</c>, <c>false</c>, GUIDs, dates
/// (<c>2026-01-31</c>) and date-times (<c>2026-01-31T08:00:00Z</c>) are
/// written bare. Keywords are case-insensitive.
/// </para>
/// <para>
/// <c>in</c>, <c>not</c>, <c>null</c>, arithmetic and every other
/// function are rejected.
/// </para>
/// </summary>
public sealed class ODataFilterParser : IFilterParser
{
    private static readonly FrozenDictionary<string, FilterOperator> Comparisons =
        new Dictionary<string, FilterOperator>
        {
            ["eq"] = FilterOperator.Equal,
            ["ne"] = FilterOperator.NotEqual,
            ["gt"] = FilterOperator.GreaterThan,
            ["ge"] = FilterOperator.GreaterThanOrEqual,
            ["lt"] = FilterOperator.LessThan,
            ["le"] = FilterOperator.LessThanOrEqual
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, FilterOperator> Functions =
        new Dictionary<string, FilterOperator>
        {
            ["contains"] = FilterOperator.Contains,
            ["startswith"] = FilterOperator.StartsWith,
            ["endswith"] = FilterOperator.EndsWith
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly string SupportedComparisons = string.Join(", ", Comparisons.Keys.Order());

    private static readonly string SupportedFunctions = string.Join(", ", Functions.Keys.Order());

    private ODataFilterParser()
    {
    }

    /// <summary>The shared parser; it holds no state.</summary>
    public static ODataFilterParser Instance { get; } = new();

    /// <inheritdoc />
    public bool TryParse(
        string? filter,
        out FilterNode? node,
        [NotNullWhen(false)] out string? error)
    {
        node = null;
        error = null;

        if (string.IsNullOrWhiteSpace(filter))
        {
            return true;
        }

        try
        {
            var reader = new Reader(Tokenize(filter));
            var parsed = ParseOr(reader);

            if (reader.Current.Kind != TokenKind.End)
            {
                throw Invalid(reader.Current, $"unexpected {Describe(reader.Current)}");
            }

            node = parsed;
            return true;
        }
        catch (FilterSyntaxException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private static FilterNode ParseOr(Reader reader)
    {
        var children = new List<FilterNode> { ParseAnd(reader) };

        while (reader.CurrentIsKeyword("or"))
        {
            reader.Advance();
            children.Add(ParseAnd(reader));
        }

        return children.Count == 1 ? children[0] : new FilterGroup(FilterLogic.Or, children);
    }

    private static FilterNode ParseAnd(Reader reader)
    {
        var children = new List<FilterNode> { ParsePrimary(reader) };

        while (reader.CurrentIsKeyword("and"))
        {
            reader.Advance();
            children.Add(ParsePrimary(reader));
        }

        return children.Count == 1 ? children[0] : new FilterGroup(FilterLogic.And, children);
    }

    private static FilterNode ParsePrimary(Reader reader)
    {
        var token = reader.Current;

        if (token.Kind == TokenKind.OpenParenthesis)
        {
            reader.Advance();
            var inner = ParseOr(reader);
            reader.Expect(TokenKind.CloseParenthesis, "')'");
            return inner;
        }

        if (token.Kind != TokenKind.Word)
        {
            throw Invalid(token, $"expected a field name but found {Describe(token)}");
        }

        if (token.Text.Equals("not", StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid(token, "'not' is not supported");
        }

        return reader.Next.Kind == TokenKind.OpenParenthesis
            ? ParseFunction(reader)
            : ParseComparison(reader);
    }

    private static FilterTerm ParseFunction(Reader reader)
    {
        var name = reader.Current;

        if (!Functions.TryGetValue(name.Text, out var @operator))
        {
            throw Invalid(
                name,
                $"function '{name.Text}' is not supported. Supported functions: {SupportedFunctions}");
        }

        reader.Advance();
        reader.Expect(TokenKind.OpenParenthesis, "'('");
        var field = ReadField(reader);
        reader.Expect(TokenKind.Comma, "','");

        var value = reader.Current;

        if (value.Kind != TokenKind.Text)
        {
            throw Invalid(value, $"'{name.Text}' needs a quoted text value");
        }

        RejectEmpty(value);
        reader.Advance();
        reader.Expect(TokenKind.CloseParenthesis, "')'");

        return new FilterTerm(field, value.Text, @operator);
    }

    private static FilterTerm ParseComparison(Reader reader)
    {
        var field = ReadField(reader);
        var operatorToken = reader.Current;

        if (operatorToken.Kind != TokenKind.Word)
        {
            throw Invalid(
                operatorToken,
                $"expected a comparison operator but found {Describe(operatorToken)}");
        }

        if (operatorToken.Text.Equals("in", StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid(operatorToken, "'in' is not supported; join comparisons with 'or' instead");
        }

        if (!Comparisons.TryGetValue(operatorToken.Text, out var @operator))
        {
            throw Invalid(
                operatorToken,
                $"unknown operator '{operatorToken.Text}'. Supported operators: {SupportedComparisons}");
        }

        reader.Advance();
        var value = reader.Current;

        switch (value.Kind)
        {
            case TokenKind.Text:
                RejectEmpty(value);
                break;
            case TokenKind.Word:
                RequireBareLiteral(value);
                break;
            default:
                throw Invalid(value, $"expected a value but found {Describe(value)}");
        }

        reader.Advance();

        return new FilterTerm(field, value.Text, @operator);
    }

    private static string ReadField(Reader reader)
    {
        var token = reader.Current;

        if (token.Kind != TokenKind.Word || !IsFieldName(token.Text))
        {
            throw Invalid(token, $"expected a field name but found {Describe(token)}");
        }

        reader.Advance();
        return token.Text;
    }

    private static bool IsFieldName(string text) =>
        (char.IsAsciiLetter(text[0]) || text[0] == '_') &&
        text.All(character => char.IsAsciiLetterOrDigit(character) || character == '_');

    private static void RejectEmpty(Token value)
    {
        if (value.Text.Length == 0)
        {
            throw Invalid(value, "a value cannot be empty");
        }
    }

    private static void RequireBareLiteral(Token value)
    {
        var text = value.Text;

        if (text.Equals("null", StringComparison.OrdinalIgnoreCase))
        {
            throw Invalid(value, "'null' is not supported");
        }

        var isLiteral =
            text.Equals("true", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("false", StringComparison.OrdinalIgnoreCase) ||
            decimal.TryParse(
                text,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out _) ||
            Guid.TryParseExact(text, "D", out _) ||
            DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
            (text.Contains('T') &&
             DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _));

        if (!isLiteral)
        {
            throw Invalid(value, $"text value '{text}' must be written in single quotes");
        }
    }

    private static List<Token> Tokenize(string filter)
    {
        var tokens = new List<Token>();
        var index = 0;

        while (index < filter.Length)
        {
            var character = filter[index];

            if (char.IsWhiteSpace(character))
            {
                index++;
                continue;
            }

            var position = index + 1;

            switch (character)
            {
                case '(':
                    tokens.Add(new Token(TokenKind.OpenParenthesis, "(", position));
                    index++;
                    break;
                case ')':
                    tokens.Add(new Token(TokenKind.CloseParenthesis, ")", position));
                    index++;
                    break;
                case ',':
                    tokens.Add(new Token(TokenKind.Comma, ",", position));
                    index++;
                    break;
                case '\'':
                    tokens.Add(ReadText(filter, ref index));
                    break;
                default:
                    tokens.Add(ReadWord(filter, ref index));
                    break;
            }
        }

        tokens.Add(new Token(TokenKind.End, string.Empty, filter.Length + 1));
        return tokens;
    }

    private static Token ReadText(string filter, ref int index)
    {
        var position = index + 1;
        var text = new System.Text.StringBuilder();
        index++;

        while (index < filter.Length)
        {
            if (filter[index] != '\'')
            {
                text.Append(filter[index]);
                index++;
                continue;
            }

            if (index + 1 < filter.Length && filter[index + 1] == '\'')
            {
                text.Append('\'');
                index += 2;
                continue;
            }

            index++;
            return new Token(TokenKind.Text, text.ToString(), position);
        }

        throw new FilterSyntaxException(
            $"Filter is invalid at position {position}: the text value is missing its closing quote.");
    }

    private static Token ReadWord(string filter, ref int index)
    {
        var start = index;

        while (index < filter.Length &&
               !char.IsWhiteSpace(filter[index]) &&
               filter[index] is not ('(' or ')' or ',' or '\''))
        {
            index++;
        }

        return new Token(TokenKind.Word, filter[start..index], start + 1);
    }

    private static string Describe(Token token) =>
        token.Kind == TokenKind.End ? "the end of the filter" : $"'{token.Text}'";

    private static FilterSyntaxException Invalid(Token token, string problem) =>
        new($"Filter is invalid at position {token.Position}: {problem}.");

    private enum TokenKind
    {
        Word,
        Text,
        OpenParenthesis,
        CloseParenthesis,
        Comma,
        End
    }

    private readonly record struct Token(TokenKind Kind, string Text, int Position);

    private sealed class Reader(List<Token> tokens)
    {
        private int _index;

        public Token Current => tokens[_index];

        public Token Next => tokens[Math.Min(_index + 1, tokens.Count - 1)];

        public void Advance() => _index = Math.Min(_index + 1, tokens.Count - 1);

        public bool CurrentIsKeyword(string keyword) =>
            Current.Kind == TokenKind.Word &&
            Current.Text.Equals(keyword, StringComparison.OrdinalIgnoreCase);

        public void Expect(TokenKind kind, string description)
        {
            if (Current.Kind != kind)
            {
                throw Invalid(Current, $"expected {description} but found {Describe(Current)}");
            }

            Advance();
        }
    }

    private sealed class FilterSyntaxException(string message) : Exception(message);
}
