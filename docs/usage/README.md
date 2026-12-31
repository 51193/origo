# Usage Documentation

> [↑ Back to Origo Manual](../README.md)

Task-oriented documentation for developers and agents building games on the
Origo runtime kernel. Origo is a deterministic, persistence-first,
engine-agnostic C# game runtime kernel: game code describes state, scenes, and
stateless strategies while the kernel owns frame orchestration, sessions, and
transactional persistence.

The runnable [Evolution Demo and Match-3 Demo](../../samples/README.md) are the
consumer-facing examples built on the local framework projects, with headless
smoke paths and local analysis tools. Their design/playtest documentation lives
separately under `samples/<Demo>/Origo.<Demo>/Docs/` (for example
[Evolution Demo Docs](../../samples/EvolutionDemo/Origo.EvolutionDemo/Docs/README.md)
and the external [Crimson Reliquary](https://github.com/51193/crimson-reliquary) showcase);
it is not framework API guidance. The [package-consumer fixture](shell-package-consumer.md)
remains the package-adoption reference. Use the capability map and task
documents below for the framework API.

## Start by task

| I need to... | Read |
|---|---|
| Understand what the framework provides | [Capabilities](capabilities.md) |
| Learn the entity/strategy/data model | [SND Entity Model](snd-entity-model.md) |
| Understand strategy hook order and teardown | [Strategy Lifecycle](strategy-lifecycle.md) |
| Write and test strategies | [Strategy Testing](strategy-testing.md) and [Origo.Testing](../Origo.Testing/README.md) |
| Work with foreground/background sessions | [Session Model](session-model.md) |
| Use the save system and recovery rules | [Persistence Flow](persistence-flow.md) |
| Use the string-stack state machine | [State Machine](state-machine.md) |
| Inspect or drive a running game | [Console Commands](console-commands.md) |
| Write reusable game architecture | [Design Patterns](design-patterns.md) |
| Have an agent work on runtime behavior | [Agent Reference](agent-reference.md) and [generated contract API](../generated/contract-api.md) |
| Inspect the shell package consumer path | [Shell Package Consumer](shell-package-consumer.md) |
| Validate JSON configs and templates | [Configuration JSON Schemas](../schemas/README.md) |
| Develop on Windows | [Windows Development](windows-development.md) |

## Recommended paths

```text
New to Origo:
  Capabilities -> Architecture Overview -> SND Entity Model -> Strategy Lifecycle

Writing gameplay:
  SND Entity Model -> Strategy Lifecycle -> Design Patterns -> Strategy Testing

Sessions and saving:
  Session Model -> Persistence Flow -> Capabilities (security and limits)

Agent work:
  Agent Reference -> generated contract API -> the task-specific usage page
```

## Documentation boundaries

The usage pages describe **how to build with the framework**. Module pages
describe **how the framework is implemented**. Generated API pages are the
source of truth for the public shell signatures; hand-written task pages link
to them rather than copying full interface declarations.

| System | Usage entry | Implementation entry |
|---|---|---|
| SND entity model | [SND Entity Model](snd-entity-model.md) | [Contracts/Snd](../Origo.Core.Contracts/Snd/README.md), [Kernel/Snd](../Origo.Core.Kernel/Snd/README.md) |
| State machine | [State Machine](state-machine.md) | [Kernel/StateMachine](../Origo.Core.Kernel/StateMachine/README.md) |
| Persistence | [Persistence Flow](persistence-flow.md) | [Kernel/Save](../Origo.Core.Kernel/Save/README.md) |
| Console | [Console Commands](console-commands.md) | [Kernel/Console](../Origo.Core.Kernel/Runtime/Console/README.md) |
| Godot adapter | [Capabilities](capabilities.md) | [Origo.GodotAdapter](../Origo.GodotAdapter/README.md) |

---
[↑ Back to Origo Manual](../README.md)
