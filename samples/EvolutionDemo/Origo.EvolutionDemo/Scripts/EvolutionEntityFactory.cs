using System;
using System.Globalization;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;
using Origo.EvolutionDemo.Logic;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo;

/// <summary>
///     Shared metadata factories for entities that are spawned by more than one
///     strategy (controller reproduction, food sources, global overgrowth).
///     Uses Origo's template access and scene aliases so base recipes live in
///     <c>snd_templates.map</c> and <c>scene_aliases.map</c>.
/// </summary>
internal static class EvolutionEntityFactory
{
    public const string ControllerSceneAlias = "world_controller";
    public const string CreatureSceneAlias = "creature";
    public const string FoodSceneAlias = "food";
    public const string CorpseSceneAlias = "corpse";

    public const string CreatureTemplateKey = "creature";
    public const string FoodTemplateKey = "food";
    public const string CorpseTemplateKey = "corpse";
    public const string FoodSourceTemplateKey = "food_source";

    public static string CreatureName(int id) =>
        string.Create(CultureInfo.InvariantCulture, $"creature_{id:000000}");

    public static string FoodName(int id) =>
        string.Create(CultureInfo.InvariantCulture, $"food_{id:000000}");

    public static string CorpseName(int id) =>
        string.Create(CultureInfo.InvariantCulture, $"corpse_{id:000000}");

    /// <summary>Creates a data-only world controller for an ecology box.</summary>
    public static SndMetaData Controller(int seed) =>
        new SndMetaFluentBuilder(DemoEntry.ControllerName)
            .SetNode("main", ControllerSceneAlias)
            .AddLifecycleStrategy("evolution.world")
            .AddLifecycleStrategy("evolution.overgrowth")
            .AddActiveStrategy(WorldControlStrategy.StrategyId)
            .SetString(DemoKeys.Kind, DemoKeys.ControllerKind)
            .SetString(DemoKeys.Phase, DemoKeys.PhaseStarting)
            .SetInt(DemoKeys.Seed, seed)
            .SetData(DemoKeys.GameplayProgressionKey.Name, new GameplayProgressionSnapshot { Mode = GameplayMode.Profile })
            .SetBool(DemoKeys.Paused, false)
            .SetBool(DemoKeys.Initialized, false)
            .Build();

    public static SndMetaData Creature(
        string name,
        Origo.EvolutionDemo.Logic.CreatureGenome genome,
        Origo.EvolutionDemo.Logic.BodyPhenotype phenotype,
        float x,
        float y,
        float heading,
        float energy,
        int generation,
        int lineage,
        int rootLineage,
        string spawnOrigin,
        float cooldown,
        string rootOriginBox = "",
        IStrategyContentReadAccess? templates = null)
    {
        var builder = templates is not null
            ? SndMetaFluentBuilder.From(templates.CloneTemplate(CreatureTemplateKey, name))
            : new SndMetaFluentBuilder(name)
                .SetNode("main", CreatureSceneAlias)
                .SetString(DemoKeys.Kind, DemoKeys.CreatureKind)
                .SetFloat(DemoKeys.Drive, 0.2f)
                .SetFloat(DemoKeys.Turn, 0f)
                .SetFloat(DemoKeys.SpikeDrive, 0f)
                .SetFloat(DemoKeys.Aim, 0f)
                .SetFloat(DemoKeys.SprintDrive, 0f)
                .SetFloat(DemoKeys.SpikeCooldown, 0f)
                .SetFloat(DemoKeys.SpikeFlash, -1f)
                .SetFloat(DemoKeys.SpikeEndX, 0f)
                .SetFloat(DemoKeys.SpikeEndY, 0f)
                .SetString(DemoKeys.SpikeFan, string.Empty)
                .SetFloat(DemoKeys.Age, 0f)
                .SetInt(DemoKeys.Children, 0)
                .SetInt(DemoKeys.Kills, 0)
                .SetInt(DemoKeys.CreatureCorpseMeals, 0)
                .SetInt(DemoKeys.CreatureSoftMeals, 0)
                .SetInt(DemoKeys.CreatureToughMeals, 0)
                .SetInt(DemoKeys.CreatureToxicMeals, 0)
                .SetString(DemoKeys.Sensors, "0,0,0,0,0,0,0,0,0,0,0,0")
                .SetString(DemoKeys.Outputs, "M 0.00 / T 0.00 / S 0.00 / A 0.00");

        return builder
            .SetString(DemoKeys.BodyGenome, genome.SerializedBody)
            .SetFloat(DemoKeys.BodyRadius, phenotype.BodyRadius)
            .SetFloat(DemoKeys.FoodPickupRadius, phenotype.FoodPickupRadius)
            .SetFloat(DemoKeys.MaxEnergy, phenotype.MaxEnergy)
            .SetFloat(DemoKeys.MoveSpeed, phenotype.MoveSpeed)
            .SetFloat(DemoKeys.TurnSpeed, phenotype.TurnSpeed)
            .SetFloat(DemoKeys.SenseRange, phenotype.SenseRange)
            .SetFloat(DemoKeys.SpikeRadius, phenotype.SpikeRadius)
            .SetFloat(DemoKeys.BasalMetabolism, phenotype.BasalMetabolism)
            .SetFloat(DemoKeys.MaxAge, phenotype.MaxAge)
            .SetInt(DemoKeys.OrganMask, phenotype.OrganMask)
            .SetInt(DemoKeys.SpikeCount, phenotype.SpikeCount)
            .SetFloat(DemoKeys.SpikeSpread, phenotype.SpikeSpreadRadians)
            .SetFloat(DemoKeys.SpikeJitter, phenotype.SpikeJitterRadians)
            .SetFloat(DemoKeys.X, x)
            .SetFloat(DemoKeys.Y, y)
            .SetFloat(DemoKeys.Heading, heading)
            .SetFloat(DemoKeys.PrevX, x)
            .SetFloat(DemoKeys.PrevY, y)
            .SetFloat(DemoKeys.PrevHeading, heading)
            .SetFloat(DemoKeys.Energy, energy)
            .SetInt(DemoKeys.Generation, generation)
            .SetInt(DemoKeys.Lineage, lineage)
            .SetInt(DemoKeys.RootLineage, rootLineage)
            .SetString(DemoKeys.SpawnOrigin, spawnOrigin)
            .SetString(DemoKeys.RootOriginBox, rootOriginBox)
            .SetFloat(DemoKeys.ReproCooldown, cooldown)
            .Build();
    }

