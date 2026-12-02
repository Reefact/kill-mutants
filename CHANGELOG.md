# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

Each release train keeps its entries here until its projects carry changelogs of
their own; see `tools/trains.sh` for the trains and `RELEASING.md` for the procedure.

`tools/packaging/check-changelog.sh` refuses to publish a version this file does not
document with a **dated** heading, so an entry left under "Unreleased" fails the
release rather than shipping undocumented.

## [Unreleased]

### Added

- Two default families swap a call for its twin, as `Linq` does. `StringMethod` swaps the calls
  that pick a side, a case or a direction: `StartsWith`/`EndsWith`, `TrimStart`/`TrimEnd`,
  `ToUpper`/`ToLower`, `ToUpperInvariant`/`ToLowerInvariant`, `PadLeft`/`PadRight`,
  `IndexOf`/`LastIndexOf` and `IndexOfAny`/`LastIndexOfAny`. It leaves alone a search of the whole
  sequence that is only compared to tell found from not found, `s.IndexOf(c) >= 0` or `!= -1`,
  where the first occurrence and the last give the same answer. `MathMethod` swaps a static arithmetic function for
  each replacement Stryker.NET's math mutator names, `Floor` for `Ceiling`, `Sin` for `Sinh`, `Cos`
  and `Tan`, `Log` for `Exp` and `Pow`, and `Min` for `Max`. It leaves alone a `Floor` or `Ceiling`
  of an integer, which rounds to itself either way. Stryker.NET runs neither family by default. On
  four repositories these swaps found fourteen untested sides - a `TrimEnd('.')`, a `PadRight`
  alignment, an `EndsWith(separator)` that let a sibling directory such as `out-evil` through - and
  20 of their 24 equivalent mutants were presence tests, which are now left alone. The trigonometric
  functions, `Exp`, `Log` and `Pow` were in no code measured. `--without StringMethod` or `--without
  MathMethod` leaves either out. A series started before this change does not continue across it,
  since its plan names another catalogue. See DEC0033, #79.
- KillMutants runs on .NET 11 as well as on .NET 10. The package carries a build for each, and the
  SDK that installs it picks the one the machine's runtime runs; it needed the .NET 10 runtime
  before, and did not start where only .NET 11 was installed. Projects on `net11.0` were already
  measured, given SDK 11: the compiler KillMutants reads them with is the one SDK 11 ships. Running
  every suite on both runtimes found that .NET 11 converts a double to a decimal exactly, so
  `--break-at 66.67` failed a score printed `66.67%` and the message named the threshold with every
  digit of its binary fraction. The threshold, on the command line and in `killmutants.json`, is now
  read and compared as the decimal that was typed, so `66.670000000000001`, which was the same double
  as `66.67`, no longer passes a score printed `66.67%` either. See DEC0032, #135.
- A project the .NET SDK refuses with `NETSDK1045`, a framework newer than it knows, is set aside
  with one more line: KillMutants builds with the first `dotnet` it finds - the installation it was
  started from when run as `dotnet killmutants.dll`, the `PATH` when run as an installed tool - so
  an SDK 11 elsewhere on the machine changes nothing. Found on `jbogard/MediatR`, whose `net11.0`
  build was refused that way while SDK 11 was first on the `PATH`. See #135.
- Each line of the verdict log carries `durationMs`, how long judging that mutant took: building
  it, putting it in place, running its tests, reading the result, and never the wait for a worker.
  A confirmed timeout's duration is its confirmation's alone. The JSON report carries none, so two
  runs on the same code still write it the same way, and a log line without the field is still
  read, `--resume` included. The console summary gains one line, `Per mutant: median 2.1 s, slowest
  41.0 s (Guards.cs:804, NegatedDecision)`, with no total, since workers judge side by side and their
  durations overlap. See DEC0031, #75.

### Changed

- `Linq` no longer swaps `Math.Min` and `Math.Max`, which it did without saying so: a `Min` or
  `Max` that is static and not an extension, `Math.Max`, `MathF.Max` or `int.Max`, is now
  `MathMethod`'s, and one that is an extension, `xs.Max()` or `Enumerable.Max(xs)`, stays `Linq`'s.
  A project that left them out with `--without Linq` now needs `--without MathMethod` as well, and
  `--mutators Linq` no longer makes them. See DEC0033, #79.
