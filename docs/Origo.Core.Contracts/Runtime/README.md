# Runtime (Console Tooling Contracts)

> [↑ Back to Origo.Core.Contracts](../README.md) · [↔ Implementation: Origo.Core.Kernel/Runtime/Console](../../Origo.Core.Kernel/Runtime/Console/README.md)

## Module Capability

Runtime tooling extension contracts for console command handling: the handler
interface, the pure-data invocation model, and the argument-validation base
class. Core routing, game code, and `Origo.GodotAdapter` command handlers
compile against these contracts without depending on kernel runtime internals;
the actual command pump remains driven exclusively by
`IOrigoFrameDriver.DriveFrame`.

## Included Files (`Runtime/Console/`)

| File | Responsibility |
|------|----------------|
| `IConsoleCommandHandler.cs` | Handler contract: `Name`, `HelpText`, positional argument bounds, and `TryExecute` |
| `CommandInvocation.cs` | Parsed invocation value model: `Command`, `PositionalArgs`, and `NamedArgs` |
| `ConsoleCommandHandlerBase.cs` | Base class enforcing positional-argument bounds before dispatching `ExecuteCore` |
| `ConsoleMessages.cs` | `internal` shared user-facing validation and error message constants |

## Design Decisions

### Why argument validation lives in `ConsoleCommandHandlerBase`

`ConsoleCommandHandlerBase.TryExecute` validates positional argument counts
before execution and publishes a clear error including `HelpText`. Centralizing
validation avoids repeating bounds checks in every handler and keeps fail-fast
behavior uniform across built-in, adapter, and consumer commands.

### Why `CommandInvocation` is pure data

`CommandInvocation` carries only the parsed command name, positional arguments,
and named arguments; it performs no parsing, routing, or execution side effects.
Parsing stays in `ConsoleCommandParser` and routing in `ConsoleCommandRouter`
inside `Origo.Core.Kernel`, keeping `Origo.Core.Contracts` dependency-free.

---
[↑ Back to Origo.Core.Contracts](../README.md)
