# Origo Manual

This is the entry point to the Origo documentation. Origo is a deterministic,
persistence-first, engine-agnostic C# game runtime kernel: define game state,
scenes, and stateless strategies, and let the kernel own orchestration,
sessions, persistence, and runtime observability.

## Choose a path

| You are... | Start with |
|---|---|
| Evaluating Origo | [Capabilities](usage/capabilities.md) and [Architecture Overview](architecture/overview.md) |
| Building a game | [Usage Documentation](usage/README.md), then the [SND Entity Model](usage/snd-entity-model.md) |
| Using an AI agent | [Agent Workflow](../AGENTS.md), [Agent Reference](usage/agent-reference.md), and the [generated contract API](generated/contract-api.md) |
| Maintaining the framework | [Contributing](../CONTRIBUTING.md), [META](META.md), [Release Process](release-process.md), and [Review Process](review-process.md) |
| Running playable sample demos | [Samples](../samples/README.md) (Evolution Demo & Match-3 Demo) |
| Reading sample design/playtest docs | [Evolution Demo docs](../samples/EvolutionDemo/Origo.EvolutionDemo/Docs/README.md) · [Crimson Reliquary (external showcase)](https://github.com/51193/crimson-reliquary) |
| Looking for a specific module | [Project Module Index](#project-module-index) |

Runnable sample demos (Evolution Demo with local analysis tools, and Match-3
Demo) live in [`samples/`](../samples/README.md). The demos are consumer-facing
examples built on the local framework projects; the capability map, architecture
documents, and the tested [package-consumer fixture](usage/shell-package-consumer.md)
remain the API references. Sample design, playtest, and balance-baseline
documents live under `samples/<Demo>/Origo.<Demo>/Docs/`; they are intentionally
separate from this framework manual.

## What Origo owns

- **Runtime orchestration**: frame driving, deferred queues, startup, and
  shutdown.
- **Entity lifecycle**: spawn, load, add/remove, kill, save, quit, and dead
  transitions, with strategy hooks in one orchestrated path.
- **Sessions**: foreground and background sessions with one lifecycle model.
- **Persistence**: the `current/` workspace, snapshot slots, strict reads, and
  interruption recovery.
- **Engine boundary**: a contract layer plus the official Godot adapter; the
  Core layer does not depend on an engine.

Game code supplies strategies, scene/data content, and entry configuration.
The framework does not require game code to duplicate its runtime wiring.

## Documentation map

| Area | Entry |
|---|---|
| Usage and task guides | [usage/README](usage/README.md) |
| Complete capability map | [usage/capabilities](usage/capabilities.md) |
| Architecture and decisions | [architecture/README](architecture/README.md) |
| Runtime, SND, save, and console internals | [Project Module Index](#project-module-index) |
| Tests and their capabilities | [Test documentation](#test-documentation) |
| Repository rules | [AGENTS.md](../AGENTS.md) |
| Review and pull-request process | [review-process](review-process.md) |
| Repository agent configuration | [agents/README](agents/README.md) |
| Documentation maintenance | [META](META.md) |
| Release and Changelog | [release-process](release-process.md) |
| Performance baselines | [benchmarks/README](benchmarks/README.md) |
| Generated shell contract API | [generated/contract-api](generated/contract-api.md) |
| Generated documentation conventions | [generated/README](generated/README.md) |
| Configuration JSON schemas | [schemas/README](schemas/README.md) |

## Project Module Index

| Module | Documentation |
|---|---|
| `Origo.Core.Contracts` | [Contracts](Origo.Core.Contracts/README.md) |
| `Origo.Core.Kernel` | [Kernel](Origo.Core.Kernel/README.md) |
| `Origo.Core` | [Consumer shell](Origo.Core/README.md) |
| `Origo.SourceGeneration` | [Source generator](Origo.SourceGeneration/README.md) |
| `Origo.GodotAdapter` | [Godot adapter](Origo.GodotAdapter/README.md) |
| `Origo.ConsoleBridge` | [Console bridge](Origo.ConsoleBridge/README.md) |
| `Origo.Testing` | [Testing infrastructure](Origo.Testing/README.md) |
| `Origo.TestSupport` | [Test support](Origo.TestSupport/README.md) |

SND is split across layers rather than owned by one directory:

- [Contracts/Snd](Origo.Core.Contracts/Snd/README.md) — data, metadata,
  strategy bases, and role interfaces.
- [Kernel/Snd](Origo.Core.Kernel/Snd/README.md) — context, world, entity,
  scene host, strategy pool, and observer topology.

## Test documentation

- [Core tests](Origo.Core.Tests/README.md)
- [Godot adapter tests](Origo.GodotAdapter.Tests/README.md)
- [Godot integration tests](Origo.GodotAdapter.Integration.Tests/README.md)
- [Console bridge tests](Origo.ConsoleBridge.Tests/README.md)
- [Source generator tests](Origo.SourceGeneration.Tests/README.md)

## Version and compatibility

The source version is defined by `<Version>` in
[Directory.Build.props](../Directory.Build.props). The release workflow stamps
the exact release version on the tag-only release commit. The pre-1.0
shell/kernel boundary and breaking-change policy are documented in
[shell-kernel-boundary](architecture/shell-kernel-boundary.md); the kernel
implementation assembly inside `Origo.Core` exports no public types.

## Documentation tooling

Generated references are produced locally and committed, because the repository
does not rely on a remote documentation service:

```bash
bash scripts/bash/docs.sh generate
bash scripts/bash/docs.sh check
```

`scripts/bash/lint-scripts.sh` runs the documentation check automatically.
- [Pre-0.1.0 Changelog Archive](archive/CHANGELOG-0.0.x.md)
