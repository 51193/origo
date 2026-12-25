using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Save.Meta;
using Xunit;

namespace Origo.Core.Tests;

/// <summary>
///     Covers the read-only blackboard projection used by save-meta contexts:
///     reads delegate to the wrapped blackboard (including the found-null
///     nullable contract) and the projection does not implement
///     <see cref="IBlackboard" />, preventing mutation even via downcast.
/// </summary>
public class ReadOnlyBlackboardTests
{
    [Fact]
    public void ReadOnlyBlackboard_ReadsDelegateAndPreserveFoundNull()
    {
        var inner = new Blackboard.Blackboard();
        inner.SetValue<string?>("note", null);
        inner.SetValue("score", 7);

        var readOnly = new ReadOnlyBlackboard(inner);

        Assert.True(readOnly.TryGet<string>("note", out var note));
        Assert.Null(note);

        Assert.True(readOnly.TryGet<int>("score", out var score));
        Assert.Equal(7, score);
        Assert.False(readOnly.TryGet<int>("missing", out _));
        Assert.False(readOnly.TryGet<long>("score", out _));
        Assert.True(readOnly.ContainsKey("score"));
        Assert.Contains("score", readOnly.GetKeys());
        Assert.True(readOnly.SerializeAll().ContainsKey("score"));
    }

    [Fact]
    public void ReadOnlyBlackboard_CannotBeDowncastToMutableBlackboard()
    {
        IReadOnlyBlackboard readOnly = new ReadOnlyBlackboard(new Blackboard.Blackboard());

        Assert.False(readOnly is IBlackboard);
    }
}
