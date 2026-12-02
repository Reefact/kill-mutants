# DEC0033 | `StringMethod` and `MathMethod` swap a method for its twin by default, from Stryker.NET's lists, and `Math.Min` and `Max` move out of `Linq`

## Status

| Date | Status | Note | Related minutes |
|---|---|---|---|
| 2026-12-02 | Proposed | First draft | |
| 2026-12-02 | Accepted | At the maintainer's request | |

## Context

DEC0024 gave the catalogue a rule that swaps a call for its counterpart only when the counterpart
binds to a **twin**: a method of the same containing type, with the same return type, returned the
same way. The rule names no class, so every mutant it makes compiles, and a method of the user's own
is swapped only when its type declares the counterpart with the same shape. DEC0027 put the `Linq`
family, the only one that applies the rule, in the default catalogue.

`Linq`'s list holds `Min` ↔ `Max`, and `System.Math` declares both with the same shape, so the
family already swaps `Math.Min` and `Math.Max`. Neither the README nor the architecture says so, and
`--without Linq` removes those mutants with the LINQ ones. The `Min` and `Max` of `Enumerable`,
`Queryable` and `ImmutableArrayExtensions` are extension methods; those of `Math`, `MathF` and the
numeric types, `int.Max` or `double.Min`, are static methods that are not. Issue #79 asks whether
the rule should reach the methods that pick a side, a direction or a case on `string` and in `Math`,
and names the questions a decision has to settle: which methods, the risk of equivalent mutants,
where the methods live, default or opt-in, and the undocumented reach of `Math.Min` and `Max`.

Stryker.NET has two mutators for these methods, read from its source. Both are at its `Advanced`
level, so neither runs by default, and neither skips a site where the swap cannot change the result.
Its string mutator makes twelve swaps, and only on `string`: `StartsWith` ↔ `EndsWith`, `TrimStart`
↔ `TrimEnd`, `ToUpper` ↔ `ToLower`, `ToUpperInvariant` ↔ `ToLowerInvariant`, `PadLeft` ↔ `PadRight`,
`IndexOf` ↔ `LastIndexOf`. Its math mutator mutates only `System.Math` calls: each trigonometric
function becomes its hyperbolic form and its two siblings (`Sin` → `Sinh`, `Cos`, `Tan`; `Acos` →
`Acosh`, `Asin`, `Atan`; and so for the twelve), `Exp` → `Log`, `Log` → `Exp`, `Pow`, `Pow` → `Log`,
`ReciprocalEstimate` → `ReciprocalSqrtEstimate`, `ReciprocalSqrtEstimate` → `ReciprocalEstimate`,
`Sqrt`, and the pairs `Floor` ↔ `Ceiling`, `BitIncrement` ↔ `BitDecrement`, `MinMagnitude` ↔
`MaxMagnitude`. It does not mutate `Math.Min` or `Math.Max`.

A prototype added Stryker's string swaps, `IndexOfAny` ↔ `LastIndexOfAny` and `Floor` ↔ `Ceiling` to
`Linq`'s list, under the twin rule, and was run with `--mutators Linq` on `Reefact/slugger`,
`Reefact/enum-member-name-binding`, `Reefact/first-class-errors` and `Reefact/just-dummies`. The 120
mutants of the new methods gave 76 killed, 38 survived and 6 without coverage. Every survivor was
read: 14 are missing tests, 3 on slugger, 4 on first-class-errors and 7 on just-dummies, and 24 are
equivalent. 20 of the 24 are `IndexOf` or `LastIndexOf` used to tell whether an element is present,
`x.IndexOf(c) >= 0` or `< 0`: a first occurrence and a last one exist together, so the swap cannot
change the answer. Two are `Floor` ↔ `Ceiling` in just-dummies' `DecimalGrid`, where the next line
moves the index by the one step rounding can leave it off. Two are an `IndexOf` on an element
present once. The missing tests are real gaps: a `TrimEnd('.')`, two `PadRight` alignments, an
`EndsWith(separator)` guarding a sibling directory such as `out-evil`, an e-mail check never tested
with two `@`, a `LastIndexOf('.')` on nested names, a culture probe `TextInfo.ToLower('I')`. Because
the twin rule names no class, the prototype also reached a list's `IndexOf` and `TextInfo`'s
`ToLower`. The results are on #79.

A second prototype added Stryker's math list to `Linq`'s, with `Floor` ↔ `Ceiling`, `MinMagnitude` ↔
`MaxMagnitude` and `BitIncrement` ↔ `BitDecrement`, and was run on just-dummies at `512e95c`, with
`tools/` excluded as in the first run. `Floor` ↔ `Ceiling` made three mutants: one killed, at
`DecimalConstraintState.cs:217`, and the two `DecimalGrid` equivalents. `BitIncrement` ↔
`BitDecrement` made two, on `Half`, which no test reaches. The trigonometric functions and `Exp`,
`Log` and `Pow` made none: all their calls in that repository are in `tools/`, so no measurement
says how they behave. A trigonometric function and each function Stryker replaces it with agree at
few points of their domain, as `Exp` and `Log` do. `Math.Min` and `Math.Max` made 54 mutants, as
they already do under `Linq`: 40 killed, 10 survived, 3 without coverage, 1 timeout.

A presence test reads the index only against `0` or `-1` in a way that separates found from not
found: `>= 0`, `< 0`, `> -1`, `<= -1`, `== -1`, `!= -1`. `== 0` and `> 0` are not presence tests:
they ask where the element is, and the swap can change their answer.

A call is a `Floor` or `Ceiling` of an integer when its argument is an integer converted to `double`
or `decimal`, or a constant with no fractional part; both methods then return the same value. The
same shape of argument says nothing about a fractional value computed at run time, such as
`DecimalGrid`'s.

