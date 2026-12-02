using KillMutants.Coverage;
using KillMutants.Mutations;
using KillMutants.Mutations.Mutators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Emit;

namespace KillMutants.Core.Tests.Mutations;

/// <summary>
/// The catalogue's assumptions about Roslyn, checked by compiling what it proposes instead of
/// reasoning about it. Two properties are asserted over a corpus of awkward C#: every proposed
/// mutant compiles, and every proposed mutant emits something different from the baseline.
/// </summary>
/// <remarks>
/// <para>
/// These are the two ways a mutator can be quietly wrong. A mutant that does not compile is only
/// wasted work, but a mutant that compiles to the <em>same</em> IL can never be killed, so it is
/// reported as a gap in the user's tests that does not exist - see RB-001. Per-family unit tests
/// check the rule each family implements; this checks the families against the language.
/// </para>
/// <para>
/// The corpus is chosen for the assumptions most likely to be wrong rather than for coverage:
/// user-defined operators, lifted operators over nullable types, target typing, implicit
/// conversions, types with only one operator of a pair, and the newer language forms.
/// </para>
/// </remarks>
public class CatalogueCorpusTests
{
    public static TheoryData<string, string, string> Corpus =>
        new()
        {
            { "lifted comparison and arithmetic", "int? a, int? b", "object? M({0}) => a > b ? a + b : a - b;" },
            { "lifted equality", "int? a, int? b", "bool M({0}) => a == b;" },
            { "lifted logical over bool?", "bool? a, bool? b", "bool? M({0}) => a & b;" },
            { "coalesce widening to object", "string a, object b", "object M({0}) => a ?? b;" },
            { "coalesce with side effects", "string? a", "string M({0}) => a ?? System.Guid.NewGuid().ToString();" },
            { "coalesce of two nullable values", "int? a, int? b", "int? M({0}) => a ?? b;" },
            { "coalesce of two settings, as an option chain reads", "Settings a, Settings b", "record Settings(string? Value); public string? M({0}) => a.Value ?? b.Value;" },
            { "coalesce onto a constant", "string? a", "string M({0}) => a ?? \"x\";" },
            { "chained coalesce", "string? a, string? b, string c", "string M({0}) => a ?? b ?? c;" },
            { "coalesce with nothing on the left", "string? s", "string? M({0}) => null ?? s;" },
            { "coalesce whose left is a call, forced and still evaluated", "System.Type t", "System.Type M({0}) => System.Nullable.GetUnderlyingType(t) ?? t;" },
            // Dropping the fallback would leave an `int?` where an `int` is required (RB-015), so the
            // forced fallback is the one mutant, and it has to compile where the drop could not.
            { "coalesce that removes nullability, its fallback forced", "int? count", "int M({0}) => count ?? 0;" },
            { "coalesce inside an expression tree, whose left is a call", "int unused", "System.Linq.Expressions.Expression<System.Func<string?, string>> M({0}) => s => s.ToString() ?? \"x\";" },
            { "decisions with no negation written", "bool a, bool b, System.Func<bool> f", "bool M({0}) { while (a) { a = f(); } if (a || b) { return f(); } return a && b; }" },
            { "a negated decision and a lambda's", "bool a, System.Func<bool> f", "object M({0}) => !a ? System.Linq.Enumerable.Where(new[] { 1 }, x => f()) : null!;" },
            { "a quantifier over a sequence", "int[] xs", "bool M({0}) => System.Linq.Enumerable.Any(xs, x => x > 0);" },
            { "an order, then a slice of it", "int[] xs", "object M({0}) => System.Linq.Enumerable.Take(System.Linq.Enumerable.OrderBy(xs, x => x), 1);" },
            { "a quantifier over an immutable array, bound outside Enumerable", "System.Collections.Immutable.ImmutableArray<int> xs", "bool M({0}) => System.Linq.ImmutableArrayExtensions.Any(xs, x => x > 0);" },
            { "a side, a case and a padding picked on a string", "string s", "string M({0}) => s.StartsWith('.') ? s.TrimEnd('/').ToUpperInvariant() : s.PadLeft(4);" },
            { "an index used for where, beside one read for presence", "string s", "string M({0}) => s.IndexOf('.') >= 0 ? s.Substring(s.LastIndexOf('.')) : s;" },
            { "an index search on a list and on a span", "System.Collections.Generic.List<int> xs, System.ReadOnlySpan<char> c", "int M({0}) => xs.IndexOf(1) + System.MemoryExtensions.IndexOfAny(c, ',', ';');" },
            { "arithmetic extremes and roundings", "double x, decimal d, int a, int b", "double M({0}) => System.Math.Max(a, b) + System.Math.Floor(x) + (double)System.Math.Ceiling(d) + int.Min(a, b);" },
            { "a function with three replacements, and a power", "double x, float f", "double M({0}) => System.Math.Sin(x) + System.Math.Pow(x, 2) + System.MathF.Log(f) + double.BitIncrement(x);" },
            { "a pair returned by reference, where a reference is required", "F f", "class F { private int v; public ref int Min() => ref v; public ref int Max() => ref v; } public ref int M({0}) => ref f.Min();" },
            { "an awaited decision handed back", "System.Func<System.Threading.Tasks.Task<bool>> f", "async System.Threading.Tasks.Task<bool> M({0}) => await f();" },
            { "an out into a declared local behind &&", "string? s", "int M({0}) { int y; if (s != null && int.TryParse(s, out y)) { return y; } return 0; }" },
            { "an out into a declared local behind ||", "string? s", "int M({0}) { int y; if (s == null || !int.TryParse(s, out y)) { return 0; } return y; }" },
            { "an assignment behind &&", "bool a, System.Func<int> f", "int M({0}) { int y; if (a && (y = f()) > 0) { return y; } return 0; }" },
            { "an out in a ternary's condition", "string s, bool a", "int M({0}) { int y; return int.TryParse(s, out y) && a ? y : 0; }" },
            { "an out read on every path", "string s", "int M({0}) { int y; bool ok = int.TryParse(s, out y); return ok ? y : -y; }" },
            { "a ternary on a call, forced and still evaluated", "System.Func<bool> f, int x, int y", "int M({0}) => f() ? x : y;" },
            { "an is pattern outside a decision", "object? o", "bool M({0}) { bool b = o is string; return b && o is not null; }" },
            { "relational patterns, nested and whole", "string s, int x", "bool M({0}) => s is { Length: > 1 } && x is >= 0;" },
            { "an or pattern and a negated one", "string s, char c", "bool M({0}) => s is \".\" or \"..\" || c is not ('}' or ']');" },
            { "an and pattern behind a null check", "string? s", "bool M({0}) => s is not null and { Length: < 9 };" },
            { "an enum member tested like a type", "System.DayOfWeek d", "bool M({0}) => d is System.DayOfWeek.Monday || d is not System.DayOfWeek.Friday;" },
            { "an and whose right arm reads the type its left arm narrows", "object o", "bool M({0}) => o is string and { Length: > 0 };" },
            { "a type test inside an expression tree", "int a", "object M({0}) { System.Linq.Expressions.Expression<System.Func<object, bool>> f = x => x is string; return f; }" },
            { "an and whose other arm matches null", "string? s", "bool M({0}) => s is not null and not \"a\";" },
            { "relational bounds of a percentage", "int c", "bool M({0}) => c is < 0 or > 100;" },
            { "target-typed conditional", "bool f, int x", "int? M({0}) => f ? x : null;" },
            { "conditional over a common base", "bool f, string s", "object M({0}) => f ? s : (object)1;" },
            { "date plus span, which does have one", "System.DateTime a, System.TimeSpan b", "object M({0}) => a + b;" },
            { "decimal arithmetic", "decimal a, decimal b", "decimal M({0}) => a * b + a % b;" },
            { "char arithmetic promotes to int", "char a", "int M({0}) => a + 1;" },
            { "native integers", "nint a, nint b", "nint M({0}) => a + b;" },
            { "checked arithmetic", "int a, int b", "int M({0}) { checked { return a + b; } }" },
            { "enum flags", "System.IO.FileAccess a, System.IO.FileAccess b", "bool M({0}) => (a & b) != 0;" },
            { "interpolation and a raw string", "string a", "string M({0}) => $\"x{a}y\" + \"\"\"z\"\"\";" },
            { "an operator inside an interpolation hole", "int a, int b", "string M({0}) => $\"{a + b} of {a} did not pass\";" },
            { "a conditional inside an interpolation hole", "bool f, int a", "string M({0}) => $\"{(f ? a : 0)} left\";" },
            { "a literal in a constant pattern", "string s", "bool M({0}) => s is \"abc\";" },
            { "a literal in a switch expression arm", "string s", "int M({0}) => s switch { \"abc\" => 1, _ => 0 };" },
            { "a for loop's clauses", "int n", "int M({0}) { int t = 0; for (int i = 0; i < n; i++) { t += i; } return t; }" },
            { "compound assignment on a string", "string a", "string M({0}) { a += \"x\"; return a; }" },
            { "compound assignment and increment", "int a", "int M({0}) { a += 1; a *= 2; a++; --a; return a; }" },
            { "switch expression with patterns", "object o", "int M({0}) => o switch { int i when i >= 3 => i, string s => s.Length, _ => 0 };" },
            { "local function and static lambda", "int a", "int M({0}) { static int F(int v) => v * 2; System.Func<int, int> g = static v => v + 1; return F(a) + g(a); }" },
            { "spans", "System.Span<int> a, System.Span<int> b, bool f", "int M({0}) => (f ? a : b).Length >= 1 ? 1 : 0;" },
            { "unary minus and bitwise complement", "int a", "int M({0}) => -a + ~a;" },
            { "calls removed in every place a statement can stand", "System.Action f, System.Text.StringBuilder b, bool a, int k", "void M({0}) { f(); if (a) f(); else b.Append('x'); b?.Clear(); new System.Text.StringBuilder(); System.Action g = () => { f(); }; g(); switch (k) { case 1: f(); break; } done: f(); }" },
            { "an awaited call removed", "System.Func<System.Threading.Tasks.Task> f", "async System.Threading.Tasks.Task M({0}) { await f(); await f(); }" },
            { "null-conditional and null-coalescing assignment", "string? a", "int M({0}) { a ??= \"x\"; return a?.Length ?? 0; }" },
            { "a constant the project reads", "int n", "const int Minimum = 100; public bool M({0}) => n >= Minimum;" },
            { "a constant computed from literals", "int n", "const long Combinations = 200L * 200; public bool M({0}) => n >= Combinations;" },
            { "a negative constant at the edge of its type", "sbyte n", "const sbyte Floor = -128; public bool M({0}) => n > Floor;" },
            { "a byte at its maximum", "int n", "const byte Full = 255; public int M({0}) => n % Full;" },
            { "fields and properties initialized by value", "int n", "static readonly System.TimeSpan Wait = System.TimeSpan.FromSeconds(30); int Retries { get; } = 3; public int M({0}) => n * Retries + Wait.Seconds;" },
            { "a constant local", "int n", "int M({0}) { const int Step = 7; return n + Step; }" },
            { "a narrow field a constant converts into", "int n", "byte Limit = 100; uint Mask = 255; public int M({0}) => n % Limit + (int)Mask;" },
            { "a negative value converted into a narrow field", "int n", "sbyte Floor = -5; public int M({0}) => n + Floor;" },
            { "a sum of constants converted into a narrow field", "int n", "byte Total = 200 + 55; public int M({0}) => n + Total;" },
            { "the minimum of each signed type", "long n", "const int IntFloor = -2147483648; const long LongFloor = -9223372036854775808; const long UnsignedFloor = -2147483648u; public bool M({0}) => n > IntFloor && n > LongFloor && n > UnsignedFloor;" },
            { "a nullable narrow field", "int n", "sbyte? Step = 3; public int M({0}) => n + (Step ?? 0);" },
            { "a narrow parameter given a constant", "int n", "static readonly int Level = Narrow(30); static int Narrow(byte b) => b; public int M({0}) => n + Level;" },
        };

