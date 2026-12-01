# DEC0032 | The tool is built for .NET 10 and for .NET 11, and the machine's runtime picks its build

## Status

| Date | Status | Note | Related minutes |
|---|---|---|---|
| 2026-12-01 | Proposed | First draft | |
| 2026-12-01 | Accepted | At the maintainer's request | |

## Context

KillMutants ships as a .NET tool, the `KillMutants` package, built for `net10.0` alone, with no
roll-forward policy. A tool built for one major version of the runtime starts only where that
runtime is installed: a machine with the .NET 11 runtime and not the .NET 10 one cannot run it.

.NET 11 was released on 2026-11-10, with its SDK 11.0.100. The maintainer asked, on 2026-12-01, that
KillMutants run on .NET 10 or on .NET 11 (#135).

What the tool measures is a separate question from what it runs on. On 2026-12-01, `Reefact/slugger`,
retargeted to `net11.0` throughout and built with SDK 11.0.100, was measured by the tool as it ships,
running on the .NET 10 runtime: the same 48 `Linq` mutants as on `net10.0`, none refused by the
compiler. The tool references Roslyn 5.12, the compiler that SDK 11.0.100 ships, which is why it
reads C# 15. The same run, with the tool forced onto the .NET 11 runtime alone
(`DOTNET_ROLL_FORWARD=LatestMajor`), reached the same verdict on every mutant.

The SDK that builds the measured projects is the one installed beside the runtime that runs the tool:
on Linux, .NET resolves the `dotnet` the tool starts from its own directory before the `PATH`. A run
of the tool from an installation that holds only SDK 10 refuses a `net11.0` project with `NETSDK1045`,
whatever the `PATH` names.

Microsoft documents roll-forward to a later major version as possible and does not promise that an
application behaves the same on it. A .NET tool package may carry one build per target framework,
and the SDK that installs it chooses the build the installed runtime can run.

The repository holds itself to `TreatWarningsAsErrors` with the analyzers at
`latest-recommended`, and every workflow that builds it installs SDK `10.0.x`. Its `global.json` pins
SDK `10.0.100` with `latestFeature`. `ci-preview.yml` builds and tests the repository on the newest
.NET preview, as a signal that does not gate; on 2026-12-01 no channel is in preview, .NET 11 having
been released.

## Decision

In this context, we decide to build the KillMutants tool for `net10.0` and for `net11.0`, so that
the runtime installed on the machine chooses which of the two runs.

## Rationale

The request is that the tool run on either runtime, and a build per runtime meets it without leaning
on a compatibility Microsoft does not promise: what runs on .NET 11 is code compiled for .NET 11,
tested on it, and checked by the analyzers that version brings.

The roll-forward measurement shows that nothing breaks today, on one repository, with one family. It
does not show it for every family, every repository, or the next patch of either runtime; a build
per runtime turns that hope into something CI establishes on every change.

The SDK that builds the measured projects follows the runtime that runs the tool. A build for
`net11.0` is the one an installation holding only .NET 11 picks, and such an installation also holds
SDK 11, which is what a `net11.0` project needs: the two requirements meet in the same installation.

## Alternatives considered

### Alternative 1 — Status quo: `net10.0` only

* **Description:** the tool keeps a single build for .NET 10 and asks for that runtime.
* **Why rejected:** a machine with .NET 11 alone cannot run the tool, which is the case the request
  names.

### Alternative 2 — One build for `net10.0`, allowed to roll forward to a later major version

* **Description:** the package keeps a single build and declares `RollForward` as `Major`, so that
  it runs on .NET 11 when .NET 10 is absent.
* **Why rejected:** it works on the one run measured, but it runs .NET 10 code on a runtime Microsoft
  does not promise it behaves the same on, and nothing in CI would establish that it does. It would
  also let the tool start on a future major version nobody has tested.

## Consequences

### Positive

* The tool runs on a machine that has .NET 10, .NET 11, or both.
* Each build is compiled, analysed and tested for the runtime it runs on.

### Negative

* Building the repository requires SDK 11, since SDK 10 cannot target `net11.0`: every contributor,
  and every workflow that builds, needs it.
* The build and the test suites run once per target framework, which lengthens CI.
* Each new major version of .NET that the tool supports is one more target framework, added by
  hand.

### Risks

* Code may compile for one framework and not for the other, or the analyzers of one may flag what
  the other accepts, and force a conditional where the code had none.
* The test suites may pass on one runtime and fail on the other, for a reason that lies in the
  runtime rather than in the tool.

### Follow-up actions

* Bring `global.json` and every workflow that builds to SDK 11, and run the tests on both runtimes.
* Say in the README which runtimes the tool runs on.
* Say plainly, when SDK 10 refuses a `net11.0` project with `NETSDK1045`, that the tool has to be
  run from an installation that holds SDK 11.
* Keep the Roslyn the tool references at least at the version of the compiler of the newest SDK
  supported.
