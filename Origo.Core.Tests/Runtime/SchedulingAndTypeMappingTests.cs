using System;
using System.Collections.Generic;
using Origo.Core.Logging;
using Origo.Core.Scheduling;
using Xunit;

namespace Origo.Core.Tests;

public class SchedulingAndTypeMappingTests
{
    [Fact]
    public void ConcurrentActionQueue_ExecuteAll_ExecutesQueuedAndNestedActions()
    {
        var queue = new ConcurrentActionQueue(NullLogger.Instance);
        var order = new List<int>();

        queue.Enqueue(() =>
        {
            order.Add(1);
            queue.Enqueue(() => order.Add(3));
        });
        queue.Enqueue(() => order.Add(2));

        var executed = queue.ExecuteAll();

        Assert.Equal(3, executed);
        Assert.Equal(new[] { 1, 2, 3 }, order);
    }

    [Fact]
    public void ConcurrentActionQueue_Clear_RemovesPendingActions()
    {
        var queue = new ConcurrentActionQueue(NullLogger.Instance);
        queue.Enqueue(() => throw new InvalidOperationException("should not execute"));
        queue.Clear();

        var executed = queue.ExecuteAll();
        Assert.Equal(0, executed);
    }

    [Fact]
    public void TypeStringMapping_HasDefaultTypes_AndSupportsCustomRegistration()
    {
        var mapping = new TypeStringMapping();

        Assert.Equal(typeof(int), mapping.GetTypeByName("Int32"));
        Assert.Equal("ArrayString", mapping.GetNameByType(typeof(string[])));

        mapping.RegisterType<Guid>("Guid");
        Assert.Equal(typeof(Guid), mapping.GetTypeByName("Guid"));
        Assert.Equal("Guid", mapping.GetNameByType(typeof(Guid)));
    }
}