    /// <summary>
    /// Code the compiler reads through a constant condition: it decides from <c>while (true)</c>
    /// that the end of the loop is unreachable, and from that what the method still owes. Some of
    /// these mutants cannot compile - flipping the constant takes the decision back - but the
    /// instrumented build must, or no mutant in the project is tested at all (RB-029).
    /// </summary>
    public static TheoryData<string, string, string> ReadThroughAConstant =>
        new()
        {
            { "a loop that only ends by a return", "bool a", "int M({0}) { while (true) { if (a) { return 1; } } }" },
            { "a value assigned before the loop's only way out", "System.Func<bool> f", "int M({0}) { int x; while (true) { if (f()) { x = 1; break; } } return x; }" },
            { "a do loop that only ends by a return", "bool a", "int M({0}) { do { if (a) { return 1; } } while (true); }" },
            { "a negated constant", "bool a", "int M({0}) { while (!false) { if (a) { return 1; } } }" },
            { "a constant in parentheses", "bool a", "int M({0}) { while ((true)) { if (a) { return 1; } } }" },
            { "a comparison of constants", "bool a", "int M({0}) { const int Limit = 3; while (Limit > 0) { if (a) { return 1; } } }" },
            { "a branch the compiler settles", "bool a", "int M({0}) { if (true) { return a ? 1 : 0; } }" },
            { "a loop in a lambda", "bool a", "System.Func<int> M({0}) => () => { while (true) { if (a) { return 1; } } };" },
            { "a constant operand of a short-circuit", "string s", "int M({0}) { int y; if (false || int.TryParse(s, out y)) { return y; } return 0; }" },
            { "a switch on a constant", "bool a", "int M({0}) { switch (true) { case true: return a ? 1 : 0; } }" },
            { "a value assigned in a ternary's only branch", "bool a", "int M({0}) { int x; int y = true ? (x = 1) : 0; return a ? x + y : 0; }" },
        };

