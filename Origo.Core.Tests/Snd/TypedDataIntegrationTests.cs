using System;
using System.Collections.Generic;
using Origo.Core.Abstractions.Entity;
using Origo.Core.DataSource;
using Origo.Core.DataSource.Converters;
using Origo.Core.Serialization;
using Origo.Core.Snd.Metadata;
using Origo.Core.Snd.Scene;
using Xunit;

namespace Origo.Core.Tests;

[Collection("TypedData")]
public class TypedDataIntegrationTests
{
    public TypedDataIntegrationTests()
    {
        TypedDataTestSupport.ResetKindRegistry();
    }

    [Fact]
    public void Entity_SetData_GetData_RoundTrip_AllRegisteredTypes()
    {
        var entity = new StubSndEntity("test");
        entity.SetData("hp", 100);
        entity.SetData("speed", 3.14f);
        entity.SetData("name", "hero");
        entity.SetData("alive", true);
        entity.SetData("ratio", 0.5);

        Assert.Equal(100, entity.GetData<int>("hp"));
        Assert.Equal(3.14f, entity.GetData<float>("speed"), 0.0001f);
        Assert.Equal("hero", entity.GetData<string>("name"));
        Assert.True(entity.GetData<bool>("alive"));
        Assert.Equal(0.5, entity.GetData<double>("ratio"));
    }

    [Fact]
    public void Entity_SetData_GetData_RoundTrip_UnregisteredReferenceType()
    {
        var runtime = TestFactory.CreateRuntime();
        var session = TestFactory.BootstrapForegroundSession(runtime);
        var entity = session.Spawn(new SndMetaData { Name = "unregistered_ref" });
        var value = new UnregisteredReference(42);

        entity.SetData("payload", value);

        Assert.Same(value, entity.GetData<UnregisteredReference>("payload"));
        Assert.True(entity.TryGetData<UnregisteredReference>("payload", out var extracted));
        Assert.Same(value, extracted);
    }

    [Fact]
    public void Entity_TryGetData_WrongType_ReturnsFalse()
    {
        var entity = new StubSndEntity("test");
        entity.SetData("val", 42);

        Assert.False(entity.TryGetData<string>("val", out _));
        Assert.False(entity.TryGetData<float>("val", out _));
        Assert.False(entity.TryGetData<bool>("val", out _));
    }

    [Fact]
    public void Entity_SetData_DifferentTypes_SameKey()
    {
        var entity = new StubSndEntity("test");
        entity.SetData("val", 100);
        entity.SetData("val", "now_a_string");

        Assert.Equal("now_a_string", entity.GetData<string>("val"));
        Assert.False(entity.TryGetData<int>("val", out _));
    }

    [Fact]
    public void Direct_Observer_Subscribe_And_Notify()
    {
        var mgr = new Origo.Core.Snd.Entity.DataObserverManager();
        var calls = new List<(TypedData oldValue, TypedData newValue)>();

        mgr.Subscribe("hp", (ov, nv) => calls.Add((ov, nv)));
        mgr.NotifyObservers("hp", (TypedData)100, (TypedData)50);
        mgr.NotifyObservers("hp", (TypedData)50, (TypedData)0);

        Assert.Equal(2, calls.Count);
        Assert.Equal(100, calls[0].oldValue.AsInt32());
        Assert.Equal(50, calls[0].newValue.AsInt32());
        Assert.Equal(50, calls[1].oldValue.AsInt32());
        Assert.Equal(0, calls[1].newValue.AsInt32());
    }

    private sealed class UnregisteredReference(int id)
    {
        public int Id { get; } = id;
    }

    [Fact]
    public void Blackboard_Set_TryGet_RoundTrip_AllTypes()
    {
        var bb = new Origo.Core.Blackboard.Blackboard();
        bb.SetValue("intVal", 42);
        bb.SetValue("floatVal", 3.14f);
        bb.SetValue("stringVal", "hello");
        bb.SetValue("boolVal", true);
        bb.SetValue("doubleVal", 2.718281828);

        Assert.True(bb.TryGet<int>("intVal", out var iv));
        Assert.Equal(42, iv);

        Assert.True(bb.TryGet<float>("floatVal", out var fv));
        Assert.Equal(3.14f, fv, 0.0001f);

        Assert.True(bb.TryGet<string>("stringVal", out var sv));
        Assert.Equal("hello", sv);

        Assert.True(bb.TryGet<bool>("boolVal", out var bv));
        Assert.True(bv);

        Assert.True(bb.TryGet<double>("doubleVal", out var dv));
        Assert.Equal(2.718281828, dv);
    }

    [Fact]
    public void Blackboard_SerializeAll_DeserializeAll_RoundTrip()
    {
        var bb1 = new Origo.Core.Blackboard.Blackboard();
        bb1.SetValue("hp", 100);
        bb1.SetValue("name", "player");
        bb1.SetValue("alive", true);

        var serialized = bb1.SerializeAll();

        var bb2 = new Origo.Core.Blackboard.Blackboard();
        bb2.DeserializeAll(serialized);

        Assert.True(bb2.TryGet<int>("hp", out var v1));
        Assert.Equal(100, v1);

        Assert.True(bb2.TryGet<string>("name", out var v2));
        Assert.Equal("player", v2);

        Assert.True(bb2.TryGet<bool>("alive", out var v3));
        Assert.True(v3);
    }
}
