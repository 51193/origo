# Strategy Testing

> [↑ Back to usage](README.md)
> [↔ Consumer Testing Package: Origo.Testing](../Origo.Testing/README.md)
> [↔ Framework Tests: Origo.Core.Tests](../Origo.Core.Tests/README.md)

## Overview

Package consumers should install [`Origo.Testing`](../Origo.Testing/README.md)
(`OrigoTestHost`, `OrigoTestHostBuilder`, `InMemoryFileSystem`, `TestLogger`,
`TestConsoleInput`, and `TestConsoleOutput`) to run deterministic, disk-free
strategy, persistence, template, observer, and console tests strictly through
the public shell API.

Within the Origo source repository, `StrategyTestScenario`
(`Origo.Core.Tests/TestSupport`) is an internal white-box helper for testing a
single strategy's lifecycle hooks in isolation without booting a runtime.

## Consumer Testing with `OrigoTestHost` (Recommended)

`OrigoTestHostBuilder` wires an in-memory `OrigoHost` with explicit strategies,
levels, templates, and optional console channels — no Godot runtime or disk
directories required.

### Lifecycle Strategy Test

```csharp
[Fact]
public void DamageTickStrategy_ReducesHp_EachFrame()
{
    var player = new SndMetaFluentBuilder("player")
        .AddLifecycleStrategy("game.damage_tick")
        .SetFloat("hp", 100f)
        .Build();

    using var host = new OrigoTestHostBuilder()
        .WithStrategy<DamageTickStrategy>()
        .WithLevel("arena", player)
        .BuildAndBootstrap();

    // Bootstrap mounts the entry level on the first frame; drive another frame
    // to execute Process(delta) on mounted entities.
    host.DriveFrame(1.0);

    var entity = host.ForegroundSession!.FindByName("player")!;
    Assert.True(entity.TryGetData<float>("hp", out var hp));
    Assert.True(hp < 100f);
}
```

### Active Strategy & Persistence Round-Trip Test

```csharp
[Fact]
public void ShopBuyStrategy_PersistsAcrossSaveAndLoad()
{
    var shop = new SndMetaFluentBuilder("shop")
        .AddActiveStrategy("shop.buy")
        .SetInt("gold", 50)
        .Build();

    using var host = new OrigoTestHostBuilder()
        .WithStrategy<ShopBuyStrategy>()
        .WithLevel("town", shop)
        .BuildAndBootstrap();

    var entity = host.ForegroundSession!.FindByName("shop")!;
    var result = entity.InvokeStrategy("shop.buy", 1);
    Assert.Equal("\"ok\"", result);

    host.Context.Persistence.Save.RequestSaveGame("slot_01");
    host.DriveFrame();
    host.Context.Persistence.Save.RequestLoadGame("slot_01");
    host.DriveFrame();

    var reloaded = host.ForegroundSession!.FindByName("shop")!;
    Assert.True(reloaded.TryGetData<int>("gold", out var gold));
    Assert.True(gold < 50);
}
```

### Template & Console Test

```csharp
[Fact]
public void ConsoleAndTemplates_WorkInMemory()
{
    var enemyTemplate = new SndMetaFluentBuilder("enemy_template")
        .SetInt("hp", 25)
        .Build();

    using var host = new OrigoTestHostBuilder()
        .WithLevel("arena")
        .WithTemplate("enemy_template", enemyTemplate)
        .WithConsole()
        .BuildAndBootstrap();

    var spawned = host.Context.Content.Template.CloneTemplate("enemy_template", "goblin_1");
    host.ForegroundSession!.Spawn(spawned);

    host.SubmitConsoleCommand("snd_count");
    Assert.Contains(host.ConsoleOutput!.SnapshotLines(), line => line.Contains("1"));
}
```

> **Persistence is host-only.** Strategies cannot request saves, loads, or level
> switches directly; those calls live on `ISndContext.Persistence` and are
> exercised through `OrigoTestHost` (or `OrigoHost`) in tests. See
> [Host-Owned Persistence and Lifecycle](strategy-lifecycle.md#host-owned-persistence-and-lifecycle).

## Internal White-Box Helper (`StrategyTestScenario`)

Inside the Origo repository (`Origo.Core.Tests/TestSupport`), framework tests
also use `StrategyTestScenario` to test a single `LifecycleStrategyBase` or
`ActiveStrategyBase` without creating a full session or entry config.

### Lifecycle Strategy Harness

```csharp
[Fact]
public void HealthStrategy_ReducesHp_InIsolation()
{
    var harness = StrategyTestScenario
        .For<DamageTickStrategy>("core.damage_tick")
        .WithEntityName("player")
        .WithData("hp", 100f)
        .WithSystemConfig("difficulty", "hard")
        .Build(); // auto-fires AfterSpawn

    harness.RunFrame(); // Process + flush deferred actions

    var hp = harness.GetEntityData<float>("hp");
    Assert.True(hp < 100f);
}
```

`TriggerBeforeSave` opens and closes a pass-scoped archive write window
equivalent to the production save workflow: `ctx.ArchiveFiles` writes succeed
only inside the hook invocation that received that `IBeforeSaveContext` view.

### Active Strategy Harness

```csharp
[Fact]
public void DamageCalc_Invoke_AppliesModifier()
{
    var harness = StrategyTestScenario
        .ForActive<DamageCalcStrategy>("combat.damage_calc")
        .WithData("base_damage", 50)
        .Build();

    var result = harness.Invoke(1.5f);
    Assert.Equal(75.0f, result);
}
```

### Capabilities vs. `OrigoTestHost`

| Capability | `OrigoTestHost` (`Origo.Testing`) | `StrategyTestScenario` (repo internal) |
|------------|----------------------------------|---------------------------------------|
| Public NuGet package | ✅ Yes | ❌ Repo-internal (`Origo.Core.Tests`) |
| Multi-entity, observers, sessions | ✅ Full runtime | ❌ Single entity only |
| Save / load / level switch | ✅ Full persistence | ❌ Not supported |
| Templates & blackboards | ✅ Yes | ✅ Yes |
| Direct single-hook isolation | Via host lifecycle | ✅ `TriggerAfterLoad` / `TriggerBeforeSave` / etc. |

## Related Documents

- [Origo.Testing](../Origo.Testing/README.md) — Shell testing package reference
- [SND Entity Model](snd-entity-model.md) — Strategy authoring rules
- [Agent Reference](agent-reference.md) — Task-oriented runtime guidance and generated API link

---
[↑ Back to usage](README.md)
