using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace KillMutants.Mutations.Mutators;

/// <summary>
/// Tells whether an expression starts from the receiver of an enclosing <c>?.</c>, which only that
/// <c>?.</c> can bind.
/// </summary>
/// <remarks>
/// <para>
/// In <c>w?.Items.Any()</c>, <c>.Items.Any()</c> is a node of its own whose leftmost part,
/// <c>.Items</c>, has no receiver written: the compiler finds it by walking up to the <c>?.</c>. A
/// rewritten copy of that node is detached from the tree, so binding it speculatively finds no
/// <c>?.</c> to walk up to, and Roslyn throws a <see cref="NullReferenceException"/> rather than
/// reporting an error, so one such site stopped a whole run: <c>Linq</c> on <c>w?.Items.Any(p)</c>,
/// and <c>Assignment</c> on C# 14's <c>w?.Count += 1</c>. Found while measuring #79, when a
/// prototype of <c>Linq</c> stopped on <c>Element?.Type.EndsWith('?')</c> in
/// <c>Reefact/just-dummies</c>.
/// </para>
/// <para>
/// A mutator that binds its rewrite speculatively leaves such a node alone rather than binding the
/// whole <c>?.</c> around it: the <c>?.</c> is the node the run would then have to record as
/// covered and put in place, which is a different mutation site from the one the family names.
/// </para>
/// </remarks>
internal static class ConditionalAccessReceiver
{
    /// <summary>
    /// True when the leftmost part of <paramref name="expression"/> is a <c>.member</c> or a
    /// <c>[index]</c> whose receiver is an enclosing <c>?.</c>.
    /// </summary>
    public static bool StartsFromOne(ExpressionSyntax expression)
    {
        ExpressionSyntax current = expression;

        while (true)
        {
            switch (current)
            {
                case MemberBindingExpressionSyntax or ElementBindingExpressionSyntax:
                    return true;
                case MemberAccessExpressionSyntax access:
                    current = access.Expression;
                    break;
                case InvocationExpressionSyntax invocation:
                    current = invocation.Expression;
                    break;
                case ElementAccessExpressionSyntax element:
                    current = element.Expression;
                    break;
                case PostfixUnaryExpressionSyntax postfix:
                    current = postfix.Operand;
                    break;
                default:
                    return false;
            }
        }
    }
}