    /// <summary>
    /// The other half of the corpus: awkward C# the catalogue is <em>supposed</em> to decline, each
    /// for a reason a family test pins down in detail. They are listed here so that a change which
    /// silently starts proposing them fails something.
    /// </summary>
    public static TheoryData<string, string, string> Declined =>
        new()
        {
            // No `string - string` exists, so an arithmetic mutant could only fail to compile (RB-011).
            { "string concatenation", "string a, string b", "string M({0}) => a + b;" },

            // `DateTime - DateTime` is defined; `DateTime + DateTime` is not. Same rule, no list of
            // special cases.
            { "date difference", "System.DateTime a, System.DateTime b", "object M({0}) => a - b;" },

            // `Any()` without a predicate has no `All()` counterpart to bind to (DEC0024). Handed back
            // as an object so that no family sees a returned bool to negate.
            { "a quantifier without a predicate", "int[] xs", "object M({0}) => System.Linq.Enumerable.Any(xs);" },

            // The ternary declares `first`, and swapping its branches would orphan it (RB-016).
            { "a conditional over a list pattern", "int[] xs", "int M({0}) => xs is [var first, ..] ? first : xs[^1];" },

            // The bool is thrown away: there is no decision, and `!s.Add(1)` is no statement.
            { "a void member that drops a bool", "System.Collections.Generic.HashSet<int> s", "void M({0}) => s.Add(1);" },
            { "an action lambda that drops a bool", "System.Collections.Generic.HashSet<int> s", "System.Action M({0}) => () => s.Add(1);" },
            { "an async member that drops an awaited bool", "System.Func<System.Threading.Tasks.Task<bool>> f", "async System.Threading.Tasks.Task M({0}) => await f();" },

            // A constant condition settles reachability: the method needs no return after a loop
            // that only ends by one, and negating or instrumenting the condition breaks that.
            // The body assigns rather than calls, so Statement has nothing to remove either.
            { "a loop on a named constant", "System.Func<int> f", "int M({0}) { const bool Forever = true; int last; while (Forever) { last = f(); } }" },

            // Removing a call that writes an out argument can leave the local unassigned (CS0165).
            { "a call that writes an out argument", "string s", "int M({0}) { int n; int.TryParse(s, out n); return n; }" },

            // Release drops the call anyway, so removing it could never be noticed.
            { "a call to a [Conditional] method", "bool a", "void M({0}) { System.Diagnostics.Debug.Assert(a); }" },

            // Not a call: Increment and Assignment already mutate these.
            { "an assignment statement", "System.Func<int> f", "int M({0}) { int x; x = f(); return x; }" },

            // A case label is not a value something is initialized with, so NumericLiteral, the
            // only family that moves a number, leaves it alone.
            { "a switch case label", "int a", "int M({0}) { switch (a) { case 3: return 1; default: return 0; } }" },

            // Only the tests could read it, and they keep the value they were compiled against.
            { "a constant nothing in the project reads", "", "const int Minimum = 100;" },

            // The only neighbour of an enum's 0 that converts to it is none.
            { "an enum field at zero", "", "System.DayOfWeek Day = 0;" },
        };

