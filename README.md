# CSharpAssay

A deterministic Roslyn verifier for functional C# policy. **.NET 11 is the only supported target and runtime.** The development package line is `0.2.0-rc.1`.

`global.json` pins SDK `11.0.100` with roll-forward disabled. Projects use `net11.0` and `LangVersion=15.0` for native C# unions. The sole profile is `native`, selected by default. Earlier frameworks, `auto`, `compat`, and third-party union/value-object library adapters are unsupported. Runtime go-live support and preview language-feature qualification are separate; see the [toolchain prerequisite](docs/agent-overhaul/toolchain-prerequisite.md).

See the [migration and validation report](docs/net11-migration.md) for breaking changes and validation results.

The current [C# depth undertaking](docs/csharp-depth.md) expands prototype
catch-all detection while retaining the existing admission and evidence limits.

The boundary/output overhaul adds shared analyzer/verifier policy, narrow grants,
MSBuild diagnostics and complete SARIF execution metadata. See the
[behavior and migration guide](docs/agent-overhaul/boundaries-and-output.md);
source-bound qualification is recorded separately from implementation.

## Start here

Use SDK 11.0.100 and the `cs-assay` executable from a locally packed and
installed `CsAssay.Tool` package. In the matching CSharpAssay.Playground
checkout, follow `docs/walkthrough.md` for a clean package-consumer exercise
with contextual `doctor`, one refined solution and two negative controls.

- [Adopt CSharpAssay in an application](docs/adoption.md)
- [Look up CLI commands and receipt fields](docs/cli-reference.md)
- [Understand functional enforcement](docs/functional-enforcement.md)

## Build and test

Use the [ExpenseGuard first-change exercise](docs/expenseguard-first-change.md)
when you need a larger application walkthrough.

Install the exact pinned SDK, then run:

```sh
./eng/restore.sh
dotnet build CSharpAssay.slnx --no-restore --configuration Release
dotnet test CSharpAssay.slnx --no-build --no-restore --configuration Release --max-parallel-test-modules 1
```

Tests are serialized because the suite includes an analyzer latency gate. Older MSBuild targets produce `CSASSAY-NET11-REQUIRED`. Unsupported analyzed targets produce incomplete evidence and cannot receive a passing verification verdict.

## Commands

```sh
dotnet run --project src/CsAssay.Runner -- doctor
dotnet run --project src/CsAssay.Runner -- catalog
dotnet run --project src/CsAssay.Runner -- check CSharpAssay.slnx
dotnet run --project src/CsAssay.Runner -- verify CSharpAssay.slnx --json artifacts/csassay.json --sarif artifacts/csassay.sarif --html artifacts/csassay.html --markdown artifacts/csassay.md
dotnet run --project src/CsAssay.Runner -- assess CSharpAssay.slnx --json artifacts/assessment.json
```

`check` is provisional; `verify` evaluates configured release evidence and required tests. Verdicts remain `Pass`, `Fail`, `Inconclusive`, and `ToolFailure`. Missing evidence never becomes a passing verdict. Tests use xUnit v3 and Microsoft Testing Platform.

`assess` performs the same authoritative evaluation as `verify` and writes an
additive `csassay-assessment/0.1` JSON envelope. Its `assessment` projection retains
scope, source identities, verdict, authority and missing/failure evidence; its
`receipt` embeds the complete original verification JSON. Existing `verify` JSON
is unchanged. Application coordinators can consume this envelope without
promoting provisional findings or changing rule admission.

Native union exhaustiveness belongs to the C# compiler. `CSAU0004` reports discard/default arms that hide future cases; its status remains `Prototype`. Selecting .NET 11 does not promote an unqualified rule. Seven previously admitted nullability, immutability, and suppression rules remain the release gate. Contextual advice remains non-blocking.

The removed `migrate --report` command and `CSAU0003` were specific to legacy OneOf/ValueOf representations. Ordinary project-owned domain types remain analyzable.

## Compare a project with earlier source

Run `cs-assay scorecard CSharpAssay.slnx --json score.json --html score.html`
to measure the active C# sources in this solution. To compare earlier code,
put copies in an `_archive` directory and exclude those copies from compilation
in the project. Every compiled file stays in scope, including linked files.
Use `verify` for an enforcement decision.

The [command reference](docs/cli-reference.md#compare-source-and-choose-an-adoption-mode)
explains directory estimates, the optional archive baseline and the
`auto`, `greenfield` and `brownfield` adoption modes.

## Packages and playground

`CsAssay.Analyzers` and `CsAssay.Tool` target .NET 11 and use version
`0.2.0-rc.1`. Analyzer hosts must run .NET 11. The playground walkthrough
uses `--bootstrap-locks` in disposable checkouts and installs the locally
packed tool from its local feed.

Historical phase-admission documents and stored `0.1.x` evidence describe the earlier toolchain, not fresh .NET 11 validation.

For a complete local qualification record, run `./eng/qualify-local`
from a clean source commit. It retains every gate result under ignored
`artifacts/local-qualification/`, including later diagnostic checks after a
test failure; release qualification remains false unless every gate passes.
See [functional enforcement](docs/functional-enforcement.md) and the
[current platform matrix](eng/qualification/platform-matrix.md).

## Estate evidence

The estate lane runs locked restore, Release build, and the source test
suite. Use the clean-checkout `./eng/qualify-local` lane to establish
package identity and independent consumer evidence for a release candidate.
Retain its qualification journal with the source commit and package hashes.
