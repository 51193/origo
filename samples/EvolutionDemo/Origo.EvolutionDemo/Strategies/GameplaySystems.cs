using System.Collections.Generic;
using System;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.EvolutionDemo.Logic;
using Origo.EvolutionDemo.Logic.Gameplay;
using Origo.EvolutionDemo.Logic.V4;

namespace Origo.EvolutionDemo;

/// <summary>Mutable state shared by systems for one fixed simulation tick.</summary>
internal sealed class EvolutionTickContext : IGameplayWorldContext
{
    public EvolutionTickContext(
        ISndEntity controller,
        IStrategyContext sndContext,
        double tickSeconds,
        EvolutionGameSession session,
        GameplayRuntime runtime,
        string boxId,
        int rootBase)
    {
        Controller = controller;
        SndContext = sndContext;
        TickSeconds = tickSeconds;
        Session = session;
        Runtime = runtime;
        BoxId = boxId;
        RootBase = rootBase;
    }

    public ISndEntity Controller { get; }
    public IStrategyContext SndContext { get; }
    public EvolutionGameSession Session { get; }
    public GameplayRuntime Runtime { get; }
    public string BoxId { get; }
    public int RootBase { get; }
    public double TickSeconds { get; }
    public double TimeSeconds => TickSeconds;
    public SensorGrid? SensorGrid { get; set; }
    public int FoodCount { get; set; }
    public int Alive { get; set; }
    public int SpikeKillsTotal { get; set; }
    public WorldSnapshot? Snapshot { get; set; }
    public List<SndMetaData> Mutations { get; } = [];
    public Random Rng { get; set; } = new();
    public int NextFoodId { get; set; }
    public int FoodAlive { get; set; }
    public int PendingFood { get; set; }
    public int CarrionFoodReleased { get; set; }
    public int NextCreatureId { get; set; }
    public int NextLineageId { get; set; }
    public int NextCorpseId { get; set; }
    public int CorpseCreated { get; set; }
    public int CorpseMeals { get; set; }
    public int CarrionDetections { get; set; }
    public int SprintActions { get; set; }
    public int SoftMeals { get; set; }
    public int ToughMeals { get; set; }
    public int ToxicMeals { get; set; }
    public int MaxGeneration { get; set; }
    public int SpikeAttacks { get; set; }
    public int SpikeHits { get; set; }
    public int SpikeKills { get; set; }
    public float SpikeDrained { get; set; }
    public int PendingChildren { get; set; }
    public float FoodAccumulator { get; set; }
    public int FeedRequest { get; set; }
    public float PondTime { get; set; }
    public bool BloomEnabled { get; set; }
    public bool CollisionEnabled { get; set; }
    public int PatchCount { get; set; }
    public int Seed { get; set; }
    public int FoodPreset { get; set; }
    public List<CollisionBody> CollisionBodies { get; } = [];
    public List<ISndEntity> CollisionEntities { get; } = [];
    public Dictionary<int, RootDeathTally> DeathByRoot { get; } = [];
    public bool DeathByRootDirty { get; set; }
    public Dictionary<int, int> BirthsByRoot { get; } = [];
    public bool BirthsByRootDirty { get; set; }
}

/// <summary>Builds the immutable entity/sensor snapshot for one tick.</summary>
internal sealed class SnapshotSimulationSystem : IGameplaySystem
{
    public string Id => "evolution.snapshot";
    public GameplayPhase Phase => GameplayPhase.Sense;
    public int Order => 0;

