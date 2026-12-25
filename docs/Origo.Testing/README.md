# Origo.Testing

> [↑ Back to Origo Manual](../README.md) · [↔ Usage: Strategy Testing](../usage/strategy-testing.md)

## Overview

`Origo.Testing` is a standalone, shell-only NuGet package providing deterministic,
disk-free test infrastructure for external Origo consumers. It compiles strictly
against `Origo.Core` (and transitively `Origo.Core.Contracts`) with no reference
to `Origo.Core.Kernel`, Godot, or any specific test framework (xUnit, NUnit, or
MSTest).

## Package Contents

- `OrigoTestHost` and `OrigoTestHostBuilder` — fluent builder and disposable
  host wrapper around `OrigoHost` backed by an `InMemoryFileSystem`,
  `TestLogger`, and optional console channels.
- `InMemoryFileSystem` — pure in-memory `IFileSystem` implementation with
  `SeedFile` and `SnapshotFilePaths` for deterministic tests without disk I/O.
- `TestLogger` — thread-safe `ILogger` capturing messages by `LogLevel` with
  snapshot helpers (`SnapshotDebugs`, `SnapshotInfos`, `SnapshotWarnings`,
  `SnapshotErrors`) and `Clear`.
- `TestConsoleInput` and `TestConsoleOutput` — thread-safe in-memory
  `IConsoleInputSource` and `IConsoleOutputChannel` doubles for testing custom
  `IConsoleCommandHandler` implementations and built-in runtime commands.

## Usage

```csharp
var entity = new SndMetaFluentBuilder("player")
    .AddLifecycleStrategy("game.health_regen")
    .SetData("hp", 50)
    .Build();

using var host = OrigoTestHost.CreateBuilder()
    .WithStrategy<HealthRegenStrategy>()
    .WithLevel("arena", [entity])
    .BuildAndBootstrap();

host.DriveFrames(10);

var player = host.ForegroundSession!.FindByName("player")!;
Assert.True(player.TryGetData<int>("hp", out var hp));
Assert.True(hp > 50);
```

## Design Decisions

### Why `Origo.Testing` is separate from `Origo.TestSupport`

`Origo.TestSupport` is an internal repository project with `InternalsVisibleTo`
access to `Origo.Core.Kernel` and white-box fault-injection hooks for testing
kernel internals. `Origo.Testing` is a published shell-only consumer package
that exercises the exact same public `OrigoHost` and `ISndContext` boundary game
code uses in production, guaranteeing tests cannot depend on internal kernel
details.

### Why `Origo.Testing` does not depend on xUnit

Keeping the package free of test-runner dependencies lets game teams use xUnit,
NUnit, MSTest, or custom simulation harnesses without pulling conflicting
assertion or runner packages.

---
[↑ Back to Origo Manual](../README.md)
