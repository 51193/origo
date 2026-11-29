using System;
using Origo.EvolutionDemo.Logic.Gameplay;
using Xunit;

namespace Origo.EvolutionDemo.Logic.Tests;

public sealed class GameplayProfileStoreTests
{
    private sealed class MemoryProfileStorage : IProfileStorage
    {
        public string? Json { get; set; }

        public bool TryRead(out string json)
        {
            json = Json ?? string.Empty;
            return Json is not null;
        }

        public void Write(string json) => Json = json;
    }

    [Fact]
    public void MissingProfile_ReturnsFalseAndLeavesProgressionUntouched()
    {
        var runtime = GameplayRuntime.CreateDefault();
        var storage = new MemoryProfileStorage();

        Assert.False(GameplayProfileStore.TryLoad(runtime, storage));
        Assert.Equal(0, runtime.Progression.Points);
    }

    [Fact]
    public void RoundTrip_RestoresPointsUnlocksAndMilestones()
    {
        var source = GameplayRuntime.CreateDefault();
        source.Progression.Points = 321;
        source.Progression.UnlockedIds.Add("unlock.spike");
        source.Progression.CompletedMilestones.Add("milestone.first");
        var storage = new MemoryProfileStorage();

        GameplayProfileStore.Save(source.Progression, storage);

        var restored = GameplayRuntime.CreateDefault();
        Assert.True(GameplayProfileStore.TryLoad(restored, storage));
        Assert.Equal(321, restored.Progression.Points);
        Assert.Contains("unlock.spike", restored.Progression.UnlockedIds);
        Assert.Contains("milestone.first", restored.Progression.CompletedMilestones);
    }

    [Fact]
    public void CorruptProfile_FailsFast()
    {
        var runtime = GameplayRuntime.CreateDefault();
        var storage = new MemoryProfileStorage { Json = "{ not json" };

        var exception = Assert.Throws<InvalidOperationException>(
            () => GameplayProfileStore.TryLoad(runtime, storage));
        Assert.Contains("corrupt", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
