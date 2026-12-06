# Documentation Maintenance Meta-Instructions

> [↑ Back to Origo Manual](README.en.md)

> **⚠️ Mandatory Development Loop: every change must close the mandatory ordered loop owned by [AGENTS.md — Development Loop](../AGENTS.md#2-development-loop-mandatory-order); do not skip or rearrange its steps. Before modifying source code, you must read the documentation of its upstream, downstream, and related facilities. Never misdiagnose cross-module collaborative design as defects.**

## Documentation Positioning

`docs/` is the Origo framework's documentation mirror, maintained alongside the source code in the same repository. The goal is: **read the root → find the target directory → continue reading → recursively descend, without having to read source code from scratch.**

## Bounded Shell Compatibility Exception

`Origo.Core`, `Origo.Core.Contracts`, `Origo.GodotAdapter`, and `Origo.ConsoleBridge` are 0.1.x shell packages that promise source/behavior compatibility, except for maintainer-approved pre-1.0 breaking changes recorded in the shell API approved-break file; the kernel implementation assembly shipped inside `Origo.Core` and nightly builds make no consumer compatibility promise. The exception covers only shell contracts, kernel-shell ports, and compatibility tests; it never relaxes fail-fast, single-access-path, or architectural isolation rules. See [shell-kernel-boundary](architecture/shell-kernel-boundary.en.md) for the design and [shell-api-baseline](architecture/shell-api-baseline.en.md) plus [release-process](release-process.en.md) for the gates.

## Framework vs Sample Demo Documentation

`docs/` is the framework manual. A playable sample demo keeps a separate
documentation set under `samples/<Demo>/Docs/`:

- **Framework docs** (`docs/`) describe APIs, architecture, contracts, tests,
  and release/development process. They mirror the source tree and follow the
  bottom-up file/interface style in this file.
- **Sample demo docs** (`samples/<Demo>/Docs/`) describe the game as a design
  artifact: **Problem → Thinking → Decision → Result**. They record player
  experience, playtest methods, balance decisions, representative player
  strategies, and archived baselines. They are not API references and do not
  need file/interface lists.
- `docs/` may link to a sample's docs (for example from the manual index or a
  usage page), but must not absorb its design prose, playtest records, or
  balance baselines. A sample change updates the sample's `Docs/` entry, not a
  framework module entry, unless the sample also changes the framework surface.
- Sample docs are maintained with the sample and are not generated or mirrored
  into `docs/generated/`. Keep their own index and links valid.

## Writing Principles

### Bottom-Up

1. **Leaf layer** (deepest directory): describe file list + feature overview + design decisions (why / why not)
2. **Intermediate layer** (with subdirectories): aggregate all sub-module capabilities, omit details, describe the module's overall external value
3. **Module root**: subsystem overview + module responsibilities + architectural constraints
4. **Project root**: top-level index, entry points for all sub-modules

### Link Conventions

- **Every README must contain a link to its parent (parent directory)**, format: `` `[↑ Back to Xxx](path)` ``
- **Every README must contain links to all sub-modules** (if it has subdirectories)
- **Horizontal associations are optional** (e.g., implementation ↔ abstraction), format: `` `[↔ Xxx](path)` ``
- **No orphan leaves**: the entire documentation tree is strictly connected through links

### Content Conventions

| Layer | Content |
|-------|---------|
| Leaf directory | File list + feature overview + design decisions (why / why not) |
| Intermediate directory | Sub-module capability summary + direct file descriptions for this layer |
| Module root | Subsystem overview + module architectural constraints |
| Top level | All module entry index + manual usage guide |

### Writing Style

