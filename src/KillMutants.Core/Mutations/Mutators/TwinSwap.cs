using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace KillMutants.Mutations.Mutators;

/// <summary>
/// The rule the method-swapping families share: a call is swapped for a counterpart only when the
/// counterpart binds, in the same place, to a <em>twin</em> of the method called - declared on the
/// same type, returning the same type the same way. DEC0024 settled it for <c>Linq</c>, and DEC0033
/// kept it for <c>StringMethod</c> and <c>MathMethod</c> rather than naming the classes they reach.
/// </summary>
/// <remarks>
/// The rule names no class. That is what reaches <c>ImmutableArrayExtensions.Any</c> as well as
/// <c>Enumerable</c>'s, a list's <c>IndexOf</c> as well as a string's, and <c>Half.BitIncrement</c>
/// as well as <c>Math</c>'s - and what leaves alone a user's own method whose type declares no
/// counterpart. Binding the whole swapped call speculatively is what RB-011 does for operators, and
/// the twin test on top is what makes every mutant compile by construction: the call's value keeps
/// its type wherever it is used, and a <c>ref</c> return is never swapped for a value return, which
/// <c>ref bool r = ref x.Any();</c> would refuse.
/// </remarks>
internal static class TwinSwap
{
    /// <summary>
    /// The call <paramref name="node"/> makes through a member access, and the method it binds to,
    /// when its name is one of <paramref name="names"/>.
    /// </summary>
    /// <remarks>
    /// A call through <c>?.</c> - <c>xs?.Any(p)</c>, and <c>w?.Items.Any(p)</c> further along the
    /// same chain - is not a site: its invocation does not bind on its own, outside the conditional
    /// access (see <see cref="ConditionalAccessReceiver"/>).
    /// </remarks>
    public static bool IsACall(
        SyntaxNode node,
        SemanticModel semanticModel,
        Func<string, bool> names,
        out InvocationExpressionSyntax invocation,
        out IMethodSymbol called)
    {
        invocation = null!;
        called = null!;

        if (node is not InvocationExpressionSyntax call ||
            call.Expression is not MemberAccessExpressionSyntax access ||
            !names(access.Name.Identifier.ValueText) ||
            ConditionalAccessReceiver.StartsFromOne(access.Expression) ||
            semanticModel.GetSymbolInfo(call).Symbol is not IMethodSymbol method)
        {
            return false;
        }

        invocation = call;
        called = method;

        return true;
    }

    /// <summary>The method name a call found by <see cref="IsACall"/> is written with.</summary>
    public static string NameOf(InvocationExpressionSyntax invocation) =>
        ((MemberAccessExpressionSyntax)invocation.Expression).Name.Identifier.ValueText;

    /// <summary>
    /// One mutant per counterpart that binds to a twin of <paramref name="called"/>, in the order
    /// the counterparts are given.
    /// </summary>
    public static IEnumerable<MutationCandidate> Swap(
        MutatorName mutator,
        InvocationExpressionSyntax invocation,
        IMethodSymbol called,
        IEnumerable<string> counterparts,
        SemanticModel semanticModel)
    {
        MemberAccessExpressionSyntax access = (MemberAccessExpressionSyntax)invocation.Expression;

        foreach (string counterpart in counterparts)
        {
            // The name token alone changes, so explicit type arguments - `xs.Any<int>(p)` - and the
            // receiver, the arguments and their lambdas are bound again exactly as written.
            InvocationExpressionSyntax swapped = invocation.ReplaceNode(
                access.Name,
                access.Name.WithIdentifier(
                    SyntaxFactory.Identifier(counterpart).WithTriviaFrom(access.Name.Identifier)));

            if (semanticModel
                    .GetSpeculativeSymbolInfo(invocation.SpanStart, swapped, SpeculativeBindingOption.BindAsExpression)
                    .Symbol is IMethodSymbol twin &&
                IsATwinOf(called, twin))
            {
                yield return new MutationCandidate(mutator, invocation, swapped.WithTriviaFrom(invocation));
            }
        }
    }

    /// <summary>
    /// True when <paramref name="twin"/> is declared on the type <paramref name="called"/> is, and
    /// returns the same type the same way - by value, by <c>ref</c>, or by <c>ref readonly</c>.
    /// </summary>
    /// <remarks>
    /// The containing types are compared by their definitions, so that a pair declared on a generic
    /// type is one pair whatever the type arguments. The return types are compared constructed, as
    /// the calls bind them: <c>Min</c> and <c>Max</c> over an <c>int[]</c> both return <c>int</c>, and
    /// that is the equality that keeps the call's value fitting where it stood.
    /// </remarks>
    private static bool IsATwinOf(IMethodSymbol called, IMethodSymbol twin) =>
        SymbolEqualityComparer.Default.Equals(
            called.ContainingType.OriginalDefinition, twin.ContainingType.OriginalDefinition) &&
        SymbolEqualityComparer.Default.Equals(called.ReturnType, twin.ReturnType) &&
        called.ReturnsByRef == twin.ReturnsByRef &&
        called.ReturnsByRefReadonly == twin.ReturnsByRefReadonly;

    /// <summary>
    /// True when <paramref name="method"/> is arithmetic in DEC0033's sense: static and not an
    /// extension, as <c>Math.Max</c>, <c>MathF.Max</c> and <c>int.Max</c> are, where
    /// <c>Enumerable.Max</c> is an extension - whether written <c>xs.Max()</c> or
    /// <c>Enumerable.Max(xs)</c>.
    /// </summary>
    public static bool IsArithmetic(IMethodSymbol method) =>
        method.IsStatic && !method.IsExtensionMethod && method.MethodKind == MethodKind.Ordinary;

    /// <summary>Maps each name of each pair to the other.</summary>
    public static Dictionary<string, string[]> BothWays(params (string, string)[] pairs)
    {
        Dictionary<string, string[]> map = new(StringComparer.Ordinal);

        foreach ((string one, string other) in pairs)
        {
            map[one] = [other];
            map[other] = [one];
        }

        return map;
    }
}