    public void Tick(IGameplayWorldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is not EvolutionTickContext world)
            throw new InvalidOperationException("SnapshotSimulationSystem requires EvolutionTickContext.");
        world.Snapshot = WorldSnapshot.Capture(world.Controller);
        world.FoodAlive = world.Snapshot.FoodAlive;
        world.PendingFood = 0;
        world.CarrionFoodReleased = 0;
        world.DeathByRoot.Clear();
        var encodedDeaths = world.Controller.TryGetData<string>(DemoKeys.DeathByRoot)
            is { found: true, value: { } stored } ? stored : string.Empty;
        foreach (var (root, tally) in RootDeathCodec.Parse(encodedDeaths))
            world.DeathByRoot[root] = tally;
        world.DeathByRootDirty = false;
        world.BirthsByRoot.Clear();
        var encodedBirths = world.Controller.TryGetData<string>(DemoKeys.BirthsByRoot)
            is { found: true, value: { } storedBirths } ? storedBirths : string.Empty;
        foreach (var (root, births) in RootBirthCodec.Parse(encodedBirths))
            world.BirthsByRoot[root] = births;
        world.BirthsByRootDirty = false;
        world.NextFoodId = ReadInt(world.Controller, DemoKeys.NextFoodId, 1);
        world.Mutations.Clear();
        WorldSimulationStrategy.AddPendingFoodSources(world);
        world.Rng = PersistentRandomAdapter.CreateOrResume(
            world.Controller.OwningSession.SessionBlackboard,
            "world",
            ReadInt(world.Controller, DemoKeys.Seed, 1));
    }

    private static int ReadInt(ISndEntity entity, string key, int fallback) =>
        entity.TryGetData<int>(key) is { found: true } result ? result.value : fallback;
}

/// <summary>Releases corpse nutrients and expires consumed corpses before creature AI.</summary>
internal sealed class CorpseSimulationSystem : IGameplaySystem
{
    public string Id => "evolution.corpse";
    public GameplayPhase Phase => GameplayPhase.Sense;
    public int Order => 10;

    public void Tick(IGameplayWorldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is not EvolutionTickContext world || world.Snapshot is null)
            throw new InvalidOperationException("CorpseSimulationSystem requires snapshot state.");
        var tickDt = Tuning.SimulationTickSeconds;
        foreach (var corpse in world.Snapshot.Corpses)
        {
            if (corpse.Entity.IsPendingKill)
                continue;
            var pendingFoodSpawns = world.Controller.TryGetData<int>(DemoKeys.PendingFoodSpawns)
                is { found: true } result ? result.value : 0;
            var freeSlots = Math.Max(
                0,
                Tuning.FoodCap - (world.FoodAlive + world.PendingFood + pendingFoodSpawns));
            var release = CarcassMath.Advance(
                corpse.Timer, corpse.Remaining, corpse.Interval, tickDt, freeSlots);
            for (var pulse = 0; pulse < release.Pulses; pulse++)
            {
                var foodPosition = WorldSimulationStrategy.ClampToPond(
                    new System.Numerics.Vector2(corpse.X, corpse.Y)
                    + WorldSimulationStrategy.RandomOffset(world.Rng),
                    Tuning.FoodPickupRadius);
                world.Mutations.Add(EvolutionEntityFactory.CorpseFood(
                    EvolutionEntityFactory.FoodName(world.NextFoodId++),
                    foodPosition.X,
                    foodPosition.Y,
                    world.SndContext.Content));
                world.FoodAlive++;
                world.PendingFood++;
                world.CarrionFoodReleased++;
            }

            corpse.Entity.SetData(DemoKeys.CorpseFoodRemaining, release.Remaining);
            corpse.Entity.SetData(DemoKeys.CorpseTimer, release.Timer);
            if (release.Remaining <= 0)
                corpse.Entity.OwningSession.RequestKillEntity(corpse.Entity.Name);
        }
    }
}

/// <summary>Runs the core creature, food, corpse, and reproduction simulation.</summary>
internal sealed class CoreSimulationSystem : IGameplaySystem
{
    public string Id => "evolution.core";
    public GameplayPhase Phase => GameplayPhase.Act;
    public int Order => 0;

    public void Tick(IGameplayWorldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is not EvolutionTickContext world)
            throw new InvalidOperationException("CoreSimulationSystem requires EvolutionTickContext.");
        WorldSimulationStrategy.RunCoreSimulation(world);
    }
}

