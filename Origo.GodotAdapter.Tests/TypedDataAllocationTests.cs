using System;
using System.Runtime.CompilerServices;
using Godot;
using Origo.Core.Blackboard;
using Origo.Core.Snd.Metadata;
using Xunit;

namespace Origo.GodotAdapter.Tests;

public class TypedDataAllocationTests
{
    [Fact]
    public void TypedData_SizeIs32Bytes_AndInlinesAllUpTo16ByteGodotStructs()
    {
        _ = new Origo.GodotAdapter.Logging.GodotLogger((_, _, _) => { });

        Assert.Equal(32, Unsafe.SizeOf<TypedData>());

        // <= 16 B Godot structs must store inline with _ref == null.
        Assert.Null(TypedData.From(new Vector2(1f, 2f))._ref);
        Assert.Null(TypedData.From(new Vector2I(1, 2))._ref);
        Assert.Null(TypedData.From(new Vector3(1f, 2f, 3f))._ref);
        Assert.Null(TypedData.From(new Vector3I(1, 2, 3))._ref);
        Assert.Null(TypedData.From(new Vector4(1f, 2f, 3f, 4f))._ref);
        Assert.Null(TypedData.From(new Quaternion(0f, 0f, 0f, 1f))._ref);
        Assert.Null(TypedData.From(new Color(0.1f, 0.2f, 0.3f, 1f))._ref);
        Assert.Null(TypedData.From(new Rect2(1f, 2f, 3f, 4f))._ref);
        Assert.Null(TypedData.From(new Rect2I(1, 2, 3, 4))._ref);
        Assert.Null(TypedData.From(new Plane(1f, 0f, 0f, 5f))._ref);

        // > 16 B Godot structs remain boxed in _ref.
        Assert.NotNull(TypedData.From(Transform2D.Identity)._ref);
        Assert.NotNull(TypedData.From(new Aabb(Vector3.Zero, Vector3.One))._ref);
        Assert.NotNull(TypedData.From(Basis.Identity)._ref);
        Assert.NotNull(TypedData.From(Transform3D.Identity)._ref);
    }

    [Fact]
    public void InlineGodotStruct_EqualityAndHashCode_PreserveSemanticSignedZeroAndZeroAlloc()
    {
        _ = new Origo.GodotAdapter.Logging.GodotLogger((_, _, _) => { });

        var negZero = TypedData.From(new Vector3(-0.0f, 0f, 0f));
        var posZero = TypedData.From(new Vector3(0.0f, 0f, 0f));
        var other = TypedData.From(new Vector3(1f, 2f, 3f));

        Assert.True(negZero.Equals(posZero));
        Assert.Equal(negZero.GetHashCode(), posZero.GetHashCode());
        Assert.False(negZero.Equals(other));

        // Warm up JIT.
        for (var i = 0; i < 1000; i++)
        {
            _ = negZero.Equals(posZero);
            _ = negZero.GetHashCode();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            if (!negZero.Equals(posZero))
                throw new InvalidOperationException("Signed-zero Vector3 equality failed.");
            _ = negZero.GetHashCode();
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void BlackboardSetAndTryGetVector3_SteadyState_DoesNotAllocate()
    {
        // Execute an adapter-assembly method so its module initializers run;
        // otherwise the generic factory in Contracts never sees the adapter
        // registration chain and this measures the wrong path.
        _ = new Origo.GodotAdapter.Logging.GodotLogger((_, _, _) => { });
        Assert.NotEqual(0, TypedDataLayeredRegistry.ResolveKind(typeof(Vector3)));

        var blackboard = new Blackboard();
        blackboard.SetValue("vector", new Vector3(1f, 2f, 3f));

        // Warm up JIT and the adapter registration.
        for (var i = 0; i < 1000; i++)
        {
            blackboard.SetValue("vector", new Vector3(i, i + 1, i + 2));
            Assert.True(blackboard.TryGet<Vector3>("vector", out _));
        }

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            var expected = new Vector3(i, i + 1, i + 2);
            blackboard.SetValue("vector", expected);
            if (!blackboard.TryGet<Vector3>("vector", out var actual) || actual != expected)
                throw new InvalidOperationException("Vector3 round-trip mismatch.");
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        Assert.Equal(0, allocated);
    }
}