- Every README begins with the parent link (↑) for the current layer
- Leaf-layer READMEs may repeat the parent link at the end (for easy back navigation)
- Tables clearly list file responsibilities and interface members
- Design decisions use "why" and "why not" bullet-point exposition
- **Uncertain design decisions must be escalated to the maintainer; do not fabricate**
- **No evolution markers**: documentation is a snapshot of the current state. Do not use markers such as "new", "legacy", "deprecated", "since v0.x" that track the version evolution history of code/interfaces. Any description of an interface/method/decision should directly state its current responsibilities and rationale, without implying whether it "previously did not exist" or "may be removed in the future."
- **No brittle implementation metrics**: do not record source line counts, approximate file sizes, or percentage breakdowns that change with refactoring. Describe responsibilities and constraints instead; keep exact counts only when they are contractual (for example a buffer limit or a runner-enforced test floor) and name the enforcement point.

### English Documentation Mechanism

`docs/` is a hand-maintained English manual co-located with the source tree.
English documentation is the single maintained language for this manual.
Each module entry explains its responsibility, public surface, design decisions,
and relevant usage or test guidance. There are no generated navigation hubs, language-pair metadata headers, or
revision files. The only generated documentation is the committed shell API
reference under `docs/generated/`; it is produced from the tracked API baseline
and checked by a local gate.

When source structure, public interfaces, configuration, or design intent
changes, update the affected English entries and their links in the same
change. Internal implementation changes need no prose update unless they alter
the documented design.

## Documentation Rules

### Situations Requiring Documentation Update

1. **Add/delete/rename source code directory** → update the affected English module entry in `docs/`
2. **Add/rename/delete any documented `.cs` file** → update the relevant English file list or module entry
3. **Add public interface/method** → update the interface list in the corresponding leaf README
4. **Design decision change** → update the design decisions section
5. **New config key/command** → update relevant README and usage docs
6. **Inter-module dependency change** → update module README links
7. **Test capability/method change** → update the corresponding `docs/Origo.*.Tests/` capability docs
8. **Sample demo gameplay/content/playtest/player-model change** → update
   `samples/<Demo>/Docs/` (problem → thinking → decision → result) and refresh
   its archived baseline; do not add the design prose to `docs/`
9. **Release or Changelog rule change** → update [release-process.en.md](release-process.en.md)
10. **AGENTS.md meta-instruction changes** → [AGENTS.md](../AGENTS.md) is authoritative on conflict; synchronize the affected sections of this document in the same change. Do not hard-code AGENTS section numbers; when a rule is owned by this document, keep the full rule here rather than a summary that can go stale.
11. **Review, remediation, or pull-request process change** → update [review-process.en.md](review-process.en.md) and, when the pull-request text rules change, the Pull Requests and Review Units section below

### Situations NOT Requiring Documentation Update

- Pure internal implementation detail changes (not affecting public API or design intent) — no design prose update required
- Code refactoring (not changing module responsibilities or interfaces) — update the relevant module entry when files are added, renamed, or deleted
- Performance optimizations (not changing external behavioral semantics) — no documentation update required unless documented behavior or design intent changes

### Documentation Checklist

After a code PR is merged, check:
- [ ] Is the affected module entry accurate?
- [ ] Are interface/file lists accurate where documented?
- [ ] Are all links and local heading anchors valid?
- [ ] Does the design decisions section reflect current design intent?
- [ ] Do `docs/usage/` and test capability docs cover new scenarios/capabilities?
- [ ] For sample demo changes, is the demo `Docs/` entry updated and is the
      affected baseline archive refreshed?
- [ ] If release or Changelog rules changed, was `release-process.en.md` updated?

## Git Commit Message Format

All non-merge commits must follow the Conventional Commits specification to keep repository history readable and machine-parseable. Merge commits are exempt because Git/GitHub generates their "Merge ..." subject and body; `scripts/bash/lint-commits.sh` therefore lints only non-merge commits. Each clone must enable the repository hooks once with `git config core.hooksPath .githooks`; the local `.githooks/pre-push` hook invokes `scripts/bash/lint-commits.sh` before Git uploads objects and checks every non-merge commit in each branch range being pushed: type, 72-character subject limit, no trailing period, and body lines no longer than 72 characters. This gate runs locally. Dependabot-authored commits are exempt because Dependabot can configure a commit-message prefix but does not support custom message templates, and its generated body lines exceed 72 characters. `.github/dependabot.yml` sets the `chore(deps)` prefix for every ecosystem so generated subjects remain Conventional Commits, and `scripts/bash/lint-commits.sh` skips Dependabot-authored commits; human-authored commits in the same branch remain fully checked.