    /// <summary>
    /// A mutant that cannot compile is cost without signal - RB-011 - and every family is supposed to
    /// ask the compiler before proposing one. This is what fails when one of them stops asking.
    /// </summary>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void Every_proposed_mutant_compiles(string description, string parameters, string member)
    {
        (Compilation compilation, IReadOnlyList<Mutant> mutants) = Analyse(parameters, member);

        Assert.All(mutants, mutant =>
        {
            // Errors only, which is what the real pipeline sees: mutant compilations have
            // warnings-as-errors relaxed (RB-004), and some mutations legitimately trip a warning -
            // dropping a null-coalescing fallback returns a maybe-null value (RB-015).
            Diagnostic[] errors = [.. Emit(compilation, mutant).Diagnostics
                .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];

            Assert.True(
                errors.Length == 0,
                $"{description}: '{mutant.OriginalText}' -> '{mutant.MutatedText}' [{mutant.Mutator}] " +
                $"does not compile: {string.Join("; ", errors.Select(d => d.GetMessage()))}");
        });
    }

    /// <summary>
    /// The worse failure. Roslyn binds and emits from the node kind, and a replacement that prints
    /// as a change while emitting the original program is silently equivalent: it can never be
    /// killed, so it is reported as a gap in the tests that does not exist. See RB-001.
    /// </summary>
    [Theory]
    [MemberData(nameof(Corpus))]
    public void Every_proposed_mutant_changes_the_emitted_program(
        string description, string parameters, string member)
    {
        (Compilation compilation, IReadOnlyList<Mutant> mutants) = Analyse(parameters, member);

        Assert.All(mutants, mutant =>
        {
            SyntaxTree tree = compilation.SyntaxTrees.Single();
            SyntaxNode mutated = tree.GetRoot(TestContext.Current.CancellationToken)
                .ReplaceNode(mutant.OriginalNode, mutant.MutatedNode);

            Assert.True(
                ChangesTheEmittedProgram(compilation, mutated),
                $"{description}: '{mutant.OriginalText}' -> '{mutant.MutatedText}' [{mutant.Mutator}] " +
                "emits the same program as the baseline, so no test could ever kill it.");
        });
    }

