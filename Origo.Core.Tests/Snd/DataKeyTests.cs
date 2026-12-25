using System;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Snd.Metadata;
using Xunit;

namespace Origo.Core.Tests;

public class DataKeyTests
{
    [Fact]
    public void Constructor_RejectsNullEmptyAndWhitespace()
    {
        Assert.Throws<ArgumentNullException>(() => new DataKey<int>(null!));
        Assert.Throws<ArgumentException>(() => new DataKey<int>(""));
        Assert.Throws<ArgumentException>(() => new DataKey<int>("   "));
    }

    [Fact]
    public void PropertiesEqualityAndToString_WorkAsValueObject()
    {
        var a = new DataKey<int>("player.hp");
        var b = new DataKey<int>("player.hp");
        var c = new DataKey<int>("player.mp");

        Assert.Equal("player.hp", a.Name);
        Assert.Equal("player.hp", a.ToString());
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Equal(string.Empty, default(DataKey<int>).ToString());
    }

    [Fact]
    public void SndDataKeyExtensions_ReadWriteContainsRemove_WorkAndFailFast()
    {
        var hpKey = new DataKey<int>("hp");
        var nameKey = new DataKey<string>("name");
        var wrongTypeKey = new DataKey<string>("hp");

        var fs = new MemoryFileSystem();
        fs.WriteAllText("/res/entry.json",
            """{"main_menu_level":"start","levels":{"start":{"snd_scene":"/res/initial/levels/start/snd_scene.json"}}}""",
            true);
        fs.WriteAllText("/res/initial/levels/start/snd_scene.json", """[]""", true);
        fs.WriteAllText("/res/initial/progress.json", """{"blackboard":{},"state_machines":{}}""", true);

        using var host = OrigoHost.Create(new OrigoHostOptions
        {
            Meta = new OrigoMeta("Test", "0.0.1", "Test"),
            FileSystem = fs,
            SaveRootPath = "/saves",
            InitialSaveRootPath = "/res/initial",
            EntryConfigPath = "/res/entry.json",
            AutoDiscoverStrategies = false
        });
        host.Context.Bootstrap();
        host.DriveFrame(0.016);
        ISndDataAccess data = host.Runtime.SessionManager.ForegroundSession!
            .Spawn(new SndMetaFluentBuilder("hero").Build());

        Assert.False(data.ContainsData(hpKey));
        Assert.False(data.TryGetData(hpKey, out var missingHp));
        Assert.Equal(0, missingHp);

        data.SetData(hpKey, 100);
        data.SetData(nameKey, "hero");

        Assert.True(data.ContainsData(hpKey));
        Assert.Equal(100, data.GetData(hpKey));
        Assert.True(data.TryGetData(hpKey, out var foundHp));
        Assert.Equal(100, foundHp);
        Assert.True(data.TryGetData(nameKey, out var foundName));
        Assert.Equal("hero", foundName);

        // Type mismatch returns false on TryGetData and throws on GetData; SetData rejects null.
        Assert.False(data.TryGetData(wrongTypeKey, out var mismatched));
        Assert.Null(mismatched);
        Assert.Throws<InvalidOperationException>(() => data.GetData(wrongTypeKey));
        Assert.Throws<ArgumentNullException>(() => data.SetData(nameKey, null!));

        Assert.True(data.RemoveData(hpKey));
        Assert.False(data.RemoveData(hpKey));
        Assert.False(data.ContainsData(hpKey));
        Assert.Throws<InvalidOperationException>(() => data.GetData(hpKey));

        // Null receiver and default key fail fast.
        ISndDataAccess nullData = null!;
        Assert.Throws<ArgumentNullException>(() => nullData.SetData(hpKey, 1));
        Assert.Throws<ArgumentNullException>(() => nullData.GetData(hpKey));
        Assert.Throws<ArgumentNullException>(() => nullData.TryGetData(hpKey, out _));
        Assert.Throws<ArgumentNullException>(() => nullData.ContainsData(hpKey));
        Assert.Throws<ArgumentNullException>(() => nullData.RemoveData(hpKey));

        var defaultKey = default(DataKey<int>);
        Assert.Throws<ArgumentNullException>(() => data.SetData(defaultKey, 1));
        Assert.Throws<ArgumentNullException>(() => data.GetData(defaultKey));
        Assert.Throws<ArgumentNullException>(() => data.TryGetData(defaultKey, out _));
        Assert.Throws<ArgumentNullException>(() => data.ContainsData(defaultKey));
        Assert.Throws<ArgumentNullException>(() => data.RemoveData(defaultKey));
    }

    [Fact]
    public void BlackboardDataKeyExtensions_ReadWriteNullStringContainsRemove_WorkAndFailFast()
    {
        var stageKey = new DataKey<int>("quest.stage");
        var labelKey = new DataKey<string?>("quest.label");

        IBlackboard bb = new Blackboard.Blackboard();
        IReadOnlyBlackboard readOnlyBb = bb;

        Assert.False(readOnlyBb.ContainsKey(stageKey));
        Assert.False(readOnlyBb.TryGet(stageKey, out var missingStage));
        Assert.Equal(0, missingStage);

        bb.SetValue(stageKey, 4);
        Assert.True(readOnlyBb.ContainsKey(stageKey));
        Assert.True(readOnlyBb.TryGet(stageKey, out var stage));
        Assert.Equal(4, stage);

        // Type mismatch returns false cleanly.
        var wrongStageKey = new DataKey<string>("quest.stage");
        Assert.False(readOnlyBb.TryGet(wrongStageKey, out var wrongStage));
        Assert.Null(wrongStage);

        // Registered reference kind (string) permits legal stored null.
        bb.SetValue(labelKey, null);
        Assert.True(readOnlyBb.ContainsKey(labelKey));
        Assert.True(readOnlyBb.TryGet(labelKey, out var nullLabel));
        Assert.Null(nullLabel);

        Assert.True(bb.Remove(stageKey));
        Assert.False(bb.Remove(stageKey));

        // Null receiver and default key fail fast.
        IBlackboard nullBb = null!;
        IReadOnlyBlackboard nullRo = null!;
        Assert.Throws<ArgumentNullException>(() => nullBb.SetValue(stageKey, 1));
        Assert.Throws<ArgumentNullException>(() => nullRo.TryGet(stageKey, out _));
        Assert.Throws<ArgumentNullException>(() => nullRo.ContainsKey(stageKey));
        Assert.Throws<ArgumentNullException>(() => nullBb.Remove(stageKey));

        var defaultKey = default(DataKey<int>);
        Assert.Throws<ArgumentNullException>(() => bb.SetValue(defaultKey, 1));
        Assert.Throws<ArgumentNullException>(() => readOnlyBb.TryGet(defaultKey, out _));
        Assert.Throws<ArgumentNullException>(() => readOnlyBb.ContainsKey(defaultKey));
        Assert.Throws<ArgumentNullException>(() => bb.Remove(defaultKey));
    }
}
