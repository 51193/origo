# Strategy (Kernel)

> [↑ Back to Snd Kernel](../README.md)

Kernel strategy pool, managers, ordering, and observer topology implementation.

## Execution Ordering (`Phase`, `Before`, `After`)

- Lifecycle strategies declare an optional integer `Phase` on `[StrategyIndex("...", Phase = N)]` (default `0`).
- During `ProcessAll`, scene hosts iterate distinct registered phases in ascending numeric order across **all** entities in the scene (all entities run phase `p1` before any entity runs phase `p2`), giving deterministic cross-entity ordering (e.g. simulation phase before visual-sync phase).
- Within a single entity and phase, relative `Before` / `After` constraints project a topological order broken by ordinal strategy index.
- Registration sealing rejects non-lifecycle strategies declaring a non-zero `Phase`, cross-phase `Before`/`After` constraints, unknown/non-lifecycle targets, self-references, and cycles.

## Statelessness Enforcement

- `SndStrategyPool.ValidateStrategyType` validates both instance and `static` members at registration time via reflection.
- `const` fields and deeply immutable `readonly`/`static readonly` fields (primitives, enums, `string`, `DataKey<T>`, `System.Collections.Immutable.*` of immutable arguments, deeply immutable sealed types) are allowed.
- Mutable instance or `static` fields, non-deeply-immutable `readonly`/`static readonly` fields (such as mutable lists/dictionaries or caches), and writable instance or `static` properties are rejected. Ephemeral per-session buffers and caches belong in `ISessionRun.SetRuntimeService` or `ISndEntity.SetTransient`.

---
[↑ Back to Snd Kernel](../README.md)
