using System;
using Xunit;

namespace Origo.Core.Tests;

// ── BlackboardSerializer ───────────────────────────────────────────

public class BlackboardTests
{
    [Fact]
    public void Blackboard_SetValue_And_TryGet_Int()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue("score", 100);
        Assert.True(bb.TryGet<int>("score", out var value));
        Assert.Equal(100, value);
    }

    [Fact]
    public void Blackboard_SetValue_And_TryGet_String()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue("name", "player");
        Assert.True(bb.TryGet<string>("name", out var value));
        Assert.Equal("player", value);
    }

    [Fact]
    public void Blackboard_TryGet_MissingKey_ReturnsFalse()
    {
        var bb = new Blackboard.Blackboard();
        Assert.False(bb.TryGet<int>("missing", out _));
    }

    [Fact]
    public void Blackboard_TryGet_WrongType_ReturnsFalse()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue("key", 42);
        Assert.False(bb.TryGet<string>("key", out _));
    }

    [Fact]
    public void Blackboard_Clear_RemovesAll()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue("a", 1);
        bb.SetValue("b", 2);
        bb.Clear();
        Assert.Empty(bb.GetKeys());
    }

    [Fact]
    public void Blackboard_GetKeys_ReturnsAllKeys()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue("a", 1);
        bb.SetValue("b", "x");
        var keys = bb.GetKeys();
        Assert.Equal(2, keys.Count);
        Assert.Contains("a", keys);
        Assert.Contains("b", keys);
    }

    [Fact]
    public void Blackboard_GetKeys_ReturnsSnapshot()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue("a", 1);

        var keys = bb.GetKeys();
        bb.SetValue("b", 2);

        Assert.Single(keys);
        Assert.DoesNotContain("b", keys);
    }

    [Fact]
    public void Blackboard_SerializeAll_And_DeserializeAll_RoundTrip()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue("key1", 42);
        bb.SetValue("key2", "val");

        var data = bb.SerializeAll();
        var bb2 = new Blackboard.Blackboard();
        bb2.DeserializeAll(data);

        Assert.True(bb2.TryGet<int>("key1", out var key1));
        Assert.Equal(42, key1);
        Assert.True(bb2.TryGet<string>("key2", out var key2));
        Assert.Equal("val", key2);
    }

    [Fact]
    public void Blackboard_SetValue_OverwriteExisting()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue("key", 1);
        bb.SetValue("key", 2);
        Assert.True(bb.TryGet<int>("key", out var value));
        Assert.Equal(2, value);
    }

    [Fact]
    public void Blackboard_SetValue_NullUnregisteredReference_Throws()
    {
        var bb = new Blackboard.Blackboard();

        var ex = Assert.Throws<ArgumentNullException>(
            () => bb.SetValue<object?>("key", null));
        Assert.Contains("registered", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Blackboard_SetValue_NullString_RemainsSupported()
    {
        var bb = new Blackboard.Blackboard();
        bb.SetValue<string?>("key", null);

        // TryGet returns bool with out T?: the entry exists, so it returns true while
        // the value is null. The nullable out parameter is part of the contract, so the
        // plain TryGet<string> spelling no longer claims a non-null value.
        Assert.True(bb.TryGet<string>("key", out var value));
        Assert.Null(value);
    }

    [Fact]
    public void Blackboard_SetValue_ThrowsOnNullKey()
    {
        var bb = new Blackboard.Blackboard();
        Assert.Throws<ArgumentException>(() => bb.SetValue(null!, 1));
    }

    [Fact]
    public void Blackboard_TryGet_ThrowsOnNullKey()
    {
        var bb = new Blackboard.Blackboard();
        Assert.Throws<ArgumentException>(() => bb.TryGet<int>(null!, out _));
    }

    [Fact]
    public void Blackboard_SetValue_ThrowsOnWhitespaceKey()
    {
        var bb = new Blackboard.Blackboard();
        Assert.Throws<ArgumentException>(() => bb.SetValue("  ", 1));
    }

    [Fact]
    public void Blackboard_DeserializeAll_Null_Throws()
    {
        var bb = new Blackboard.Blackboard();
        Assert.Throws<ArgumentNullException>(() => bb.DeserializeAll(null!));
    }
}

// ── DataObserverManager ────────────────────────────────────────────────
