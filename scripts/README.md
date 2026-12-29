# Repository Scripts

> [↑ Back to AGENTS.md](../AGENTS.md)
> [Manual](../docs/README.md) · [Environment Bootstrap](../docs/META.md#environment-bootstrap)

Origo maintains a single unified Bash (`scripts/bash/`) and Python (`scripts/python/`)
script suite that runs across Linux, macOS, and Windows (via Git Bash).

## Start Here

| Host | Full gate | Prerequisites |
|---|---|---|
| Linux / macOS | `bash scripts/bash/ci.sh` | Bash 3.2+, Python 3.10+ |
| Windows | `bash scripts/bash/ci.sh` | Git Bash (Git for Windows), Python 3.10+ |

## Layout

```text
scripts/
  README.md        this file
  bash/            cross-platform Bash entry points, sourced helpers, and self-tests
  python/          cross-platform Python validators, planners, and unit tests
dotnet             repository-root SDK launcher (Bash; delegates via scripts/bash/dotnet-env.sh)
```

Rules:

- `.sh` files belong in `bash/`, `.py` in `python/`.
- `scripts/` root contains only this README. Add new scripts under the language directory.
- Entry points are `ci` and the gate named after the command (`format`, `test`,
  `benchmark`, ...). Files prefixed `test-` are self-tests; files ending `-lib`
  or `-env` are sourced helpers, not entry points.
- When a script path changes, update this file and every reference in
  `AGENTS.md`, `docs/`, `.github/`, and `.githooks/` in the same change.

## Bash (`scripts/bash`)

| Script | Purpose |
|---|---|
| `ci.sh` | Full local gate: lint, format, API baseline, test, benchmark, Godot, package smoke |
| `docs.sh` | Generate or validate committed documentation artifacts |
| `check.sh` | Layered `plan` / `quick` / `affected` / `full` verification |
| `test.sh` | Restore, build, `dotnet test`, Coverlet ≥ 90% minimum line coverage per assembly |
| `format.sh` | `dotnet format --verify-no-changes --severity info` |
| `api-inventory.sh` | Shell API baseline verification and generation |
| `benchmark.sh` | Benchmark tests and baseline comparison |
| `godot-test.sh` | Godot headless integration tests plus Evolution Demo and Match-3 Demo headless smokes |
| `package-consumer-smoke.sh` | Packed-package consumer adoption smoke (Core-only, Godot, ConsoleBridge, Testing) |
| `lint-scripts.sh` | ShellCheck, Python syntax, workflow YAML, workflow guards, and script self-tests |
| `lint-commits.sh` | Conventional Commit message lint |
| `lint-pr-body.sh` | Local PR title/body lint for squash commit messages |
| `install-dotnet.sh` | Install the `global.json` SDK (uses `dotnet-install.ps1` on Windows/Git Bash) |
| `dotnet-env.sh` | Source-only SDK selection and `global.json` validation |
| `python-env.sh` | Source-only Python 3.10+ resolver (`ORIGO_PYTHON`, `py -3`, `python`, `python3`) |
| `download-godot.sh` | Resolve/cache the Godot mono binary matching `Origo.GodotAdapter.csproj` (verified against pinned `godot-binaries.sha512`) |
| `check-weekly-base.sh` | Validate weekly snapshot base/version against latest formal release |
| `release-check.sh` | Local release preflight in a temporary detached worktree |
| `verify-release.sh` | Release metadata verification (version stamps, Changelog, analyzer releases) |
| `verify-release-provenance.sh` | Tag ancestry and release-commit provenance |
| `validate-release-packages.sh` | Validate the five-package release set, exact ranges, analyzer, and kernel isolation |
| `package-framework-artifacts.sh` | Bundle the five framework `.nupkg` files, `nuget.config`, and `SHA256SUMS` into `.zip` and `.tar.gz` |
| `package-demo-web.sh` | Build an itch.io-ready WebAssembly `.zip` archive for `evolution` or `match3` demo |
| `validate-release-artifacts.sh` | Validate the exact 14 release archive asset names before publishing |
| `validate-release-source.sh` | Validate the release source archive |
| `work-identity.sh` | Branch/worktree identity validation and creation |
| `package-consumer-smoke-lib.sh` | Source-only helpers for the package smoke |
| `demo-acceptance-gate-lib.sh` | Source-only Evolution Demo acceptance-marker gate |
| `test-*.sh` | Regression self-tests for the Bash scripts above (run by `lint-scripts.sh`) |

**Script-lint environment**: CI hard-fails when `shellcheck` or `PyYAML` is
missing, while a local run without `shellcheck` prints a warning and still runs
`bash -n`.

## Python (`scripts/python`)

| Script | Purpose |
|---|---|
| `check.py` | Planner/executor used by `check.sh` |
| `check_test.py` | Regression tests for the layered-check planner |
| `docs_generate.py` | Generate committed contract API and validate local documentation links and anchors |
| `docs_generate_test.py` | Focused tests for the documentation generator and checks |
| `lint-pr-body.py` | PR title/body lint for squash commit messages |
| `verify-ci-workflow.py` | Pin CI workflow triggers, permissions, SHA actions, gates, and safe `env:` passing |
| `test-verify-ci-workflow.py` | Tests for the CI workflow guard |
| `validate-release-workflow.py` | Release/weekly workflow, job dependency chain, and trusted validator guard |
| `test-validate-release-workflow.py` | Tests for the release workflow guard |
| `test-validate-release-packages.py` | Exercises the release package validator |
| `work_identity.py` | Branch/worktree identity implementation |
| `work_identity_test.py` | Tests for branch/worktree identity |
| `write-version-stamp.py` | Stamp version properties for release/snapshot commits |
| `normalize_package_dependencies.py` | Wrap packed `Origo.*` dependencies in exact NuGet version ranges |
| `normalize_package_dependencies_test.py` | Tests for the exact-range package normalizer |

These helpers are invoked through the Bash gates; they are not standalone
platform entry points.

## Adding or Moving Scripts

1. Place the file under `bash/` or `python/` by suffix.
2. Update this README, `AGENTS.md`, and any affected `docs/` entry.
3. Update every reference in `.github/`, `.githooks/`, and caller scripts.
4. Add or update a `test-*` self-test when the script has behavior that can regress.
5. Run `bash scripts/bash/ci.sh` and `bash scripts/bash/lint-commits.sh`.
