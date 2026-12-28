using System;
using System.Collections.Immutable;
using Origo.Core.Snd.Metadata;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo.Logic;

/// <summary>
///     Immutable, source-generated persistence snapshot for Evolution Demo
///     campaign/sandbox progression stored on the SND world controller.
/// </summary>
[SndDataModel("evo.gameplay_progression")]
public sealed partial record GameplayProgressionSnapshot
{
    public long Points { get; init; }
    public ImmutableArray<string> UnlockedIds { get; init; } = [];
    public ImmutableArray<string> CompletedMilestones { get; init; } = [];
    public double LifetimeSeconds { get; init; }
    public GameplayMode Mode { get; init; } = GameplayMode.Sandbox;
}

/// <summary>
///     Immutable, source-generated box identity and unlock profile persisted on
///     each box's session blackboard and mirrored on its world controller.
/// </summary>
[SndDataModel("evo.box_profile")]
public sealed partial record BoxProfileSnapshot
{
    public string BoxId { get; init; } = string.Empty;
    public string ProfileId { get; init; } = string.Empty;
    public ImmutableArray<string> UnlockIds { get; init; } = [];
    public int Seed { get; init; }
    public int RootBase { get; init; }
}

/// <summary>
///     Immutable, source-generated world configuration persisted on each box's
///     world controller under <c>world.config</c>. Mutable UI drafts live in
///     <see cref="DemoSettings" /> and convert at the settings boundary.
/// </summary>
[SndDataModel("evo.world_settings")]
public sealed partial record WorldSettingsModel
{
    // World / population.
    public float PondRadius { get; init; } = 10_000f;
    public int InitialPopulation { get; init; } = 900;
    public int PopulationCap { get; init; } = 2_500;
    public int InitialFood { get; init; } = 2_000;
    public int FoodCap { get; init; } = 6_000;
    public float FoodPerSecond { get; init; } = 250f;
    public float BodyRadius { get; init; } = 5f;
    public float CreatureSpeed { get; init; } = 55f;
    public float TurnSpeed { get; init; } = 2.8f;
    public float SenseRange { get; init; } = 120f;
    public float FoodPickupRadius { get; init; } = 14f;
    public float SenseHalfAngle { get; init; } = MathF.PI / 3f;
    public float OscillatorPeriodSeconds { get; init; } = 6f;
    public float DriveThreshold { get; init; } = 0.15f;
    public float SimulationTickSeconds { get; init; } = 0.1f;
    public int AiUpdateBatch { get; init; } = 600;
    public float MaxCatchUpStepsPerFrame { get; init; } = 40f;
    public float IterateCheckpointIntervalSeconds { get; init; }

    // Energy / reproduction.
    public float InitialEnergy { get; init; } = 78f;
    public float FoodEnergy { get; init; } = 18f;
    public float ToughFoodEnergy { get; init; } = 25f;
    public float ToxicFoodEnergy { get; init; } = 26f;
    public float ToughFoodShare { get; init; } = 0.40f;
    public float ToxicFoodShare { get; init; } = 0.40f;
    public float BaseMetabolismPerSecond { get; init; } = 0.55f;
    public float MoveEnergyPerSecond { get; init; } = 1.1f;
    public float SprintSurchargeFraction { get; init; } = 2.5f;
    public float OrganUpkeepPerSecond { get; init; } = 0.06f;
    public float ArmorSpeedMultiplier { get; init; } = 0.90f;
    public float GenomeMaintenanceScale { get; init; } = 0.01f;
    public float TurnEnergyPerSecond { get; init; } = 0.2f;
    public float ReproductionEnergy { get; init; } = 140f;
    public float ReproductionParentCost { get; init; } = 70f;
    public float ReproductionChildEnergy { get; init; } = 30f;
    public float ReproductionCooldownSeconds { get; init; } = 10f;
    public float MaxAgeSeconds { get; init; } = 300f;
    public double DefaultMutationRate { get; init; } = 0.015d;
    public double BodyMutationRate { get; init; } = 0.015d;
    public double BrainMutationRate { get; init; } = 0.003d;
    public double BodyLengthMutationRate { get; init; } = 0.005d;
    public int LineageMutationThreshold { get; init; } = 2;