/// <summary>Resolves soft creature collisions after the creature act phase.</summary>
internal sealed class CollisionSimulationSystem : IGameplaySystem
{
    public string Id => "evolution.collision";
    public GameplayPhase Phase => GameplayPhase.Move;
    public int Order => 0;

    public void Tick(IGameplayWorldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is not EvolutionTickContext world)
            throw new InvalidOperationException("CollisionSimulationSystem requires EvolutionTickContext.");
        if (!world.CollisionEnabled || world.CollisionBodies.Count <= 1)
            return;
        var bodyArray = world.CollisionBodies.ToArray();
        if (bodyArray.Length >= 128)
            CreatureCollision.ResolveSweep(bodyArray, Tuning.PondRadius);
        else
            CreatureCollision.Resolve(bodyArray, Tuning.PondRadius, Tuning.CollisionIterations);
        for (var i = 0; i < bodyArray.Length; i++)
        {
            world.CollisionEntities[i].SetData(DemoKeys.X, bodyArray[i].X);
            world.CollisionEntities[i].SetData(DemoKeys.Y, bodyArray[i].Y);
        }
    }
}

/// <summary>Adds feed spawns and uniform/early-bloom food after core ecology.</summary>
internal sealed class FoodBloomSimulationSystem : IGameplaySystem
{
    public string Id => "evolution.foodbloom";
    public GameplayPhase Phase => GameplayPhase.ResolveAction;
    public int Order => 0;

    public void Tick(IGameplayWorldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is not EvolutionTickContext world)
            throw new InvalidOperationException("FoodBloomSimulationSystem requires EvolutionTickContext.");
        var tickDt = Tuning.SimulationTickSeconds;
        var foodTarget = WorldSimulationStrategy.FoodTargetForPreset(world.FoodPreset, world.PondTime, world.BloomEnabled);
        var bloomRate = world.BloomEnabled && world.PondTime < Tuning.EarlyFoodRampSeconds
            ? Tuning.EarlyFoodSpawnBonus * (1f - (world.PondTime / Tuning.EarlyFoodRampSeconds))
            : 0f;
        var foodAccumulator = world.FoodAccumulator + ((Tuning.FoodPerSecond + bloomRate) * tickDt);
        var pendingFoodSpawns = world.Controller.TryGetData<int>(DemoKeys.PendingFoodSpawns)
            is { found: true } result ? result.value : 0;
        var feedRequest = world.FeedRequest;
        while (feedRequest > 0
            && world.FoodAlive + world.PendingFood + pendingFoodSpawns < Tuning.FoodCap)
        {
            var position = WorldSimulationStrategy.RandomFoodPosition(
                world.Rng, world.Seed, world.PatchCount);
            world.Mutations.Add(EvolutionEntityFactory.Food(
                EvolutionEntityFactory.FoodName(world.NextFoodId++), position.X, position.Y,
                templates: world.SndContext.Content));
            world.FoodAlive++;
            world.PendingFood++;
            feedRequest--;
        }

        if (world.PatchCount <= 0)
        {
            while (foodAccumulator >= 1f
                && world.FoodAlive + world.PendingFood + pendingFoodSpawns < foodTarget
                && world.FoodAlive + pendingFoodSpawns < Tuning.FoodCap)
            {
                var position = WorldSimulationStrategy.RandomFoodPosition(
                    world.Rng, world.Seed, world.PatchCount);
                world.Mutations.Add(EvolutionEntityFactory.Food(
                    EvolutionEntityFactory.FoodName(world.NextFoodId++), position.X, position.Y,
                    templates: world.SndContext.Content));
                foodAccumulator -= 1f;
                world.FoodAlive++;
                world.PendingFood++;
            }
        }
        else
        {
            foodAccumulator = Math.Min(foodAccumulator, 1f);
        }

        world.FoodAccumulator = foodAccumulator;
        world.FeedRequest = feedRequest;
    }
}

