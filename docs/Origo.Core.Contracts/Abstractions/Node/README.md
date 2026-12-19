# Node (Abstractions)

> [↑ Back to Abstractions](../README.md) · [↔ Implementation: GodotAdapter/Snd](../../../Origo.GodotAdapter/Snd/README.md)

## Overview

Defines the abstract engine-node contracts between Core and adapter layers.
Core triggers basic node behavior (visibility, freeing) through `INodeHandle`
and creates node instances through `INodeFactory`; neither exposes concrete
engine node types.

The node container interface `INodeHost` is a Core-internal orchestration
contract and remains in
[Origo.Core.Kernel/Abstractions/Node](../../../Origo.Core.Kernel/Abstractions/Node/README.md).

## Design Decisions

### Why INodeHandle does not expose native node objects

Core operates on nodes through `INodeHandle` methods and neither holds nor
exposes engine-specific types. When a native node is needed, the adapter's
`SndEntityNodeExtensions` provides `GetNativeNode()` and
`GetNodeFromSnd<T>()`; engine access is uniformly declared through those
adapter extensions, and `INodeHandle` itself exposes no engine type through
`object`.

---
[↑ Back to Abstractions](../README.md)
