# Robustness backlog — edge cases inherited from Stryker.NET

Stryker.NET has been in the field for years, and its scar tissue is knowledge. This file is how we
inherit that knowledge **as specifications and tests** rather than as architecture.

The method for every piece of Stryker complexity that looks strange, defensive or historical:

1. find the tests that cover the behaviour;
2. find the associated GitHub issues;
3. find, where it informs, the PR or commit that introduced or fixed it;
4. understand the bug, edge case or constraint that motivated it;
5. only then decide whether that constraint still exists for C#, modern .NET and xUnit 4.

Complexity is not dismissed because it looks excessive. It is dismissed only once we can name what
it was defending against and show that the threat is gone. When the threat remains, we reproduce it
as our own regression test, even though our implementation of the mechanism is entirely different.

**Status vocabulary.** `COVERED` — a KillMutants test fails if the behaviour regresses.
`OPEN` — understood, reproduced, not yet handled. `ACCEPTED` — understood and deliberately not
handled, with the reason recorded.

---

## RB-001 — A mutation must change the node kind, not only the operator token · COVERED

**What Stryker does.** `BinaryExpressionMutator` always constructs a fresh node via
`SyntaxFactory.BinaryExpression(kind, …)` and only then re-attaches the original operator token's
trivia (`Mutators/BinaryExpressionMutator.cs:60-62`). Their design note states the reason outright:
*"Changing the token changes the text representation, but the compiled version will retain the
original operator!"* (`docs/technical-reference/Mutation Orchestration Design.md:33`).

**Why it exists.** Roslyn binds and emits from the node kind. Swapping only the token produces a
tree that *prints* as `age > 18` while emitting the IL of `age >= 18`.

**Does it still apply?** Yes, entirely. This is a property of Roslyn, not of any legacy constraint.
Reproduced independently during this project's design, at IL level: the token-swap variant emitted
`clt`, identical to the original, while the node replacement emitted `cgt`.

**Why it is the worst failure mode we know of.** The mutant compiles, the report looks right, the
tests pass, and it is recorded **Survived** — an invented gap in the user's test suite. Baseline
verification (DEC0005) cannot catch it, because that guards against false *kills*.

**What the guarantee actually says.** Not "the mutated syntax differs" — that is the very thing a
token-only rewrite gets right — but *the emitted program differs*. The check compares the whole
emitted assembly rather than method bodies alone, because a changed string literal can leave the IL
byte-identical (`ldstr` keeps its heap index) while the program plainly differs; comparing the file
covers the metadata heaps too.

**What that comparison depends on, and how it once failed.** `CSharpCompilationOptions` defaults
`Deterministic` to `false`, and the corpus built its snippets without setting it. Measured against
Roslyn 5.9: two emits of an *identical* program then differ, because the module version id and the
header timestamp are generated afresh each time. So the comparison reported every mutant as
different — including one that changed nothing — and the guarantee passed while proving nothing. The
real pipeline was never affected: the compiler command line MSBuild reports carries
`/deterministic+`. With determinism the file is a function of the program alone; measured, the same
program emits byte-identical assemblies through reformatting, an added comment and a changed file
path, and no debug stream is emitted, so nothing carries source positions either.

**Our tests.** Every family in the catalogue carries an
`Every_replacement_carries_the_kind_it_prints` test — `ComparisonOperatorMutatorTests`,
`LogicalOperatorMutatorTests`, `BooleanLiteralMutatorTests` — and the behavioural guard sits in
`ProjectCompilationTests.A_mutant_emits_an_assembly_that_actually_differs_from_the_baseline` and in
`CatalogueCorpusTests.Every_proposed_mutant_changes_the_emitted_program` across the corpus. The rule
is stated in the `IMutator` contract so every new mutator inherits it, and enforced structurally by
`BinaryOperatorMutator`, which builds replacements by kind on behalf of the whole family.
**Every mutator added to the catalogue must be covered by an equivalent assertion.**

**And the guard on the guard.** A check that only ever sees real mutants pass is not evidence, so two
tests hold it up. `The_same_compilation_emits_the_same_bytes_twice` asserts the precondition rather
than assuming it. `A_token_only_rewrite_is_rejected_although_the_syntax_shows_a_mutation` builds this
entry's exact mistake on purpose — a swapped operator token on a node that keeps its original kind —
asserts that the syntax plainly shows `>` where `>=` was, and requires the check to answer that
nothing changed. Removing `WithDeterministic(true)` fails both of them, and only them: the corpus
guarantee itself still passes, which is precisely how the hole stayed invisible.

---

## RB-002 — Source generators contribute code that is not on the source list · COVERED

**What Stryker does.** Runs the generator driver, and re-runs it after every `ReplaceSyntaxTree`
(`Compiling/CsharpCompilingProcess.cs:360-364`). It also detects projects pinning a newer compiler
than its own and logs it by name (`ReferencesNewerCompiler`,
`Buildalyzer/IAnalyzerResultExtensions.cs:115-120`).

**Why it exists.** `CscCommandLineArgs` lists generators under `/analyzer:` but does **not** list
their output among the sources — the compiler produces it during the build.

**Does it still apply?** Yes, and more than before: `[GeneratedRegex]`, `[JsonSerializable]`,
`[LibraryImport]`, Mapperly, Refit and ASP.NET Core minimal APIs are all generator-based. Reproduced:
a project with a `[GeneratedRegex]` partial property failed the baseline with `CS9248`, while
building perfectly under `dotnet build`. Even our trivial fixture's command line carries eight
`/analyzer:` assemblies; the generator project carries seven actual generators.

**Our behaviour.** `SourceGenerators` loads every generator named on the command line and runs it
through `CSharpGeneratorDriver`, with the real `.editorconfig` / `.globalconfig` files the compiler
was given and the project's `AdditionalFiles`, so generators reading MSBuild properties see the same
values they would during a real build.

**Regenerated per mutant, and measured rather than assumed.** Generator output can depend on the
code being mutated, so the driver is re-run for each mutant instead of its output being reused.
Measured on the seven-generator project: the first driver run costs about a second, every later one
**1.4 ms**, against 60 ms to emit and roughly 600 ms to run the tests. Correctness is essentially
free here, so no approximation was needed. This lands on the same behaviour as Stryker, but for a
reason verified on this platform rather than inherited.

**Generated code is compiled, never mutated.** The generated trees must be in the compilation the
mutators read — a semantic model that cannot see generated types answers the binding question
wrongly — but they are excluded from mutation by path. Pinned by a test asserting every mutant comes
from the hand-written file, since the generated regex engine is full of comparisons and arithmetic
that nobody wrote and nobody can fix.

**An analyzer that cannot be loaded is named.** Usually a project pinning a newer Roslyn than
KillMutants runs on, which silently contributes nothing. Those assemblies are recorded and reported
with our Roslyn version attached, rather than surfacing as "KillMutants could not compile your
project".

**Our tests.**
`MutationTestingEndToEndTests.A_project_that_depends_on_a_source_generator_is_mutated_and_tested`,
which fails with `CS9248` if the driver stops running.

---

## RB-003 — A crashed test host must cost one mutant, not the run · COVERED

**What Stryker does.** Keeps a fixture that exists solely for this
(`integrationtest/…/StrykerFeatures/StackOverflow.cs`), a dedicated branch in
`Mutants/Mutant.cs:45-51`, and an `IsAlive` flag for "initialised but the process is gone"
(`AssemblyTestServer.cs:44-51`).

**Why it exists.** A mutation can remove a recursion base case. The resulting
`StackOverflowException` cannot be caught and kills the process before any result is written.

**Does it still apply?** Yes. It is a property of the CLR, not of VSTest.

**Our behaviour.** The runner returns `TestRunOutcome.FromCrash` instead of throwing. The session
then decides by context: during baseline verification a crash aborts the run with a clear message,
because nothing downstream would be trustworthy; for a mutant it is recorded `Killed`, since the
baseline already proved the host runs cleanly unmutated, so the crash is attributable to the
mutation.

**Our tests.** `XUnitTestRunnerTests.A_host_that_writes_no_result_file_is_reported_rather_than_thrown`,
`TestRunOutcomeTests.A_crashed_run_is_neither_a_pass_nor_an_empty_run`.

---

## RB-004 — Warnings-as-errors must be fully neutralised · COVERED

**Why it matters.** A mutation frequently makes live code unreachable (CS0162) or a variable unused
(CS0219). If those still fail the compilation, the mutant is recorded `CompileError` and dropped from
the denominator, silently understating the score for a reason unrelated to the tests.

**The trap.** `WithGeneralDiagnosticOption(Default)` clears `/warnaserror+` but leaves
`SpecificDiagnosticOptions` untouched. Verified against Roslyn 5.9: after that call,
`/warnaserror+:CS0162,CS0219` still maps both to `Error`. `<WarningsAsErrors>nullable</WarningsAsErrors>`
is common in real projects, and our own fixture's command line carries
`/warnaserror+:NU1605,SYSLIB0011`.

**Our behaviour.** Every entry whose value is `Error` is demoted to `Warn`. Suppressions from
`/nowarn:` are preserved — the user silenced those deliberately, and honouring that cannot cost us a
mutant.

**Our tests.** `WarningsAsErrorsTests`.

---

## RB-005 — Compile-time constants cannot be mutated observably · COVERED

**What Stryker does.** Maintains a do-not-mutate list covering `const`, attribute arguments and enum
members.

**Why it exists.** C# copies these values into every *call site* at the consumer's build time.

**Does it still apply?** Yes — it is a language rule. Verified: mutating `const Limit = 18` to `99`
and swapping the assembly left an already-compiled consumer still reading `18`. A nuance worth
recording: the library's *own* code does observe the new value; it is specifically the consumer —
which is the test project — that does not.

**Impact.** Such a mutant is guaranteed to survive however good the tests are. Generating it would
manufacture a gap the user cannot act on and depress the score for no reason.

**Our behaviour.** `MutationSite.IsObservable` excludes `const` fields and locals, default parameter
values, attribute arguments and enum members. They are skipped, not reported.

**Our tests.** `MutationSiteTests`.

---

## RB-006 — Injection is not crash-safe · COVERED