/// <summary>Commits tick counters, ids, deferred spawns, and extinction state.</summary>
internal sealed class CommitSimulationSystem : IGameplaySystem
{
    public string Id => "evolution.commit";
    public GameplayPhase Phase => GameplayPhase.Commit;
    public int Order => 0;

    public void Tick(IGameplayWorldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is not EvolutionTickContext world)
            throw new InvalidOperationException("CommitSimulationSystem requires EvolutionTickContext.");
        var controller = world.Controller;
        var tickDt = Tuning.SimulationTickSeconds;
        controller.SetData(DemoKeys.Time, ReadFloat(controller, DemoKeys.Time, 0f) + tickDt);
        controller.SetData(DemoKeys.Tick, ReadInt(controller, DemoKeys.Tick, 0) + 1);
        controller.SetData(DemoKeys.NextCreatureId, world.NextCreatureId);
        controller.SetData(DemoKeys.NextLineageId, world.NextLineageId);
        controller.SetData(DemoKeys.NextFoodId, world.NextFoodId);
        controller.SetData(DemoKeys.NextCorpseId, world.NextCorpseId);
        controller.SetData(DemoKeys.CorpsesCreated,
            ReadInt(controller, DemoKeys.CorpsesCreated, 0) + world.CorpseCreated);
        controller.SetData(DemoKeys.CarrionFoodReleased,
            ReadInt(controller, DemoKeys.CarrionFoodReleased, 0) + world.CarrionFoodReleased);
        controller.SetData(DemoKeys.CorpseMeals,
            ReadInt(controller, DemoKeys.CorpseMeals, 0) + world.CorpseMeals);
        controller.SetData(DemoKeys.CarrionDetections,
            ReadInt(controller, DemoKeys.CarrionDetections, 0) + world.CarrionDetections);
        controller.SetData(DemoKeys.SprintActions,
            ReadInt(controller, DemoKeys.SprintActions, 0) + world.SprintActions);
        controller.SetData(DemoKeys.FoodSoftMeals,
            ReadInt(controller, DemoKeys.FoodSoftMeals, 0) + world.SoftMeals);
        controller.SetData(DemoKeys.FoodToughMeals,
            ReadInt(controller, DemoKeys.FoodToughMeals, 0) + world.ToughMeals);
        controller.SetData(DemoKeys.FoodToxicMeals,
            ReadInt(controller, DemoKeys.FoodToxicMeals, 0) + world.ToxicMeals);
        controller.SetData(DemoKeys.MaxGeneration, world.MaxGeneration);
        controller.SetData(DemoKeys.FoodAccumulator, world.FoodAccumulator);
        controller.SetData(DemoKeys.FeedRequest, world.FeedRequest);
        controller.SetData(DemoKeys.SpikeAttacks,
            ReadInt(controller, DemoKeys.SpikeAttacks, 0) + world.SpikeAttacks);
        controller.SetData(DemoKeys.SpikeKills,
            ReadInt(controller, DemoKeys.SpikeKills, 0) + world.SpikeKills);
        controller.SetData(DemoKeys.SpikeHits,
            ReadInt(controller, DemoKeys.SpikeHits, 0) + world.SpikeHits);
        controller.SetData(DemoKeys.SpikeDrained,
            ReadFloat(controller, DemoKeys.SpikeDrained, 0f) + world.SpikeDrained);
        if (world.Mutations.Count > 0)
        {
            var spawn = world.Mutations.ToArray();
            var pendingCreatures = world.PendingChildren;
            var pendingFood = world.PendingFood;
            if (pendingFood > 0)
                world.Controller.SetData(
                    DemoKeys.PendingFoodSpawns,
                    ReadInt(world.Controller, DemoKeys.PendingFoodSpawns, 0) + pendingFood);
            world.SndContext.EnqueueBusinessDeferred(() =>
            {
                world.Controller.OwningSession.SpawnMany(spawn);
                if (pendingCreatures > 0)
                    world.Controller.SetData(
                        DemoKeys.PendingCreatureSpawns,
                        Math.Max(
                            0,
                            ReadInt(world.Controller, DemoKeys.PendingCreatureSpawns, 0) - pendingCreatures));
                if (pendingFood > 0)
                    world.Controller.SetData(
                        DemoKeys.PendingFoodSpawns,
                        Math.Max(
                            0,
                            ReadInt(world.Controller, DemoKeys.PendingFoodSpawns, 0) - pendingFood));
            });
        }

