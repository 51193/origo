using Origo.Core.Save.Serialization;
using Origo.Core.Snd;
using Xunit;

namespace Origo.Core.Tests;

// ── BlackboardSerializer ───────────────────────────────────────────

public class BlackboardSerializerTests
{
    private static SndWorld CreateWorld() => TestFactory.CreateSndWorld();

    [Fact]
    public void BlackboardSerializer_RoundTrip_PreservesData()
    {
        var world = CreateWorld();
        var serializer = new BlackboardSerializer(world.ConverterRegistry);
        var bb = new Blackboard.Blackboard();
        bb.SetValue("intKey", 42);
        bb.SetValue("strKey", "hello");

        using var node = serializer.Serialize(bb);
        var bb2 = new Blackboard.Blackboard();
        serializer.DeserializeInto(bb2, node);

        Assert.True(bb2.TryGet<int>("intKey", out var intVal));
        Assert.Equal(42, intVal);
        Assert.True(bb2.TryGet<string>("strKey", out var strVal));
        Assert.Equal("hello", strVal);
    }

    [Fact]
    public void BlackboardSerializer_Serialize_EmptyBlackboard_ReturnsValidJson()
    {
        var world = CreateWorld();
        var serializer = new BlackboardSerializer(world.ConverterRegistry);
        var bb = new Blackboard.Blackboard();

        using var node = serializer.Serialize(bb);
        var json = TestFactory.JsonFromNode(node);
        Assert.NotNull(json);
        Assert.Contains("{", json);
    }

    [Fact]
    public void BlackboardSerializer_DeserializeInto_OverwritesExisting()
    {
        var world = CreateWorld();
        var serializer = new BlackboardSerializer(world.ConverterRegistry);
        var bb = new Blackboard.Blackboard();
        bb.SetValue("key1", "old");
        bb.SetValue("key2", "keep");

        var source = new Blackboard.Blackboard();
        source.SetValue("key1", "new");
        using var node = serializer.Serialize(source);
        serializer.DeserializeInto(bb, node);

        Assert.True(bb.TryGet<string>("key1", out var key1));
        Assert.Equal("new", key1);
        // DeserializeAll replaces all data
        Assert.False(bb.TryGet<string>("key2", out _));
    }
}

// ── Blackboard ─────────────────────────────────────────────────────────