GitHub's squash merge uses the pull-request body as the commit body. Because no local hook sees that generated commit, the `pr-body-lint` CI workflow runs `scripts/python/lint-pr-body.py` on opened, synchronized, reopened, and edited pull requests; it checks the title as a Conventional Commit subject (including GitHub's ` (#number)` suffix) and enforces the 72-character body-line rule (excluding fenced code blocks, table rows, and single-URL lines). It always runs the linter from `origin/main`, so a pull request cannot weaken the linter it relies on; if `main` no longer ships the linter the check fails instead of falling back to the pull-request tree. Wrap prose in the PR body; a passing local commit is not sufficient when the squash body would violate the rule.

### Basic Format

```
type: short description

Detailed paragraphs explaining **what** was changed and **why**, not
implementation details (the code diff already shows "how").

Multi-line body: each line no more than 72 characters, blank lines
between paragraphs. Use group headers when the change involves
multiple sub-projects.
```

### Types

| Type | Usage |
|------|-------|
| `feat` | New feature (user-facing or for downstream library consumers) |
| `fix` | Bug fix |
| `refactor` | Code restructuring that does not change external behavior |
| `perf` | Performance optimization |
| `docs` | Documentation-only changes |
| `test` | Test-only additions or modifications |
| `chore` | Build, dependencies, version bumps, and other maintenance changes |
| `build` | Build-system or external dependency changes |
| `ci` | CI configuration or CI script changes |
| `style` | Formatting/style changes that do not affect code meaning |
| `revert` | Revert a previous commit |

### Short Description Rules

- Use English imperative mood (e.g., `add`, `fix`, `remove`, `extract`), start with lowercase
- One line only, no more than 72 characters
- No trailing period
- Describe external behavior, not internal details

### Body Rules (required when multi-paragraph, optional for single-line fixes)

- Explain **why** the change was made (e.g., design flaw, tech debt, new requirement)
- Explain **impact on users** (API changes, behavioral changes, breaking changes)
- Breaking changes must be preceded by a `BREAKING CHANGE:` prefixed paragraph at the end of the body
- Associated issue or PR numbers go on the last line (`Closes #xxx` / `Refs #xxx`)

### Examples

```
feat: add Vector3 support to TypedData inline storage

Register Vector3, Vector3I, and Vector4 as GodotAdapter inline types
with startKind=128. The TypedData source generator now emits TryGetXxx
and AsXxx extension methods for all registered adapter types.

Closes #42
```

```
refactor: extract SaveCoordinator from ProgressRun nested class

SaveCoordinator held references to ProgressRun internals via _owner,
preventing isolated testing. Extracting it with explicit constructor
injection makes save orchestration independently testable and clarifies
the ProgressRun persistence boundary.

BREAKING CHANGE: SaveCoordinator constructor now requires IStateMachineContainer
instead of accessing ProgressScope.StateMachines through the owner reference.
```

```
fix: prevent partial session state after failed load recovery

ResetAfterLoadFailure used a single try-catch that swallowed all
exceptions, leaving the session in an inconsistent state. Split into
per-step try-finally blocks with aggregate rethrow to ensure each
cleanup step executes independently and failures are surfaced.
```

```
chore: bump Origo to 0.0.7-nightly.20260608
```

### Forbidden Practices

