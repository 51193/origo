# Node (Core Internal Host)

> [↑ Back to Abstractions](../README.md) · [↔ Consumer contracts: Origo.Core.Contracts/Node](../../../Origo.Core.Contracts/Abstractions/Node/README.md)

## Overview

Core-internal node container contract `INodeHost`: manages node recovery,
reclamation, and metadata export. Consumer/adapter-facing `INodeFactory` and
`INodeHandle` live in
[Origo.Core.Contracts/Abstractions/Node](../../../Origo.Core.Contracts/Abstractions/Node/README.md).

## Design Decisions

### Why INodeHost is internal

`INodeHost` is the contract for SND entities' internal node management, not an
externally exposed capability. Strategy code accesses nodes through
`ISndEntity` (which composes `ISndNodeAccess`) without needing to know the node
container's recovery/reclamation lifecycle. internal visibility prevents
strategy code from bypassing the entity to manipulate the node pool directly.

---
[↑ Back to Abstractions](../README.md)
