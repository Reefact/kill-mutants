using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace KillMutants.Mutations.Mutators;

/// <summary>
/// Swaps a call for its counterpart - <c>xs.Any(p)</c> becomes <c>xs.All(p)</c>, <c>Skip</c>
/// becomes <c>Take</c> - when the counterpart is a twin of the method called: declared on the same
/// type, returning the same type the same way. DEC0024.
/// </summary>
/// <remarks>
/// <para>
/// The pairs are the ones whose two members have the same shape and whose swap changes what the
/// call computes: a quantifier, an extreme, an order, a side of a sequence, a set operation. The
/// pairs that change something else are deliberately absent. <c>First</c> ↔ <c>FirstOrDefault</c>
/// swaps an exception for a <c>null</c> and was near-equivalent six times out of six on
/// <c>Reefact/first-class-errors</c>; <c>Sum</c>, <c>Count</c> and <c>Average</c> swaps change the
/// type; <c>First</c> ↔ <c>Last</c> is equivalent on a single element (#63).
/// </para>
/// <para>
/// The rule names no class (see <see cref="TwinSwap"/>). That is what reaches
/// <c>System.Linq.ImmutableArrayExtensions.Any</c> - which is where <c>candidates.Any(...)</c> binds in
/// a Roslyn analyzer, and one of the two gaps that motivated the family - as well as
/// <c>Enumerable</c> and <c>Queryable</c>, and leaves alone a user's own <c>Any()</c> whose type
/// declares no <c>All</c>. A user type that declares both with the same shape is swapped: its author
/// made them comparable.
/// </para>
/// <para>
/// <c>Min</c> ↔ <c>Max</c> stops at a static method that is not an extension, <c>Math.Max</c> or
/// <c>int.Max</c>: that one is arithmetic, and <c>MathMethod</c> swaps it (DEC0033). Until then this
/// family swapped <c>Math.Min</c> and <c>Math.Max</c> without saying so, and <c>--without Linq</c>
/// silenced them with the sequences' extremes.
/// </para>
/// <para>
/// A call through <c>?.</c> - <c>xs?.Any(p)</c>, and <c>w?.Items.Any(p)</c> further along the same
/// chain - is not reached in this version: its invocation does not bind on its own, outside the
/// conditional access, and the family is measured before it grows (see
/// <see cref="ConditionalAccessReceiver"/>). The whole invocation is the mutated node, so DEC0007's
/// <c>Hit&lt;T&gt;</c> records its coverage as any expression's.
/// </para>
/// </remarks>
internal sealed class LinqMutator : IMutator
{
    private static readonly Dictionary<string, string[]> Counterparts = TwinSwap.BothWays(
        ("Any", "All"),
        ("Min", "Max"),
        ("MinBy", "MaxBy"),
        ("OrderBy", "OrderByDescending"),
        ("ThenBy", "ThenByDescending"),
        ("Order", "OrderDescending"),
        ("Skip", "Take"),
        ("SkipWhile", "TakeWhile"),
        ("SkipLast", "TakeLast"),
        ("Union", "Intersect"),
        ("Concat", "Except"));

    /// <inheritdoc />
    public MutatorName Name { get; } = MutatorName.Create("Linq");

    /// <inheritdoc />
    public IEnumerable<MutationCandidate> Mutate(SyntaxNode node, SemanticModel semanticModel)
    {
        ArgumentNullException.ThrowIfNull(semanticModel);

        if (!TwinSwap.IsACall(
                node, semanticModel, Counterparts.ContainsKey, out InvocationExpressionSyntax invocation,
                out IMethodSymbol called) ||
            (TwinSwap.NameOf(invocation) is "Min" or "Max" && TwinSwap.IsArithmetic(called)))
        {
            return [];
        }

        return TwinSwap.Swap(Name, invocation, called, Counterparts[TwinSwap.NameOf(invocation)], semanticModel);
    }
}
