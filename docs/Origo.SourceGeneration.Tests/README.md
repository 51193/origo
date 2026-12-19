# Origo.SourceGeneration.Tests

> [↑ Back to Origo Manual](../README.md) · [↔ Module Under Test: Origo.SourceGeneration](../Origo.SourceGeneration/README.md) · [↔ Performance Baselines](../benchmarks/README.md)

## Overview

`Origo.SourceGeneration.Tests` contains three categories of verification:

- **Generator behavior and incremental-caching tests** (`TypedDataGeneratorTests.cs`): Drive `TypedDataGenerator` directly over in-memory Roslyn compilations (referencing the generator as a regular library rather than an analyzer attachment) to verify Home/Adapter mode output, inline vs `_ref` storage models, XML `<summary>` emission on generated public members, `ORIGOSG001`–`ORIGOSG009` error diagnostics and locations, output determinism (LF normalization), and incremental pipeline step caching (`TrackedSteps`).
- **Repository-wide source & naming guardrails** (`PrivateFieldNamingTests.cs`, `ApiDocumentationGuardrailTests.cs`): Enforce `_camelCase` private field naming on the generator assembly, scan all production C# roots (`Origo.Core.Contracts`, `Origo.Core.Kernel`, `Origo.Core`, `Origo.GodotAdapter`, `Origo.ConsoleBridge`, `Origo.SourceGeneration`, `Origo.TestSupport`) to require non-empty `<summary>` or `<inheritdoc />` on every public/protected API declaration, and mechanically pin the production `InternalsVisibleTo` allowlist documented in `META-TEST.md`.
- **Generated artifact micro-benchmarks** (`Benchmarks/TypedDataGeneratedBenchmarkTests.cs`): Tagged `[Trait("Category", "Benchmark")]` and executed exclusively by `scripts/bash/benchmark.sh` (see [Performance Baselines](../benchmarks/README.md)).

## Test Support Infrastructure

| Facility | Type | Purpose |
|----------|------|---------|
| `GeneratorTestHarness` | Internal static class | Constructs in-memory `CSharpCompilation` (with `TRUSTED_PLATFORM_ASSEMBLIES` excluding `Origo.*`), runs `TypedDataGenerator`, exposes generated sources, generator diagnostics, and merged compilation errors; provides `CreateTrackedDriver` / `RunIncremental` for incremental pipeline assertions |
| `GeneratorOutput` | Internal record | Wraps generated sources, generator diagnostics, and merged compilation errors with `AllGeneratedText` and `HasGeneratorDiagnostic(id)` helpers |

## Line Coverage Gate

Coverlet enforces `Origo.SourceGeneration` line coverage ≥ 90% in CI and local `scripts/bash/test.sh` runs.

## Design Decisions

### Why use a generator driver instead of snapshot/Verifier frameworks

Directly using `CSharpGeneratorDriver` to drive the generator minimizes dependencies and allows asserting generated source text, generator diagnostics, and merged compilation results all within the same test. This seamlessly integrates with the repository's unified xUnit v3 usage without introducing additional verification framework dependencies.

### Why use runtime trusted platform assemblies as references while excluding `Origo.*` assemblies

The test compilation uses the current runtime's `TRUSTED_PLATFORM_ASSEMBLIES` as metadata references, enabling the in-memory compilation to resolve arbitrary BCL usages (`BitConverter`, `Unsafe`, `ModuleInitializer`, etc.) without fixed reference assembly packages. `Origo.*` assemblies are explicitly excluded: the performance benchmarks reference the real `Origo.Core`, which brings it into the test process's trusted platform assembly list, while the generator driver tests simulate `Origo.Core.Snd.Metadata` types with embedded source scaffolds — if the in-memory compilation also referenced the real `Origo.Core`, same-named types would conflict (CS0433).

### Why Adapter cases reference a separate host assembly and declare `InternalsVisibleTo`

The generator determines Home/Adapter mode by the assembly that defines `TypedData`. Adapter cases place the `TypedData` definition in a referenced host assembly, making the current compilation recognized as an adapter layer; the host assembly declares `InternalsVisibleTo` so that generated adapter layer code can access `TypedData`'s internal fields, matching the real relationship between `Origo.Core.Contracts` and `Origo.GodotAdapter`.

---

[↑ Back to Origo Manual](../README.md)
