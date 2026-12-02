using KillMutants.Mutations;
using KillMutants.Mutations.Mutators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace KillMutants.Core.Tests.Mutations.Mutators;

/// <summary>
/// A call that picks a side, a case or a direction is swapped for its twin that picks the other,
/// except an index search read only as a presence test - DEC0033.
/// </summary>
public class StringMethodMutatorTests
{
    private static readonly StringMethodMutator Mutator = new();

    private static IReadOnlyList<MutationCandidate> MutateAll(string source)
    {
        (SyntaxTree tree, SemanticModel model) = TestCompilation.WithModel(source);

        return [.. tree.GetRoot(TestContext.Current.CancellationToken)
            .DescendantNodes()
            .SelectMany(node => Mutator.Mutate(node, model))];
    }

    private static IReadOnlyList<string> Replacements(string source) =>
        [.. MutateAll(source).Select(candidate => candidate.Replacement.ToString())];

    private static string Member(string member) => $"public class C {{ public {member} }}";

    /// <summary>Stryker.NET's twelve swaps, and <c>IndexOfAny</c> ↔ <c>LastIndexOfAny</c>.</summary>
    [Theory]
    [InlineData("bool M(string s) => s.StartsWith(\"a\");", "s.EndsWith(\"a\")")]
    [InlineData("bool M(string s) => s.EndsWith('a');", "s.StartsWith('a')")]
    [InlineData("string M(string s) => s.TrimStart('.');", "s.TrimEnd('.')")]
    [InlineData("string M(string s) => s.TrimEnd();", "s.TrimStart()")]
    [InlineData("string M(string s) => s.ToUpper();", "s.ToLower()")]
    [InlineData("string M(string s) => s.ToLower();", "s.ToUpper()")]
    [InlineData("string M(string s) => s.ToUpperInvariant();", "s.ToLowerInvariant()")]
    [InlineData("string M(string s) => s.ToLowerInvariant();", "s.ToUpperInvariant()")]
    [InlineData("string M(string s) => s.PadLeft(4);", "s.PadRight(4)")]
    [InlineData("string M(string s) => s.PadRight(4, '-');", "s.PadLeft(4, '-')")]
    [InlineData("int M(string s) => s.IndexOf('.');", "s.LastIndexOf('.')")]
    [InlineData("int M(string s) => s.LastIndexOf(\".\");", "s.IndexOf(\".\")")]
    [InlineData("int M(string s) => s.IndexOfAny(['.', ',']);", "s.LastIndexOfAny(['.', ','])")]
    [InlineData("int M(string s) => s.LastIndexOfAny(['.', ',']);", "s.IndexOfAny(['.', ','])")]
    public void A_call_becomes_the_one_that_picks_the_other_side(string member, string replacement)
    {
        MutationCandidate candidate = Assert.Single(MutateAll(Member(member)));

        Assert.IsType<InvocationExpressionSyntax>(candidate.Original);
        Assert.IsType<InvocationExpressionSyntax>(candidate.Replacement);
        Assert.Equal(replacement, candidate.Replacement.ToString());
    }

    /// <summary>
    /// The rule names no class: a list's <c>IndexOf</c> and <c>TextInfo</c>'s <c>ToLower</c> were
    /// both reached on the repositories measured for #79, and a span's <c>StartsWith</c> binds to
    /// <c>MemoryExtensions</c>, which declares <c>EndsWith</c> beside it.
    /// </summary>
    [Theory]
    [InlineData("int M(System.Collections.Generic.List<int> xs) => xs.IndexOf(3);", "xs.LastIndexOf(3)")]
    [InlineData("char M(System.Globalization.TextInfo t) => t.ToLower('I');", "t.ToUpper('I')")]
    [InlineData("bool M(System.ReadOnlySpan<char> s) => System.MemoryExtensions.StartsWith(s, \"a\");",
        "System.MemoryExtensions.EndsWith(s, \"a\")")]
    public void The_twin_is_found_wherever_a_type_declares_the_pair(string member, string replacement)
    {
        Assert.Equal([replacement], Replacements(Member(member)));
    }

