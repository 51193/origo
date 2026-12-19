# Logging (Abstractions)

> [↑ Back to Abstractions](../README.md) · [↔ Implementation: Origo.Core.Contracts/Logging](../../../Origo.Core.Contracts/Logging/README.md)

## Overview
Defines the engine-agnostic basic logging interface `ILogger` and the log level enumeration `LogLevel`. The Core layer only cares about message content and level, not the output destination.

## Design Decisions

### Why log level and interface are in the same file
`LogLevel` is tightly coupled to `ILogger`. Splitting them offers no reuse value.

### Why not provide a formatting method
Formatting is a caller concern. `ILogger` maintains a minimal interface receiving plain strings.

---
[↑ Back to Abstractions](../README.md)
