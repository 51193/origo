# Snd (Kernel)

> [↑ Back to Origo.Core.Kernel](../README.md)

Kernel implementation of the SND context/world, entity aggregate, scene host,
strategy/observer machinery, and their internal file companions.

## Sub-modules

| Sub-module | Capability | Details |
|------------|------------|---------|
| [Companions](Companions/README.md) | Internal `SndContext` role companions | Blackboard / deferred / template / console / state-machine / save / lifecycle / state-machine-context views |
| [Entity](Entity/README.md) | SND entity aggregate implementation | Entity data, node, passive/active strategy managers, and raw-subscription plumbing |
| [Scene](Scene/README.md) | Scene host and entity factory | Full-memory scene host, entity naming policy, spawn rollback, and node factory |
| [Strategy](Strategy/README.md) | Strategy pool, managers, and observer topology | Lifecycle ordering, active/passive managers, pool, and observer binding topology |

---
[↑ Back to Origo.Core.Kernel](../README.md)