A family's name is part of the command line and of every saved `--with`, `--without` or `mutators`
in `killmutants.json`. A resumed series is refused when its plan names another catalogue (DEC0015),
so a change to the default catalogue stops a series from continuing across it, as DEC0027's did. The
maintainer asked that the work start from what Stryker.NET does and improve on it, that `string` and
math methods each have a family, `StringMethod` and `MathMethod`, that both run by default, and that
`Math.Min` and `Max` leave `Linq`. On the trigonometric functions and `Exp`, `Log` and `Pow`, which
no run has measured, the maintainer chose to keep them in the default family and to record that they
are unmeasured.

## Decision

In this context, we decide that two default families, `StringMethod` and `MathMethod`, swap a call
for its twin from Stryker.NET's string and math lists, widened by `IndexOfAny` ↔ `LastIndexOfAny`
and by the `Min` ↔ `Max` of a static method that is not an extension, taken from `Linq`, and leave
out an index search read only as a presence test and a `Floor` or `Ceiling` of an integer.

## Rationale

Stryker's lists are the starting point because they are the established answer to "which methods
pick a side", and the measurement shows where they fall short. Its string list, under the twin rule,
found real gaps on three repositories of four, and the only pair that made noise, `IndexOf` ↔
`LastIndexOf`, made it in one shape that is visible in the syntax: a presence test. Leaving that
shape out removes 20 of the 24 equivalents of the first run and keeps every gap the pair found,
which is what makes a default family of it acceptable when Stryker keeps both mutators off by
default and filters nothing. `IndexOfAny` ↔ `LastIndexOfAny` has the same shape and takes the same
filter.

The `Floor` and `Ceiling` filter leaves out the one case where the swap is equivalent by
construction, an integer argument; the swap itself is kept because it found a gap. The `DecimalGrid`
equivalents are not of that shape, and the record does not claim the filter removes them.

The twin rule is kept as DEC0024 settled it, naming no class, rather than Stryker's restriction to
`string` and `System.Math`: that is how the first run reached a list's `IndexOf` and a culture probe
on `TextInfo`, and how the second reached `Half.BitIncrement`. Every mutant still compiles.

The trigonometric functions and `Exp`, `Log` and `Pow` stay in the default family, unmeasured. A
call is replaced by a function that agrees with it at few points, so a test that reaches the call
and asserts its result tells the two apart; and the methods cost nothing in a project that does not
call them.

A family per kind of method, rather than a wider `Linq`, because the name is what a user writes in
`--without`: a project that wants to silence string swaps should not lose LINQ's, and `Linq` already
swaps `Math.Min` and `Max` without saying so. Moving them to `MathMethod` makes the name true, and
the line between the two families is one the binding already draws: an extension method is LINQ's, a
static method that is not is arithmetic. Since the default catalogue changes anyway, and a series
refuses to continue across it, this is the change in which a family's reach can move at least cost.

## Alternatives considered

### Alternative 1 — Status quo

* **Description:** leave `string` and `Math` methods unmutated, apart from `Math.Min` and `Max`
  under `Linq`.
* **Why rejected:** the first run found fourteen gaps the catalogue cannot see, in parsing, path and
  normalisation code, and `Linq` keeps swapping `Math` methods under a name that does not say so.

### Alternative 2 — Stryker.NET's behaviour as it is

* **Description:** the same lists, restricted to `string` and `System.Math`, off by default, with no
  filter.
* **Why rejected:** off by default, most users never see a family (DEC0020, DEC0027); restricted to
  two classes, it misses the list and `TextInfo` cases the twin rule reached; unfiltered, the
  `IndexOf` presence tests are most of what the family reports.

### Alternative 3 — Widen `Linq`'s list

* **Description:** add the methods to `Linq`, as both prototypes did.
* **Why rejected:** `--without Linq` would silence string and math swaps with LINQ's, and a family
  named `Linq` would hold most of the catalogue's method swaps.

### Alternative 4 — The trigonometric functions and `Exp`, `Log`, `Pow` opt-in, or measured first

* **Description:** keep them out of the default family until a run on code that calls them, such as
  just-dummies' `tools/`, has measured them.
* **Why rejected:** the maintainer chose to keep them in by default and to record them as
  unmeasured: a function and its replacement agree at few points, and the methods cost nothing where
  they are not called.

## Consequences

### Positive

* A test whose input does not tell one side, case or direction from the other is reported, in the
  code where a wrong side is a real bug.
* Every mutant compiles, and the presence tests that made most of the noise are not generated.
* `--without StringMethod` and `--without MathMethod` silence each kind on its own, and `--without
  Linq` now silences only LINQ.

### Negative

* Every project's score moves.
* A series started before this change does not continue across it (DEC0015).
* A project that removed `Math.Min` and `Max` with `--without Linq`, or that runs `--mutators Linq`
  to get them, now needs `MathMethod` to be named.
* The `DecimalGrid` kind of equivalent, a rounding absorbed by the next line, still reaches the
  reader.

### Risks

* The trigonometric functions and `Exp`, `Log` and `Pow` may make noise on code that calls them,
  which no run has shown.
* A case conversion of text already normalised upstream, a one-character input or an element present
  once may make equivalents that no filter recognises.
* A type of the user's own that declares both names of a pair with unrelated meanings yields a
  mutant that compiles and asks nothing.

### Follow-up actions

* Implement both families in the default catalogue, with the two filters, and move `Math.Min` and
  `Max` from `Linq` to `MathMethod`.
* Update the help, the README, the catalogue table in `architecture-en.md` and `architecture-fr.md`
  and the CHANGELOG, saying that a series does not continue across the change.
* Measure `MathMethod` on code that calls the trigonometric functions, `Exp`, `Log` and `Pow`, and
  record the numbers on #79.
