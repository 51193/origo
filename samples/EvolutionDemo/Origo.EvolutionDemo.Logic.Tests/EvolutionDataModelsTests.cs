using System;
using System.Collections.Immutable;
using Origo.Core.DataSource;
using Origo.Core.Serialization;
using Origo.Core.Snd.Metadata;
using Origo.EvolutionDemo.Logic;
using Origo.EvolutionDemo.Logic.Gameplay;
using Xunit;

namespace Origo.EvolutionDemo.Logic.Tests;

public sealed class EvolutionDataModelsTests
{
    [Fact]
    public void SndDataModelRegistration_RoundTripsGameplayBoxAndWorldSettingsModels()
    {
        var typeMapping = new TypeStringMapping();
        var registry = new DataSourceConverterRegistry();
        SndDataModelRegistration.RegisterFromAssembly(
            typeof(GameplayProgressionSnapshot).Assembly,
            typeMapping,
            registry);

        var progression = new GameplayProgressionSnapshot
        {
            Points = 123_456_789_012L,
            UnlockedIds = ["unlock.core", "unlock.enrichment", "unlock.predation"],
            CompletedMilestones = ["milestone.first_birth", "milestone.generation_5"],
            LifetimeSeconds = 12_345.6789d,
            Mode = GameplayMode.Campaign
        };
        var restoredProgression = RoundTrip(registry, progression);
        Assert.Equal(progression, restoredProgression);
        Assert.Equal(123_456_789_012L, restoredProgression.Points);
        Assert.Equal(12_345.6789d, restoredProgression.LifetimeSeconds, 9);

        var boxProfile = new BoxProfileSnapshot
        {
            BoxId = "box_meadow",
            ProfileId = "profile_default",
            UnlockIds = ["unlock.core", "unlock.predation"],
            Seed = 20261101,
            RootBase = 4000
        };
        var restoredBoxProfile = RoundTrip(registry, boxProfile);
        Assert.Equal(boxProfile, restoredBoxProfile);

        var draft = DemoSettings.Defaults();
        draft.PondRadius = 4_200f;
        draft.FoodPatchRadius = 320f;
        draft.FoodPatchCount = 9;
        draft.CollisionEnabled = true;
        draft.DefaultMutationRate = 0.042d;
        draft.Normalize();

        var settingsModel = WorldSettingsModel.FromSettings(draft);
        var restoredModel = RoundTrip(registry, settingsModel);
        Assert.Equal(settingsModel, restoredModel);

        var restoredDraft = restoredModel.ToSettings();
        Assert.Equal(4_200f, restoredDraft.PondRadius);
        Assert.Equal(320f, restoredDraft.FoodPatchRadius);
        Assert.Equal(9, restoredDraft.FoodPatchCount);
        Assert.True(restoredDraft.CollisionEnabled);
        Assert.Equal(0.042d, restoredDraft.DefaultMutationRate, 9);
    }

    private static T RoundTrip<T>(DataSourceConverterRegistry registry, T value)
    {
        using var node = registry.Write(value);
        return registry.Read<T>(node);
    }
}