    // Spike.
    public float SpikeThreshold { get; init; } = 0.05f;
    public float SpikeEnergyCost { get; init; } = 3f;
    public float SpikePerPelletCost { get; init; } = 1f;
    public float SpikeCooldownPerExtraPellet { get; init; } = 0.10f;
    public float SpikeEnergyPerUnit { get; init; } = 0.04f;
    public float SpikeAimHalfAngleRadians { get; init; } = MathF.PI / 3f;
    public float SpikeBeamRadius { get; init; } = 32f;
    public float SpikeDamageFraction { get; init; } = 0.50f;
    public float SpikeKillStealFraction { get; init; } = 0.50f;
    public float SpikeArmorDamageMultiplier { get; init; } = 0.40f;
    public float SpikeRadius { get; init; } = 48f;
    public float SpikeCooldownSeconds { get; init; } = 1.5f;

    // Collision / bloom / feeding.
    public bool CollisionEnabled { get; init; }
    public int CollisionIterations { get; init; } = 2;
    public bool EarlyFoodBloomEnabled { get; init; }
    public float EarlyFoodBonus { get; init; } = 500f;
    public float EarlyFoodRampSeconds { get; init; } = 180f;
    public float EarlyFoodSpawnBonus { get; init; } = 50f;
    public int StartupFoodPerFounder { get; init; } = 1;
    public int DeathFoodCount { get; init; } = 2;
    public float CarcassFoodIntervalSeconds { get; init; } = 1.25f;
    public int FeedFoodCount { get; init; } = 40;
    public float FeedCooldownSeconds { get; init; } = 5f;

    // Food patches / adaptive sources.
    public int FoodPatchCount { get; init; } = 16;
    public float FoodPatchRadius { get; init; } = 900f;
    public float FoodPatchFalloff { get; init; } = 0.55f;
    public int FoodPatchLocalCapacity { get; init; } = 240;
    public int FoodPatchLayoutVersion { get; init; } = 2;

    // Body-gene phenotype ranges.
    public float BodyRadiusBase { get; init; } = 5f;
    public float FoodPickupPadding { get; init; } = 9f;
    public float BodySizeMin { get; init; } = 0.65f;
    public float BodySizeMax { get; init; } = 1.8f;
    public float BodySpeedMin { get; init; } = 30f;
    public float BodySpeedMax { get; init; } = 90f;
    public float BodyTurnMin { get; init; } = 1.5f;
    public float BodyTurnMax { get; init; } = 4.5f;
    public float BodySenseMin { get; init; } = 60f;
    public float BodySenseMax { get; init; } = 260f;
    public float BodySpikeMin { get; init; } = 20f;
    public float BodySpikeMax { get; init; } = 120f;
    public float BodyMetabolismMin { get; init; } = 0.55f;
    public float BodyMetabolismMax { get; init; } = 1.6f;
    public float BodyAgeMin { get; init; } = 120f;
    public float BodyAgeMax { get; init; } = 600f;
    public float BodyMaxEnergyBase { get; init; } = 120f;
    public float BodyMaxEnergyPerSize { get; init; } = 80f;
    public float FoodSourceScanIntervalSeconds { get; init; } = 1f;
    public float FoodSourceSpawnIntervalSeconds { get; init; } = 0.5f;
    public int FoodSourceSpawnBurst { get; init; } = 8;
    public float FoodSourceWalkIntervalSeconds { get; init; } = 0.5f;
    public float FoodSourceWalkSpeedMin { get; init; } = 4f;
    public float FoodSourceWalkSpeedMax { get; init; } = 16f;
    public float FoodSourceWalkTurnRadians { get; init; } = 0.55f;
    public float FoodSourceCyclePeriodMin { get; init; } = 90f;
    public float FoodSourceCyclePeriodMax { get; init; } = 240f;
    public float FoodSourceCycleLowMin { get; init; } = 0.05f;
    public float FoodSourceCycleLowMax { get; init; } = 0.35f;
    public float FoodSourceCycleHighMin { get; init; } = 1.4f;
    public float FoodSourceCycleHighMax { get; init; } = 2.5f;

