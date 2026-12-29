# Samples

Playable consumer-facing examples built on the Origo shell packages.

## Origo 3D Match-3 Demo

A playable 3D Match-3 core game showcasing SND tile entities, templates and scene
aliases, special-tile multi-match combos, cross-entity observers, session state
machines, deferred spawning, and mid-cascade Save/Load. See the
[Match-3 demo README](Match3Demo/Origo.Match3Demo/README.md) and
[Match-3 design notes](Match3Demo/Origo.Match3Demo/Docs/README.md).

## Origo Evolution Demo

A playable artificial-life idle sandbox: watch creatures with small neural
genomes forage, reproduce, mutate, and split into lineages. See the
[demo README](EvolutionDemo/Origo.EvolutionDemo/README.md) for controls, the genome layout,
and the save/load behavior.

Demo design, playtest methods, and representative-player baselines live in
[demo Docs](EvolutionDemo/Origo.EvolutionDemo/Docs/README.md). They are written for game
design work (problem → thinking → decision → result), not as framework API
reference; the framework manual under `docs/` intentionally links to them
instead of duplicating them.

### Requirements

- .NET SDK pinned by [`global.json`](../global.json); run
  `bash scripts/bash/install-dotnet.sh` if it is not installed.
- Godot 4.8.0 (the same version pinned by `Origo.GodotAdapter.csproj`):
  `bash scripts/bash/download-godot.sh` downloads and caches the matching binary.

### Run

```bash
bash scripts/bash/download-godot.sh
./dotnet build samples/EvolutionDemo/Origo.EvolutionDemo/Origo.EvolutionDemo.csproj
GODOT="$(bash scripts/bash/download-godot.sh)"
"$GODOT" --path samples/EvolutionDemo/Origo.EvolutionDemo
```

The demo uses `ProjectReference` entries to the local framework projects, so it
runs directly from a development checkout. The NuGet package-adoption contract
is covered separately by `tools/ShellPackageConsumer` and
`scripts/bash/package-consumer-smoke.sh`.

Saves are written under `user://evolution_demo_saves` (on Linux typically
`~/.local/share/godot/app_userdata/Origo Evolution Demo/evolution_demo_saves`).
Delete that directory to reset all saves and the system blackboard.

### Headless smoke

The demo has a deterministic local acceptance mode for checking startup,
simulation, save, and load without opening a window:

```bash
GODOT="$(bash scripts/bash/download-godot.sh)"
ORIGO_DEMO_SMOKE=1 ORIGO_DEMO_SMOKE_SECONDS=30 \
  "$GODOT" --headless --path samples/EvolutionDemo/Origo.EvolutionDemo --quit-after 4000
```

It prints `DEMO_SMOKE_OK ...` on success and exits non-zero on a failed check.
The Godot CI gate also runs a short campaign-autoplay checkpoint smoke; the
command above remains useful for longer local runs. Setting
`ORIGO_DEMO_SCREENSHOT_DIR` additionally writes `menu.png`/`game.png` captures
for local UI review.

### Genome v4 and benchmark

The Genome v4 architecture, tests, and mock benchmark live in
[`Origo.EvolutionDemo.Logic/V4`](EvolutionDemo/Origo.EvolutionDemo.Logic/V4/README.md) and
[`Origo.EvolutionDemo.GenomeV4.Bench`](EvolutionDemo/Origo.EvolutionDemo.GenomeV4.Bench/).
V4 is the runtime genome used by the playable demo; the standalone benchmark
remains an isolated capacity/mutation measurement.

### Release packages

Each framework release publishes self-contained playable demo archives for
Linux x86_64, Windows x86_64, macOS universal, and WebAssembly (itch.io HTML5):

```text
origo-evolution-demo-<version>-linux-x86_64.tar.gz
origo-evolution-demo-<version>-windows-x86_64.zip
origo-evolution-demo-<version>-macos-universal.zip
origo-evolution-demo-<version>-web.zip
origo-match3-demo-<version>-linux-x86_64.tar.gz
origo-match3-demo-<version>-windows-x86_64.zip
origo-match3-demo-<version>-macos-universal.zip
origo-match3-demo-<version>-web.zip
```

Desktop archives are exported from the pinned Godot mono version; WebAssembly
archives are built via `scripts/bash/package-demo-web.sh <evolution|match3> <version> <artifacts-dir>`
using `2dog` and the `.NET` `wasm-tools` workload (`dotnet workload install wasm-tools`).

The release job exports them from the pinned Godot mono version; packages
include the Godot runtime and demo assemblies. Before unpacking the mono export
templates, the release job verifies the archive against the SHA-512 pinned in
`Origo.EvolutionDemo/export-templates.sha512`; update that entry with the
Godot.NET.Sdk pin. The demo project carries the solution file and the ETC2/ASTC
import flag that the macOS universal export requires, and packaging fails if a
platform export omits the published demo assemblies.

### Analysis tools

The game includes local, Godot-free analysis tools for current v7 saves and
pipeline profiles: see the
[analysis README](EvolutionDemo/Origo.EvolutionDemo.Analysis/README.md). The tool and its
regression suite are part of the root solution and the normal format/test
gates; run them directly with:

```bash
./dotnet test samples/EvolutionDemo/Origo.EvolutionDemo.Analysis.Tests/Origo.EvolutionDemo.Analysis.Tests.csproj
```

### Logic tests

```bash
./dotnet test samples/EvolutionDemo/Origo.EvolutionDemo.Logic.Tests/Origo.EvolutionDemo.Logic.Tests.csproj
```

The pure genome/neural-network/sensor layer has no Godot dependency. The logic
regression suite is part of the root solution and the normal format/test gates,
alongside the analysis tool suite.
