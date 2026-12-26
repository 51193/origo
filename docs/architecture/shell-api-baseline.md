# Shell API Baseline and Gate

> [↑ Back to architecture](README.md) · [↔ shell/kernel boundary](shell-kernel-boundary.md)

This document defines Origo's shell API baseline gate: a tracked Roslyn metadata
inventory (`tools/ApiInventoryTool/shell-api-baseline.json`) is generated from a
real Release build, and every shell API addition, removal, or signature change
must update the baseline in the same reviewed change. Signature changes include
generic variance, `scoped` modifiers, enum underlying types, `allows ref struct`
constraints, and whitelisted nullable-flow / control-flow attributes.

## Scope

- Covers the exported surface of `Origo.Core.Contracts`, `Origo.Core`,
  `Origo.GodotAdapter`, `Origo.ConsoleBridge`, and `Origo.Testing`.
- Exported types (including nested `public` and `protected` types on non-sealed
  classes, C# modifiers, enum underlying types, generic variance, generic
  constraints, `init`/`set` accessors, extension-method `this`, explicit
  `scoped` parameters, Source Generator output, and Godot-generated nested
  signal types) enter the baseline.
- Whitelisted flow attributes (`NotNullWhen`, `MaybeNullWhen`, `NotNull`,
  `MaybeNull`, `AllowNull`, `DisallowNull`, `NotNullIfNotNull`, `MemberNotNull`,
  `MemberNotNullWhen`, `DoesNotReturn`, `DoesNotReturnIf`, `SetsRequiredMembers`)
  are rendered explicitly with fully-qualified names in deterministic ordinal
  order.
- `Origo.Core.Kernel` stays out of the baseline; the tool fails explicitly if
  any exported shell signature references a kernel type or an unresolved type.

## Gate Execution

`bash scripts/bash/api-inventory.sh [verify|generate]`:

1. Builds all five shell projects in `Release` (`TreatWarningsAsErrors=true`).
2. Runs `tools/ApiInventoryTool` over the five Release assemblies and their
   output reference directories.
3. In `verify` mode (default), compares every assembly and API line against
   `tools/ApiInventoryTool/shell-api-baseline.json` (verifying `schemaVersion`
   explicitly) and fails on any addition, removal, or signature change.
4. In `generate` mode, rewrites `tools/ApiInventoryTool/shell-api-baseline.json`
   deterministically (ordinal assembly & API sorting, LF endings). Follow up
   with `bash scripts/bash/docs.sh generate` to refresh
   `docs/generated/contract-api.md`.
5. When `ORIGO_PREVIOUS_API_BASELINE` is explicitly set, also runs
   `tools/ApiInventoryTool -- compare` against that baseline file (allowing
   backward-compatible additions and reporting removals/signature changes,
   requiring a matching `schemaVersion` and failing fast on older schemas).

The gate runs in CI (`ubuntu-latest` on pull requests; `ubuntu-latest` and
`windows-latest` on `main`), local `scripts/bash/ci.sh`, and
`.github/workflows/release.yml`.

## Failure Semantics

- Build failure or Source Generator error: exits before inventory generation.
- Missing assembly, missing reference directory, unresolved type reference,
  non-managed PE image issues (native DLLs in framework dirs are skipped cleanly),
  or exported signature leaking `Origo.Core.Kernel`: fails explicitly without
  writing output.
- Unsupported `schemaVersion` in an input baseline file: fails explicitly.
- C# source in `tools/ApiInventoryTool.Tests/` owns the per-method test
  inventory (baseline content, inventory determinism, kernel-reference
  rejection, modifiers/attributes/constraints, CLI exit codes).

## Design Decisions

### Why a JSON Baseline Before an Analyzer

While Origo is pre-1.0, a tracked JSON baseline gives a single reviewable diff
in CI and drives `docs/generated/contract-api.md` from one authoritative source
of truth.

### Why Additions Also Require a Baseline Update

An added public API expands the consumer contract just like a removal, so every
surface change must be reviewed and committed together with its generated API
reference.

### Why the Baseline Excludes Kernel Assemblies

`Origo.Core.Kernel` is an internal implementation assembly with no consumer
compatibility promise. Any shell signature referencing a kernel type is a
compile-surface leak and fails the gate immediately.

---
[↑ Back to Origo Manual](../README.md)
