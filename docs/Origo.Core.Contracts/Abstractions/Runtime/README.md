# Runtime (Abstractions)

> [↑ Back to Abstractions](../README.md) · [↔ Implementation: Origo.Core.Kernel/Scheduling](../../../Origo.Core.Kernel/Scheduling/README.md)

## Overview
Defines the frame-driven and stable host/runtime abstractions. `IOrigoFrameDriver` is the frame boundary between the host environment and Core — the adapter layer transfers frame control via `DriveFrame(delta)`. The kernel-internal scheduling contract and implementation live in [Origo.Core.Kernel/Scheduling](../../../Origo.Core.Kernel/Scheduling/README.md).

## Design Decisions

### Why the system blackboard has one shell access path

`IOrigoRuntime` does not duplicate the system blackboard; the public entry is
`ISndContext.State.Blackboard.SystemBlackboard` (and its `IStateMachineContext` view).
The kernel runtime keeps the same instance internally, so state changes,
persistence, and lifecycle side effects are implemented once and every view
observes the same state.

### Why metadata-list resolution lives only on `ISndTemplateAccess`

`ISndWorldAccess` does not duplicate `ResolveMetaListFromJsonArray`; template and
entity-list resolution stay on `ISndContext.Content.Template`. The kernel `SndWorld`
implementation remains the single underlying implementation rather than a
second public entry point.

### Why console-handler registration lives on `IOrigoRuntime`

`IConsoleCommandHandler` and `ConsoleCommandHandlerBase` are shell tooling extensions; registration must go through the runtime console router so strategies or adapters cannot parse and execute commands outside the console pump and its argument validation. Core and adapter hosts share the stable `IOrigoRuntime.RegisterConsoleCommandHandler` entry point, and registration fails fast when the host did not inject both console channels.

### Why the frame driver is independent of the scheduling implementation

`IOrigoFrameDriver` is the externally exposed frame-boundary abstraction;
adapter layers hand over frame control through it without knowing the internal
queue order or entity-processing pipeline. The scheduling queue contract and
implementation are kernel-internal and live in
[Origo.Core.Kernel/Scheduling](../../../Origo.Core.Kernel/Scheduling/README.md).
The two responsibilities are orthogonal: frame boundary and queue management.

### Why there is no ability to cancel a single action
In the single-threaded frame-loop model, actions queued within a frame are generally one-shot lightweight transactions that do not need cancellation. Conditional execution should be decided by the strategy before enqueuing, or handled by an early exit inside the action. A cancellation mechanism would significantly increase queue implementation complexity without solving a real business problem.

---
[↑ Back to Abstractions](../README.md)