    // Global overgrowth / mutation pressure.
    public bool OvergrowthEnabled { get; init; } = true;
    public float OvergrowthScanIntervalSeconds { get; init; } = 8f;
    public float OvergrowthCellSize { get; init; } = 1_000f;
    public int OvergrowthFoodThreshold { get; init; } = 70;
    public double OvergrowthMutationRate { get; init; } = 0.25d;
    public int OvergrowthFoodCost { get; init; } = 28;
    public float OvergrowthChildEnergy { get; init; } = 55f;

    /// <summary>Converts a mutable <see cref="DemoSettings" /> instance into an immutable model.</summary>
    public static WorldSettingsModel FromSettings(DemoSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new WorldSettingsModel
        {
            PondRadius = settings.PondRadius,
            InitialPopulation = settings.InitialPopulation,
            PopulationCap = settings.PopulationCap,
            InitialFood = settings.InitialFood,
            FoodCap = settings.FoodCap,
            FoodPerSecond = settings.FoodPerSecond,
            BodyRadius = settings.BodyRadius,
            CreatureSpeed = settings.CreatureSpeed,
            TurnSpeed = settings.TurnSpeed,
            SenseRange = settings.SenseRange,
            FoodPickupRadius = settings.FoodPickupRadius,
            SenseHalfAngle = settings.SenseHalfAngle,
            OscillatorPeriodSeconds = settings.OscillatorPeriodSeconds,
            DriveThreshold = settings.DriveThreshold,
            SimulationTickSeconds = settings.SimulationTickSeconds,
            AiUpdateBatch = settings.AiUpdateBatch,
            MaxCatchUpStepsPerFrame = settings.MaxCatchUpStepsPerFrame,
            IterateCheckpointIntervalSeconds = settings.IterateCheckpointIntervalSeconds,
            InitialEnergy = settings.InitialEnergy,
            FoodEnergy = settings.FoodEnergy,
            ToughFoodEnergy = settings.ToughFoodEnergy,
            ToxicFoodEnergy = settings.ToxicFoodEnergy,
            ToughFoodShare = settings.ToughFoodShare,
            ToxicFoodShare = settings.ToxicFoodShare,
            BaseMetabolismPerSecond = settings.BaseMetabolismPerSecond,
            MoveEnergyPerSecond = settings.MoveEnergyPerSecond,
            SprintSurchargeFraction = settings.SprintSurchargeFraction,
            OrganUpkeepPerSecond = settings.OrganUpkeepPerSecond,
            ArmorSpeedMultiplier = settings.ArmorSpeedMultiplier,
            GenomeMaintenanceScale = settings.GenomeMaintenanceScale,
            TurnEnergyPerSecond = settings.TurnEnergyPerSecond,
            ReproductionEnergy = settings.ReproductionEnergy,
            ReproductionParentCost = settings.ReproductionParentCost,
            ReproductionChildEnergy = settings.ReproductionChildEnergy,
            ReproductionCooldownSeconds = settings.ReproductionCooldownSeconds,
            MaxAgeSeconds = settings.MaxAgeSeconds,
            DefaultMutationRate = settings.DefaultMutationRate,
            BodyMutationRate = settings.BodyMutationRate,
            BrainMutationRate = settings.BrainMutationRate,
            BodyLengthMutationRate = settings.BodyLengthMutationRate,
            LineageMutationThreshold = settings.LineageMutationThreshold,
            SpikeThreshold = settings.SpikeThreshold,
            SpikeEnergyCost = settings.SpikeEnergyCost,
            SpikePerPelletCost = settings.SpikePerPelletCost,
            SpikeCooldownPerExtraPellet = settings.SpikeCooldownPerExtraPellet,
            SpikeEnergyPerUnit = settings.SpikeEnergyPerUnit,
            SpikeAimHalfAngleRadians = settings.SpikeAimHalfAngleRadians,
            SpikeBeamRadius = settings.SpikeBeamRadius,
            SpikeDamageFraction = settings.SpikeDamageFraction,
            SpikeKillStealFraction = settings.SpikeKillStealFraction,
            SpikeArmorDamageMultiplier = settings.SpikeArmorDamageMultiplier,
            SpikeRadius = settings.SpikeRadius,
            SpikeCooldownSeconds = settings.SpikeCooldownSeconds,
            CollisionEnabled = settings.CollisionEnabled,
            CollisionIterations = settings.CollisionIterations,
            EarlyFoodBloomEnabled = settings.EarlyFoodBloomEnabled,
            EarlyFoodBonus = settings.EarlyFoodBonus,
            EarlyFoodRampSeconds = settings.EarlyFoodRampSeconds,
            EarlyFoodSpawnBonus = settings.EarlyFoodSpawnBonus,
            StartupFoodPerFounder = settings.StartupFoodPerFounder,
            DeathFoodCount = settings.DeathFoodCount,
            CarcassFoodIntervalSeconds = settings.CarcassFoodIntervalSeconds,
            FeedFoodCount = settings.FeedFoodCount,
            FeedCooldownSeconds = settings.FeedCooldownSeconds,
            FoodPatchCount = settings.FoodPatchCount,
            FoodPatchRadius = settings.FoodPatchRadius,
            FoodPatchFalloff = settings.FoodPatchFalloff,
            FoodPatchLocalCapacity = settings.FoodPatchLocalCapacity,
            FoodPatchLayoutVersion = settings.FoodPatchLayoutVersion,
            BodyRadiusBase = settings.BodyRadiusBase,
            FoodPickupPadding = settings.FoodPickupPadding,
            BodySizeMin = settings.BodySizeMin,
            BodySizeMax = settings.BodySizeMax,
            BodySpeedMin = settings.BodySpeedMin,
            BodySpeedMax = settings.BodySpeedMax,
            BodyTurnMin = settings.BodyTurnMin,
            BodyTurnMax = settings.BodyTurnMax,
            BodySenseMin = settings.BodySenseMin,
            BodySenseMax = settings.BodySenseMax,
            BodySpikeMin = settings.BodySpikeMin,
            BodySpikeMax = settings.BodySpikeMax,
            BodyMetabolismMin = settings.BodyMetabolismMin,
            BodyMetabolismMax = settings.BodyMetabolismMax,
            BodyAgeMin = settings.BodyAgeMin,
            BodyAgeMax = settings.BodyAgeMax,
            BodyMaxEnergyBase = settings.BodyMaxEnergyBase,
            BodyMaxEnergyPerSize = settings.BodyMaxEnergyPerSize,
            FoodSourceScanIntervalSeconds = settings.FoodSourceScanIntervalSeconds,
            FoodSourceSpawnIntervalSeconds = settings.FoodSourceSpawnIntervalSeconds,
            FoodSourceSpawnBurst = settings.FoodSourceSpawnBurst,
            FoodSourceWalkIntervalSeconds = settings.FoodSourceWalkIntervalSeconds,
            FoodSourceWalkSpeedMin = settings.FoodSourceWalkSpeedMin,
            FoodSourceWalkSpeedMax = settings.FoodSourceWalkSpeedMax,
            FoodSourceWalkTurnRadians = settings.FoodSourceWalkTurnRadians,
            FoodSourceCyclePeriodMin = settings.FoodSourceCyclePeriodMin,
            FoodSourceCyclePeriodMax = settings.FoodSourceCyclePeriodMax,
            FoodSourceCycleLowMin = settings.FoodSourceCycleLowMin,
            FoodSourceCycleLowMax = settings.FoodSourceCycleLowMax,
            FoodSourceCycleHighMin = settings.FoodSourceCycleHighMin,
            FoodSourceCycleHighMax = settings.FoodSourceCycleHighMax,
            OvergrowthEnabled = settings.OvergrowthEnabled,
            OvergrowthScanIntervalSeconds = settings.OvergrowthScanIntervalSeconds,
            OvergrowthCellSize = settings.OvergrowthCellSize,
            OvergrowthFoodThreshold = settings.OvergrowthFoodThreshold,
            OvergrowthMutationRate = settings.OvergrowthMutationRate,
            OvergrowthFoodCost = settings.OvergrowthFoodCost,
            OvergrowthChildEnergy = settings.OvergrowthChildEnergy
        };
    }

