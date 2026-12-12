# Save (Display-Metadata Contracts)

> [↑ Back to Origo.Core.Contracts](../README.md) · [↔ Implementation: Origo.Core.Kernel/Save/Meta](../../Origo.Core.Kernel/Save/Meta/README.md)

## Overview

Save consumer-contract layer defining display-metadata contracts for `meta.map` — the lightweight save-selection metadata separated from gameplay payloads: the contributor interface, the read-only build context handed to contributors, the read-only blackboard wrapper, and the save-slot listing entry model. Merge orchestration and delegate adaptation live in [Origo.Core.Kernel/Save/Meta](../../Origo.Core.Kernel/Save/Meta/README.md).

## Included Files (`Save/Meta/`)

| File | Responsibility |
|------|----------------|
| `ISaveMetaContributor.cs` | Contributor contract: `Contribute(in SaveMetaBuildContext)` returns a key-value dictionary of display metadata |
| `SaveMetaBuildContext.cs` | `readonly struct` context for one save operation: `SaveId`, `CurrentLevelId`, read-only `Progress` and `Session` blackboards, and read-only `ISndSceneReadAccess` |
| `ReadOnlyBlackboard.cs` | `internal` read-only `IBlackboard` wrapper: reads pass through; `SetValue`, `Clear`, and `DeserializeAll` throw `InvalidOperationException` |
| `SaveMetaDataEntry.cs` | Save-slot listing record carrying `SaveId` plus display metadata read from `meta.map` via `ISndSaveOperations.ListSavesWithMetaData()` |

## Metadata Contribution Contract

1. Register contributors via `ISndSaveOperations.RegisterSaveMetaContributor()`.
2. At save time the framework builds `SaveMetaBuildContext` (`in` parameter to avoid copying) with `Progress` and `Session` blackboards wrapped in `ReadOnlyBlackboard`.
3. Contributors return independent `IReadOnlyDictionary<string, string>` instances and must not mutate save state. Returning a null dictionary, blank key, or null value throws `InvalidOperationException` naming the contributor before any save file is written.
4. Keys and values must round-trip through line-based `meta.map`: keys must be non-empty, must not start with `#`, must not contain `:` or line breaks, must have no leading/trailing whitespace, and must be well-formed UTF-16; values must contain no line breaks, no leading/trailing whitespace, and must be well-formed UTF-16.
5. `SaveMetaMerger` merges contributor dictionaries in registration order (later keys override earlier ones) and writes `meta.map`.

## Design Decisions

### Why display metadata is separated from business data

Gameplay state (`progress.json` and per-level triples) can be large; KB-scale `meta.map` files let save-selection menus list slots without parsing full gameplay payloads.

### Why contributors return independent dictionaries and receive read-only blackboards

Returning `IReadOnlyDictionary<string, string>` prevents a contributor from calling `Clear()` or `Remove()` on another contributor's keys, while `ReadOnlyBlackboard` guarantees metadata collection cannot mutate persisted game state during a save.

### Why invalid contributor output must fail the save

`ISaveMetaContributor` promises mergeable key-value pairs that `meta.map` can round-trip. Silently skipping null dictionaries, blank keys, null values, or unencodable characters (`:` in keys, padded values, line breaks) would either disguise a bug as missing metadata or fail later inside the codec after `current/` was partially written and without naming the offending contributor. Validating up front preserves fail-fast integrity with zero disk side effects.

### Why `SaveMetaBuildContext` is a `readonly struct` passed by `in`

Avoids heap allocation on the save path while preventing field mutation across contributor calls.

---
[↑ Back to Origo.Core.Contracts](../README.md)