    public static SndMetaData CorpseFood(string name, float x, float y, IStrategyContentReadAccess? templates = null) =>
        Food(name, x, y, fromCorpse: true, templates: templates);

    public static SndMetaData Food(
        string name,
        float x,
        float y,
        bool fromCorpse = false,
        FoodType foodType = FoodType.Soft,
        IStrategyContentReadAccess? templates = null)
    {
        var food = templates is not null
            ? SndMetaFluentBuilder.From(templates.CloneTemplate(FoodTemplateKey, name))
            : new SndMetaFluentBuilder(name)
                .SetNode("main", FoodSceneAlias)
                .SetString(DemoKeys.Kind, DemoKeys.FoodKind);

        food.SetInt(DemoKeys.FoodType, (int)foodType)
            .SetFloat(DemoKeys.X, x)
            .SetFloat(DemoKeys.Y, y);
        if (fromCorpse)
            food.SetBool(DemoKeys.FoodFromCorpse, true);
        return food.Build();
    }

    public static SndMetaData Corpse(
        string name,
        float x,
        float y,
        int foodRemaining,
        float intervalSeconds,
        IStrategyContentReadAccess? templates = null)
    {
        var corpse = templates is not null
            ? SndMetaFluentBuilder.From(templates.CloneTemplate(CorpseTemplateKey, name))
            : new SndMetaFluentBuilder(name)
                .SetNode("main", CorpseSceneAlias)
                .SetString(DemoKeys.Kind, DemoKeys.CorpseKind)
                .SetFloat(DemoKeys.CorpseTimer, 0f);

        return corpse
            .SetFloat(DemoKeys.X, x)
            .SetFloat(DemoKeys.Y, y)
            .SetInt(DemoKeys.CorpseFoodRemaining, foodRemaining)
            .SetInt(DemoKeys.CorpseFoodTotal, foodRemaining)
            .SetFloat(DemoKeys.CorpseInterval, intervalSeconds)
            .Build();
    }

    public static SndMetaData FoodSource(
        string name,
        int patchIndex,
        int patchCount,
        int seed,
        float? x = null,
        float? y = null,
        IStrategyContentReadAccess? templates = null)
    {
        var builder = templates is not null
            ? SndMetaFluentBuilder.From(templates.CloneTemplate(FoodSourceTemplateKey, name))
            : new SndMetaFluentBuilder(name)
                .SetNode("main", FoodSceneAlias)
                .SetString(DemoKeys.Kind, DemoKeys.FoodSourceKind)
                .AddLifecycleStrategy("evolution.foodsource");

        builder
            .SetInt(DemoKeys.PatchIndex, patchIndex)
            .SetInt(DemoKeys.PatchCount, Math.Max(patchCount, patchIndex + 1))
            .SetInt(DemoKeys.Seed, seed);
        if (x is { } px)
            builder.SetFloat(DemoKeys.X, px);
        if (y is { } py)
            builder.SetFloat(DemoKeys.Y, py);
        return builder.Build();
    }
}