- ❌ Commit messages without a type prefix
- ❌ Empty commit messages
- ❌ Messages with no informational value such as `update`, `fix bug`, `wip`
- ❌ Writing implementation details in the commit message ("changed to use class X", "changed parameter from A to B") — those are in the diff
- ❌ Describing plans or intentions outside the scope of this commit
- ❌ Using internal codenames or priority markers (e.g., `P0`, `P1`, `Phase 1`, etc.) — commit messages are intended for readers without prior context and should directly describe the change content, not internal development classifications
- ❌ Preserving intermediate development commit messages during squash merge (rewrite a feature-oriented message instead)

## Branch and Worktree Naming

Human- or agent-created work branches use `<type>/<creator>/<MMDD>/<purpose>`;
manual sibling worktrees use `<repo>--<type>--<creator>--<MMDD>--<purpose>`.
Creator and purpose are lowercase; creation identity/date remain stable after
handoff, and meaningless numeric suffixes are forbidden. `main`, `master`,
`dependabot/**`, and tags are exempt; `codex/**` and `deepseek/**` are not.
Pull request branches from forks are exempt in CI because the base repository
does not own their names; same-repository pull request branches stay validated.
Use `bash scripts/bash/work-identity.sh validate` or `new`; creator resolution is
explicit `--creator`, local `origo.githubUser`, then authenticated `gh api user`.

## Pull Requests and Review Units

Pull requests are reviewable delivery units; scope, blind audit, remediation,
evidence, and merge rules are owned by
[review-process.en.md](review-process.en.md). The pull-request title is a
Conventional Commit subject and the squash body follows §Git Commit Message
Format.

## Layered Test Checks

Use `bash scripts/bash/check.sh plan`, `quick`, `affected`, or `full`; quick requires
an explicit project/filter and does not measure coverage, affected uses the
evaluated project graph and impact contracts, and full remains the final CI
gate. Unknown or empty selections stop and require `full`. Documentation changes
are not attributable to a test project; review links/content manually and then
run the explicit `full` gate.

## Directory Structure Conventions

```
docs/                            # Documentation root (inside the origo repository)
├── README.en.md                # Top-level English index
├── META.en.md                  # Maintenance meta-instructions
├── release-process.en.md       # Formal releases and Changelog rules
├── maintenance-log.en.md       # Rolling record of repository-only maintenance changes
├── review-process.en.md        # Review rounds, PR units, merge protocol
├── generated/                  # Generated, committed signature references
├── usage/                      # System usage documentation
├── architecture/               # Architecture overview, decisions, and deferred designs
├── agents/                     # Matt Pocock skills configuration and manual entry
├── benchmarks/                 # Performance baselines and baseline.json
├── Origo.Core/                  # Mirrors the repo root Origo.Core/ directory structure
├── Origo.Core.Contracts/        # Mirrors the repo root Origo.Core.Contracts/ directory structure
├── Origo.Core.Kernel/           # Mirrors the repo root Origo.Core.Kernel/ directory structure
├── Origo.Core.Tests/            # Test capability docs grouped by capability
├── Origo.GodotAdapter/          # Mirrors the repo root Origo.GodotAdapter/
├── Origo.GodotAdapter.Tests/    # GodotAdapter test capability docs
├── Origo.GodotAdapter.Integration.Tests/ # Godot headless integration test docs
├── Origo.ConsoleBridge/         # Mirrors the repo root Origo.ConsoleBridge/
├── Origo.ConsoleBridge.Tests/   # ConsoleBridge test capability docs
├── Origo.SourceGeneration/      # Mirrors the repo root Origo.SourceGeneration/
├── Origo.SourceGeneration.Tests/ # Source generator test capability docs
└── Origo.TestSupport/           # Test support library docs
```

Every manual content file is hand-authored in English. The three `docs/agents/`
tool configuration files remain at fixed paths. Architecture overviews, decision
records, and deferred designs live in `docs/architecture/`.

> Top-level entry point [AGENTS.md](../AGENTS.md) lives at the repo root, is auto-injected into every session, and links to this file.
>
> Manual entries are linked from the English top-level index and from their
> parent module entries.