**Why it exists.** A run killed by SIGKILL or a cancelled CI job cannot clean up after itself, so it
leaves a mutated assembly in the developer's output directory. Stryker has the same wound and only
logs it (`ProjectComponents/TestProjects/TestProjectsInfo.cs:51-58`).

**How we first fixed it, and why that changed.** Taking custody of an assembly restored any
abandoned backup before doing anything else. That worked, but it was a rule to remember.

Parallelism made it unnecessary. Each worker now runs from a private copy of the test output
directory, so **KillMutants never writes into the developer's build output at all**. A run that dies
halfway leaves nothing behind but a temporary directory. The failure mode is gone by construction
rather than by cleanup, which is the better kind of fix: there is no longer a rule to forget.

---

## RB-007 — A multi-targeted project yields one command line per framework · COVERED

**Why it exists.** Asking MSBuild about a project that targets several frameworks without saying
which one gives an answer for an unspecified one. Mutants could then be emitted against a framework
the test project never loads.

**Our behaviour.** A project under test is always resolved against the framework of the test project
that reaches it, pinned explicitly on both MSBuild queries. A *test* project that targets several is
refused with a message naming them and the option that lifts the refusal, rather than silently picking
one and reporting a score for a framework the user did not choose — each would need its own run, its
own output and its own verdict. `--target-framework` names the one it runs on (DEC0021); a test project
that does not offer the value stops the run too, instead of dropping out of the report unseen. A
partial run reads the earlier state of such a suite for the same framework: the outer build has no
`TargetFramework`, so a reference conditioned on one is absent from it, and a change removing that
edge would otherwise pass without the library having been seen to lose its suite.

**The framework is the one the test project loads the library for, not its own.** A `net10.0` suite
referencing a library built for `netstandard2.0` alone loads the `netstandard2.0` build, and asking
that library to be analysed "for `net10.0`" stopped the run with NETSDK1005 on a target it never had.
Any `netstandard2.0` library under a modern suite met it. The framework is now the one NuGet
negotiated, read from the suite's `project.assets.json` — transitive references included — and only
when the library does not declare the suite's own framework, where an exact match wins and nothing
is read. The suite is restored first, for the run's configuration and whether or not a restore result
exists: one left by an earlier build names frameworks a library edited since no longer offers, and
trusting it falls back to the very framework this negotiation exists to avoid. When the file cannot
answer, the suite's framework is used, as before.

**This entry was wrong for a while, and that is worth recording.** "Pinned explicitly on the MSBuild
query" was true of the query for a project's *facts* and false of the query for its *compiler command
line*, which named no framework at all. An automated review of the opening pull request found it. The
consequence is not the one this entry predicted: an outer build does not answer for an unspecified
framework, it answers with an empty list and exits zero — measured against the .NET 10 SDK — so
`CscCommandLine.Parse` refused it and the run stopped, blaming a build that had succeeded. A library
targeting two frameworks could not be mutated at all.

The lesson is about this document rather than about MSBuild. COVERED was written from the design,
not from a test, and nothing here exercised a multi-targeted project until
`tests/fixtures/multitarget` existed. An entry claiming a defect is handled has to name what holds it.

**Our tests.** `MultiTargetedProjectTests.A_library_built_for_several_frameworks_is_mutated_for_the_one_its_tests_load`,
against a library built for `netstandard2.0;net10.0` and a test project that loads one of them.

---

## RB-008 — Generated-file exclusion is path-based only · COVERED

**Why it matters.** Mutating generated code reports findings the developer cannot act on: the answer
to "this mutant survived" is to change a template, a schema or somebody else's generator. It also
buries the real findings under hundreds of them.

**What was missing.** The rule was `.g.cs`, `.g.i.cs` and anything under `obj/` — names and
directories, which only catch what we thought of. A project with a custom
`BaseIntermediateOutputPath` puts its intermediates somewhere else entirely; T4 writes its output
beside the template; protobuf and the resx designers use their own conventions; and the next
generator will call its output whatever it likes.

**What Stryker.NET does.** `GeneratedCodeFilterExtension` (`MutantFilters/`) recognises
`*.designer.cs` by name and, more importantly, an `<auto-generated` or `<autogenerated` marker in the
leading comment of the file — a rule its header credits to StyleCopAnalyzers. Neither their rule nor
ours was a superset of the other: they had the header and `.designer.cs`, we had `.g.cs` and `obj/`.

**The rule now.** The union, implemented from the convention rather than from their code. The header
is the part that closes the entry, because it travels *with* the file instead of describing where the
file sits — which is exactly why the convention exists: the C# compiler reads it to suppress analyser
warnings, and T4, protobuf, the designers, XSD and EF all emit it. It is honoured only at the very
top of the file, before any code, as the convention specifies; a comment further down is a comment.

**The path half was wrong on Windows until the suite ran there.** The `obj/` rule was built from
`Path.DirectorySeparatorChar` alone, so on Windows it recognised `\src\obj\x.cs` and missed
`/src/obj/x.cs` — a separator that platform accepts and that .NET treats as equivalent. Measured on a
Windows runner: an `AssemblyInfo.cs` under `obj` was mutated, and its mutants reported as survivors.
The rule now reads a path the way `PathFilter` and `ProjectDiscovery` already did, through both
separators; on Unix the two are the same character, so a backslash stays an ordinary character in a
file name rather than being promoted to a separator.

That the header rule would have caught this particular file anyway is luck, not cover. The entry says
COVERED for two rules, and one of them was working on one platform out of two.

**Our tests.** The `SourceFileTests` suite, in particular
`A_file_that_declares_itself_generated_is_recognised_wherever_it_lives` — an ordinary name, outside
`obj`, recognised on its header alone — `The_header_only_counts_at_the_top_of_the_file`, and
`A_path_written_with_the_platform_separator_is_recognised_too`, which builds its separator at runtime
so it exercises whichever character the platform running it uses.

---

## RB-009 — Retaining every mutant's artefacts will not scale · ACCEPTED

Recorded as a worry, then measured. The worry was wrong about what is retained, and the measurement
says so plainly.

**What was assumed.** "Mutated syntax trees, emitted byte arrays and per-mutant diagnostics are all
held for the whole run." Emitted assemblies are not: `EmitWith` returns them to a local, the sandbox
writes them to disk, and nothing keeps a reference. What a finished mutant actually retains is its
two syntax nodes — whose green nodes are shared with the tree the compilation already holds — a
status, and a diagnostics string only when it failed to compile.

**The measurement.** Resident set sampled every two seconds through a full run over
`KillMutants.Core`, 384 mutants on four cores:

| Point in the run | RSS |
|---|---|
| Start | 39 MB |
| After building the test projects | 41 MB |
| After reading the compiler command lines | 47 MB |
| After building the Roslyn compilation and running the generators | 210 MB |
| Start of the mutant phase | 321 MB |
| End of the mutant phase | 399 MB (peak 402 MB) |

The shape is what settles it. Within the mutant phase, RSS reaches 399 MB after about 100 seconds
and then stays between 396 and 402 MB for the remaining 255 seconds — roughly three hundred more
mutants at no additional cost. Retention linear in the mutant count would have climbed throughout;
it does not. The rise that does happen is the heap reaching its working size against transient emit
buffers, most of which land on the large object heap and are then reused.

**Why it is accepted rather than fixed.** The fixed cost is Roslyn: 280 MB of the 402 is the
compilation, its semantic models and seven source generators, and it is there before the first
mutant. Making the per-mutant state smaller would not move a number that is already flat. If a much
larger solution ever shows a rising profile rather than a flat one, the measurement to repeat is this
one, and the thing to look at first is the compilation, not the mutants.

---

## RB-010 — A mutation can turn a terminating loop into an endless one · COVERED

**Why it exists.** Stryker derives a per-session timeout from the baseline run and force-kills the
test host on expiry, for one reason: a mutation can make a loop never finish. No dedicated mutator is
needed to reach this. The arithmetic family already does it — rewriting `value = value + 1` to
`value - 1` makes a `while (value <= limit)` condition permanently true.

**Our behaviour.** `TimeoutPolicy` derives the budget as `baseline x factor + margin`, defaulting to
three times the baseline plus thirty seconds. The default is deliberately generous: a mutant wrongly
reported as timed out hides a real gap in the tests, which is worse than waiting. `ProcessRunner`
kills the entire process tree on expiry, and the mutant is recorded `Timeout` — counted as a
detection in the score, because a mutation that hangs the suite did change observable behaviour.

**The trap, met head-on while writing the test.** The first fixture used `int` counters and the
mutant was reported *killed*, not timed out. The decrementing counter reaches `int.MinValue`, wraps
to `int.MaxValue`, and the loop condition goes false — so it finishes after about two billion
iterations, in roughly seventeen seconds. Widening the counters to `long` puts the wrap around nine
quintillion iterations away. The lesson generalises beyond the fixture: **many mutants that look like
infinite loops are merely very slow ones**, which is an argument for the budget being a deadline
rather than an attempt to detect non-termination.

**Our tests.** `MutationTestingEndToEndTests.A_mutation_that_never_terminates_is_recorded_as_timed_out`
runs the real tool against a real project and asserts the arithmetic mutant times out while the other
three are killed. `ProcessRunnerTests.A_process_that_never_finishes_is_killed_and_reported_as_timed_out`
pins the kill itself, and `TimeoutPolicyTests` the arithmetic of the budget.

---

## RB-011 — A mutation that cannot compile is cost without signal · COVERED

**Why it matters.** `"a" + "b"` is concatenation; `"a" - "b"` does not exist. An arithmetic mutator
that rewrote it would produce a mutant that fails to emit — a correct outcome, but a useless one that
costs analysis and clutters the report.

**The general answer, rather than a list.** Every binary mutator asks the compiler whether the
replacement would bind, via `GetSpeculativeTypeInfo`. One rule rejects string concatenation,
user-defined types declaring only one operator of a pair, and every case nobody has thought of yet —
while allowing delegates, where both `+` and `-` exist.

**The trap inside the trap.** The test must be on the resulting **type**, not on the symbol. Verified
against Roslyn 5.9: `a && b` rewritten to `a || b` binds to a *null symbol* — the conditional
operators on `bool` have no operator method — while still yielding type `bool`. A symbol-based check
compiles, passes a casual review, and silently discards every logical mutant. Our own family tests
caught it.