    /// <summary>
    /// The precondition the check above rests on, asserted rather than assumed: the same compilation
    /// must emit the same bytes twice.
    /// </summary>
    /// <remarks>
    /// <see cref="CSharpCompilationOptions"/> defaults <c>Deterministic</c> to <see langword="false"/>,
    /// and without it every emit carries a fresh module version id and header timestamp. The
    /// comparison would then report <em>every</em> mutant as different, including one that changed
    /// nothing - the guarantee would pass while proving nothing at all. If determinism is ever lost,
    /// this fails first and says why.
    /// </remarks>
    [Fact]
    public void The_same_compilation_emits_the_same_bytes_twice()
    {
        Compilation compilation = TestCompilation.From("class C { public bool M(int a) => a >= 18; }");

        Assert.True(
            Emit(compilation).AsSpan().SequenceEqual(Emit(compilation)),
            "two emits of one compilation differ, so comparing emitted assemblies proves nothing.");
    }

    /// <summary>
    /// The negative control, built to be exactly the mistake RB-001 describes: the operator
    /// <em>token</em> is swapped while the node keeps its original kind.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Roslyn binds and emits from the node kind, so this prints as <c>age &gt; 18</c> and compiles to
    /// the IL of <c>age &gt;= 18</c>. It is the precise shape of a mutant that can never be killed,
    /// and the check above exists to reject it. A guarantee that only ever sees real mutants pass is
    /// not evidence of anything; this is what makes it evidence.
    /// </para>
    /// <para>
    /// It also pins the other half of the property down: the check must be blind to the source text.
    /// Here the text plainly differs and the answer is still "no change".
    /// </para>
    /// </remarks>
    [Fact]
    public void A_token_only_rewrite_is_rejected_although_the_syntax_shows_a_mutation()
    {
        Compilation compilation = TestCompilation.From("class C { public bool M(int age) => age >= 18; }");
        SyntaxTree tree = compilation.SyntaxTrees.Single();

        BinaryExpressionSyntax original = tree.GetRoot(TestContext.Current.CancellationToken)
            .DescendantNodes()
            .OfType<BinaryExpressionSyntax>()
            .Single();

        // Exactly the mistake: a new operator token, and the node kind left alone.
        BinaryExpressionSyntax tokenOnly = original.WithOperatorToken(
            SyntaxFactory.Token(SyntaxKind.GreaterThanToken));

        // The syntax says a mutation happened...
        Assert.Equal("age >= 18", original.ToString());
        Assert.Contains(">", tokenOnly.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(">=", tokenOnly.ToString(), StringComparison.Ordinal);
        Assert.True(tokenOnly.IsKind(SyntaxKind.GreaterThanOrEqualExpression));

        // ...and the emitted program says none did.
        SyntaxNode rewritten = tree.GetRoot(TestContext.Current.CancellationToken)
            .ReplaceNode(original, tokenOnly);

        Assert.False(
            ChangesTheEmittedProgram(compilation, rewritten),
            "a token-only rewrite emits a different program, so this check cannot tell a real " +
            "mutant from one that changes only the source text.");
    }

    /// <summary>
    /// True when replacing the compilation's tree with <paramref name="mutated"/> emits a different
    /// program.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The whole emitted assembly is compared, not just method bodies, and the difference matters:
    /// changing a string literal can leave the IL byte-identical - <c>ldstr</c> keeps its heap
    /// index - while the program plainly differs. Comparing the file catches the metadata heaps too.
    /// </para>
    /// <para>
    /// Under <c>Deterministic</c> the file is a function of the program alone. Measured against
    /// Roslyn 5.9: reformatting the source, adding a comment and changing the file path all emit
    /// byte-identical assemblies, while a changed operator or a changed string literal do not. No
    /// debug stream is emitted, so nothing carries source positions either.
    /// </para>
    /// </remarks>
    private static bool ChangesTheEmittedProgram(Compilation compilation, SyntaxNode mutated)
    {
        SyntaxTree tree = compilation.SyntaxTrees.Single();

        byte[] after = Emit(compilation.ReplaceSyntaxTree(
            tree, tree.WithRootAndOptions(mutated, tree.Options)));

        return !Emit(compilation).AsSpan().SequenceEqual(after);
    }

    private static byte[] Emit(Compilation compilation)
    {
        var stream = new MemoryStream();
        EmitResult result = compilation.Emit(
            stream, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Success, string.Join("; ", result.Diagnostics.Select(d => d.GetMessage())));

        return stream.ToArray();
    }

    [Theory]
    [MemberData(nameof(Declined))]
    public void The_catalogue_declines_what_it_cannot_usefully_mutate(
        string description, string parameters, string member)
    {
        Assert.True(
            Generate(parameters, member).Count == 0,
            $"{description}: the catalogue proposed a mutation it is supposed to decline.");
    }

    /// <summary>
    /// The instrumentation's own corpus. The recorder returns its argument, so it cannot change what
    /// an expression evaluates to - but it can change how the surrounding source <em>parses</em>, and
    /// when it does the whole run stops before a single mutant is tested.
    /// </summary>
    /// <remarks>
    /// Found the hard way: a mutation site inside an interpolation hole became
    /// <c>$"{global::…Hit(1, a + b)}"</c>, where the colon reads as the start of a format specifier.
    /// The build failed with CS0103 and no coverage could be measured at all.
    /// </remarks>
    /// <summary>
    /// A call that returns by reference is swapped like any other, and runs against the whole suite:
    /// <c>Hit&lt;T&gt;</c> returns a value, and <c>ref Hit(…)</c> is no variable (review of #72).
    /// </summary>
    [Fact]
    public void A_call_that_returns_by_reference_is_mutated_but_carries_no_recorder()
    {
        (Compilation compilation, IReadOnlyList<Mutant> mutants) = Analyse(
            "F f",
            "class F { private int v; public ref int Min() => ref v; public ref int Max() => ref v; } " +
            "public ref int M({0}) => ref f.Min();");

        Assert.Equal(["f.Max()"], mutants.Select(mutant => mutant.MutatedText));
        Assert.Empty(MutationSites.From(mutants, compilation).IdentifierByNode);
    }

    [Theory]
    [MemberData(nameof(Corpus))]
    [MemberData(nameof(ReadThroughAConstant))]
    public void Instrumenting_every_site_leaves_the_project_compiling(
        string description, string parameters, string member)
    {
        (Compilation compilation, IReadOnlyList<Mutant> mutants) = Analyse(parameters, member);
        MutationSites sites = MutationSites.From(mutants, compilation);

        if (sites.IdentifierByNode.Count == 0)
        {
            return;
        }

        SyntaxTree tree = compilation.SyntaxTrees.Single();
        SyntaxNode instrumented = CoverageRewriter.Instrument(
            tree.GetRoot(TestContext.Current.CancellationToken), sites.IdentifierByNode);

        Compilation probed = compilation
            .ReplaceSyntaxTree(tree, tree.WithRootAndOptions(instrumented, tree.Options))
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText(
                CoverageProbe.Source, cancellationToken: TestContext.Current.CancellationToken));

        Diagnostic[] errors = [.. probed
            .Emit(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken)
            .Diagnostics
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)];

