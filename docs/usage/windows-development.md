# Windows Development

> [↑ Back to Usage Documentation](README.md)

Origo uses one unified cross-platform Bash (`scripts/bash/*.sh`) and Python
(`scripts/python/*.py`) script suite across Linux, macOS, and Windows. On
Windows, run all repository scripts from **Git Bash** (included with Git for
Windows).

## Prerequisites

- Windows 10/11 with [Git for Windows](https://git-scm.com/download/win) (provides Git Bash, `git`, `curl`, `unzip`, `tar`).
- Python 3.10+ (`py -3`, `python`, or `python3` — resolved automatically by `scripts/bash/python-env.sh`; override with `ORIGO_PYTHON` if needed). Install `PyYAML` (`py -3 -m pip install pyyaml`) if running `lint-scripts.sh` locally.
- Network access on first use for the .NET SDK, Godot mono archive, and NuGet packages.

## First Run

Install the exact .NET SDK pinned by `global.json` into `%USERPROFILE%\.dotnet`
(or `.dotnet/` if already present or `%USERPROFILE%` is unwritable):

```bash
bash scripts/bash/install-dotnet.sh
```

On Windows/Git Bash, `install-dotnet.sh` automatically downloads Microsoft's
official `dotnet-install.ps1` and invokes `powershell.exe` with native Windows
paths converted via `cygpath -w`.

Then run the full local gate:

```bash
bash scripts/bash/ci.sh
```

## Command Reference

| Gate | Command (from Git Bash at repository root) |
|---|---|
| Install SDK | `bash scripts/bash/install-dotnet.sh` |
| Format | `bash scripts/bash/format.sh` |
| Shell API baseline | `bash scripts/bash/api-inventory.sh` |
| Build + tests + coverage | `bash scripts/bash/test.sh` |
| Benchmarks | `bash scripts/bash/benchmark.sh` |
| Godot integration + demo smokes | `bash scripts/bash/godot-test.sh` |
| Package consumer smoke | `bash scripts/bash/package-consumer-smoke.sh` |
| Script lint | `bash scripts/bash/lint-scripts.sh` |
| Documentation check | `bash scripts/bash/docs.sh check` |
| Layered checks | `bash scripts/bash/check.sh <plan\|quick\|affected\|full>` |
| Commit lint | `bash scripts/bash/lint-commits.sh` |
| Full local pipeline | `bash scripts/bash/ci.sh` |
| Godot download | `bash scripts/bash/download-godot.sh` |

## Windows-Specific Handling in the Bash Suite

- **SDK selection (`dotnet-env.sh`)**: Checks `DOTNET_INSTALL_DIR`, repository-local `.dotnet/`, `$HOME/.dotnet/`, then `PATH`, validating against `global.json`.
- **Python selection (`python-env.sh`)**: On `MINGW*`/`MSYS*`/`CYGWIN*`, prefers `py -3`, then `python`, then `python3` and verifies Python ≥ 3.10 (skipping broken Microsoft Store aliases).
- **Godot (`download-godot.sh`)**: Downloads the `win64` mono zip matching `Origo.GodotAdapter.csproj`, caches it under `.godot_binary/<version>/`, and prefers `Godot*console*.exe` so headless stdout/stderr attach cleanly to Git Bash.
- **Package smoke (`package-consumer-smoke.sh`)**: Converts local feed and isolated `NUGET_PACKAGES` paths via `cygpath -w` before writing `nuget.config` and verifies `project.assets.json` `packageFolders` through Python path normalization.

## CI Coverage

`.github/workflows/ci.yml` runs `bash-build-and-test` on both `ubuntu-latest`
and `windows-latest`, exercising `format.sh`, `api-inventory.sh`, `test.sh`,
and `benchmark.sh` directly in Git Bash on Windows.