**Our tests.** `ArithmeticOperatorMutatorTests.String_concatenation_is_not_mutated`,
`A_type_that_declares_only_one_operator_of_the_pair_is_not_mutated`,
`A_type_that_declares_both_operators_is_mutated`, and the `LogicalOperatorMutatorTests` suite, which
is what fails if the check regresses to the symbol.

---

## RB-012 — Reading the compiler command line can destroy the build output · COVERED

Found while making multi-project solutions work, and the single most surprising thing in this file.
Two switches that look like sensible isolation are actively harmful, and neither fails visibly on a
single-project solution.

**`IntermediateOutputPath` is global.** Redirecting it to keep generated artefacts out of the user's
`obj` directory propagates to every referenced project, so the command line points at reference
assemblies in a directory where the compiler was never allowed to run. Any project with a project
reference then fails with `FileNotFoundException` before it can be mutated.

**`CopyBuildOutputToOutputDirectory=false` deletes the built assembly.** With the copy suppressed and
the compiler skipped, MSBuild's incremental clean sees an assembly it did not write and removes it
from `bin`. Verified: querying `Core` deleted `Core/bin/Release/net10.0/Core.dll`, and the next
project's query then failed trying to copy the reference that had just vanished.

**Our behaviour.** Neither switch is used. `CoreCompile` is forced to re-run by deleting the cache
file its incremental check reads — a file MSBuild regenerates — and the query runs *after* the real
build, so the intermediate assembly still exists, the copy succeeds and nothing is cleaned.

**Where this knowledge lives, and why inheriting it was not enough.** Stryker contains none of these
properties; it delegates the whole problem to Buildalyzer, whose `MsBuildProperties.DesignTime` is a
set of about fifteen global properties meant to be used together — including `SkipCopyBuildProduct`,
`BuildProjectReferences` and `UseCommonOutputDirectory` alongside the
`CopyBuildOutputToOutputDirectory` we reached for alone. Taking one property out of a coordinated set
is what produced the bug.

But applying that set wholesale does **not** fix it, which was measured rather than assumed: with the
full canonical design-time properties, one fixture project still returned an empty command line and
the built assemblies were still deleted from `bin`. Buildalyzer's constraint is not ours. It analyses
projects and never needs their build output to survive; KillMutants analyses a project and then runs
tests against those very artifacts. The lesson is therefore sharper than "read the dependency you
replaced": when you drop a dependency you inherit its problem space but not its scar tissue, and its
scar tissue may not even fit your problem.

**The ordering is now a rule, not an accident.** Build every test project, then read every compiler
command line, then inject. MSBuild must not run before the build, because the query depends on its
output; and must not run after injection, because `dotnet build` and `dotnet test` both copy the
pristine assembly back over the mutant.

**Our tests.** `MutationTestingEndToEndTests.Several_projects_and_several_test_suites_are_all_covered`,
which runs from a clean checkout and fails if either switch comes back.

---

## RB-013 — The timeout budget is measured alone but spent under load · COVERED

The per-mutant budget is derived from a baseline run that happens with nothing else running, while
mutants are then tested with up to `--parallel` siblings competing for the machine. A healthy but slow
mutant could exceed its budget purely because of that contention and be recorded `Timeout` — counted
as a **detection**, so the effect is to *inflate* the score rather than to depress it. That is the
worst direction for an error to go in: the suite is credited with catching something it never
noticed.

**What contention actually costs.** Measured on a four-core machine: four concurrent runs of the
fixture's start-up-dominated suite took 0.444–0.514 s against 0.431–0.444 s alone — 18% worse at the
tail, which the default budget of three times the baseline plus thirty seconds absorbs many times
over. A CPU-bound suite has no such bound, though, because the test host parallelises internally as
well: the demand is workers times the host's own threads, against however many cores exist.

**The options, and why the chosen one is not a bigger number.** Scaling the factor by the worker
count, deriving the baseline under load, or simply widening the margin all make a false timeout less
likely without making it impossible, and each buys that by making every genuine endless loop slower
to detect. Re-running the timeouts once the workers have finished removes the cause instead: at that
point nothing else of ours is running, so a mutant that still exceeds its budget is slow on its own
merits. The cost is one extra run per timeout, and timeouts are rare — on a suite where they are not,
they are already the mutants dominating the run.

**What that cost comes to, and why it is not cut further.** #83 measured it on `just-dummies`: 21
endless loops among 5,645 mutants, confirmed one after the other in 33 minutes, 43% of the run. A
genuine endless loop always runs to the end of its budget, so the phase costs one budget per
timeout it re-runs, and none of the ways to pay less keeps the guarantee. Re-running several at
once brings back the contention the phase exists to remove. A shorter budget makes a false timeout
*more* likely, the direction this entry guards against. A budget scaled by the number re-run
together gains nothing, since each loop then runs that much longer. Two things were done instead.
A timeout reached with no other mutant running beside it — every one with a single worker, and the
last ones of a pass once the other workers have finished — is already the measurement the
confirmation would take, and is believed without a second run. And the phase says when it starts
about how long it will take if each mutant times out again, so a long end of run is not mistaken
for a hang. An estimate, not a maximum: a target with several test projects gives each its own
budget.

**Our tests.** `TimeoutConfirmationTests.A_timeout_that_does_not_reproduce_alone_is_not_believed`,
which injects a timeout into the first mutant exactly as contention would, while another worker is
testing a mutant beside it, and requires the run to reach that mutant's real verdict anyway;
`A_timeout_that_does_reproduce_is_still_recorded`, so the confirmation cannot quietly turn a genuine
endless loop into a survivor; and `A_timeout_reached_alone_is_not_run_again`, so a single worker
pays one budget per endless loop rather than two.

---

## RB-014 — Process startup is now the floor · ACCEPTED

With coverage-driven selection in place, a mutant's run costs roughly 0.5 s to launch a test host
against 0.12 s of actually testing. Selecting fewer tests can no longer help much; the launch
dominates.

The obvious next lever is a warm, reused test host, and it is **deliberately refused**. Stryker, which does reuse hosts, needs explicit points at which
they are reset (`MicrosoftTestPlatformRunnerPool.cs:96,140`); we would need the same discipline, and
an assembly already loaded by a warm process is not re-read from disk at all. A tool whose whole purpose is to tell the
truth about a test suite cannot buy speed with a mechanism that quietly reports mutants as killed
when they were not.

Recorded as accepted rather than open: the cost is understood, the alternative is understood, and
the trade has been made on purpose.

---

## RB-015 — A deletion mutator can change the type, not only the value · COVERED

Found while adding the `NullCoalescing` family in M9, and the reason that family is not the one-line
rewrite it looks like.

**Why it matters.** `a ?? b` is very often there to *remove* nullability rather than to supply a
fallback value. Dropping the fallback then leaves an expression of a different type:
`int total = count ?? 0` mutated to `int total = count` is a hard error (CS0266), not a mutant. Worse,
the reference-typed case is not symmetric with it — `string s = name ?? ""` mutated to `string s = name`
compiles, because the nullability complaint is a warning, and warnings are already neutralised for
mutant compilations by RB-004. So a naive rule silently produces useful mutants in one half of the
cases and compile errors in the other.

**The rule.** Classify the conversion the compiler would have to make from the left operand alone to
whatever the surrounding code expected: `ClassifyConversion(coalesce.Left, GetTypeInfo(coalesce).ConvertedType)`,
and propose the mutation only when that conversion exists and is implicit. This keeps the widening
cases mutable (`object o = text ?? fallback`) and rejects exactly the nullability-removing ones.

**Why not the mirror mutation.** Rewriting `a ?? b` into `b` is tempting for symmetry, and is
deliberately not done: it discards the left operand and any side effect it carries, which turns a
missing-coverage signal into an unrelated behaviour change. The surviving mutant would be true but
uninformative.

**The neighbouring case, same milestone.** `Conditional` swapped the branches of `c ? a : b` (it
forces the condition each way since DEC0017), and a
ternary whose branches are the same expression would yield a mutant that behaves exactly like the
original: guaranteed to survive, for a reason that says nothing about the tests. Those are skipped.
The binding check for this family also had to be *weaker* than the binary one: a conditional need not
have a natural type — `flag ? 1 : null` only acquires one from its target — so a null type must not be
read as a failure the way `BinaryOperatorMutator` reads it.

**Our tests.** `NullCoalescingMutatorTests.A_fallback_that_removes_nullability_is_not_dropped`,
`A_left_operand_that_widens_to_the_expected_type_is_dropped`,
`ConditionalExpressionMutatorTests.A_ternary_with_identical_branches_is_not_mutated`,
`A_target_typed_conditional_is_mutated`, and the end-to-end
`Every_mutator_family_is_exercised_against_the_fixture`, which fails if any family stops producing
mutants against a real project.

---

## RB-016 — A mutation must not orphan a declaration · COVERED

Found on the very first run of KillMutants against its own source, which is the whole reason M10 did
that. It showed up twice, in two different disguises, before a single mutant had been tested.

**The underlying fact.** A pattern variable or an `out` variable is definitely assigned only
**conditionally** — "assigned when this expression is false" — and every mutation this tool makes to
such an expression changes when its parts are evaluated. This, which is ordinary C# and everywhere in
this codebase:

```csharp
if (node is not BinaryExpressionSyntax binary ||
    !Replacements.TryGetValue(binary.Kind(), out IReadOnlyList<SyntaxKind>? replacements))
{
    yield break;
}
```

mutated from `||` to `&&` leaves both `binary` and `replacements` unassigned at every later use:
`CS0165`. The same happens to a ternary — swapping the branches of
`d.TryGetValue(k, out var v) ? v : 0` moves `v` into the branch where it was never assigned. Sixteen
mutants in the first dogfood run were compile errors, every one of this shape.

**The second disguise, and the one that stopped the run.** The coverage probe erases the same state
for a different reason: `Hit(id, value)` returns its argument, so it cannot change what an expression
*evaluates to*, but conditional definite assignment does not survive being passed through a method
call. Wrapping that same `||` produced ten `CS0165`s across seven files, and the instrumented build
failed outright — no coverage, no run, no report.

**Why it was invisible until now.** The fixture code — comparisons, arithmetic, a ternary, a
null-coalesce — contains no pattern variables at all. The entire family sat outside what fixtures
could reach. Only real code has guard clauses.

