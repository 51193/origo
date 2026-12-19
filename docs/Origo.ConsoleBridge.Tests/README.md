# Origo.ConsoleBridge.Tests

> [↑ Back to Origo Manual](../README.md)
> [↔ Module under test: Origo.ConsoleBridge](../Origo.ConsoleBridge/README.md) · [↔ Test Engineering Meta-Instructions](../Origo.Core.Tests/META-TEST.md)

## Test Strategy Overview

`Origo.ConsoleBridge.Tests` verifies the loopback TCP remote console bridge server (`ConsoleBridgeServer` and `ConsoleBridgeOptions`) under Coverlet's ≥ 90% line coverage gate:

- **Real loopback TCP integration**: Lifecycle (`Start` / `Stop` / `Dispose`, port-conflict rollback and retry), FIFO command input framing, bounded line-length rejection, pub/sub output delivery, single-client connection enforcement, disconnect/reconnect recovery, concurrent read/publish thread safety, and command-response workflows drive real `TcpClient` sockets over loopback.
- **Scoped reflection fault injection**: `Origo.ConsoleBridge` exposes no `InternalsVisibleTo`. Fault states that have no public trigger path (such as a faulted accept task or broken client stream writer in `ConsoleBridgeServerErrorPathTests.cs`) use scoped reflection rather than adding test-only production members, following [META-TEST §2](../Origo.Core.Tests/META-TEST.md#2-internalsvisibleto-whitelist), polling conditions via `SpinUntil` rather than `Thread.Sleep`.
- **Assembly isolation & architecture guards** (`Architecture/ConsoleBridgeArchitectureGuardrailTests.cs`): Reflectively asserts that `Origo.ConsoleBridge` references only `Origo.Core.Contracts` and BCL assemblies (never `Origo.Core`, `Origo.Core.Kernel`, `Godot*`, or `Origo.GodotAdapter`) and enforces `_camelCase` private field naming. Exported shell API membership is verified separately by `scripts/bash/api-inventory.sh` (see [shell-api-baseline.md](../architecture/shell-api-baseline.md)).

---

[↑ Back to Origo Manual](../README.md)
