using KillMutants.Mutations;
using KillMutants.Mutations.Mutators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace KillMutants.Core.Tests.Mutations.Mutators;

/// <summary>
/// An arithmetic function - static, not an extension - is swapped for each twin Stryker.NET's math
/// mutator names, and <c>Min</c> for <c>Max</c>, except a <c>Floor</c> or <c>Ceiling</c> of an
/// integer - DEC0033.
/// </summary>
public class MathMethodMutatorTests
{
    private static readonly MathMethodMutator Mutator = new();

    private static IReadOnlyList<MutationCandidate> MutateAll(string source)
    {
        (SyntaxTree tree, SemanticModel model) = TestCompilation.WithModel(source);

        return [.. tree.GetRoot(TestContext.Current.CancellationToken)
            .DescendantNodes()
            .SelectMany(node => Mutator.Mutate(node, model))];
    }

    private static IReadOnlyList<string> Replacements(string source) =>
        [.. MutateAll(source).Select(candidate => candidate.Replacement.ToString())];

    private static string Member(string member) => $"using System; public class C {{ public {member} }}";

    [Theory]
    [InlineData("int M(int a, int b) => Math.Min(a, b);", "Math.Max(a, b)")]
    [InlineData("double M(double a, double b) => Math.Max(a, b);", "Math.Min(a, b)")]
    [InlineData("double M(double a, double b) => Math.MinMagnitude(a, b);", "Math.MaxMagnitude(a, b)")]
    [InlineData("double M(double x) => Math.Floor(x);", "Math.Ceiling(x)")]
    [InlineData("decimal M(decimal x) => Math.Ceiling(x);", "Math.Floor(x)")]
    [InlineData("double M(double x) => Math.BitIncrement(x);", "Math.BitDecrement(x)")]
    [InlineData("double M(double x) => Math.Exp(x);", "Math.Log(x)")]
    [InlineData("double M(double x, double y) => Math.Pow(x, y);", "Math.Log(x, y)")]
    public void A_function_becomes_its_counterpart(string member, string replacement)
    {
        MutationCandidate candidate = Assert.Single(MutateAll(Member(member)));

        Assert.IsType<InvocationExpressionSyntax>(candidate.Original);
        Assert.IsType<InvocationExpressionSyntax>(candidate.Replacement);
        Assert.Equal(replacement, candidate.Replacement.ToString());
    }

    /// <summary>One function, several replacements, in Stryker.NET's order: one mutant each.</summary>
    [Theory]
    [InlineData("double M(double x) => Math.Sin(x);", new[] { "Math.Sinh(x)", "Math.Cos(x)", "Math.Tan(x)" })]
    [InlineData("double M(double x) => Math.Acosh(x);", new[] { "Math.Acos(x)", "Math.Asinh(x)", "Math.Atanh(x)" })]
    [InlineData("double M(double x) => Math.Log(x);", new[] { "Math.Exp(x)" })]
    [InlineData("double M(double x) => Math.ReciprocalSqrtEstimate(x);", new[] { "Math.ReciprocalEstimate(x)", "Math.Sqrt(x)" })]
    public void A_function_with_several_counterparts_makes_one_mutant_each(string member, string[] replacements)
    {
        Assert.Equal(replacements, Replacements(Member(member)));
    }

    /// <summary>
    /// The rule names no class: <c>MathF</c>, <c>Half</c> and the numeric types are reached where they
    /// declare the pair, and a user's own static pair with the same shape is swapped.
    /// </summary>
    [Theory]
    [InlineData("float M(float x) => MathF.Floor(x);", "MathF.Ceiling(x)")]
    [InlineData("Half M(Half x) => Half.BitIncrement(x);", "Half.BitDecrement(x)")]
    [InlineData("int M(int a, int b) => int.Max(a, b);", "int.Min(a, b)")]
    [InlineData("double M(double x) => double.Floor(x);", "double.Ceiling(x)")]
    public void The_twin_is_found_wherever_a_type_declares_the_pair(string member, string replacement)
    {
        Assert.Equal([replacement], Replacements(Member(member)));
    }

    /// <summary>
    /// An integer rounds to itself either way, so the swap cannot change the result - including a
    /// floating value truncated by a cast before it is rounded (review of #139).
    /// </summary>
    [Theory]
    [InlineData("double M(int i) => Math.Floor((double)i);")]
    [InlineData("decimal M(long i) => Math.Ceiling((decimal)(i));")]
    [InlineData("double M(int i) => double.Floor(i);")]
    [InlineData("double M(double x) => Math.Floor((double)(int)x);")]
    [InlineData("double M(double x) => Math.Ceiling((double)((long)x));")]
    [InlineData("double M() => Math.Ceiling(3.0);")]
    [InlineData("decimal M() => Math.Floor(2m);")]
    public void A_rounding_of_an_integer_is_left_alone(string member)
    {
        Assert.Empty(MutateAll(Member(member)));
    }

    /// <summary>A fractional value, or a fractional constant, is still rounded both ways.</summary>
    [Theory]
    [InlineData("double M(int i) => Math.Floor(i / 2.0);", "Math.Ceiling(i / 2.0)")]
    [InlineData("double M() => Math.Ceiling(2.5);", "Math.Floor(2.5)")]
    public void A_rounding_of_a_fraction_is_still_swapped(string member, string replacement)
    {
        Assert.Equal([replacement], Replacements(Member(member)));
    }

    /// <summary>
    /// An extension is not arithmetic, whatever its name - <c>Enumerable.Max</c> is <c>Linq</c>'s -
    /// nor is an instance method; a call through <c>?.</c> does not bind on its own.
    /// </summary>
    [Theory]
    [InlineData("using System.Linq; public class C { public int M(int[] xs) => xs.Max(); }")]
    [InlineData("using System.Linq; public class C { public int M(int[] xs) => Enumerable.Max(xs); }")]
    [InlineData("public class F { public double Floor() => 0; public double Ceiling() => 1; } public class C { public double M(F f) => f.Floor(); }")]
    [InlineData("public class F { public static double Exp(double x) => x; } public class C { public double M() => F.Exp(1); }")]
    public void What_is_not_an_arithmetic_twin_is_left_alone(string source)
    {
        Assert.Empty(MutateAll(source));
    }
}