        Assert.True(
            errors.Length == 0,
            $"{description}: instrumenting the sites broke the build: " +
            string.Join("; ", errors.Select(diagnostic => diagnostic.ToString())));
    }

    /// <summary>The opt-in families included: a corpus that skipped them would vouch for nothing about them.</summary>
    private static MutatorCatalog EveryFamily => MutatorCatalog.Of(MutatorCatalog.Names);

    private static (Compilation Compilation, IReadOnlyList<Mutant> Mutants) Analyse(
        string parameters, string member)
    {
        Compilation compilation = TestCompilation.From(
            $"#nullable enable{Environment.NewLine}public class C {{ public {member.Replace("{0}", parameters, StringComparison.Ordinal)} }}");

        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));

        IReadOnlyList<Mutant> mutants = new MutantGenerator(EveryFamily).Generate(compilation);

        // Without this the assertions below pass vacuously on any entry the catalogue ignores, and
        // the corpus would quietly stop testing the thing it was written for. The cases the
        // catalogue is meant to decline live in Declined instead.
        Assert.NotEmpty(mutants);

        return (compilation, mutants);
    }

    private static IReadOnlyList<Mutant> Generate(string parameters, string member)
    {
        Compilation compilation = TestCompilation.From(
            $"#nullable enable{Environment.NewLine}public class C {{ public " +
            $"{member.Replace("{0}", parameters, StringComparison.Ordinal)} }}");

        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));

        return new MutantGenerator(EveryFamily).Generate(compilation);
    }

    private static EmitResult Emit(Compilation compilation, Mutant mutant) =>
        Mutate(compilation, mutant).Emit(
            new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);

    private static Compilation Mutate(Compilation compilation, Mutant mutant)
    {
        SyntaxTree tree = compilation.SyntaxTrees.Single();
        SyntaxNode mutated = tree.GetRoot().ReplaceNode(mutant.OriginalNode, mutant.MutatedNode);

        return compilation.ReplaceSyntaxTree(tree, tree.WithRootAndOptions(mutated, tree.Options));
    }
}