## Environment Bootstrap

- `scripts/bash/test.sh` gives its test host a private writable `XDG_RUNTIME_DIR`.
  Coverlet's instrumentation tracker creates a named mutex during unload; on
  Linux .NET stores it under `XDG_RUNTIME_DIR`, and a read-only
  `/run/user/<id>` makes the test host emit an unhandled
  `System.IO.IOException` after a fully passing run. The script-local
  directory keeps the coverage gate free of that false crash report.

Before running any `dotnet` command, configure the environment to match the
repository instead of editing `global.json` to match the machine:

1. `global.json` is the single authority for the required .NET SDK feature band.
   Never downgrade the request or edit `global.json` to match an
   already-installed SDK.
2. Run `bash scripts/bash/install-dotnet.sh`. It parses `global.json` and installs the
   exact SDK through the official `dotnet-install.sh` into the SDK root the
   scripts use: an explicit `DOTNET_INSTALL_DIR` wins, an existing
   repository-local `.dotnet/` is refreshed in place, and otherwise the default
   install root (`$HOME/.dotnet`) is used so a normal login shell resolves plain
   `dotnet` without per-session exports. The installed SDK is verified against
   `global.json` before the script reports success.
3. When the default install root is read-only, the script falls back to the
   repository-local `.dotnet/`; use the tracked `./dotnet` wrapper. The wrapper
   applies the same selection and validation as the scripts and exports nothing
   into the caller shell.
4. Repository scripts source `scripts/bash/dotnet-env.sh`, which selects that same
   SDK root (falling back to the `dotnet` on PATH when no root is installed)
   and validates it against `global.json` before exporting anything; a
   stale selection fails with the required version, the selected path, the
   installed SDKs, and the install command instead of suggesting an edit to
   `global.json`. Do not add `PATH` / `DOTNET_ROOT` / `NUGET_PACKAGES` exports to
   shell profiles or per-session workflows as a substitute for the install
   script.
5. The Godot engine binary is separate: `scripts/bash/download-godot.sh` reads the
   `Godot.NET.Sdk` version from `Origo.GodotAdapter/Origo.GodotAdapter.csproj`
   and caches the matching engine under `.godot_binary/`.

Repository scripts are grouped by implementation language under
`scripts/bash/` (POSIX entry points, helpers, and self-tests),
`scripts/powershell/` (Windows suite), and `scripts/python/` (cross-platform
helpers). [scripts/README.md](../scripts/README.md) is the script map: it lists
every gate, both OS entry points, and the directory rules for adding or moving
scripts.

Windows development uses the native PowerShell suite under `scripts/powershell/`
instead of the POSIX scripts; the two sets implement the same development gate sequence and never
invoke each other; the Bash parity gate also checks that the PowerShell test gate's
explicit project list matches the solution's xUnit test projects; Bash-free shared
Python validators run on both, while Bash-backed POSIX self-tests remain Linux-side. `scripts/powershell/install-dotnet.ps1` installs the pinned SDK
through `dotnet-install.ps1`, and `scripts/powershell/ci.ps1` is the Windows
equivalent of `scripts/bash/ci.sh` (script parse/lint, format, API baseline, build
and tests, benchmarks, Godot integration, and package consumer smoke).
Prerequisites, the command table, SDK/Python/Godot resolution, and CI parity are
documented in [Windows Development](usage/windows-development.en.md).

## Local Agent Work Buffer

`_origo_local/` is a git-ignored single-book work buffer for findings and
handoffs that cannot be finished immediately. Root `README.md` is the live
index/status holder; numbered chapters belong to the same work item.

- **Status**: `inbox`, `in-progress`, `blocked`, `done`, or `superseded`;
  record owner/date/baseline commit.
- **Producer**: include problem evidence, official docs, upstream/downstream
  collaborators, related tests, relevant git history, scope/acceptance criteria,
  commands run, and known unknowns. Do not dump raw chat transcripts.