        if (world.Alive == 0
            && world.PendingChildren == 0
            && ReadBool(controller, DemoKeys.Initialized, false))
            controller.SetData(DemoKeys.Phase, DemoKeys.PhaseExtinct);
    }

    private static float ReadFloat(ISndEntity entity, string key, float fallback) =>
        entity.TryGetData<float>(key) is { found: true } result ? result.value : fallback;

    private static int ReadInt(ISndEntity entity, string key, int fallback) =>
        entity.TryGetData<int>(key) is { found: true } result ? result.value : fallback;

    private static bool ReadBool(ISndEntity entity, string key, bool fallback) =>
        entity.TryGetData<bool>(key) is { found: true } result ? result.value : fallback;
}

/// <summary>Runs the SND food-source lifecycle strategies in the environment phase.</summary>
internal sealed class FoodSourceSimulationSystem : IGameplaySystem
{
    public string Id => "evolution.foodsource";
    public GameplayPhase Phase => GameplayPhase.Environment;
    public int Order => 0;

    public void Tick(IGameplayWorldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is not EvolutionTickContext world
            || world.SensorGrid is null)
            throw new InvalidOperationException("FoodSourceSimulationSystem requires core tick state.");
        FoodSourceStrategy.TickAll(
            world.Controller, world.SndContext, world.SensorGrid, world.FoodCount,
            world.PendingFood, world.Runtime);
    }
}

/// <summary>Advances lifetime and declarative milestone rewards.</summary>
internal sealed class ProgressionSimulationSystem : IGameplaySystem
{
    public string Id => "evolution.progression";
    public GameplayPhase Phase => GameplayPhase.Progress;
    public int Order => 0;

    public void Tick(IGameplayWorldContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context is not EvolutionTickContext world)
            throw new InvalidOperationException("ProgressionSimulationSystem requires EvolutionTickContext.");
        var runtime = world.Runtime;
        if (runtime.Progression.Mode is not GameplayMode.Campaign)
            return;
        var controller = world.Controller;
        var hardDigest = 0;
        var toxinResistance = 0;
        if (world.Snapshot is { } snapshot)
        {
            foreach (var creature in snapshot.Creatures)
            {
                if ((creature.OrganMask & (int)DemoOrganMaskV4.HardDigest) != 0)
                    hardDigest++;
                if ((creature.OrganMask & (int)DemoOrganMaskV4.ToxinResistance) != 0)
                    toxinResistance++;
            }
        }

        runtime.TickProgression(
            world.TickSeconds,
            new MilestoneMetrics(
                Population: world.Alive,
                Kills: world.SpikeKillsTotal,
                MealsTotal: ReadCounter(controller, DemoKeys.FoodSoftMeals)
                    + ReadCounter(controller, DemoKeys.FoodToughMeals)
                    + ReadCounter(controller, DemoKeys.FoodToxicMeals),
                ToughMeals: ReadCounter(controller, DemoKeys.FoodToughMeals),
                ToxicMeals: ReadCounter(controller, DemoKeys.FoodToxicMeals),
                CorpseMeals: ReadCounter(controller, DemoKeys.CorpseMeals),
                Births: ReadCounter(controller, DemoKeys.Births),
                MaxGeneration: ReadCounter(controller, DemoKeys.MaxGeneration),
                Lineages: Math.Max(0, ReadCounter(controller, DemoKeys.NextLineageId) - 1),
                HardDigestCreatures: hardDigest,
                ToxinResistanceCreatures: toxinResistance));
    }

    private static int ReadCounter(ISndEntity entity, string key) =>
        entity.TryGetData<int>(key) is { found: true } result ? result.value : 0;
}


