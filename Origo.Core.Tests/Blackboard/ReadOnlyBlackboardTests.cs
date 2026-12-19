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

        var (found, note) = readOnly.TryGet<string>("note");
        Assert.True(found);
        Assert.Null(note);

        Assert.Equal(7, readOnly.TryGet<int>("score").value);
        Assert.False(readOnly.TryGet<int>("missing").found);
        Assert.False(readOnly.TryGet<long>("score").found);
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