    /// <summary>Materializes a normalized mutable <see cref="DemoSettings" /> instance.</summary>
    public DemoSettings ToSettings()
    {
        var settings = new DemoSettings
        {
            PondRadius = PondRadius,
            InitialPopulation = InitialPopulation,
            PopulationCap = PopulationCap,
            InitialFood = InitialFood,
            FoodCap = FoodCap,
            FoodPerSecond = FoodPerSecond,
            BodyRadius = BodyRadius,
            CreatureSpeed = CreatureSpeed,
            TurnSpeed = TurnSpeed,
            SenseRange = SenseRange,
            FoodPickupRadius = FoodPickupRadius,
            SenseHalfAngle = SenseHalfAngle,
            OscillatorPeriodSeconds = OscillatorPeriodSeconds,
            DriveThreshold = DriveThreshold,
            SimulationTickSeconds = SimulationTickSeconds,
            AiUpdateBatch = AiUpdateBatch,
            MaxCatchUpStepsPerFrame = MaxCatchUpStepsPerFrame,
            IterateCheckpointIntervalSeconds = IterateCheckpointIntervalSeconds,
            InitialEnergy = InitialEnergy,
            FoodEnergy = FoodEnergy,
            ToughFoodEnergy = ToughFoodEnergy,
            ToxicFoodEnergy = ToxicFoodEnergy,
            ToughFoodShare = ToughFoodShare,
            ToxicFoodShare = ToxicFoodShare,
            BaseMetabolismPerSecond = BaseMetabolismPerSecond,
            MoveEnergyPerSecond = MoveEnergyPerSecond,
            SprintSurchargeFraction = SprintSurchargeFraction,
            OrganUpkeepPerSecond = OrganUpkeepPerSecond,
            ArmorSpeedMultiplier = ArmorSpeedMultiplier,
            GenomeMaintenanceScale = GenomeMaintenanceScale,
            TurnEnergyPerSecond = TurnEnergyPerSecond,
            ReproductionEnergy = ReproductionEnergy,
            ReproductionParentCost = ReproductionParentCost,
            ReproductionChildEnergy = ReproductionChildEnergy,
            ReproductionCooldownSeconds = ReproductionCooldownSeconds,
            MaxAgeSeconds = MaxAgeSeconds,
            DefaultMutationRate = DefaultMutationRate,
            BodyMutationRate = BodyMutationRate,
            BrainMutationRate = BrainMutationRate,
            BodyLengthMutationRate = BodyLengthMutationRate,
            LineageMutationThreshold = LineageMutationThreshold,
            SpikeThreshold = SpikeThreshold,
            SpikeEnergyCost = SpikeEnergyCost,
            SpikePerPelletCost = SpikePerPelletCost,
            SpikeCooldownPerExtraPellet = SpikeCooldownPerExtraPellet,
            SpikeEnergyPerUnit = SpikeEnergyPerUnit,
            SpikeAimHalfAngleRadians = SpikeAimHalfAngleRadians,
            SpikeBeamRadius = SpikeBeamRadius,
            SpikeDamageFraction = SpikeDamageFraction,
            SpikeKillStealFraction = SpikeKillStealFraction,
            SpikeArmorDamageMultiplier = SpikeArmorDamageMultiplier,
            SpikeRadius = SpikeRadius,
            SpikeCooldownSeconds = SpikeCooldownSeconds,
            CollisionEnabled = CollisionEnabled,
            CollisionIterations = CollisionIterations,
            EarlyFoodBloomEnabled = EarlyFoodBloomEnabled,
            EarlyFoodBonus = EarlyFoodBonus,
            EarlyFoodRampSeconds = EarlyFoodRampSeconds,
            EarlyFoodSpawnBonus = EarlyFoodSpawnBonus,
            StartupFoodPerFounder = StartupFoodPerFounder,
            DeathFoodCount = DeathFoodCount,
            CarcassFoodIntervalSeconds = CarcassFoodIntervalSeconds,
            FeedFoodCount = FeedFoodCount,
            FeedCooldownSeconds = FeedCooldownSeconds,
            FoodPatchCount = FoodPatchCount,
            FoodPatchRadius = FoodPatchRadius,
            FoodPatchFalloff = FoodPatchFalloff,
            FoodPatchLocalCapacity = FoodPatchLocalCapacity,
            FoodPatchLayoutVersion = FoodPatchLayoutVersion,
            BodyRadiusBase = BodyRadiusBase,
            FoodPickupPadding = FoodPickupPadding,
            BodySizeMin = BodySizeMin,
            BodySizeMax = BodySizeMax,
            BodySpeedMin = BodySpeedMin,
            BodySpeedMax = BodySpeedMax,
            BodyTurnMin = BodyTurnMin,
            BodyTurnMax = BodyTurnMax,
            BodySenseMin = BodySenseMin,
            BodySenseMax = BodySenseMax,
            BodySpikeMin = BodySpikeMin,
            BodySpikeMax = BodySpikeMax,
            BodyMetabolismMin = BodyMetabolismMin,
            BodyMetabolismMax = BodyMetabolismMax,
            BodyAgeMin = BodyAgeMin,
            BodyAgeMax = BodyAgeMax,
            BodyMaxEnergyBase = BodyMaxEnergyBase,
            BodyMaxEnergyPerSize = BodyMaxEnergyPerSize,
            FoodSourceScanIntervalSeconds = FoodSourceScanIntervalSeconds,
            FoodSourceSpawnIntervalSeconds = FoodSourceSpawnIntervalSeconds,
            FoodSourceSpawnBurst = FoodSourceSpawnBurst,
            FoodSourceWalkIntervalSeconds = FoodSourceWalkIntervalSeconds,
            FoodSourceWalkSpeedMin = FoodSourceWalkSpeedMin,
            FoodSourceWalkSpeedMax = FoodSourceWalkSpeedMax,
            FoodSourceWalkTurnRadians = FoodSourceWalkTurnRadians,
            FoodSourceCyclePeriodMin = FoodSourceCyclePeriodMin,
            FoodSourceCyclePeriodMax = FoodSourceCyclePeriodMax,
            FoodSourceCycleLowMin = FoodSourceCycleLowMin,
            FoodSourceCycleLowMax = FoodSourceCycleLowMax,
            FoodSourceCycleHighMin = FoodSourceCycleHighMin,
            FoodSourceCycleHighMax = FoodSourceCycleHighMax,
            OvergrowthEnabled = OvergrowthEnabled,
            OvergrowthScanIntervalSeconds = OvergrowthScanIntervalSeconds,
            OvergrowthCellSize = OvergrowthCellSize,
            OvergrowthFoodThreshold = OvergrowthFoodThreshold,
            OvergrowthMutationRate = OvergrowthMutationRate,
            OvergrowthFoodCost = OvergrowthFoodCost,
            OvergrowthChildEnergy = OvergrowthChildEnergy
        };
        if (settings.FoodPatchLayoutVersion < 2)
        {
            settings.FoodPatchRadius = 900f;
            settings.FoodPatchFalloff = 0.55f;
            settings.FoodPatchLocalCapacity = 300;
            settings.FoodPatchLayoutVersion = 2;
        }

        settings.Normalize();
        return settings;
    }
}
