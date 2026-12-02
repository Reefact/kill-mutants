using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace KillMutants.Mutations.Mutators;

/// <summary>
/// Swaps an arithmetic function for another of the same shape - <c>Math.Floor(x)</c> becomes
/// <c>Math.Ceiling(x)</c>, <c>Math.Min(a, b)</c> becomes <c>Math.Max(a, b)</c>, <c>Math.Sin(x)</c>
/// becomes <c>Math.Sinh(x)</c>, <c>Math.Cos(x)</c> and <c>Math.Tan(x)</c> - when the replacement is
/// a twin of the method called and the method is static and not an extension. DEC0033.
/// </summary>
/// <remarks>
/// <para>
/// The list is Stryker.NET's math mutator's, which it runs only at its <c>Advanced</c> level, with
/// <c>Min</c> ↔ <c>Max</c>, which <c>Linq</c> used to swap on <c>Math</c> without saying so. A
/// static method that is not an extension is the line: <c>Math.Max</c>, <c>MathF.Max</c> and
/// <c>int.Max</c> are arithmetic and swapped here; <c>Enumerable.Max</c> is an extension and stays
/// <c>Linq</c>'s. Under the twin rule rather than Stryker's restriction to <c>System.Math</c> (see
/// <see cref="TwinSwap"/>), so <c>MathF</c>, <c>Half</c> and the numeric types are reached where they
/// declare the pair.
/// </para>
/// <para>
/// The trigonometric functions, <c>Exp</c>, <c>Log</c> and <c>Pow</c> were in no measured code when
/// the family was decided, and are kept on the argument that a function and its replacement agree
/// at few points, so a test that asserts the result tells them apart. A measurement on code that
/// calls them is DEC0033's follow-up.
/// </para>
/// <para>
/// A <c>Floor</c> or <c>Ceiling</c> of an integer is left out: an integer converted to a floating or
/// decimal type, or a constant with no fractional part, rounds to itself either way, so the swap
/// cannot change the result. A fractional value computed at run time that a later line corrects is
/// not that shape, and is still swapped.
/// </para>
/// </remarks>
internal sealed class MathMethodMutator : IMutator
{
    private static readonly Dictionary<string, string[]> Replacements = new(StringComparer.Ordinal)
    {
        ["Min"] = ["Max"],
        ["Max"] = ["Min"],
        ["MinMagnitude"] = ["MaxMagnitude"],
        ["MaxMagnitude"] = ["MinMagnitude"],
        ["Floor"] = ["Ceiling"],
        ["Ceiling"] = ["Floor"],
        ["BitIncrement"] = ["BitDecrement"],
        ["BitDecrement"] = ["BitIncrement"],
        ["Acos"] = ["Acosh", "Asin", "Atan"],
        ["Acosh"] = ["Acos", "Asinh", "Atanh"],
        ["Asin"] = ["Asinh", "Acos", "Atan"],
        ["Asinh"] = ["Asin", "Acosh", "Atanh"],
        ["Atan"] = ["Atanh", "Acos", "Asin"],
        ["Atanh"] = ["Atan", "Acosh", "Asinh"],
        ["Cos"] = ["Cosh", "Sin", "Tan"],
        ["Cosh"] = ["Cos", "Sinh", "Tanh"],
        ["Sin"] = ["Sinh", "Cos", "Tan"],
        ["Sinh"] = ["Sin", "Cosh", "Tanh"],
        ["Tan"] = ["Tanh", "Cos", "Sin"],
        ["Tanh"] = ["Tan", "Cosh", "Sinh"],
        ["Exp"] = ["Log"],
        ["Log"] = ["Exp", "Pow"],
        ["Pow"] = ["Log"],
        ["ReciprocalEstimate"] = ["ReciprocalSqrtEstimate"],
        ["ReciprocalSqrtEstimate"] = ["ReciprocalEstimate", "Sqrt"],
    };

    /// <inheritdoc />
    public MutatorName Name { get; } = MutatorName.Create("MathMethod");

    /// <inheritdoc />
    public IEnumerable<MutationCandidate> Mutate(SyntaxNode node, SemanticModel semanticModel)
    {
        ArgumentNullException.ThrowIfNull(semanticModel);

        if (!TwinSwap.IsACall(
                node, semanticModel, Replacements.ContainsKey, out InvocationExpressionSyntax invocation,
                out IMethodSymbol called) ||
            !TwinSwap.IsArithmetic(called))
        {
            return [];
        }

        string name = TwinSwap.NameOf(invocation);

        if (name is "Floor" or "Ceiling" && RoundsAnInteger(invocation, semanticModel))
        {
            return [];
        }

        return TwinSwap.Swap(Name, invocation, called, Replacements[name], semanticModel);
    }

    /// <summary>
    /// True when the one value rounded is an integer: an expression of an integral type, converted
    /// implicitly or by a cast, or a constant with no fractional part.
    /// </summary>
    private static bool RoundsAnInteger(InvocationExpressionSyntax call, SemanticModel semanticModel)
    {
        if (call.ArgumentList.Arguments is not [{ Expression: var argument }])
        {
            return false;
        }

        if (semanticModel.GetConstantValue(argument).Value is { } constant)
        {
            return constant switch
            {
                double value => double.IsFinite(value) && value == Math.Truncate(value),
                float value => float.IsFinite(value) && value == MathF.Truncate(value),
                decimal value => value == decimal.Truncate(value),
                _ => IsIntegral(semanticModel.GetTypeInfo(argument).Type),
            };
        }

        // Each stage is asked, not only the innermost: in `(double)(int)x` the value rounded is the
        // `int` the cast truncated to, whatever `x` was before it (review of #139).
        for (ExpressionSyntax rounded = argument; ;)
        {
            if (IsIntegral(semanticModel.GetTypeInfo(rounded).Type))
            {
                return true;
            }

            switch (rounded)
            {
                case ParenthesizedExpressionSyntax parenthesized:
                    rounded = parenthesized.Expression;
                    continue;
                case CastExpressionSyntax cast:
                    rounded = cast.Expression;
                    continue;
                default:
                    return false;
            }
        }
    }

    private static bool IsIntegral(ITypeSymbol? type) => type?.SpecialType is
        SpecialType.System_SByte or SpecialType.System_Byte or
        SpecialType.System_Int16 or SpecialType.System_UInt16 or
        SpecialType.System_Int32 or SpecialType.System_UInt32 or
        SpecialType.System_Int64 or SpecialType.System_UInt64 or
        SpecialType.System_IntPtr or SpecialType.System_UIntPtr or
        SpecialType.System_Char;
}
