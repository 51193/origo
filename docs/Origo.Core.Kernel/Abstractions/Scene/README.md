# Scene (Abstractions)

> [↑ Back to Abstractions](../README.md) · [↔ Implementation: Snd/Scene](../../Snd/Scene/README.md)

## Overview
Defines the Core layer's abstract capabilities for orchestrating SND scenes. `ISndSceneReadAccess` is the public read-only view; `ISndSceneAccess`, `ISndSceneHost`, and `IOwningSessionBindable` are `internal` — visible only to the Core session lifecycle and adapter assemblies granted `InternalsVisibleTo`. The context-binding interface `ISndContextAttachableSceneHost` lives in [Snd/Scene](../../Snd/Scene/README.md).

## Design Decisions

The design decisions for the scene abstractions live in [Origo.Core.Contracts/Abstractions/Scene](../../../Origo.Core.Contracts/Abstractions/Scene/README.md#design-decisions).

---
[↑ Back to Abstractions](../README.md)
