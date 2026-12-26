# Origo Test Authoring & Maintenance Rules

> [↑ Back to Origo Manual](../README.md) · [↔ Core Tests](README.md)

> Authoritative rules for test structure, `InternalsVisibleTo`, dead-code
> enforcement, static-state isolation, and red-first regression tests.
> C# source owns `[Fact]`/`[Theory]` inventories — do **not** mirror test
> method lists in Markdown tables.

## 1. Dead-Code Gate

All C# projects compile with `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`
and dead-code analyzers (`IDE0051`, `IDE0052`, `CS0168`, `CS0219`, `CS0414`,
`CA1812` where enabled). Never suppress analyzer rules to bypass `format.sh`.

## 2. `InternalsVisibleTo` Whitelist

Production code must never add `public` or `internal` members solely for test
convenience. Test assemblies access internal types only through the explicit
`InternalsVisibleTo` grants declared in each `.csproj`:

- `Origo.Core.Kernel` → `Origo.Core`, `Origo.GodotAdapter`, `Origo.Core.Tests`,
  `Origo.GodotAdapter.Tests`, `Origo.GodotAdapter.Integration.Tests`,
  `Origo.TestSupport`, `Origo.ConsoleBridge.Tests`
- `Origo.Core.Contracts` → `Origo.Core.Kernel`, `Origo.GodotAdapter`,
  `Origo.Core.Tests`, `Origo.GodotAdapter.Tests`,
  `Origo.GodotAdapter.Integration.Tests`, `Origo.SourceGeneration.Tests`,
  `Origo.TestSupport`
- `Origo.Core` → *(none)*
- `Origo.GodotAdapter` → `Origo.GodotAdapter.Tests`, `Origo.GodotAdapter.Integration.Tests`
- `Origo.ConsoleBridge` → *(none)*
- `Origo.Testing` → *(none)*
- `Origo.SourceGeneration` → *(none)*
- `Origo.TestSupport` → `Origo.Core.Tests`, `Origo.GodotAdapter.Tests`
- `ApiInventoryTool` → `ApiInventoryTool.Tests`
- `Origo.EvolutionDemo.Analysis` → `Origo.EvolutionDemo.Analysis.Tests`

Production allowlists are enforced mechanically by
`ApiDocumentationGuardrailTests.ProductionProjects_InternalsVisibleTo_MatchDocumentedAllowlist`.
Any new `InternalsVisibleTo` grant requires an explicit justification in the
owning `.csproj`, an update to both this list and the guardrail test, and a
review check confirming it does not leak kernel types into consumer-facing
assemblies.

## 3. Namespace Convention

Test projects use flat root namespaces (`Origo.Core.Tests`,
`Origo.GodotAdapter.Tests`, `Origo.ConsoleBridge.Tests`,
`Origo.Testing.Tests`, `Origo.SourceGeneration.Tests`,
`ApiInventoryTool.Tests`) regardless of
subfolder nesting; `IDE0130` is suppressed for test paths in `.editorconfig`.

## 4. Static Mutable State Isolation

xUnit v3 executes test classes in parallel by default. Any test touching
process-wide static state (e.g., `DataSourceFactory`, `TypedDataFactory`
registrations, environment variables, or global hooks) must either:

- Use isolated instances (preferred — e.g., fresh `DataSourceConverterRegistry`
  and `TypeStringMapping`), or
- Place the tests in a dedicated `[Collection("...")]` with
  `DisableParallelization = true` and restore state in `finally`/`Dispose`.

## 5. Red-First Real-Path Regression Tests

Every bug fix must follow the red-first regression protocol:

1. Write a test exercising the **real production path** (no mocking away the
   broken collaborator) that reproduces the exact user-observable symptom.
2. Run the test against the unmodified production code and confirm it **fails
   for the bug's own symptom** (not a setup/compilation error).
3. Implement the minimal fix in production code.
4. Re-run the exact same test unchanged and confirm it passes.
5. Check sibling paths (e.g., foreground vs background, memory vs Godot,
   sync vs deferred) for the same defect class.

## 6. Shared Test Infrastructure

- Put reusable fakes (`MemoryFileSystem`, `TestSndSceneHost`, `StubSndSceneHost`,
  `TestLogger`, `LevelBuilder`) in `Origo.TestSupport` rather than copying them
  across test projects.
- All measured test projects pinned in `scripts/bash/test.sh` import
  `Directory.Test.props`, which pins Coverlet `<Threshold>90</Threshold>`,
  `<ThresholdType>line</ThresholdType>`, and `<ThresholdStat>minimum</ThresholdStat>`.

## 7. Layered Test Checks (`check.sh`)

Use `bash scripts/bash/check.sh` in `plan`, `quick`, `affected`, or `full` mode:

- **`quick`**: requires explicit `--project` and `--filter` (excluding
  `Benchmark`), disables Coverlet (`-p:CollectCoverage=false`), reports
  `coverage: not-measured`, and fails explicitly if `0` tests execute.
- **`affected`**: computes reverse dependency closure over the MSBuild-evaluated
  project graph (including analyzer/source-generator edges) plus Godot assets,
  running full non-Benchmark suites with their ≥ 90% minimum Coverlet gates.
- **`full`**: runs `ci.sh` followed by commit lint. Repository-wide contract
  files (`Directory.Build.props`, `Directory.Packages.props`,
  `Directory.Test.props`, `global.json`, `Origo.sln`, `.editorconfig`,
  `AGENTS.md`, `scripts/`, `.github/`), `docs/` changes, unknown paths, empty
  selections, and stale plan fingerprints stop `affected` and require `full`.
