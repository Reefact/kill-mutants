# Decision records

*🇫🇷 [Version française](README-fr.md)*

> Maintainer documentation. This base is the repository's memory of **why**, and it is not part of
> any documentation describing **what** the tool does today.

Records are numbered `DECNNNN` and live in this folder. They were called `ADR-NNNN` in `docs/adr`
until 2026-09-02, when the base moved to the writing method's own identifier; the numbers themselves
did not change, so `ADR-0003` and `DEC0003` are the same record. Identifiers are cited from
`README.md`, `docs/architecture-*`, `docs/robustness-backlog-*`, `docs/study/*` and from source
comments, so a number, once assigned, is a permanent handle.

## What a record is

A record captures one important or structuring decision and lets a reader, months or years later,
understand why that decision was the right one **at the moment it was taken**.

It is **historical memory, not living documentation.** It states what was true, known, expected or
decided on the day. Any of it may stop being true later without the record changing a word.

## The rules that actually bite

* **One decision, one record.** When a discussion turns out to carry several independent decisions,
  that is said out loud and a split is proposed. Keeping them together stays the maintainer's call.
* **An accepted record is never rewritten.** A decision that evolves is a *new* record; the old one's
  status gains a row saying it was superseded. Its body is history.
* **Decision is exactly one sentence** — present tense, active voice, self-contained. No context, no
  justification, no consequence, no comparison.
* **Context holds facts, Rationale holds arguments drawn from those facts.** An argument that needs a
  fact absent from Context does not get to smuggle it in: the fact is checked with the maintainer,
  added to Context, and only then used.
* **Nothing is invented.** A hypothesis, an alternative, a consequence or a risk raised while
  thinking becomes part of a record only once the maintainer has validated it explicitly — dates,
  statuses and links included. Where a historical record says nothing, the section says so rather
  than filling the gap.
* **A record is not a specification.** No configuration, inventory, procedure or current state that
  would need maintaining. The filter for any sentence: *does this help understand why the decision
  was taken then?* If not, it belongs to another document.

**One exception, bounded here rather than left implicit.** On 2026-09-02 the ten records that
existed — `ADR-0001` to `ADR-0010`, all of them accepted — were migrated into this format and
renumbered from `ADR-NNNN` to `DECNNNN`. The exception is that whole migration, and nothing outside
it.

Most of it was presentation: wording moved between sections, sections with no recorded material say
so rather than being filled, and no status row was added because no decision changed state. Three
records read differently, and each change is the migration itself. DEC0001 names the folder and the
identifier that were renamed. DEC0009 was rewritten into the single sentence the format requires, its
table of exit codes being user documentation that already lives in the repository's `README.md`. And
`ADR-0010` was **split into two records** — DEC0010 for what a partial run prints, DEC0011 for what it
selects — because it carried two decisions that are independently reversible and whose alternatives
belong to one or the other, never to both.

That split is structural, not cosmetic, and it is the reason this exception is written as a boundary
rather than as a principle. It is not licensed by the record's age: there is no grace period during
which an accepted record stays rewritable, and inferring one from this migration would be reading it
backwards. **From the merge of this migration onward, an accepted record is never rewritten** — a
decision that evolves becomes a new record, and the old one's status gains a row.

## Where the format comes from