- A call further along a `?.` chain, `w?.Items.Any(p)`, and C# 14's null-conditional assignment,
  `w?.Count += 1`, no longer stop the run with a `NullReferenceException` thrown from Roslyn while
  the mutants are generated. Their rewrite binds only inside the `?.`, and binding it on its own
  threw where it should have been refused: `Linq` and `Assignment` now leave these sites alone,
  as `Linq` already did a call made directly through `?.`. Found while measuring #79 on
  `Reefact/just-dummies`, where a prototype of the family stopped on `Element?.Type.EndsWith('?')`
  before its first mutant; earlier versions of `Linq` stopped the same way on any of its own pairs
  in that position.
- A timeout reached with no other mutant running beside it is believed without being run again:
  it is already what the confirmation alone would measure, and the re-run paid the whole budget a
  second time to learn nothing. Every timeout of a run with one worker is in that case, and so are
  the last ones of a pass, once the other workers have finished. A timeout reached under load is
  still confirmed alone. The confirmation phase now says when it starts how long it will take if
  each mutant times out again, `Confirming timeouts — 21 re-run one at a time, budget 1m31s, about
  31m51s if each times out again`, and the live line estimates the time left from the budgets still
  to come rather than from the re-runs so far: a run on `just-dummies` spent 33
  minutes there, which a bare "Confirming timeouts" could not tell from a hang. Why the phase is not
  made shorter than one budget per re-run is written under RB-013. See #83.
- `none` given to `--mutators`, `--with` or `--without` on the command line empties the families
  given before it, as `--ignore-calls none` already did: `--without Linq --without none` left
  `Linq` out, because `none` was added to the list as nothing rather than clearing it. A family
  after `none` fills the list again. Found by a property-based test that reads random command
  lines beside a model of the rules.
- The score reads `100%` only when no mutant survived, and `0%` only when none was detected. It
  was rounded to two decimals as it stood, so one survivor among twenty thousand printed `100%`,
  wrote `1` as the report's `score`, and passed `--break-at 100`, since the gate allowed the same
  half-hundredth so as to agree with the console. A score just short of either end now prints
  `99.99%` or `0.01%`, the report's `score` is that figure as a ratio, and the gate compares the
  threshold with the printed figure itself, so the two still agree; the message of a gate that
  fails names the threshold with every digit it was given, so `--break-at 66.671` no longer reads
  "66.67% is below the 66.67% threshold". Found by a property-based test.
- A verdict log whose last line lost only its line feed - a run killed between the closing brace
  and the line break - reads that line as torn, which is how appending to the log already treated
  it. A `--resume` run used to inherit that verdict and then cut it from the log, so the log no
  longer held a verdict the run had inherited: the next resume judged the mutant again, and the
  plan's count of where each run's lines begin was off by one. Found by a property-based test that
  cuts the log at every kind of place a kill can land. See DEC0014, DEC0015.
- A strong-named project is measured. The compilation rebuilt from its command line could not
  sign with the key file it names, so every emit failed with CS7027, "Assembly signing not
  supported", and the project was set aside at the baseline before a mutant was tested; it is now
  given the provider `csc` uses, and the mutant keeps the identity its tests were compiled
  against. Found on `jbogard/MediatR`, which signs its packages. See RB-035.
- A declaration or an assignment inside a lambda, an anonymous method or a local function no
  longer refuses the expression around it (RB-016, RB-030): the variable is scoped to the function,
  so the call around it is mutated and probed without orphaning anything, while the expression
  inside that declares it is refused as before. Found on `enum-member-name-binding`, where a sort
  key reading an `out` variable had no mutant from any family. See #78.
- `NullCoalescing` asks whether the left of `a ?? b` is ever non-null where it could not before:
  when the swap `b ?? a` is refused - the left is a call, a getter that runs code, a fallback that
  cannot stand on the left - the fallback is forced with the left still evaluated,
  `(a is null ? b : b)`, in the manner DEC0017 settled for a ternary. Keeping only `b`, as
  Stryker.NET does, is still not made, since it drops the left's side effects; nor is the forced
  form inside an expression tree, which accepts no pattern. Found on
  `enum-member-name-binding`, where `Nullable.GetUnderlyingType(enumType) ?? enumType` reached no
  test with a nullable enum and no mutant could say so. See RB-034, #77.
- `Linq` runs by default. It entered the catalogue opt-in until it had been measured (DEC0024); on
  `enum-member-name-binding` it made five mutants on three hundred, every one compiled, four killed
  and the one survivor a low-value finding, which is `Statement`'s profile. `--with Linq` is no
  longer needed and still works; `--without Linq` (or `"without": ["Linq"]`) leaves it out. A series
  started before this change does not continue across it, since its plan names another catalogue.
  See DEC0027, #82.
