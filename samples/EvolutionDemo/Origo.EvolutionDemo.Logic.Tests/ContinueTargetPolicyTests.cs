using System;
using Origo.EvolutionDemo.Logic.Gameplay;
using Xunit;

namespace Origo.EvolutionDemo.Logic.Tests;

public class ContinueTargetPolicyTests
{
    private const string Auto = "auto";
    private const string CheckpointPrefix = "iterate_";

    private static ContinueTargetCandidate C(string id, string? utc = null) => new(id, utc);

    [Fact]
    public void Pick_Empty_ReturnsNull()
    {
        Assert.Null(ContinueTargetPolicy.Pick([], Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_PrefersAutosave_EvenWhenAnotherSaveIsNewer()
    {
        var saves = new[]
        {
            C(Auto, "2026-12-05T10:01:00Z"),
            C("slot_1", "2026-12-05T10:05:00Z"),
        };

        Assert.Equal(Auto, ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_NewestNonCheckpoint_ByExactTime_NotListOrder()
    {
        // ListSavesWithMetaData is ordinal-sorted: slot_1 precedes slot_3.
        // An order-based pick would return the older slot_3.
        var saves = new[]
        {
            C("slot_1", "2026-12-05T10:05:00Z"),
            C("slot_3", "2026-12-05T10:01:00Z"),
        };

        Assert.Equal("slot_1", ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_NonCheckpointClass_PreferredOverTimedCheckpoint()
    {
        var saves = new[]
        {
            C("iterate_120", "2026-12-05T10:02:00Z"),
            C("slot_b"),
        };

        Assert.Equal("slot_b", ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_NonCheckpointWins_EvenWhenCheckpointIsNewer()
    {
        var saves = new[]
        {
            C("iterate_120", "2026-12-05T10:02:00Z"),
            C("slot_b", "2026-12-05T10:01:00Z"),
        };

        Assert.Equal("slot_b", ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_MixedTimedAndLegacy_PrefersTimedCandidate()
    {
        var saves = new[]
        {
            C("slot_1", "2026-12-05T10:01:00Z"),
            C("slot_3"),
        };

        Assert.Equal("slot_1", ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_CheckpointOnly_NewestByExactTime_ActualListOrder()
    {
        // Ordinal order puts iterate_120 before iterate_60.
        var saves = new[]
        {
            C("iterate_120", "2026-12-05T10:02:00Z"),
            C("iterate_60", "2026-12-05T10:01:00Z"),
        };

        Assert.Equal("iterate_120", ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_LegacyWithoutTime_FallsBackToLastInList()
    {
        var saves = new[] { C("iterate_60"), C("slot_b") };

        Assert.Equal("slot_b", ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_LegacyNonCheckpoint_TwoEntries_FallsBackToLastInList()
    {
        var saves = new[] { C("slot_a"), C("slot_b") };

        Assert.Equal("slot_b", ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_CheckpointOnlyLegacy_PrefersHighestNumberedCheckpoint()
    {
        var saves = new[] { C("iterate_120"), C("iterate_60") };

        Assert.Equal("iterate_120", ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_LegacyMixedCheckpointIds_PrefersHighestNumeric()
    {
        var saves = new[] { C("iterate_final"), C("iterate_120"), C("iterate_60") };

        Assert.Equal("iterate_120", ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_LegacyNonNumericCheckpoints_FallsBackToLastInList()
    {
        var saves = new[] { C("iterate_final"), C("iterate_alpha") };

        Assert.Equal("iterate_alpha", ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_InvalidSavedUtc_FallsBackToLastInClass()
    {
        var saves = new[] { C("slot_1", "not-a-date"), C("slot_3") };

        Assert.Equal("slot_3", ContinueTargetPolicy.Pick(saves, Auto, CheckpointPrefix));
    }

    [Fact]
    public void Pick_Throws_OnNullSaves()
    {
        Assert.Throws<ArgumentNullException>(
            () => ContinueTargetPolicy.Pick(null!, Auto, CheckpointPrefix));
    }
}