The method — the two collaboration modes, the construction loops, the mandatory format and the final
coherence check — is
[`Reefact/guidelines` → `important-decision-record-guideline.md`](https://github.com/Reefact/guidelines/blob/801615b78569eba80bf577a801d02a954819cbdc/important-decision-record-guideline.md),
at commit `801615b` (2026-09-01).

**That repository is private**, so a contributor or an agent working in this one cannot open it, and
a pointer to a document its reader cannot read is not an instruction. The guideline is therefore
rendered inside this repository, as the `decision-record` skill under
[`.claude/skills/decision-record/`](../../.claude/skills/decision-record/SKILL.md). That rendering is
a delivery mechanism, never a second source of truth: where the two disagree on method, the guideline
is right and the skill is the defect. The guideline says how a decision is reasoned about and written;
which decisions earn a record here at all is DEC0001's to say, and the two do not compete.

## File conventions

* One decision per file, named `NNNN-kebab-case-summary-en.md`, with a French twin
  `NNNN-kebab-case-summary-fr.md`. **The English file is canonical**; the French one is a translation
  that changes with it, carrying the same number, the same status history and the same content.
* The title names the **decision**, never the question or the problem.
* **No section is added to the format, and none is removed.** Every record carries exactly Status,
  Context, Decision, Rationale, Alternatives considered and Consequences, and Consequences carries
  exactly Positive, Negative, Risks and Follow-up actions.
* **Status is an append-only history** — one row per state the decision actually reached, and no
  existing row is ever edited or deleted. Statuses in use: *Proposed*, *Accepted*, *Rejected*,
  *Deprecated*, *Superseded by DECNNNN*.
* A supersession is written on both sides: the superseded record gains a status row naming its
  successor and nothing else about it changes; the successor names what it replaces in its own
  Context.
* Records are cited by identifier from elsewhere in the documentation and from source comments.
  Renumbering one breaks those citations silently, so numbers are permanent handles.

## Who proposes, who accepts

An agent — or anyone preparing a record — **drafts and proposes**. It never accepts, rejects,
deprecates or supersedes a record, and never adds a status row on its own authority. That is the
maintainer's call, and it is deliberately the same boundary that keeps an agent from merging a pull
request.

## Index

| DEC | Title | Status |
|---|---|---|
| [DEC0001](0001-record-architecture-decisions-en.md) | Record architecture decisions | Accepted |
| [DEC0002](0002-one-compilation-per-mutant-en.md) | One compilation per mutant | Accepted |
| [DEC0003](0003-compilation-inputs-from-csc-command-line-en.md) | Take compilation inputs from MSBuild's `csc` command line | Accepted |
| [DEC0004](0004-run-tests-by-launching-the-test-executable-en.md) | Run tests by launching the test project's executable | Accepted |
| [DEC0005](0005-verify-the-baseline-before-mutating-en.md) | Verify the baseline through the mutation path before mutating | Superseded by DEC0022 |
| [DEC0006](0006-identify-tests-by-name-not-by-unique-id-en.md) | Identify tests by name, not by their unique id | Accepted |
| [DEC0007](0007-measure-coverage-with-a-type-preserving-probe-en.md) | Measure coverage with a type-preserving probe, one test at a time | Accepted |
| [DEC0008](0008-never-reuse-a-test-host-between-mutants-en.md) | Never reuse a test host between mutants | Accepted |
| [DEC0009](0009-exit-codes-are-a-public-contract-en.md) | Exit codes are a public contract | Accepted |
| [DEC0010](0010-a-partial-run-reports-findings-not-a-score-en.md) | A partial run reports findings, not a score | Accepted |
| [DEC0011](0011-widen-a-partial-run-selection-when-a-test-file-changes-en.md) | Widen a partial run's selection when a test file changes | Accepted |
| [DEC0012](0012-a-partial-run-abstains-when-the-earlier-state-is-incomplete-en.md) | A partial run withholds its verdict over an incomplete earlier state | Accepted |
| [DEC0013](0013-a-stopped-run-reports-what-it-judged-and-passes-no-gate-en.md) | A stopped run reports what it judged and passes no gate | Accepted |
| [DEC0014](0014-each-verdict-is-appended-to-a-log-beside-the-report-en.md) | Each verdict is appended to a log beside the report as soon as it is final | Accepted |
| [DEC0015](0015-a-resumed-run-inherits-the-verdicts-its-series-reached-on-the-same-code-en.md) | A resumed run inherits the verdicts its series reached on the same code | Accepted |
| [DEC0016](0016-the-run-writes-its-plan-beside-the-report-en.md) | The run writes its plan beside the report, as a file of its own | Accepted |
| [DEC0017](0017-a-ternary-is-forced-each-way-rather-than-swapped-en.md) | A ternary's condition is forced each way, still evaluated, rather than its branches swapped | Accepted |
| [DEC0018](0018-patterns-are-mutated-by-a-family-of-their-own-en.md) | The patterns of an `is` are mutated by a family of their own, as the catalogue's operators are | Accepted |
| [DEC0019](0019-numeric-literals-are-an-opt-in-family-that-reaches-the-constants-its-project-reads-en.md) | Numeric literals are an opt-in family, moved one step each way, that reaches the constants its project reads | Accepted |
| [DEC0020](0020-a-call-statement-is-removed-by-a-default-family-measured-by-a-statement-probe-en.md) | A call statement is removed by a default family, and its coverage is measured by a probe placed before it | Accepted |
| [DEC0021](0021-the-developer-chooses-the-framework-the-test-projects-run-on-en.md) | The developer chooses the framework the test projects run on, and an ambiguous run is refused without that choice | Accepted |
| [DEC0022](0022-a-run-carries-on-past-what-fails-and-reports-what-it-measured-and-what-it-could-not-en.md) | A run carries on past what fails, sets it aside with its reason, and reports what it measured and what it could not | Accepted |
| [DEC0023](0023-the-console-progress-is-chosen-by-an-option-and-defaults-to-a-log-that-reads-anywhere-en.md) | The console progress mode is chosen explicitly, with `log` as the default and no detection of the terminal | Accepted |
| [DEC0024](0024-an-opt-in-linq-family-swaps-a-method-for-its-twin-on-the-same-type-en.md) | An opt-in `Linq` family swaps a method for its counterpart, when the counterpart is a twin on the same type | Superseded by DEC0027 |
| [DEC0025](0025-a-series-names-the-untracked-files-that-do-not-make-its-tree-dirty-en.md) | A series names the untracked files that do not make its tree dirty, and a pattern that could cover code is refused | Accepted |
| [DEC0026](0026-a-project-names-the-calls-it-silences-and-the-report-counts-what-it-chose-not-to-hear-en.md) | A project names the calls it silences, and the report counts what it chose not to hear | Accepted |
| [DEC0027](0027-linq-runs-by-default-and-without-leaves-it-out-en.md) | `Linq` runs by default, and `--without` leaves it out | Accepted |
| [DEC0028](0028-the-tool-is-published-as-killmutants-and-its-command-is-killmutants-en.md) | The tool is published as `KillMutants`, and its command is `killmutants` | Accepted |
| [DEC0029](0029-an-outside-contribution-is-accepted-only-with-the-contributor-agreement-en.md) | An outside contribution is accepted only with the Contributor Agreement, which assigns its economic rights to the Project Owner | Accepted |
| [DEC0030](0030-a-dependabot-pull-request-needs-no-agreement-while-its-head-is-dependabots-own-signed-commit-en.md) | A Dependabot pull request needs no Contributor Agreement while its head is Dependabot's own signed commit | Accepted |
| [DEC0031](0031-a-verdict-log-line-carries-the-judgements-duration-which-the-report-does-not-en.md) | A verdict log line carries how long its judgement took, which the JSON report does not | Accepted |
| [DEC0032](0032-the-tool-is-built-for-each-supported-runtime-en.md) | The tool is built for .NET 10 and for .NET 11, and the machine's runtime picks its build | Accepted |
| [DEC0033](0033-string-and-math-methods-are-swapped-for-their-twin-by-default-en.md) | `StringMethod` and `MathMethod` swap a method for its twin by default, from Stryker.NET's lists, and `Math.Min` and `Max` move out of `Linq` | Accepted |