- `Statement` also removes a `yield return`, unless it is the only one of its iterator, whose
  removal would not compile. Removing one skips an element and leaves the iterator well-formed, so
  it needs none of the flow analysis that keeps `return`, `throw`, `break` and `yield break` out
  (DEC0020). Found on `first-class-errors`, where a tokenizer in a security analyzer could drop the
  token before a separator or a camel-case hump without a test noticing, and no family had a
  mutant on either line. See #62.
- A part of the run that cannot be measured is set aside with its reason, and the run carries on:
  a project MSBuild cannot read, a test project that does not build, a compilation that cannot be
  reconstructed, a red baseline, a failed coverage pass. Each was a stop; now the report names them
  under "Set aside" (and `setAside` in the JSON), the score covers the part measured and says so -
  or is withheld when a project could not be read - no gate passes, and the exit code is `2`. In
  the JSON, `complete` is then `false` and `mutantsSelected` counts the mutants left unjudged. A
  `--resume` run of the series completes what was set aside, including a target whose mutants were
  never generated. See DEC0022.

### Added

- `--ignore-calls <pattern>` (and `ignoreCalls` in `killmutants.json`) names the calls a project does
  not want to hear about, by the fully qualified name of the method or constructor the call binds to,
  with `*` as in `--exclude`. A mutant of such a call's statement or arguments is generated, never
  tested, and reported as `Ignored`: outside the score, counted per family and per rule - a rule
  that silenced nothing is named - and beside the score itself; `totals.ignored`, `ignoredCalls` and
  each mutant's `ignoredBy` in the JSON. The body of a lambda or local function handed to the call is
  not silenced. A series refuses to continue under another list. See DEC0026 (#42).

- An opt-in `Linq` family, run with `--with Linq` or `--mutators Linq`, swaps a call for its
  counterpart in eleven pairs - `Any`/`All`, `Min`/`Max`, `MinBy`/`MaxBy`, `OrderBy`/
  `OrderByDescending`, `ThenBy`/`ThenByDescending`, `Order`/`OrderDescending`, `Skip`/`Take`,
  `SkipWhile`/`TakeWhile`, `SkipLast`/`TakeLast`, `Union`/`Intersect`, `Concat`/`Except` - when the
  counterpart binds to a twin of the method called: same containing type, same return type,
  returned the same way. The rule names no class, so `ImmutableArray`'s `Any` is reached as
  `Enumerable`'s is, and a method of your own that merely shares a name is left alone. Two
  `Any` → `All` gaps confirmed on `first-class-errors` motivated it. See DEC0024, #63.
- `--progress <mode>` (and `progress` in `killmutants.json`) chooses what standard error shows while
  the run runs: `log`, the default, dated lines with the mutant in progress once a minute; `live`,
  one line rewritten in place with the mutant in progress, and the bar, the time left and the
  verdicts so far as the terminal's width allows; `none`, only the parts set aside. Nothing about the terminal is detected any more, where the
  form used to follow whether standard error was redirected. A part set aside is written the moment
  it happens, and `--slow <time>` (30 seconds by default) names a mutant still running after that
  long, once. The lines are not an interface: tools read the JSON report. See DEC0023 (#65).

- `--ignore-untracked <pattern>` (and `ignoreUntracked` in `killmutants.json`) names the untracked
  files a `--resume` series does not count when it reads its tree, such as the `.received` files a
  snapshot test writes beside its source. Each file ignored is named on standard error and recorded
  per run in the report's `series.runs` (`ignoreUntracked`, `ignoredUntracked`). A pattern that could
  cover a source or build file is refused before the run, and a run whose compiler reads an ignored
  file is refused once the build has named its inputs. See DEC0025.
- A series refused for a dirty tree names the untracked files that appeared since it began, as
  likely written by its own run, and says whether tracked files differ too (#66).
- A run that finds no xUnit test project names the projects that reference xUnit but were never
  restored, and asks for `dotnet restore`, before what it set aside: a test project that leaves its
  output type to a package such as `Microsoft.NET.Test.Sdk` is only an executable once restored, and
  the refusal used to point at an unrelated project it had set aside (#66).

- `--target-framework <tfm>` (and `targetFramework` in `killmutants.json`) names the one framework the
  test projects run on. A test project targeting several frameworks was refused outright; it is
  now refused only without the option, and the message lists what it offers. See DEC0021.
- Release pipeline: tag-triggered publish to NuGet with OIDC trusted publishing,
  SLSA build provenance attestation, embedded SPDX SBOM, and a side-effect-free
  rehearsal (`release-dryrun`) on every pull request.
