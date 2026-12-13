using System;
using System.Collections.Generic;
using System.Globalization;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.EvolutionDemo.Logic;
using Origo.EvolutionDemo.Logic.Gameplay;
using NumericsVector2 = System.Numerics.Vector2;

namespace Origo.EvolutionDemo;

/// <summary>Typed context for one creature death event.</summary>
internal sealed class DeathHandlerContext
{
    public required ISndEntity Controller { get; init; }
    public required CreatureSnapshot Creature { get; init; }
    public required NumericsVector2 Position { get; init; }
    public required Random Rng { get; init; }
    public required List<SndMetaData> Mutations { get; init; }
    public required MechanicVariant Variant { get; init; }
    public IStrategyContentReadAccess? Templates { get; init; }
    public int FoodAlive { get; set; }
    public int PendingFood { get; set; }
    public int NextFoodId { get; set; }
    public int NextCorpseId { get; set; }
    public int CorpsesCreated { get; set; }
}

internal sealed class InstantFoodDeathHandler : IGameplayHandler<DeathHandlerContext>
{
    public string Id => "instant_food";

    public void Execute(DeathHandlerContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var pendingFoodSpawns = context.Controller.TryGetData<int>(DemoKeys.PendingFoodSpawns)
            is { found: true } result ? result.value : 0;
        var foodCount = Math.Min(
            Tuning.DeathFoodCount,
            Math.Max(0, Tuning.FoodCap - (context.FoodAlive + context.PendingFood + pendingFoodSpawns)));
        for (var bite = 0; bite < foodCount; bite++)
        {
            var foodPosition = WorldSimulationStrategy.ClampToPond(
                context.Position + WorldSimulationStrategy.RandomOffset(context.Rng),
                context.Creature.FoodPickupRadius);
            context.Mutations.Add(EvolutionEntityFactory.Food(
                EvolutionEntityFactory.FoodName(context.NextFoodId++),
                foodPosition.X,
                foodPosition.Y,
                templates: context.Templates));
            context.FoodAlive++;
            context.PendingFood++;
        }
    }
}

internal sealed class CorpsePulseDeathHandler : IGameplayHandler<DeathHandlerContext>
{
    public string Id => "corpse_pulse";

    public void Execute(DeathHandlerContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Tuning.DeathFoodCount <= 0)
            return;
        if (!context.Variant.Data.TryGetValue("interval", out var rawInterval)
            || !float.TryParse(rawInterval, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var interval)
            || !float.IsFinite(interval)
            || interval <= 0f)
            throw new InvalidOperationException(
                $"Corpse handler variant '{context.Variant.Id}' needs a positive interval.");
        var resolvedInterval = CarcassMath.ResolveInterval(Tuning.CarcassFoodIntervalSeconds, interval);
        context.Mutations.Add(EvolutionEntityFactory.Corpse(
            EvolutionEntityFactory.CorpseName(context.NextCorpseId++),
            context.Position.X,
            context.Position.Y,
            Tuning.DeathFoodCount,
            resolvedInterval,
            context.Templates));
        context.CorpsesCreated++;
    }
}

/// <summary>Typed context for a food-source spawn-policy decision.</summary>
internal sealed class SpawnPolicyContext
{
    public required ISndEntity Controller { get; init; }
    public required ISndEntity Source { get; init; }
    public required Random Rng { get; init; }
    public required List<SndMetaData> Metas { get; init; }
    public required string HandlerId { get; init; }
    public required MechanicVariant Variant { get; init; }
    public IStrategyContentReadAccess? Templates { get; init; }
    public bool EnrichmentSuppressed { get; init; }
    public int NextCreatureId { get; set; }
    public int NextLineageId { get; set; }
    public int SpawnedCreatures { get; set; }
}

internal sealed class BaseSpawnPolicyHandler : IGameplayHandler<SpawnPolicyContext>
{
    public string Id => "base_spawn";

    public void Execute(SpawnPolicyContext context)
    {
    }
}

internal sealed class FoodEnrichmentSpawnHandler : IGameplayHandler<SpawnPolicyContext>
{
    public string Id => "food_enrichment_spawn";

    public void Execute(SpawnPolicyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.EnrichmentSuppressed)
            return;
        var session = context.Source.OwningSession;
        var chance = 0.08d;
        if (context.Variant.Data.TryGetValue("chance", out var rawChance)
            && float.TryParse(rawChance, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var parsedChance)
            && float.IsFinite(parsedChance))
            chance = Math.Clamp(parsedChance, 0f, 1f);
        var pending = ReadInt(context.Controller, DemoKeys.PendingCreatureSpawns, 0);
        if (CountCreatures(session) + pending >= Tuning.PopulationCap
            || context.Rng.NextDouble() >= chance)
            return;
        var box = EvolutionGameSession.ForSession(session).BoxFor(session);
        var gate = box.Runtime.GenomeGate;
        var founder = CreatureGenome.RandomFounder(context.Rng, gate);
        var position = new NumericsVector2(
            ReadFloat(context.Source, DemoKeys.X, 0f),
            ReadFloat(context.Source, DemoKeys.Y, 0f));
        var lineage = context.NextLineageId++;
        context.Metas.Add(EvolutionEntityFactory.Creature(
            EvolutionEntityFactory.CreatureName(context.NextCreatureId++),
            founder,
            founder.Phenotype,
            position.X,
            position.Y,
            (float)(context.Rng.NextDouble() * MathF.Tau),
            MathF.Min(Tuning.InitialEnergy, founder.Phenotype.MaxEnergy),
            0,
            box.RootBase + lineage,
            box.RootBase + lineage,
            "enrichment",
            0f,
            box.Id,
            templates: context.Templates));
        context.SpawnedCreatures++;
    }

    private static int CountCreatures(ISessionRun session)
    {
        var count = 0;
        foreach (var candidate in session.GetEntities())
        {
            if (candidate.IsPendingKill)
                continue;
            if (candidate.TryGetData<string>(DemoKeys.Kind) is { found: true } result
                && string.Equals(result.value, DemoKeys.CreatureKind, StringComparison.Ordinal))
                count++;
        }

        return count;
    }

    private static float ReadFloat(ISndEntity entity, string key, float fallback) =>
        entity.TryGetData<float>(key) is { found: true } result ? result.value : fallback;

    private static int ReadInt(ISndEntity entity, string key, int fallback) =>
        entity.TryGetData<int>(key) is { found: true } result ? result.value : fallback;
}

/// <summary>Startup-built typed handler registries for the demo.</summary>
internal static class DemoMechanicHandlers
{
    public static GameplayHandlerRegistry<DeathHandlerContext> Death { get; } = CreateDeath();
    public static GameplayHandlerRegistry<SpawnPolicyContext> Spawn { get; } = CreateSpawn();

    public static void Validate(GameplayRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        Death.Validate(runtime.Content, "death.handler");
        Spawn.Validate(runtime.Content, "spawn.policy");
    }

    private static GameplayHandlerRegistry<DeathHandlerContext> CreateDeath()
    {
        var registry = new GameplayHandlerRegistry<DeathHandlerContext>();
        registry.Register(new InstantFoodDeathHandler());
        registry.Register(new CorpsePulseDeathHandler());
        return registry;
    }

    private static GameplayHandlerRegistry<SpawnPolicyContext> CreateSpawn()
    {
        var registry = new GameplayHandlerRegistry<SpawnPolicyContext>();
        registry.Register(new BaseSpawnPolicyHandler());
        registry.Register(new FoodEnrichmentSpawnHandler());
        return registry;
    }
}
