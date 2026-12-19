# Console (Abstractions)

> [↑ Back to Abstractions](../README.md) · [↔ Implementation: Origo.Core.Kernel/Runtime/Console](../../../Origo.Core.Kernel/Runtime/Console/README.md)

## Overview
Defines the input/output abstraction between the Core layer and external console systems. Core does not directly depend on a concrete console implementation. The adapter layer dispatches commands via `Enqueue`, and Core consumes them per-frame via `TryDequeueCommand`.

## Design Decisions

### Why Enqueue and Clear are also on the interface
Originally `IConsoleInputSource` only exposed `TryDequeueCommand`, forcing adapters and ConsoleBridge to depend on the concrete class `ConsoleInputBuffer` to call `Enqueue` and `Clear`, causing an abstraction leak. Promoting these two methods to the interface eliminates compile-time dependency on the concrete class.

### Why input uses polling rather than events
Origo adopts a single-threaded frame loop model. The polling-style `TryDequeueCommand` processes commands at a deterministic point within the frame, avoiding unpredictable execution order and potential recursion introduced by event callbacks.

### Why output uses publish-subscribe
Console output may have multiple consumers (log file writing, screen rendering, remote forwarding). The publish-subscribe pattern lets Core operate without knowing the number or types of consumers.

### Why the output channel does not keep history
`IConsoleOutputChannel` has no local buffer; it only dispatches. History management is left to the individual consumers, avoiding interface bloat.

---
[↑ Back to Abstractions](../README.md)
