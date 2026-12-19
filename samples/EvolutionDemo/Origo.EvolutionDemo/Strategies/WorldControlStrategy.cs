using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Strategy;
using Origo.EvolutionDemo.Logic;
using Origo.EvolutionDemo.Logic.V4;
using NumericsVector2 = System.Numerics.Vector2;

namespace Origo.EvolutionDemo;

/// <summary>
///     Command payload for <see cref="WorldControlStrategy" />. Keeps UI-driven
///     simulation mutations behind a single active-strategy access path.
/// </summary>
public sealed record WorldControlCommand(
    string Action,
    bool BoolValue = false,
    int IntValue = 0,
    float FloatValue = 0f,
    float FloatValue2 = 0f,
    string? StringValue = null);

/// <summary>
///     Active strategy mounted on <c>world_controller</c> that handles UI and
///     console control commands (pause, speed, feed, cursor god tools,
///     fast-forward, inspection target, and campaign expansion) without leaking
///     direct entity-data mutations into UI code.
/// </summary>
[StrategyIndex("evolution.world.control")]
public sealed class WorldControlStrategy : ActiveStrategyBase
{
    public const string StrategyId = "evolution.world.control";

    public const string ActionSetPaused = "set_paused";
    public const string ActionSetSpeed = "set_speed";
    public const string ActionFeed = "feed";
    public const string ActionSetInspectTarget = "set_inspect_target";
    public const string ActionStartFastForward = "start_fast_forward";
    public const string ActionCancelFastForward = "cancel_fast_forward";
    public const string ActionApplyCampaignScale = "apply_campaign_scale";
    public const string ActionDropFoodAt = "drop_food_at";
    public const string ActionCullAt = "cull_at";
    public const string ActionMutateAt = "mutate_at";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    /// <inheritdoc />
    public override object? Invoke(ISndEntity entity, IStrategyContext ctx, object? input)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(ctx);

