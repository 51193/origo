# CommandHandlers

> [↑ Back to Console](../README.md) · [↔ Usage: console-commands](../../../../usage/console-commands.md)

## Overview
Concrete built-in console command handlers. All are `internal`, registered via `OrigoConsole`.

## Command Details

### bb_get

```
bb_get <layer> <key>
```
Reads the key value from the given blackboard layer (`system`, `progress`, or `session`). Requesting `progress` or `session` before a progress run or foreground session is active returns a command error.

### bb_set

Syntax and type-inference rules: [Usage: Console Commands — bb_set](../../../../usage/console-commands.md#bb_set).

### spawn

```
spawn <name> <template>
spawn name=<name> template=<template>
```
Spawns an entity from a template (`AllowNamedArgs => true`, rejecting unknown keys). Mixing positional and named arguments is not supported. Templates resolve via `SndTemplateManager`; an **unknown template alias** (or templates not yet loaded) and a **duplicate entity name** are treated as user input errors and return an error message (consistent with `bb_get`'s unknown-layer handling), never breaking out of the command loop. An unregistered strategy index or a throwing `AfterSpawn` hook still propagates as a real configuration/strategy failure.

### invoke_strategy

```
invoke_strategy <entity> <strategy_index> [input]
```
Finds the entity by name, invokes the active strategy via `ISndActiveStrategyAccess.InvokeStrategy`, and prints the return value. `input` is optional, supports a JSON string, and is parsed by the strategy itself.

### list_saves

Syntax and output format: [Usage: Console Commands — list_saves](../../../../usage/console-commands.md#list_saves--save--load--delete_save--switch_level).

### save / load / switch_level

Deferred-queue semantics and syntax: [Usage: Console Commands — save / load / switch_level](../../../../usage/console-commands.md#list_saves--save--load--delete_save--switch_level).

### delete_save

```
delete_save <saveId>
```
Synchronously deletes an inactive save slot and its `.tmp`/`.bak` remnants. The save currently backing the current progress run, the continue target, and running or pending persistence requests are rejected with an error.

## Design Decisions

### Why `progress` and `session` layers resolve dynamically
Progress and foreground-session blackboards are null before a progress run or session starts (and after `Shutdown`). Resolving them dynamically through `OrigoRuntime` providers lets `bb_get`/`bb_set`/`bb_keys` inspect live game state when active while returning a clear command error when inactive.

### Why bb_set auto-infers types
Manual type specification would reduce debug efficiency. Auto-inference covers 95% of needs.

### Why named args are opt-in on `ConsoleCommandHandlerBase`
`ConsoleCommandHandlerBase.AllowNamedArgs` defaults to `false` so positional commands (such as `bb_set` or `invoke_strategy`) can safely accept payload tokens containing `=` without being misclassified as named arguments. `spawn` opts in (`AllowNamedArgs => true`) because named arguments are clearer with long template names and reject unexpected keys explicitly.

---
[↑ Back to Console](../README.md)
