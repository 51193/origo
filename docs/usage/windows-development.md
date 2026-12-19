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

All gate, test, benchmark, documentation, and release commands are identical on
Linux, macOS, and Windows (run from Git Bash at the repository root via
`bash scripts/bash/<script>.sh`). See [scripts/README.md](../../scripts/README.md)
for the authoritative command inventory.

## Windows-Specific Handling in the Bash Suite

- **SDK selection (`dotnet-env.sh`)**: Checks `DOTNET_INSTALL_DIR`, repository-local `.dotnet/`, `$HOME/.dotnet/`, then `PATH`, validating against `global.json`.
- **Python selection (`python-env.sh`)**: On `MINGW*`/`MSYS*`/`CYGWIN*`, prefers `py -3`, then `python`, then `python3` and verifies Python ≥ 3.10 (skipping broken Microsoft Store aliases).
- **Godot (`download-godot.sh`)**: Downloads the `win64` mono zip matching `Origo.GodotAdapter.csproj`, caches it under `.godot_binary/<version>/`, and prefers `Godot*console*.exe` so headless stdout/stderr attach cleanly to Git Bash.
- **Package smoke (`package-consumer-smoke.sh`)**: Converts local feed and isolated `NUGET_PACKAGES` paths via `cygpath -w` before writing `nuget.config` and verifies `project.assets.json` `packageFolders` through Python path normalization.

## CI Coverage

`.github/workflows/ci.yml` runs `bash-build-and-test` on both `ubuntu-latest`
and `windows-latest`, exercising `format.sh`, `api-inventory.sh`, `test.sh`,
and `benchmark.sh` directly in Git Bash on Windows.