        var command = ParseCommand(input);
        switch (command.Action)
        {
            case ActionSetPaused:
                entity.SetData(DemoKeys.Paused, command.BoolValue);
                return true;

            case ActionSetSpeed:
                entity.SetData(DemoKeys.Speed, Math.Clamp(command.IntValue, 1, 8));
                entity.SetData(DemoKeys.Paused, false);
                return true;

            case ActionFeed:
                if (command.IntValue <= 0)
                    return false;
                var current = ReadInt(entity, DemoKeys.FeedRequest, 0);
                entity.SetData(DemoKeys.FeedRequest, FeedRequestMath.Add(current, command.IntValue));
                return true;

            case ActionSetInspectTarget:
                entity.SetData(DemoKeys.InspectTarget, command.StringValue ?? string.Empty);
                return true;

            case ActionStartFastForward:
                entity.SetData(DemoKeys.FastForwardStart, command.FloatValue);
                entity.SetData(DemoKeys.FastForwardTarget, command.FloatValue2);
                entity.SetData(DemoKeys.FastForwardProgress, 0f);
                entity.SetData(DemoKeys.FastForwardActive, true);
                entity.SetData(DemoKeys.Paused, false);
                entity.SetData(DemoKeys.Accumulator, 0f);
                return true;

            case ActionCancelFastForward:
                entity.SetData(DemoKeys.FastForwardActive, false);
                return true;

            case ActionApplyCampaignScale:
                var currentPatches = ReadInt(entity, DemoKeys.FoodPatchCount, command.IntValue);
                if (command.IntValue > currentPatches)
                {
                    var pending = ReadInt(entity, DemoKeys.PendingSourceSpawns, 0);
                    entity.SetData(DemoKeys.PendingSourceSpawns, pending + (command.IntValue - currentPatches));
                    entity.SetData(DemoKeys.FoodPatchCount, command.IntValue);
                }

                if (!string.IsNullOrEmpty(command.StringValue))
                    entity.SetData(DemoKeys.ConfigJson, command.StringValue);
                return true;

            case ActionDropFoodAt:
                return HandleDropFoodAt(entity, ctx, command);

            case ActionCullAt:
                return HandleCullAt(entity, command);

            case ActionMutateAt:
                return HandleMutateAt(entity, ctx, command);

            default:
                throw new ArgumentException($"Unknown world control action '{command.Action}'.", nameof(input));
        }
    }

    private static DemoSettings ResolveBoxSettings(ISndEntity controller) =>
        controller.TryGetData<string>(DemoKeys.ConfigJson) is { found: true, value: { Length: > 0 } cfg }
            ? WorldSimulationStrategy.ResolveCachedSettings(controller, cfg)
            : DemoSettings.Current;

    private static bool HandleDropFoodAt(ISndEntity controller, IStrategyContext ctx, WorldControlCommand command)
    {
        var previousSettings = DemoSettings.Current;
        DemoSettings.Current = ResolveBoxSettings(controller);
        try
        {
            var session = controller.OwningSession;
            var count = int.TryParse(command.StringValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
                ? Math.Clamp(parsed, 1, 100)
                : 12;
            var foodType = (FoodType)Math.Clamp(command.IntValue, 0, 2);
            var center = new NumericsVector2(command.FloatValue, command.FloatValue2);

            var foodAlive = 0;
            foreach (var candidate in session.GetEntities())
            {
                if (!candidate.IsPendingKill
                    && candidate.TryGetData<string>(DemoKeys.Kind) is { found: true, value: DemoKeys.FoodKind })
                    foodAlive++;
            }

            var pending = ReadInt(controller, DemoKeys.PendingFoodSpawns, 0);
            var freeSlots = Math.Max(0, Tuning.FoodCap - (foodAlive + pending));
            var toSpawn = Math.Min(count, freeSlots);
            if (toSpawn <= 0)
                return false;

            var seed = ReadInt(controller, DemoKeys.Seed, 1);
            var rng = PersistentRandomAdapter.CreateOrResume(session.SessionBlackboard, "world", seed);
            var nextFood = Math.Max(1, ReadInt(controller, DemoKeys.NextFoodId, 1));
            var metas = new List<SndMetaData>(toSpawn);
            for (var i = 0; i < toSpawn; i++)
            {
                var angle = rng.NextDouble() * Math.Tau;
                var radius = MathF.Sqrt((float)rng.NextDouble()) * 42f;
                var pos = WorldSimulationStrategy.ClampToPond(
                    center + new NumericsVector2(MathF.Cos((float)angle) * radius, MathF.Sin((float)angle) * radius),
                    Tuning.FoodPickupRadius);
                metas.Add(EvolutionEntityFactory.Food(
                    EvolutionEntityFactory.FoodName(nextFood++),
                    pos.X,
                    pos.Y,
                    foodType: foodType,
                    templates: ctx.Content));
            }

            controller.SetData(DemoKeys.NextFoodId, nextFood);
            controller.SetData(DemoKeys.PendingFoodSpawns, pending + metas.Count);
            ctx.EnqueueBusinessDeferred(() =>
            {
                session.SpawnMany(metas.ToArray());
                controller.SetData(
                    DemoKeys.PendingFoodSpawns,
                    Math.Max(0, ReadInt(controller, DemoKeys.PendingFoodSpawns, 0) - metas.Count));
            });
            return true;
        }
        finally
        {
            DemoSettings.Current = previousSettings;
        }
    }

    private static bool HandleCullAt(ISndEntity controller, WorldControlCommand command)
    {
        var session = controller.OwningSession;
        var target = FindNearestCreature(session, command.FloatValue, command.FloatValue2,
            MathF.Max(16f, command.IntValue));
        if (target is null)
            return false;

        session.RequestKillEntity(target.Name);
        return true;
    }

    private static bool HandleMutateAt(ISndEntity controller, IStrategyContext ctx, WorldControlCommand command)
    {
        var previousSettings = DemoSettings.Current;
        var boxSettings = ResolveBoxSettings(controller);
        DemoSettings.Current = boxSettings;
        try
        {
            var session = controller.OwningSession;
            var target = FindNearestCreature(session, command.FloatValue, command.FloatValue2,
                MathF.Max(16f, command.IntValue));
            if (target is null)
                return false;

            var creatures = 0;
            foreach (var candidate in session.GetEntities())
            {
                if (!candidate.IsPendingKill
                    && candidate.TryGetData<string>(DemoKeys.Kind) is { found: true, value: DemoKeys.CreatureKind })
                    creatures++;
            }

            var pending = ReadInt(controller, DemoKeys.PendingCreatureSpawns, 0);
            if (creatures + pending >= Tuning.PopulationCap)
                return false;

            var genomeRaw = target.TryGetData<string>(DemoKeys.BodyGenome) is { found: true, value: not null } g
                ? g.value
                : string.Empty;
            if (!CreatureGenome.TryDecode(genomeRaw, out var parentGenome) || parentGenome is null)
                return false;

            var seed = ReadInt(controller, DemoKeys.Seed, 1);
            var rng = PersistentRandomAdapter.CreateOrResume(session.SessionBlackboard, "world", seed);
            var profile = MutationProfile.ForOvergrowth(boxSettings, rng);
            var mutated = CreatureGenome.Mutate(parentGenome, profile, rng, out _);
            var phenotype = mutated.Phenotype;
            var px = target.TryGetData<float>(DemoKeys.X) is { found: true } xVal ? xVal.value : command.FloatValue;
            var py = target.TryGetData<float>(DemoKeys.Y) is { found: true } yVal ? yVal.value : command.FloatValue2;
            var pos = WorldSimulationStrategy.ClampToPond(
                new NumericsVector2(px, py) + WorldSimulationStrategy.RandomOffset(rng),
                phenotype.BodyRadius);
            var nextId = Math.Max(1, ReadInt(controller, DemoKeys.NextCreatureId, 1));
            var nextLineage = Math.Max(1, ReadInt(controller, DemoKeys.NextLineageId, 1));
            var gen = (target.TryGetData<int>(DemoKeys.Generation) is { found: true } genVal ? genVal.value : 0) + 1;
            var rootLineage = target.TryGetData<int>(DemoKeys.RootLineage) is { found: true } rootVal
                ? rootVal.value
                : nextLineage;
            var rootOriginBox = target.TryGetData<string>(DemoKeys.RootOriginBox) is { found: true, value: not null } originVal
                ? originVal.value
                : session.LevelId;
            var child = EvolutionEntityFactory.Creature(
                EvolutionEntityFactory.CreatureName(nextId),
                mutated,
                phenotype,
                pos.X,
                pos.Y,
                (float)(rng.NextDouble() * Math.Tau),
                MathF.Min(Tuning.InitialEnergy, phenotype.MaxEnergy),
                gen,
                nextLineage,
                rootLineage,
                "mutate_tool",
                0f,
                rootOriginBox,
                templates: ctx.Content);

            controller.SetData(DemoKeys.NextCreatureId, nextId + 1);
            controller.SetData(DemoKeys.NextLineageId, nextLineage + 1);
            controller.SetData(DemoKeys.PendingCreatureSpawns, pending + 1);
            ctx.EnqueueBusinessDeferred(() =>
            {
                session.SpawnMany(child);
                controller.SetData(
                    DemoKeys.PendingCreatureSpawns,
                    Math.Max(0, ReadInt(controller, DemoKeys.PendingCreatureSpawns, 0) - 1));
            });
            return true;
        }
        finally
        {
            DemoSettings.Current = previousSettings;
        }
    }

    private static ISndEntity? FindNearestCreature(
        Origo.Core.Abstractions.Lifecycle.ISessionRun session,
        float x,
        float y,
        float maxRadius)
    {
        ISndEntity? best = null;
        var bestDistSq = maxRadius * maxRadius;
        foreach (var entity in session.GetEntities())
        {
            if (entity.IsPendingKill)
                continue;
            if (entity.TryGetData<string>(DemoKeys.Kind) is not { found: true, value: DemoKeys.CreatureKind })
                continue;
            var ex = entity.TryGetData<float>(DemoKeys.X) is { found: true } xv ? xv.value : 0f;
            var ey = entity.TryGetData<float>(DemoKeys.Y) is { found: true } yv ? yv.value : 0f;
            var dx = ex - x;
            var dy = ey - y;
            var distSq = (dx * dx) + (dy * dy);
            if (distSq <= bestDistSq)
            {
                bestDistSq = distSq;
                best = entity;
            }
        }

        return best;
    }

    private static int ReadInt(ISndEntity entity, string key, int fallback) =>
        entity.TryGetData<int>(key) is { found: true } result ? result.value : fallback;

    private static WorldControlCommand ParseCommand(object? input)
    {
        if (input is WorldControlCommand direct)
            return direct;
        if (input is string json)
        {
            var parsed = JsonSerializer.Deserialize<WorldControlCommand>(json, JsonOptions);
            if (parsed is not null)
                return parsed;
        }

        throw new ArgumentException("WorldControlStrategy expects a WorldControlCommand or JSON payload.", nameof(input));
    }
}