    /// <summary>
    /// A first occurrence and a last one exist together, so a comparison that only tells found from
    /// not found gives the same answer either way: 20 of the 24 equivalents measured for #79.
    /// </summary>
    [Theory]
    [InlineData("bool M(string s) => s.IndexOf('.') >= 0;")]
    [InlineData("bool M(string s) => s.IndexOf('.') < 0;")]
    [InlineData("bool M(string s) => s.IndexOf('.') > -1;")]
    [InlineData("bool M(string s) => s.IndexOf('.') <= -1;")]
    [InlineData("bool M(string s) => s.IndexOf('.') == -1;")]
    [InlineData("bool M(string s) => s.LastIndexOf('.') != -1;")]
    [InlineData("bool M(string s) => 0 <= s.IndexOf('.');")]
    [InlineData("bool M(string s) => -1 == (s.IndexOf('.'));")]
    [InlineData("bool M(string s) => s.IndexOfAny(['.', ',']) >= 0;")]
    [InlineData("bool M(string s) => s.IndexOf('.') is -1;")]
    [InlineData("bool M(string s) => s.IndexOf('.') is not -1;")]
    [InlineData("bool M(string s) => s.IndexOf('.') is >= 0;")]
    [InlineData("bool M(System.Collections.Generic.List<int> xs) => xs.IndexOf(3) < 0;")]
    public void A_presence_test_is_left_alone(string member)
    {
        Assert.Empty(MutateAll(Member(member)));
    }

    /// <summary>
    /// <c>== 0</c> and <c>&gt; 0</c> ask where the element is - first or not - and the swap can change
    /// that answer, as can any other use of the index. So can a presence test on a bounded search:
    /// <c>"ab".IndexOf('a', 1)</c> looks forward from 1 and finds nothing, <c>LastIndexOf('a', 1)</c>
    /// looks back from 1 and finds the <c>a</c> (review of #139).
    /// </summary>
    [Theory]
    [InlineData("bool M(string s) => s.IndexOf('.') == 0;", "s.LastIndexOf('.')")]
    [InlineData("bool M(string s) => s.IndexOf('.') > 0;", "s.LastIndexOf('.')")]
    [InlineData("bool M(string s) => s.IndexOf('.') >= 1;", "s.LastIndexOf('.')")]
    [InlineData("bool M(string s) => s.IndexOf('.') is 0;", "s.LastIndexOf('.')")]
    [InlineData("string M(string s) => s.Substring(s.IndexOf('.'));", "s.LastIndexOf('.')")]
    [InlineData("bool M(string s) => s.IndexOf('a', 1) >= 0;", "s.LastIndexOf('a', 1)")]
    [InlineData("bool M(string s) => s.LastIndexOf('a', 3, 2) != -1;", "s.IndexOf('a', 3, 2)")]
    [InlineData("bool M(string s) => s.IndexOfAny(['a'], 1) < 0;", "s.LastIndexOfAny(['a'], 1)")]
    [InlineData("bool M(System.Collections.Generic.List<int> xs) => xs.IndexOf(3, 1) >= 0;", "xs.LastIndexOf(3, 1)")]
    public void A_search_that_asks_where_is_still_swapped(string member, string replacement)
    {
        Assert.Equal([replacement], Replacements(Member(member)));
    }

    /// <summary>
    /// What has no twin is left alone: a method of the user's own type with no counterpart, a call
    /// through <c>?.</c>, and a counterpart with another return type.
    /// </summary>
    [Theory]
    [InlineData("public class F { public bool StartsWith(string p) => true; } public class C { public bool M(F f) => f.StartsWith(\"a\"); }")]
    [InlineData("public class C { public bool? M(string? s) => s?.StartsWith(\"a\"); }")]
    [InlineData("public class F { public int TrimStart() => 0; public long TrimEnd() => 0; } public class C { public long M(F f) => f.TrimStart(); }")]
    public void What_has_no_twin_is_left_alone(string source)
    {
        Assert.Empty(MutateAll(source));
    }
}
