using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace KillMutants.Mutations.Mutators;

/// <summary>
/// Swaps a call that picks a side, a case or a direction for the one that picks the other -
/// <c>path.StartsWith(p)</c> becomes <c>path.EndsWith(p)</c>, <c>ToUpperInvariant</c> becomes
/// <c>ToLowerInvariant</c> - when the counterpart is a twin of the method called. DEC0033.
/// </summary>
/// <remarks>
/// <para>
/// The pairs are Stryker.NET's string mutator's twelve swaps, with <c>IndexOfAny</c> ↔
/// <c>LastIndexOfAny</c>, which has the same shape. A test whose input does not tell the two sides
/// apart passes either way, and that is a missing test rather than an equivalent mutant: measured on
/// four repositories for #79, the survivors were a <c>TrimEnd('.')</c> never fed a leading dot, a
/// <c>PadRight</c> alignment never asserted, an <c>EndsWith(separator)</c> guarding a sibling
/// directory such as <c>out-evil</c>.
/// </para>
/// <para>
/// Under the twin rule rather than Stryker's restriction to <c>string</c> (see
/// <see cref="TwinSwap"/>): the same measurement reached a list's <c>IndexOf</c> and a culture
/// probe <c>TextInfo.ToLower('I')</c>, and the family is named for what it mostly reaches, not for
/// a limit.
/// </para>
/// <para>
/// An index search over the whole sequence read only as a presence test is left out -
/// <c>s.IndexOf(c) &gt;= 0</c>, <c>&lt; 0</c>, <c>!= -1</c> and their kin. A first occurrence and a last one exist together, so
/// the swap cannot change the answer: 20 of the 24 equivalents of that measurement were this shape,
/// and Stryker, which filters nothing, keeps the family off by default instead. <c>== 0</c> and
/// <c>&gt; 0</c> ask <em>where</em> the element is, and are swapped.
/// </para>
/// </remarks>
internal sealed class StringMethodMutator : IMutator
{
    private static readonly Dictionary<string, string[]> Counterparts = TwinSwap.BothWays(
        ("StartsWith", "EndsWith"),
        ("TrimStart", "TrimEnd"),
        ("ToUpper", "ToLower"),
        ("ToUpperInvariant", "ToLowerInvariant"),
        ("PadLeft", "PadRight"),
        ("IndexOf", "LastIndexOf"),
        ("IndexOfAny", "LastIndexOfAny"));

    /// <inheritdoc />
    public MutatorName Name { get; } = MutatorName.Create("StringMethod");

    /// <inheritdoc />
    public IEnumerable<MutationCandidate> Mutate(SyntaxNode node, SemanticModel semanticModel)
    {
        ArgumentNullException.ThrowIfNull(semanticModel);

        if (!TwinSwap.IsACall(
                node, semanticModel, Counterparts.ContainsKey, out InvocationExpressionSyntax invocation,
                out IMethodSymbol called))
        {
            return [];
        }

        string name = TwinSwap.NameOf(invocation);

        if (name.Contains("IndexOf", StringComparison.Ordinal) &&
            !IsBounded(called) &&
            IsReadAsPresence(invocation, semanticModel))
        {
            return [];
        }

        return TwinSwap.Swap(Name, invocation, called, Counterparts[name], semanticModel);
    }

    /// <summary>
    /// True when the search starts from a given index or covers a given count, which the two
    /// directions read differently: <c>IndexOf('a', 1)</c> looks from 1 to the end and
    /// <c>LastIndexOf('a', 1)</c> from 1 back to the start, so <c>"ab"</c> has an <c>a</c> for one and
    /// not for the other, and a presence test can tell them apart (review of #139).
    /// </summary>
    private static bool IsBounded(IMethodSymbol called) =>
        called.OriginalDefinition.Parameters.Any(parameter => parameter.Name is "startIndex" or "index" or "count");

    /// <summary>
    /// True when the index <paramref name="call"/> returns is only compared in a way that tells found
    /// from not found: <c>&gt;= 0</c>, <c>&lt; 0</c>, <c>&gt; -1</c>, <c>&lt;= -1</c>, <c>== -1</c>,
    /// <c>!= -1</c>, written either way round or as an <c>is</c> pattern.
    /// </summary>
    private static bool IsReadAsPresence(InvocationExpressionSyntax call, SemanticModel semanticModel)
    {
        SyntaxNode read = call;

        while (read.Parent is ParenthesizedExpressionSyntax parenthesized)
        {
            read = parenthesized;
        }

        switch (read.Parent)
        {
            case BinaryExpressionSyntax comparison when comparison.Left == read:
                return IsPresence(comparison.Kind(), Constant(comparison.Right, semanticModel));

            case BinaryExpressionSyntax comparison when comparison.Right == read:
                return IsPresence(Mirrored(comparison.Kind()), Constant(comparison.Left, semanticModel));

            case IsPatternExpressionSyntax test when test.Expression == read:
                return IsPresence(test.Pattern, semanticModel);

            default:
                return false;
        }
    }

    private static bool IsPresence(PatternSyntax pattern, SemanticModel semanticModel) => pattern switch
    {
        ParenthesizedPatternSyntax inner => IsPresence(inner.Pattern, semanticModel),
        ConstantPatternSyntax constant =>
            IsPresence(SyntaxKind.EqualsExpression, Constant(constant.Expression, semanticModel)),
        UnaryPatternSyntax { Pattern: ConstantPatternSyntax constant } =>
            IsPresence(SyntaxKind.NotEqualsExpression, Constant(constant.Expression, semanticModel)),
        RelationalPatternSyntax relational =>
            IsPresence(Comparison(relational.OperatorToken.Kind()), Constant(relational.Expression, semanticModel)),
        _ => false,
    };

    private static bool IsPresence(SyntaxKind comparison, long? constant) => (comparison, constant) switch
    {
        (SyntaxKind.GreaterThanOrEqualExpression or SyntaxKind.LessThanExpression, 0) => true,
        (SyntaxKind.GreaterThanExpression or SyntaxKind.LessThanOrEqualExpression
            or SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression, -1) => true,
        _ => false,
    };

    /// <summary>The comparison read from the other side: <c>0 &lt;= i</c> is <c>i &gt;= 0</c>.</summary>
    private static SyntaxKind Mirrored(SyntaxKind comparison) => comparison switch
    {
        SyntaxKind.LessThanExpression => SyntaxKind.GreaterThanExpression,
        SyntaxKind.LessThanOrEqualExpression => SyntaxKind.GreaterThanOrEqualExpression,
        SyntaxKind.GreaterThanExpression => SyntaxKind.LessThanExpression,
        SyntaxKind.GreaterThanOrEqualExpression => SyntaxKind.LessThanOrEqualExpression,
        _ => comparison,
    };

    private static SyntaxKind Comparison(SyntaxKind relationalOperator) => relationalOperator switch
    {
        SyntaxKind.LessThanToken => SyntaxKind.LessThanExpression,
        SyntaxKind.LessThanEqualsToken => SyntaxKind.LessThanOrEqualExpression,
        SyntaxKind.GreaterThanToken => SyntaxKind.GreaterThanExpression,
        SyntaxKind.GreaterThanEqualsToken => SyntaxKind.GreaterThanOrEqualExpression,
        _ => SyntaxKind.None,
    };

    private static long? Constant(ExpressionSyntax expression, SemanticModel semanticModel) =>
        semanticModel.GetConstantValue(expression).Value switch
        {
            int value => value,
            long value => value,
            _ => null,
        };
}