- **Consumer**: claim only after re-reading the full chain context and
  revalidating that its baseline assumptions still hold; set `in-progress` and
  add owner/branch or a new baseline commit; never delete or rewrite another
  agent's `in-progress` work.
- **Closeout**: only after the full AGENTS development loop passes; record the
  final commit and durable documentation location. Never delete or mark `done`
  an unverified, partially implemented, or uncommitted item; leave an exact
  handoff instead: worktree state, changed files, commands run, failures, and
  exact next action.
- **Constraints**: never `git add` or commit anything under `_origo_local/`;
  never store secrets. Stale content is marked `superseded` with a pointer to
  the replacement, not deleted for cleanliness. Durable conclusions must be
  migrated into tracked `docs/`, tests, or `CHANGELOG.md`.
- If the buffer grows large, organize it by date/topic without breaking the
  producer/consumer lifecycle.

Live protocol: `_origo_local/README.md`. These tracked rules are authoritative
when the buffer is present.

## Manual Version

Documentation is maintained with the source in the repository. The manual refers
to `<Version>` in `Directory.Build.props` instead of copying the number, so it
cannot drift from the build stamp. A release tag receives the exact version from
the Release workflow as described in
[release-process.en.md](release-process.en.md); `scripts/bash/verify-release.sh`
checks the stamped build properties, not a second documentation literal.

## Generation

Narrative documentation is hand-written after analyzing source code. Quality
depends on correct understanding of the source code and the maintainer's design
knowledge. If discrepancies are found, report to the manual maintainer.

Public shell signatures are generated locally from
`tools/ApiInventoryTool/shell-api-baseline.json`:

```bash
bash scripts/bash/docs.sh generate
bash scripts/bash/docs.sh check
```

The generated file is committed so documentation remains available without a
remote generation service. `docs.sh check` also validates local Markdown link targets and heading anchors
across the root Markdown files, the manual under `docs/`, `scripts/README.md`,
and `.github/` Markdown; missing directories are skipped so focused tests can
build a minimal documentation root.
`scripts/bash/test-docs.sh` runs the check in the normal local lint gate; do not
edit generated files by hand.

### Extending the generated and checked documentation

The generator is intentionally small but explicit. Adapt it in the same commit
when the documentation surface changes:

- **Public shell API changes** — the API baseline is the source of truth. Run
  `scripts/bash/docs.sh generate`, review the generated diff, and commit it.
  `docs.sh check` fails if the committed page is stale. Never hand-edit
  `docs/generated/contract-api.en.md`.
- **A new generated artifact** — add a renderer and output path in
  `scripts/python/docs_generate.py`, register it in `GENERATED_ARTIFACTS`
  (the wrappers dispatch over that registry), document it in
  `docs/generated/README.en.md` and the manual index, add the output to the
  script map, and add a focused test in `scripts/python/docs_generate_test.py`.
- **A new top-level summary document** — add its path to `SUMMARY_DOCS` in
  `scripts/python/docs_generate.py` so the brittle-count and stale quick-start
  checks cover it. Narrative module leaves are still covered by the all-doc
  link check.
- **A new exact count that cannot be replaced by names** — add a validator to
  `validate_counts()` with an explicit source of truth and enforcement point.
  Do not add a free-floating count to prose.
- **A new generated-data contract** — add a test to
  `docs_generate_test.py`; the generator's own formatting and validation
  behavior must stay covered.
- **Local workflow** — `.githooks/pre-commit` checks both the staged generated
  file and the working tree; `scripts/bash/test-docs.sh` runs the generator
  tests plus the working-tree check; `scripts/powershell/docs.ps1` runs the
  same check in the Windows lint gate.
  These are local because generated docs are committed and the repository does
  not depend on a remote documentation service.

The maintenance rule is: change the generator or validator and the source of
truth together; a generated page is never the source of truth.

---
[↑ Back to Origo Manual](README.en.md)