**One rule, both symptoms.** An expression that declares a variable anywhere beneath it is not
mutated. That is checked once, at generation, in `MutationSite.DeclaresAVariable` — and because a
site is by definition a node some mutant replaces, a node that is never mutated is never instrumented
either. The instrumentation failure disappears as a consequence rather than needing a rule of its own.

The rule is deliberately blunt: any declaration beneath the node, even one nothing reads afterwards.
What it costs is that rare mutation; what it buys is that neither failure can recur.

**The one boundary it stops at (#78).** "Even one whose scope could not escape it" was how the
rule first read, and the scope that cannot escape is a lambda's. On `Reefact/enum-member-name-binding`
at `bc6eda9`, `EnumContract.cs:184` reads
`names.OrderByDescending(member => byClrName.TryGetValue(member, out object? value) ? PopCount(value) : 0)`,
and no family had a mutant anywhere on the line — `Linq`, asked for, made five on the project and
none here, although `OrderBy` is its twin and binds. The `out` variable is scoped to the lambda:
replacing the call, or wrapping it in the probe, changes nothing about when the lambda's own parts
are evaluated, so neither CS0165 nor the instrumented-build failure can happen. A lambda, an
anonymous method or a local function strictly beneath the node is therefore not walked into; the
node that *is* the lambda still declares what it declares. The ternary inside that lambda is refused
as before, because the declaration is in its own condition with no boundary between. RB-030's walk
stops at the same boundary, for the same reason: an assignment inside a lambda never makes a
variable definitely assigned outside it. Stryker.NET made the `OrderBy` mutant and reported it
survived; applied by hand, the full suite kills it with three failures — a mutant lost, not a gap
missed, on the kind of line where `Linq` has its mutants.

**Our tests.** `MutationSiteTests.An_expression_that_declares_a_variable_is_not_mutated`, which also
asserts that the ordinary expressions beside the guard are still mutated — a rule that swallowed the
file would pass a weaker test. `A_declaration_inside_a_lambda_does_not_refuse_the_expression_around_it`
and `An_assignment_inside_a_lambda_does_not_refuse_the_expression_around_it` hold the boundary from
both sides, and `A_linq_call_whose_lambda_declares_a_variable_is_mutated` is the line above.

---

## RB-017 — The probe cannot accept every type a site can have · COVERED

The sibling of RB-016, and the reason its "sites are never instrumented if they are never mutated"
argument does not close the subject entirely.

**Why it matters.** The recorder is `T Hit<T>(int id, T value)`, and C# does not let every type be a
`T`. Verified against the .NET 10 SDK:

```
error CS9244: The type 'Span<int>' may not be a ref struct or a type parameter allowing ref
              structs in order to use it as parameter 'T'
```

A conditional expression is a mutation site, and `flag ? a : b` over two spans has exactly that type.
So this is reachable in ordinary code, and unlike RB-016 the mutation itself is perfectly valid — it
is only the *measurement* that cannot be expressed.

**Why the obvious repair is refused.** `where T : allows ref struct` fixes it in one word, and needs
C# 13. The probe is compiled into the **user's** project, whose language version we do not control;
[DEC0007](decisions/0007-measure-coverage-with-a-type-preserving-probe-en.md) keeps that source
deliberately conservative for exactly this reason. Buying coverage for spans at the price of refusing
to run on an older language version is the wrong trade.

**The rule.** A site whose value is a ref struct, a pointer, or `void` carries no recorder. Its
mutants are then tested against the whole suite, which is slower and never wrong. This is what makes
`CoverageMap.TestsReaching` answer three things rather than two: a list of tests, an empty list
(measured, nothing reaches it — `NoCoverage`), and `null` (not measured — run everything). Collapsing
the last two would report `NoCoverage` against code the tests do exercise.

**Our tests.** `MutationSitesTests.A_site_whose_value_is_a_ref_struct_carries_no_recorder`,
`An_ordinary_expression_still_carries_one`,
`Every_mutant_keeps_a_representative_and_every_site_lands_in_one_bucket`.

---

## RB-018 — A generator is rarely one file, and is not the developer's code · COVERED

Found by building the fixture this entry now rests on: a source generator with a helper assembly of
its own, referenced the way a packaged generator is. Two independent defects, either of which was
enough to make a perfectly ordinary project unusable.

**The generator's dependency did not load.** `AnalyzerLoader.AddDependencyLocation` did nothing, on
the stated grounds that "dependencies resolve from the analyzer's own directory, which the default
context already probes". Measured against the .NET 10 SDK: it does not.
`AssemblyLoadContext.Default` resolves a loaded assembly's dependencies through the *host's* probing
paths, not the loaded file's directory, so the generator threw `FileNotFoundException` during
initialisation. Roslyn reports that as `CS8784` — a **warning** — so the generator silently
contributed nothing and the project then failed to compile for want of the code it should have
produced, with an error that blamed KillMutants for a reconstruction that was in fact correct.
Mapperly, Refit and protobuf all ship helper assemblies, so this is the common shape rather than an
exotic one.

The fix records the directory of everything Roslyn registers and serves misses from there, through
`AssemblyLoadContext.Default.Resolving`. Hooking the fallback rather than loading eagerly is what
makes it safe: the event fires only after the normal search has failed, so an analyzer directory can
never win over the host's own `Microsoft.CodeAnalysis` and type identity across the boundary holds.

**The generator was being mutated.** A generator is referenced with `OutputItemType="Analyzer"` and
`ReferenceOutputAssembly="false"` — it runs inside the compiler at build time, and its assembly never
reaches the test project's output directory. Discovery followed the reference anyway, so the run
mutated the generator's own source. Every one of those mutants is uncoverable by construction: the
tests do not execute that code, and there is no assembly in the output directory to swap. Measured on
the fixture: ten of twelve mutants came from the generator, and now that uncovered mutants count
against the score (RB-012's sibling, and the reason this was worth finding), they dragged a project
with perfectly good tests from 100% to 16.67%. Project references are now followed only when they
contribute an assembly the tests will load.

**What this establishes about generator support, and what it does not.** A generator whose helper
assemblies sit beside it on the compiler's analyzer list now works. A generator built against a newer
Roslyn than the one KillMutants runs on still cannot be inspected — that is recorded in
`SourceGenerators.Unloadable` and reported by name rather than surfacing as an unexplained compile
error. A generator needing a *different version* of an assembly the host has already loaded will get
the host's: the `Resolving` fallback never fires for an assembly that resolved. That last one is
**accepted** rather than fixed. Loading analyzers into their own context would address it and would
require sharing the Roslyn assemblies across the boundary by hand, which is a great deal of machinery
for a case we have not yet seen.

**Our tests.** `MutationTestingEndToEndTests.A_source_generator_with_a_dependency_of_its_own_is_run_and_not_mutated`,
against `tests/fixtures/generator`, which fails on either defect alone.

---

## RB-019 — A pattern is made of constants, and a recorder is not one · COVERED

The one entry in this file that came from reading Stryker.NET rather than from running our own tool,
which is what the method in the header is for.

**How it was found.** Their orchestrator list carries a `ConstantPatternSyntaxOrchestrator` whose
whole body is "block injection here, restore it after". Nothing in it says why, so the question was
whether the constraint it defends against still exists for us — our instrumentation is a wrapping
call rather than an injected switch, so most of their placement rules do not apply. This one does.
Measured against the .NET 10 SDK: instrumenting the literal in `s is "abc"` yields
`CS9135 - a constant value of type 'string' is expected`, and the same for a switch expression arm.
The instrumented build fails, so the run stops before a single mutant is tested.

**The rule.** No site with a `PatternSyntax` or `SwitchLabelSyntax` ancestor carries a recorder. A
`when` clause is deliberately outside it: it is a sibling of the pattern rather than part of it, and
its expressions are ordinary code. A pattern that is itself a site, which the `Pattern` family makes of
`< 0 or > 100` (DEC0018), carries none either: it is not an expression, and a call has nothing there
to wrap.

**What stays.** The *mutation* is unaffected and must be: `s is "abc"` rewritten to `s is ""` is a
constant, compiles, and changes what matches. This is a rule about recorders, exactly like RB-017 —
the mutants at those sites are tested against the whole suite instead of a measured subset.

**Our tests.** `MutationSitesTests.A_site_inside_a_pattern_carries_no_recorder`,
`A_site_in_a_when_clause_still_carries_one`, and the corpus entries "a literal in a constant pattern"
and "a literal in a switch expression arm", which assert both halves at once: the mutants compile and
differ, and instrumenting the file still leaves it building.


---

## RB-020 — A second run in one process reuses the first run's generators · OPEN

**How it was found.** Writing the test for RB-021, by accident. Two end-to-end tests in one process
run against the same generator fixture: the first adds a generator that throws, the second uses the
fixture unchanged. The second failed, deterministically, on three runs out of three — and it failed
because it was running the *first* test's generators.

**The mechanism.** `SourceGenerators.AnalyzerLoader` loads a project's generator assemblies with
`AssemblyLoadContext.Default.LoadFromAssemblyPath`. That context caches by assembly *identity*, not
by path, so the second call for a `Sample.Generator.dll` at a different path returns the assembly
already loaded from the first path — whatever it contains, and even when that path no longer exists.
The `Directories` list the `Resolving` fallback searches is `static` as well, so one run's analyzer
directories stay on the list for every run after it.

It shows up in two shapes, both observed. The second run gets the first run's generators — the case
above — or it gets no generators at all: running the whole suite, a run of the generator fixture
reported eight generators where it should have had nine, the project's own having quietly
contributed nothing, and the compilation then failed on the code it should have produced. Nothing
was recorded as unloadable, so the run had no idea anything was missing.

**What it costs.** Nothing through the CLI, which runs one session per process and exits. Through the
library API — `MutationTesting.RunAsync` called twice, which is what our own tests do and what a
watch mode or an IDE integration would do — a second run silently generates with the first run's
generators. The compilation is then not the project's, and every verdict measured against it
describes something else. That is the failure this tool exists not to produce, reached by a path the
shipped tool does not currently take.

**A second consequence, on Windows only.** An assembly loaded into a context that is never unloaded
stays *open*, and Windows will not delete an open file. Measured on a Windows runner: two end-to-end
tests failed in teardown with `UnauthorizedAccessException: Access to the path 'Sample.Generator.dll'
is denied` while removing the temporary directory the fixture had been copied into - every assertion
in both tests having passed. Linux and macOS delete the file regardless and say nothing.

So a library caller running KillMutants in-process on Windows cannot clean up the directories a run's
analyzers came from, for as long as the process lives. That is a leak rather than a wrong verdict,
which is why it does not change this entry's priority - but it is the same root cause wearing
different clothes, and it is what makes the fix below matter on Windows sooner than elsewhere.

**Why it is open rather than fixed.** The fix is the one RB-018 already declined: give the analyzers
their own `AssemblyLoadContext` and share the Roslyn assemblies across the boundary by hand. That is
real machinery, and it belongs in a change of its own rather than at the end of an unrelated one.
Until then, our own generator fixture renames its assembly when it carries a deliberately broken
generator, so the collision cannot reach another test, and `FixtureCopy.Dispose` tolerates a
directory Windows will not let it remove.

**Our tests.** None yet for the reuse itself. That is what OPEN means here. The Windows lock is
tolerated rather than tested, since a test asserting that a file stays locked would be a test
asserting the defect.

---

## RB-021 — A generator that fails is a warning, and warnings do not stop a run · COVERED

**How it was found.** An automated review of the pull request that opened this repository pointed at
`SourceGenerators.Run` discarding the diagnostics `RunGeneratorsAndUpdateCompilation` returns. It was
right, and the reason it matters is the severity.

**What was measured.** Against Roslyn 5.9, a generator throwing from its initialiser is reported as
`CS8784`, severity **Warning**; one throwing while generating is `CS8785`, also a warning. In both
cases the generator contributes nothing and the compilation still emits. That is correct behaviour
for a compiler — the errors that follow point at the real problem — and it is the wrong behaviour to
inherit silently: RB-004 already relaxes warnings-as-errors, so nothing downstream would have
noticed.

**Why it is not merely a compile error.** When the missing code is required, the emit fails and the
run stops loudly; that case was never in doubt. The dangerous one is a generator whose output the
selected tests do not exercise: the assembly emits, the baseline passes, mutants are killed, and the
score describes an assembly the project does not build.

**The rule.** A generator run carries its failures out with it. Reconstructing the baseline, a
failure is fatal — everything the run measures is compared against that compilation. Emitting a
mutant, it is not: a mutation can genuinely break what a generator reads, so the mutant is reported
as one that could not be built, which the score leaves out and the run reports as untestable. An
error from a generator counts as a failure too: the project built before KillMutants touched it.

**Our tests.** `SourceGeneratorFailureTests`, which pins the two diagnostic ids and their severity
and proves a generator's own warnings are not treated as failures, and
`FailedGeneratorTests.A_run_stops_rather_than_reporting_on_a_compilation_a_generator_did_not_finish`,
which adds a throwing generator whose output nothing needs — so the build still works, and only the
new rule stops the run.

---

## RB-022 — Every emit builds a new generator driver · ACCEPTED

**How it was found.** The same automated review as RB-021 pointed out that
`SourceGenerators.Run` discards the driver `RunGeneratorsAndUpdateCompilation` returns — the one
holding Roslyn's incremental state — so a project with hundreds of mutants runs its generators from
cold hundreds of times instead of getting the cached subsequent runs the design documents.

**What was measured.** The claim is accurate about the mechanism and wrong about what it costs.
Against the .NET 10 SDK on `tests/fixtures/single`, which carries eight generators without asking for
any of them — `Microsoft.Interop.LibraryImportGenerator` and its siblings ship with the framework:

| | Cost |
| --- | --- |
| First generator run in the process | 1 139 ms |
| Every run after it | 4.5 ms |
| The whole emit around it | 9 ms |

The first run is assembly loading and JIT. That is paid once per process however the driver is held,
so it is not what driver reuse would save; the 4.5 ms is. Against our own last self-run — 499 mutants
in 7.4 minutes — reusing driver state could recover about two seconds, under one percent of the run,
and the mutant phase is dominated by launching test hosts rather than by anything Roslyn does.

**Why it is accepted rather than fixed.** A driver is state, and mutants are tested on several
workers at once. Buying under one percent of a run with state shared across those workers is a poor
trade in a tool whose worst failure is a verdict that is quietly wrong — and RB-020, on the same
page, is what sharing loader state across runs already cost us. This is recorded rather than done, so
that the next person to notice the discarded driver finds the measurement instead of repeating it.

---

## RB-023 — A sandbox isolates the assembly, not the filesystem the tests touch · OPEN

**How it was found.** By running the test a second field report proposed: sweep the same project at
concurrency 1 and at concurrency N, and require the verdicts to match mutant by mutant. If they do
not, the tool is measuring the machine rather than the code.

**What was measured.** This repository, 516 mutants, four cores:

| | `-p 1` | `-p 4` |
| --- | --- | --- |
| Killed | 156 | 158 |
| Survived | 169 | 167 |
| Timed out | 0 | 0 |
| Score | 30.23 % | 30.62 % |

Two mutants out of 516 — 0.4 % — survive alone and are killed under load. Both are in
`MsBuildQuery`, and both killers belong to `ProjectCompilationTests`, the one test class that runs a
real MSBuild against the repository's shared fixture directory. One of the two inverts the guard that
forces `CoreCompile` to run, so whether it is observable depends entirely on a cache file in a
directory the other three workers are also writing to.

**The mechanism.** Each worker gets its own sandbox, and the sandbox holds the assembly under test.
It does not hold anything the tests reach on their own: a fixture directory, a temporary path, a
database, a port. Four workers therefore run four copies of a suite that was written to run once, and
`DisableParallelization` inside one test process says nothing about four of them.

**What it is not.** Not the timeout failure the field report described — no mutant timed out in
either sweep, and the budget was never close. This is the same class of defect arriving by a
different route: a verdict that depends on something other than the code under test.

**What is already there.** `--verify-kills` re-runs a sample of the mutants reported killed, on their
own, and records a disagreement without changing the status. That is exactly the mechanism that
catches this, and in the `-p 4` sweep it sampled ten of 158 kills and did not draw either of the two.
The sample size is now reported, so the strength of the check is visible rather than assumed.

**Why it is open.** Isolating the filesystem a test suite reaches is not something this tool can do
from the outside without deciding what "the filesystem a test suite reaches" means — a copy of the
whole repository per worker is the honest version and it is expensive. The alternatives worth
weighing are: making the sample size default to something meaningful rather than zero, verifying
survivors as well as kills, and simply saying in the report that a suite touching shared state will
not give the same answer at two concurrencies. None of them is free, and picking between them is a
decision rather than a fix.

**Our tests.** None. The reproduction is two full sweeps of this repository, which is not a test.

---

## RB-024 — The compiler server caches an analyzer assembly past the life of its directory · COVERED

**How it was found.** By refusing to accept "flaky". The generator fixture failed to build from
inside the test host perhaps one run in three, all session, with a message blaming a generator
dependency that was plainly on disk. It passed every time it was run by hand.

**Reproduced with no part of this tool involved.** Plain `dotnet build`, three commands:

1. Build a copy of `tests/fixtures/generator`, whose analyzer assembly is `Sample.Generator.Support`.
2. Delete that copy.
3. Build a *fresh* copy of the same fixture.

The third step fails, every time:

```
CSC : warning CS8784: Generator 'LimitsGenerator' failed to initialize ...
      Could not load file or assembly 'Sample.Generator.Support, Version=1.0.0.0' ...
      The system cannot find the path specified.
Ages.cs(8,23): error CS0103: The name 'Limits' does not exist in the current context
```

The shared compiler server outlives the build that started it and caches analyzer assemblies by
identity. The second build gets the first build's copy, loaded from a directory that no longer
exists. `-p:UseSharedCompilation=false` makes it succeed.

**Why it is ours to know about.** It is the same defect as RB-020 in a different process: an assembly
identity resolved from a stale path, reported as a warning, leaving generated code missing and the
compilation to fail somewhere else entirely. Ours is in `AssemblyLoadContext.Default`; this one is in
the SDK's build server. Neither says what actually happened.

**What was done.** `UseSharedCompilation` is off for the generator fixture, which is the only fixture
that builds an analyzer and the only one copied per test. It is deliberately *not* set in the
product: a user builds their project in place, so the stale path never arises, and disabling the
compiler server would cost them build time for a problem they do not have.

**What it explains.** Every intermittent failure of the generator end-to-end tests recorded during
this work, including the one that first sent us looking at RB-020. RB-020 is still real and still
open - it was measured separately, in our own process - but it was not the cause of the build
failures.

## RB-025 — Test support is not the subject, and xUnit's own advice made it worse · COVERED

**How it was found.** A review of DEC0010, on the fifth pass over the same rule. Each earlier pass
had found the fix resting on something the change itself could delete; this one found the fix resting
on a classification the tool does not make. Running the tool on the shape it described then found
something worse, and the reading that predicted it was wrong.

**What the reading said.** That `Tests -> TestSupport -> ProjectA` would lose `ProjectA`, because
discovery stops walking at a test project.

**What the run said.** It never got that far:

```text
Discovering projects - Sample.Library.Tests
Building test projects - Sample.Support
'Sample.Support' cannot be used: KillMutants could not find 'xunit.v3.core.dll' ...
```

xUnit v3 refuses to be referenced by a class library - *"xUnit.net v3 test projects must be
executable ... If this is not a test project, reference xunit.v3.extensibility.core instead"* - so a
helper library has to reference `xunit.v3.assert` or `xunit.v3.extensibility.core`. Both begin with
`xunit.v3`, and `IsTestProject` matched that prefix. The library was therefore classified as a test
suite, the run tried to launch it, and it stopped. **Following xUnit's own instruction made a project
impossible to measure.**

**The fix, in two halves.** A test project must now also be `Exe` - the same condition xUnit enforces
at build time. That covers every support library that references xUnit, which is most of them, with
nothing for the user to declare.

`Exe` alone is not enough, and review caught the overclaim before it shipped: an executable
referencing `xunit.v3.extensibility.core` is not a test project either, and calling one would make it
a wall in the reference graph rather than a hole. Measured against the 4.0.0 packages, by building an
executable with a `Main` of its own against each:

| Package | Builds with its own `Main` | `xunit.v3.core.dll` in output |
| --- | --- | --- |
| `xunit.v3`, `xunit.v3.core`, `xunit.v3.mtp-v2` | no - CS0017, xUnit already supplied one | - |
| `xunit.v3.extensibility.core` | yes | **yes** |
| `xunit.v3.assert` | yes | no |

The middle row is the sharp one: such a project passes the prefix test *and* the runnability check
this tool makes after the build, so nothing downstream would have caught it. So the package is now
matched by name against the four that pull in `xunit.v3.core.mtp-v2` - the package that generates the
entry point - and xUnit's own `XunitTestProject` property is asked first. That property is set in
`xunit.v3.core.mtp-v2`'s `buildTransitive` props, so it recognises flavours this tool has never heard
of; it arrives through NuGet's generated imports, so it is empty until the project has been restored
- measured `true` on a restored project and empty on the same one with its `obj` removed - and
discovery runs before anything is built. Neither question suffices alone.

The rest is declared, because for a plain library of builders no structural fact separates it from
the code under test: `<KillMutantsTestSupport>true</KillMutantsTestSupport>` suppresses the project as
a target without hiding what sits behind it - a hole in the graph, not a wall, exactly as an exclusion
is.

A second review round added the precedence between the two, which was missing: a declaration outranks
detection, so the two answers can never both be yes. Without it, discovery reaches its test-project
check first and stops walking there, and a declared helper that happens to be a runnable test
application would be launched as a suite and would hide everything it references - the declaration
silently ignored, which is the one thing a declaration must never be.

**What it was costing.** Measured on `tests/fixtures/testsupport`, whose support library carries one
comparison of its own:

| | Mutants | Score |
| --- | --- | --- |
| Undeclared | 4, in two files | 25 % |
| Declared | 2, in the library under test | 50 % |

Scaffolding nobody set out to measure was halving the reported score.

**What is still open.** DEC0011's `--since` boundary. A change to a *declared* support library can
now be recognised as test-side, which is what that record needs; a change to an undeclared one still
cannot, and neither can a change to shared configuration outside a test project. The guarantee stated
there is unchanged: it covers recognized test projects, and this entry narrows how much sits outside
them rather than closing the boundary. That bounded wording is itself why this entry exists - the
document once said "never a false green" - and it stays bounded.

**Our tests.** `ProjectFactsTests` pins the truth table both ways: `xunit.v3.assert` on a library, an
executable referencing `xunit.v3.extensibility.core`, an executable that references no test framework,
and a flavour nobody has named that xUnit's own property vouches for. `TestSupportProjectTests` runs all three
end-to-end: the production code behind a support library is reached, an undeclared support library is
mutated like any other project, and a declared one is skipped without hiding what it references.


## RB-026 — A repository behind a symbolic link loses its transitive project references · COVERED

**How it was found.** The macOS leg of CI failed three end-to-end tests that pass on Linux and
Windows, with `CS0103: The name 'Money' does not exist in the current context` - a test project
compiling without the library it is meant to exercise.

**What it is.** On macOS `Path.GetTempPath()` returns a path under `/var`, which is a symbolic link to
`/private/var`. MSBuild resolves the link for the referenced projects and not for the one it was
handed. The restore log says both spellings, two lines apart:

```text
Restored /private/var/.../Sample.Support/Sample.Support.csproj
Restored /var/.../Sample.Library.Tests/Sample.Library.Tests.csproj
```

and the transitive reference is lost between them: `Tests -> Support -> Library` compiles without
`Library`.

**It is not a macOS defect.** Reproduced on Linux by planting the same fixture behind a symbolic link
and building through it - the identical error, from plain `dotnet build`, with KillMutants not
involved at all. What is ours is the end-to-end harness, which handed MSBuild a path shape no real
repository has.

**The fix.** `FixtureCopy` resolves every link on the way to the temporary directory once, so every
fixture is built at the path a user's repository would be at. There is no `realpath` in .NET, so the
path is walked from the root down and each component resolved with `ResolveLinkTarget` - on macOS the
link is `/var`, four levels above the leaf.

**What is still open.** A user whose repository really is reached through a symbolic link gets the
same failure from their own `dotnet build`, before KillMutants is involved, so there is nothing here
for the tool to correct. It is recorded because the failure names a missing type rather than a
missing reference, and nobody reading it would suspect the path.


## RB-027 — A test project is still a wall in the reference graph · OPEN

**How it was found.** Read from the code while fixing RB-025, and not yet reproduced against a
fixture - which is why this is a claim about `ProjectDiscovery.ReachableProjectsAsync` and not a
measurement.

**What it says.** The traversal stops at a test project:

```csharp
if (facts is null || facts.IsTestProject) { continue; }
```

`continue` comes before the references are enqueued, so nothing beneath a test project is walked.
`Tests -> IntegrationTests -> Core` would therefore lose `Core`, unless some other test project
reaches it directly.

**Why it matters.** It is the third instance of one pattern, and the first two both turned out to be
real: an excluded project used to be a wall - `Tests -> ExcludedFacade -> Core` dropped `Core` and
said nothing - and a test-support library was one until this change. The rule those two settled is
that a project left out as a *target* must still be walked as a *graph*, and this is the one place
the rule is not applied. Leaving a test project out of
the targets is right - its code is the yardstick, not the subject - but the assemblies beneath it are
loaded by the test host exactly like any other.

**What it would cost to close.** One line, and a fixture with a test project referencing another.
Left open rather than folded into RB-025's change: this was found during a review round, and widening
a change under review is how a two-round review becomes a five-round one.


## RB-028 — A run cancelled by its first failure reads as a run that ran nothing · COVERED

**How it was found.** Reading a full run of `Reefact/slugger`'s suite for tests worth adding. Two
mutants share `TokenLength.cs:31`: `value <= 1` was killed by
`TokenMouldTests.Draws_one_character_at_the_position_the_source_gives`, and `value >= 1` - which
refuses every length that same test asks for - was reported survived, with the same covering tests.
Applied by hand, three of the report's survivors made 9, 25 and 55 of slugger's unit tests fail.
Re-run with one worker on those mutants alone, the tool reported six survivors out of seven again: a
verdict, not a race between workers.

**What happens.** A mutant's run passes `-stopOnFail`, and xUnit 4 cancels the rest of the suite at
the first failure. An assembly's totals are written when the assembly finishes, which a cancelled run
never does, so the result file says:

```xml
<assembly total="0" passed="0" failed="0" errors="1" not-run="0" skipped="0" ...>
  <errors>
    <error type="assembly-cleanup" ...>
      <failure exception-type="System.OperationCanceledException"> ...
  </errors>
  <collection total="12" passed="12" failed="0" ...> ...
```

while its collections still record the tests they finished - measured on the slugger mutant, 176
tests in 19 collections, one of them failed and named. The runner read its counts from the assembly's
attributes alone, so the outcome was "no test ran, one error", and the session asks whether no test
ran before it asks whether one failed. It took the run for a test project holding none of the
mutant's tests, moved on to the next one, whose tests passed, and recorded a survivor.

**Why it matters.** It invented gaps in the tests where there were none, and it chose the wrong
mutants to invent them for: the more a mutant broke, the sooner its first failure came and the likelier
the cancellation was to land before the assembly finished. The mutants most obviously killed were
the ones it reported as survived. On a pull request, a survivor invented this way fails the gate.
Because it depends on timing, it is also a likely source of verdicts that change between two runs of
the same code: across four runs of slugger's suite on one revision of its source, 8 to 19 of the 909
mutants every run judged changed verdict, almost all of them between killed and survived.

**The fix, in two halves.** The counts are read from the tests the file records as run as well as
from the assembly's attributes, and the larger is kept: each can only under-count - the attributes
on a cancelled run, the tests in a file whose writer leaves them out. A test written as not run,
such as an explicit test nobody asked for, is left out of both, or a baseline that executed nothing
would pass. And a run that reports an error is no longer an empty one, which covers a cancellation
that lands before any collection has finished: a mutant's run that sees an error counts it as a
kill, as it counts a failed test. Re-run on the same seven slugger mutants after the fix, with one
worker: seven killed, each with the test that killed it named.

**Our tests.** `XUnitTestRunnerTests.A_run_cancelled_by_its_first_failure_is_counted_from_the_tests_it_recorded`
reads the measured shape, and `A_test_the_runner_did_not_run_does_not_count_as_one_that_ran` its
counterweight. `TestRunOutcomeTests.A_run_that_reported_an_error_did_not_run_nothing`
pins the second half. `CancelledRunTests.A_run_cancelled_before_it_counted_a_test_still_kills_the_mutant`
runs the fixture with every failing mutant run turned into "nothing counted, one error"; without the
fix, all four of the fixture's mutants come out survived.


## RB-029 — A constant the compiler reads cannot be wrapped in a call · COVERED

**How it was found.** Reviewing #31, where an automated review showed that `NegatedDecision` made a
site of `Forever` in `while (Forever)`, over `const bool Forever = true`, and that the instrumented
build then failed. The family was taught to leave a constant alone, and the same failure was then
reproduced on `main` with no new family involved: `BooleanLiteral` already makes a site of the
`true` in `while (true)`.

**What happens.** C# reads a constant condition to decide what is reachable and which variables are
assigned. From `while (true)` the compiler concludes that the loop ends only by a `return` or a
`break`, so a method returning a value owes nothing after it, and a variable assigned before every
`break` is assigned after the loop. The probe is a call, and a call is never a constant: wrapped,
the condition settles nothing. Measured against the .NET 10 SDK, the instrumented build fails with
`CS0161 - not all code paths return a value`, `CS1643` for a lambda, or
`CS0165 - use of unassigned local variable`, and the run stops before a single mutant is tested.

**Why it matters.** A loop that only ends by a `return` is how a retry or a reader is ordinarily
written. One such method anywhere in a project was enough to stop every run on it, with an error
pointing at code the developer never wrote.

**The rule.** A site that is a constant, or part of one, carries no recorder when the compiler reads
it. C#'s rules for reachability and definite assignment read a constant in five places: the
condition of a branch, of a loop and of a ternary, the value a `switch` statement matches, and an
operand of `&&` or `||`, where `false || int.TryParse(s, out y)` leaves `y` assigned whenever it is
true. The rule climbs through every enclosing constant first, because what the compiler reads is the
whole of it: `false` inside `while (!false)`, or a literal inside a comparison of two constants,
breaks the build exactly as `true` does. A constant the compiler does not read keeps its recorder,
which matters because `return true;` is where most `BooleanLiteral` mutants live.

**What stays.** As in RB-017 and RB-019, this is a rule about recorders: the mutants are kept, and
tested against the whole suite. Some of them cannot compile - `while (false)` in a method that
relied on `while (true)` - and cost one compilation each, reported as `CompileError` and left out of
the score. That cost is accepted rather than removed. In a method that returns nothing the same
mutant compiles, and asks whether the loop does anything a test checks; telling the two cases apart
would mean compiling the mutant, which is what the run already does.

**Our tests.** `MutationSitesTests.A_constant_the_compiler_reads_carries_no_recorder`, its
counterweight `A_constant_the_compiler_does_not_read_still_carries_one`, and the corpus set
`ReadThroughAConstant`: eleven shapes, from a `while (true)` that only ends by a `return` to a
constant operand of `||`. Each of them broke the instrumented build before the rule, and builds
after it.


## RB-030 — A variable assigned behind a short-circuit is RB-016 without the declaration · COVERED

**How it was found.** Probing the neighbours of RB-029. `if (s != null && int.TryParse(s, out y))`,
with `int y;` declared on a line of its own, broke the instrumented build on `main`.

**What happens.** It is RB-016's failure exactly. `y` is assigned only when the left operand is
true, because otherwise `&&` skips its right operand; `TryParse` assigns it even when parsing fails.
So the compiler knows `y` is assigned whenever the whole condition is true, which is all the
`return y` needs. Turning the `&&` into an `||`, or negating the condition, breaks that: `y` is read
where it may be unassigned, `CS0165`, a compile error. Wrapping the condition in the probe loses
what the compiler knew about the true case the same way, the instrumented build fails, and the run
stops before a single mutant is tested. RB-016's rule did not see it because it looks for a
declaration, and there is none in the condition: the variable was declared earlier. An assignment,
`a && (y = f()) > 0`, does the same.

**Why it matters.** `int value; if (... && int.TryParse(text, out value))` is how C# was written
before `out var`, and code of that age is exactly what a mutation tool is pointed at.

**The rule.** An expression that assigns a variable in a part C# may skip is not mutated, and so,
as in RB-016, never instrumented. The parts that may be skipped are the right operand of `&&`, `||`
or `??`, a branch of a ternary, what follows a `?.`, and a `switch` arm. An assignment is an `out`
argument or an assignment expression. A part that always runs does not count: in
`int.TryParse(s, out y) && a` the `out` is in the left operand, `y` is assigned on every path, and
the `&&` is still mutated. Nor do the operands themselves: `s != null` is still mutated beside the
`TryParse`, since neither assigns anything it may skip.

**What it costs.** The mutants of a condition that assigns behind a short-circuit: its `&&` swap and
its negation. The comparisons and calls inside it are kept.

**Our tests.** `MutationSiteTests.An_expression_that_assigns_on_some_paths_only_is_not_mutated`,
which also asserts that the operands beside it are still mutated, and its counterweight
`An_expression_that_assigns_on_every_path_is_still_mutated`. The corpus holds five shapes: an `out`
behind `&&` and behind `||`, an assignment behind `&&`, an `out` in a ternary's condition, and an
`out` read on every path. The first three broke both the mutants and the instrumented build before
the rule, and every one of them now compiles both ways.


---

## RB-031 — A test with a display name was never run against the mutants meant for it · COVERED

**How it was found.** Running KillMutants against `Reefact/just-dummies`. Its generator project
reported 6% killed, and every mutator at or near zero. The first survivor, `"Create"` becoming `""`
in `Composition.cs`, applied by hand failed two of its tests; run with `--no-coverage`, 13 of the
file's 18 mutants were killed, against none with coverage on. The score was a measurement of the
filter, not of the tests.

**What happens.** The coverage pass listed tests with `-list tests/json`, which prints each test's
display name, and handed each name back to the runner through `-method`. A display name is
`Namespace.Class.Method` only by default. `[Fact(DisplayName = "The v1.0 pattern is Any{Type}.")]`
prints that sentence, `-method` takes a method, and a sentence selects no test: measured against
xUnit 4.0.2, zero tests run. That suite declares 266 display names this way. Every mutant the
selection reached was then run against nothing, the run saw no failure, and the verdict was
`Survived` - a gap blamed on tests that had never been asked.

It is the second half of a problem already solved on the other side. `ReadFailures` names a killer
from the result's `type` and `method` for the same reason, and says so; the listing had not been
given the same care. DEC0006 already states the identity to key on, `Namespace.Class.Method`. The
code had measured display name to be that on a fixture with default names and taken the two for the
same thing.

**Why it matters.** The failure is silent and it is wrong in the direction that reads as a finding.
A team that writes its tests as prose gets a mutation score near zero, concludes that its tests are
weak, and is told nothing that would let it doubt the tool.

**The rule.** Two, because either alone leaves the other's failure standing.

1. Tests are listed with `-list methods/json`, which prints the identity `-method` accepts.
2. A mutant is `Survived` only if some test ran. When the selection reached no test in any project,
   the whole suite is run instead - slower, never wrong - as the run already does when coverage is
   unknown. That is RB-028's lesson again: a verdict has to come from a run that judged something.
   When even the whole suite runs nothing, there is no verdict to record: the baseline proved the
   unmutated suite runs tests, not that the mutant still produces any. The run stops and names the
   mutant, as a broken environment and not as a survivor.

**What it costs.** One more run of the full suite for a mutant whose selection matched nothing, which
after the first rule is a listing that disagrees with the filter and not a normal case. Selection is
per method, as DEC0006 already says, so a theory's cases are still run together.

**Our tests.** `DisplayNamedTestsTests`: selecting by coverage gives the verdicts of running
everything on a suite whose tests all carry a sentence for a name (it fails without the listing
change), that a killer is still named by its method, and, on a runner whose listing returns
sentences, that the fallback turns would-be survivors into the kills the suite makes (it fails
without the fallback).

---

## RB-032 — A sandbox in the temporary directory loses the ancestors its tests walk up to · COVERED

**How it was found.** Running KillMutants against `Reefact/first-class-errors` at `8f84258` (#44).
The baseline of `FirstClassErrors.RequestBinder.UnitTests` failed 35 minutes into the run, with two
tests out of 152, although the suite passed under `dotnet test` three times in a row.

**What happens.** Both tests, in `AnalyzerDogfoodingTests`, find the project they check by walking
up from `AppContext.BaseDirectory` until a directory holds
`FirstClassErrors.RequestBinder/FirstClassErrors.RequestBinder.csproj`. The project's own comment
says why it does not use `[CallerFilePath]`: a deterministic CI build maps that path to `/_/…`. The
sandbox copied the test output to a directory under `Path.GetTempPath()`, where no ancestor holds
the repository, so the walk found nothing and both tests threw. Copying the output directory to
`/tmp` and running the test application there reproduces it without KillMutants.

**Why it matters.** Walking up from the test assembly is a common way to reach a project file, a
solution, a `.git` or a fixture folder, and it is the way that survives a deterministic build. A
suite written that way could not be measured at all, and the stop came late: every project before it
had been judged, and the report was lost with the run.

**The rule.** Each test project's sandbox copies are made beside its own build output, in a
`killmutants` directory next to `bin/<configuration>/<framework>`, rather than in the temporary
directory. The copy then has the ancestors the original has. Each test project, not each target:
a target can hold several suites in different directories, and the first version of this rule put
them all beside the first suite's output, where the second lost its own ancestors - found in review
of #58. It is the one place a project already
writes to and every repository already ignores, so the working tree stays as clean as the build left
it, which a resumed series requires (DEC0015). The directories are removed after the target, and so is
each `killmutants` when nothing else is left in it.

**What it is not.** RB-023 is the other face of the same choice: a sandbox isolates the assembly but
not the filesystem the tests reach, so concurrent workers can still meet in a shared fixture
directory. Moving the sandbox does not change that.

**What it costs.** A run that is killed now leaves its sandbox under `bin` rather than in the
temporary directory (RB-006); deleting the build output removes it.

**Our tests.** `SandboxParentTests`: the parent sits beside a test project's own build output, for
the conventional layout and for the artifacts layout, and with two suites in distinct directories
each copy keeps its own suite among its ancestors and not the other's (it fails when every copy goes
beside the first suite's output). Checked on the real case: with only `RequestBinder.UnitTests` selected, the baseline
passes, the sandboxes appear under `bin/Release/killmutants`, and nothing is left behind.

---

## RB-033 — A capacity argument yields a mutant its caller cannot kill · OPEN

**How it was found.** Running KillMutants `13b0229` against `Reefact/enum-member-name-binding` at
`bc6eda9`, beside Stryker.NET 5.0.0 on the same commit (#76). Of the 26 survivors, five read as
equivalent, and this one was in both reports: `EnumMemberNameSchemaTransformer.cs:233`,
`StringBuilder escaped = new(name.Length * 4);`, where `Arithmetic` made `name.Length / 4`. The
builder's capacity changes when it grows, never what it holds, and that caller reads only what it
holds, so no test of that caller can kill the mutant.

**A rule was tried, and withdrawn in review (#81).** The first version of this entry made every
node beneath an argument bound to a parameter named `capacity` of a type under `System` a non-site,
as a constant is. Review found four reasons it does not hold, each a real mutant the rule would have
lost:

- A capacity is observable through the API that takes it: `new StringBuilder(n * 4).Capacity` and
  `new List<int>(n + 1).Capacity` expose the value, and a capacity mutated negative changes whether
  the constructor throws `ArgumentOutOfRangeException`. The measured survivor is equivalent *in its
  caller*; the constructor is not equivalent in every caller, and a syntactic rule cannot tell the
  two apart.
- The name does not mean allocation everywhere under `System`:
  `Channel.CreateBounded<T>(capacity: n * 2)` decides how many writes succeed before the channel
  blocks, which tests observe.
- The argument's subtree can have effects of its own: in `new List<int>(++n); return n;`, the
  increment's mutant changes what is returned, whatever the list does with the value.
- A namespace is not ownership: user code may declare `namespace System.Custom`, and a `capacity`
  parameter there is a business value the rule would have silenced.

**Where it stands.** A false gap of this shape is a statement about one caller, which is what
`--ignore-calls` already lets a project make (DEC0026): naming the constructor silences its
arguments' mutants and reports them as `Ignored`, outside the score and counted. No catalogue rule
replaces that until a rule can see what the caller does with the object, which none here does.

**The other four read as equivalent on that project** — an `inherit: false` on an attribute an enum
cannot inherit, a loop bound of `char.MaxValue` where U+FFFF has no other casing, a `Remove` whose
effect the caller never reads, a `Length > 0` where the constructor has an argument — are equivalent
for reasons the syntax alone cannot see either, and are the same answer.

**Our tests.** None: nothing is covered. The entry records the measurement and why the obvious rule
is wrong, so that the next attempt starts from the four cases above.

---

## RB-034 — A `??` whose left runs code had no mutant asking whether the left is ever non-null · COVERED

**How it was found.** Running KillMutants `13b0229` against `Reefact/enum-member-name-binding` at
`bc6eda9`, beside Stryker.NET 5.0.0 on the same commit (#77). Of the 35 mutants Stryker left
undetected, this was the one true gap KillMutants did not reach: every other Stryker-only survivor
was either killed by the full suite when applied by hand — five of them, in statically cached code
Stryker's per-test coverage misjudges — or read as equivalent.

**What happens.** `EnumMemberNames.cs:85` reads `Nullable.GetUnderlyingType(enumType) ?? enumType`.
Stryker's "remove left" made it `enumType`, and the mutant survived; applied by hand, all 972 tests
pass. No test calls the method with a nullable enum, so the branch that unwraps one is unverified.
`NullCoalescing` had two mutants for a `??` and neither could say so: the fallback dropped,
`Nullable.GetUnderlyingType(enumType)`, is killed because a plain enum makes it `null` and the next
line throws; the swap is refused because the left is a call, and `b ?? a` would skip it whenever
`b` is set (#17). Keeping only `b`, as Stryker does, was deliberately not made either: it discards
the left operand and with it any side effect, turning a coverage signal into an unrelated behaviour
change.

**The rule.** The question is asked without dropping the call, in the manner DEC0017 settled for a
ternary — forced, still evaluated: `a ?? b` becomes `(a is null ? b : b)`. `a` still runs, so a
side effect in it keeps happening (RB-015); the result is always `b`, so the mutant survives
exactly when no test reaches the site with a non-null left and notices. It is made only where the
swap is not: for a left that only reads, the two ask the same thing and would be judged twice. The
refusals are the swap's — nothing on either side, a `throw` on the right, which has no type to give
both branches, the same expression on both sides — and the forced form has to convert to what the
original stood for, as the swap must (RB-011): `count ?? 0` into an `int`, whose drop cannot
compile, now has the forced fallback as its one mutant. Parenthesised, because `??` binds tighter
than `?:` and the original may stand on the right of another `??` or in a ternary's condition. Not
made inside an expression tree, which accepts no pattern (CS8122): the speculative binding does not
see that, and the mutant could only ever have been reported as a compile error — found in review of
#81, and the same boundary `Pattern` already stops at.

**Why no record.** The swap (#17, `be39346`) entered the family without one, and this variant
applies an accepted principle to a sibling operator rather than choosing between answers; the
maintainer may still want one, since it changes what the default catalogue makes.

**Our tests.** `NullCoalescingMutatorTests.A_left_that_runs_code_is_forced_to_its_fallback_and_still_evaluated`
is the line above; `A_property_whose_getter_runs_code_is_not_swapped`,
`A_left_operand_that_does_more_than_read_is_not_swapped` and
`A_fallback_that_cannot_be_null_is_not_swapped` now assert the forced fallback beside the drop;
`A_fallback_that_removes_nullability_is_not_dropped` asserts it alone; `A_throw_fallback_is_not_forced`
and `The_fallback_is_dropped_and_the_operands_are_swapped` hold the refusals and the swap's
precedence; `The_forced_fallback_is_a_parenthesised_conditional_on_the_left_being_null` is the
RB-001 check. `CatalogueCorpusTests` compiles both shapes and finds each emits differently.

---

## RB-035 — A strong-named project could not be compiled again, so it was never measured · COVERED

**How it was found.** Measuring the `Linq` family on `jbogard/MediatR` at `62010ba`, in a scratch
copy whose only change took `xunit.v3` from 3.2.2 to 4.0.2 (#82). Its suites pass, 270 and 107
tests, yet the run set `MediatR` aside at the baseline and measured nothing:

```text
error CS7027: Error signing output with public key from file '../../MediatR.snk' -- Assembly signing not supported.
```

**What happens.** A strong-named project's command line carries `/keyfile:`, and the compilation
rebuilt from it knows which key to sign with, but signing also needs a provider to read the key, and
the options parsed from a command line come without one; `csc` supplies its own, which is why the
same project builds. Every emit of such a project failed: the baseline, and so every mutant. Strong
naming is common among public libraries - MediatR signs both its packages and its tests - so the
whole of each such project was out of reach.

**The rule.** The compilation is given the provider `csc` would use, reading the key from the
command line's own search paths, so a key file named relative to the project resolves as it does
for the build. Signed, the mutant keeps the identity the test assembly was compiled against, rather
than an unsigned assembly of the same name standing in for it.

**And the key is an input.** Read on every emit, it belongs with the source among what the
compilation consumes, and review of #86 found both places that did not know it. A series told to
ignore an untracked `*.snk` refuses only an ignored file the compilation reads (DEC0025), and the
key was not among those. And a partial run attributes a changed file to the project that consumes
it, from the project's items; the key is a property, `AssemblyOriginatorKeyFile`, and MediatR's sits
two directories above the project, so a diff carrying only a new key was attributed to nothing - as
a generator outside every project once was. The compilation now lists the key it resolves, and the
project's inputs include it whenever `SignAssembly` is set.

**Checked on the real case.** With the provider, the MediatR run passes its baseline and measures
715 mutants in 17 minutes; without it, it stops at the baseline as above. A probe outside the tool
showed the same split: the parsed options alone fail with CS7027, and with the provider the same
compilation emits.

**Our tests.** `StrongNameSigningTests.A_project_signed_with_a_key_file_above_it_emits_a_signed_assembly`,
on MediatR's shape - a key file two directories above the project, named relative to it - asserts
that the baseline emits and carries a public key. It fails with CS7027 without the provider.
`The_key_file_above_the_project_is_an_input_of_the_compilation` holds the first half of the input
rule, and `AnalyzerInputTests.The_key_a_project_signs_with_is_one_of_its_inputs` the second, from
both queries that read a project's inputs, for a project that signs and one that does not.

---

## RB-036 — A project whose `obj` is not beside it cannot have its compiler command line read · OPEN

**How it was found.** Reading the Stryker.NET 5.2.0 release notes for what they say about the field.
Its `fix(analysis): incorrect SolutionDir property` (#4043, closing #4032) repairs a project whose
`Directory.Build.props` builds `BaseIntermediateOutputPath` from `$(SolutionDir)`: Stryker looked for
the reference assemblies under the project folder instead of the solution's. The question was
whether that shape reaches this tool, and it does - not through `SolutionDir`, and not as Stryker
fails.

**What happens.** Reproduced at `44ca3be`, on a copy of the repository built for `net10.0` only (the
`global.json` here asks for SDK 11, which the machine lacked) and run on a copy of
`tests/fixtures/single`, which measures 29 mutants as it stands. With the properties below in the
`Directory.Build.props` the run sets `Sample.Library` aside and measures nothing, exit code 2:

```text
Set aside - Sample.Library (could not be analysed)
  MSBuild reported an empty compiler command line. The project may not have been built.
```

| `Directory.Build.props` sets                                           | Result          |
| ---                                                                    | ---             |
| nothing                                                                | 29 mutants      |
| `BaseOutputPath` beside the solution                                   | 29 mutants      |
| `BaseIntermediateOutputPath` beside the solution                       | set aside       |
| `BaseIntermediateOutputPath` from `$(SolutionDir)` (Stryker's #4032)   | set aside       |
| `UseArtifactsOutput` = `true`                                          | set aside       |

So `SolutionDir` is incidental: `$(MSBuildThisFileDirectory)` fails the same way. What fails is
moving `obj`, by any route - and `UseArtifactsOutput` is the SDK's own switch for it, not an exotic
one.

**Why.** `MsBuildQuery.ForceCompileToRun` makes MSBuild re-run `CoreCompile` by deleting the
`*.CoreCompileInputs.cache` its incremental check reads (RB-012), and looks for it in
`<project>/obj`, spelled out. With `obj` elsewhere the cache is never found, the query runs after a
real build, MSBuild finds the project up to date, skips `CoreCompile` and publishes no command line.
Confirmed rather than assumed: on a scratch copy of the code, also deleting the caches under the
relocated `obj` makes the same project measure its 29 mutants.

**What `SolutionDir` does change, for the record.** MSBuild leaves it undefined for a project built
alone (`-getProperty:SolutionDir` answers `*Undefined*`), which is how every query here builds, so a
path made from it lands under the project where the user's solution build puts it at the root. The
two trees are consistent with themselves and the run does not need them to agree, but a tool that
reads the user's `obj` rather than its own would be wrong in the way #4032 was. This one does not.

**What it would take to close.** Ask MSBuild where the intermediate directory is, with the
`-getProperty` the other queries already use, and delete the cache there. That is reading the
property, not redirecting it, so it does not meet RB-012's objection to a global
`IntermediateOutputPath`. Whether `IntermediateOutputPath` or `BaseIntermediateOutputPath` is the
right one to read - the first carries the configuration and framework, the second the root - is not
settled here, nor whether a multi-targeted project needs one answer per framework.

**Our tests.** None yet. The failing test is the table's last row: a fixture next to
`tests/fixtures/single` whose `Directory.Build.props` sets `UseArtifactsOutput`, run end to end,
which must measure rather than set aside. A fixture that moves `obj` through
`BaseIntermediateOutputPath` is the second case, since the two take different paths through MSBuild.
