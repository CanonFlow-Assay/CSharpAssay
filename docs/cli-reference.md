# CSharpAssay command and receipt reference

The `0.2.0-rc.1` development package uses executable `cs-assay`, SDK
`11.0.100`, .NET 11, C# 15 and profile `native`. Use the path to the
locally installed tool if it is outside `PATH`.

| Command | Meaning |
| --- | --- |
| `cs-assay --help` | List the installed command surface. |
| `cs-assay doctor [SUBJECT] [--policy FILE]` | Inspect runtime, SDK selection, MSBuild, Roslyn and policy parse. Doctor leaves project evaluation, compilation and required tests unexecuted. |
| `cs-assay check SUBJECT [--policy FILE] [--json FILE]` | Perform the configured analysis and report provisional evidence. |
| `cs-assay verify SUBJECT [--policy FILE] [--json FILE]` | Evaluate the target frameworks and run policy-required tests. |
| `cs-assay assess SUBJECT [--policy FILE] [--json FILE]` | Run verification and emit the assessment envelope with its native receipt. |
| `cs-assay scorecard [PATH] [--policy FILE] [--json FILE] [--markdown FILE] [--html FILE]` | Measure syntax and complexity for a project, solution or directory. |
| `cs-assay catalog` or `cs-assay explain RULE` | Look up rule status or an individual rule. |

`SUBJECT` is a project or solution. Run the tool from the application
checkout with its pinned SDK. By default, the tool looks for `.csassay.json`
along the application's ancestor path. To specify a policy file directly,
pass its path with `--policy`. Project paths in the policy are relative to
that file.
Use `--sarif FILE`, `--markdown FILE` or `--html FILE` for additional verification views.
Required tests start in the directory of the nearest `global.json` above the
test input, or in the test input directory if no pin exists.

## Compare source and choose an adoption mode

Run these commands from a trusted checkout with its dependencies restored.

```sh
cs-assay scorecard App.csproj --json metrics.json --html metrics.html
cs-assay verify App.csproj --json receipt.json
```

For a project or solution, MSBuild evaluates the project graph. The scorecard
counts each source document once across target frameworks and skips generated
code. Compiled files remain subject to verification even when their path
includes an archive directory, when linked from another directory or when
the entire checkout sits below an archive directory.

For a directory, `scorecard` scans C# files without evaluating MSBuild.
It defaults to the current directory. The scan skips `bin`, `obj`, `.git`,
`node_modules` and reparse points. `doctor` also uses a directory estimate.
Both estimates can differ from the files a project compiles.

### Configure comparisons

The optional policy field `archiveDirectories` defaults to `["_archive"]`.
Use individual directory names such as `["legacy", "_archive"]` or set
`[]` to disable comparison folders. Matching starts below the input directory.
For an evaluated project or solution only files outside the compilation
can enter the archive baseline. The JSON policy never changes MSBuild inputs.

If the SDK includes comparison copies by default, exclude those copies in
the project. For example, use the following item group for a custom folder.

```xml
<ItemGroup>
  <Compile Remove="**/legacy/**/*.cs" />
</ItemGroup>
```

With the analyzer package, the project property
`<CsAssayExcludeArchive>true</CsAssayExcludeArchive>` explicitly removes
`**/_archive/**/*.cs`. The default and `false` leave compile items unchanged.
The property operates independently of the JSON comparison list.

### Interpret the output

The optional policy field `mode` controls guidance only. The default `auto`
suggests brownfield adoption when more than ten active files accompany a
legacy signal such as an archive, a missing policy or incomplete nullable
settings. Set `greenfield` or `brownfield` to choose the guidance explicitly.
Each mode preserves the same rule and test requirements.

Read `evidence.projectScale` and `evidence.archivedCode` in the verification
receipt for the counts and archive hashes. An unreadable comparison file
creates a missing evidence entry. The standalone scorecard uses
`csassay-scorecard/0.1`. When `hasArchiveBaseline` is false, ignore the
archived and delta fields. The score uses syntax counts, with at least 100
source lines as the denominator for rates per 100 lines. A score alone
cannot establish behavioral equivalence.

For `scorecard`, exit 0 means the report completed. Exit 2 indicates missing
input, invalid policy or incomplete workspace evidence. Exit 3 covers
read or write failures and cancellation. Exit 64 indicates invalid usage.

Offline HTML reports use the CanonFlow design baseline at
`3b1c3d10363a46cbb3c717f3bf798c4f608d1631`. They follow the system color scheme
and need no external scripts, fonts or stylesheets.

## Read the native result

The receipt records `verdict`, `exitCode` and an `evidence` object. Read
`evidence.verificationMode`, `evidence.authoritative`, the evaluated
`projects`, `policy` identity, `findings`, and `missingEvidence` together.
Each `evidence.tests` entry identifies the test project, configuration and
required status. An executed test entry records the outcome, exit code and
passed, failed and skipped counts.

| CLI exit | Native verdict | Interpretation |
| --- | --- | --- |
| 0 | Pass | Inspect the mode and authority flag before using the receipt. |
| 1 | Fail | The receipt records the failure. A provisional check can report a failure alongside missing evidence. |
| 2 | Inconclusive | Required evidence was incomplete. Inspect the recorded gaps. |
| 3 | ToolFailure | The tool could not produce trustworthy verification evidence. Inspect the failure details. |

See [adoption](adoption.md) for policy setup and [functional enforcement](functional-enforcement.md)
for the boundary between compiler guarantees, admitted rules and application tests.
