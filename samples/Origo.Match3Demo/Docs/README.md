# Origo 3D Match-3 Demo — Design Notes

## Problem

Validate Origo's core framework ergonomics on a fast, tactile, animation-driven 3D game
with frequent entity creation/destruction, dynamic strategy transitions, cross-entity
observation, stack state machines, and arbitrary mid-action Save/Load.

## Architecture Decisions

1. **Every tile is a first-class SND entity**: Each of the 64 board tiles is cloned from
   `snd_templates.map` (`tile_base`) with a 3D `PackedScene` resolved via
   `scene_aliases.map` (`tile_3d`).
2. **Mid-cascade Save/Load by construction**: Every turn phase (`ready`, `swapping`,
   `reverting`, `clearing`, `falling`, `shuffling`), timer, pending clear set, and
   special spawn list lives in entity `TypedData` + session `IStateMachine` (`match3.flow`)
   + `SessionBlackboard` (deterministic XorShift128+ PRNG state). Saving mid-animation
   and reloading resumes the exact cascade deterministically.
3. **Framework capabilities exercised**:
   - `ISndDataAccess.RemoveData` / `ContainsData` for cleaning up transient per-turn keys.
   - `ISndStrategyAccess.HasStrategy` / `ISndActiveStrategyAccess.HasActiveStrategy` for
     idempotent special-tile marker strategy sync.
   - `IStrategyContext.Logger` / `IStateMachineContext.Logger` for engine-agnostic logging.
   - `ISessionRun.RequestSpawnMany` + `RequestKillEntity` for safe in-`Process` tile
     replacement.
   - `ObserverStrategyBase` (`score_hud` observing `board`) with automatic save/load
     topology restoration.
   - GodotAdapter inline `TypedData` (`Vector3` `tile.visual_pos`) and strategy partial
     ordering (`match3.tile.visual_sync` after `match3.board.controller`).
