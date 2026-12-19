using System.Collections.Generic;
using Origo.Core.Snd;
using Origo.Core.Snd.Strategy;
using Xunit;

namespace Origo.Core.Tests;

public class ActiveStrategyJsonBaseTests
{
    private static readonly DummySndEntity _entity = new("active_test");

    [Fact]
    public void Invoke_ValidJsonInput_DeserializesAndSerializesResult()
    {
        var strategy = new EchoStrategy();

        var result = strategy.Invoke(
            _entity, NullSndContext.Instance, "{\"Value\": 7}");

        var json = Assert.IsType<string>(result);
        var payload = System.Text.Json.JsonSerializer.Deserialize<TestPayload>(json);
        Assert.NotNull(payload);
        Assert.Equal(7, payload!.Value);
    }

    [Fact]
    public void Invoke_StringResult_IsSerializedAsJsonString()
    {
        var strategy = new StringResultStrategy();

        var result = strategy.Invoke(
            _entity, NullSndContext.Instance, "{}");

        var json = Assert.IsType<string>(result);
        Assert.Equal("\"ok\"", json);
    }

    [Fact]
    public void Invoke_ErrorResult_IsSerializedAsJsonString()
    {
        var strategy = new StringResultStrategy();

        var result = strategy.Invoke(
            _entity, NullSndContext.Instance, "{\"Value\": -1}");

        var json = Assert.IsType<string>(result);
        Assert.Equal("\"err:invalid\"", json);
    }

    [Fact]
    public void Invoke_InvalidJsonInput_ReturnsErrorResult()
    {
        var strategy = new EchoStrategy();

        var result = strategy.Invoke(
            _entity, NullSndContext.Instance, "not-json");

        var json = Assert.IsType<string>(result);
        Assert.Equal("\"err:Invalid request\"", json);
    }

    [Fact]
    public void Invoke_NonStringInput_ReturnsErrorResult()
    {
        var strategy = new EchoStrategy();

        var result = strategy.Invoke(
            _entity, NullSndContext.Instance, new object());

        var json = Assert.IsType<string>(result);
        Assert.Equal("\"err:Invalid request\"", json);
    }

    [Fact]
    public void Invoke_NullResult_SerializesNull()
    {
        var strategy = new NullResultStrategy();

        var result = strategy.Invoke(
            _entity, NullSndContext.Instance, "{}");

        Assert.Equal("null", result);
    }

    [Fact]
    public void Invoke_NullInput_ExecutesWithDefault()
    {
        var strategy = new IntResultStrategy();

        var result = strategy.Invoke(
            _entity, NullSndContext.Instance, null);

        var json = Assert.IsType<string>(result);
        Assert.Equal("0", json);
    }

    [Fact]
    public void Invoke_StringReferenceTypeInput_RoundTrips()
    {
        var strategy = new EchoStringStrategy();

        var result = strategy.Invoke(
            _entity, NullSndContext.Instance, "\"hello\"");

        var json = Assert.IsType<string>(result);
        Assert.Equal("\"hello\"", json);
    }

    [Fact]
    public void Invoke_NullJsonInput_ExecutesWithNullReference()
    {
        var strategy = new EchoStringStrategy();

        var result = strategy.Invoke(
            _entity, NullSndContext.Instance, "null");

        Assert.Equal("null", result);
    }

    [Fact]
    public void Invoke_NullEntityOrContext_ThrowsArgumentNullException()
    {
        var strategy = new EchoStrategy();
        Assert.Throws<System.ArgumentNullException>(() => strategy.Invoke(null!, NullSndContext.Instance, "{}"));
        Assert.Throws<System.ArgumentNullException>(() => strategy.Invoke(_entity, null!, "{}"));
    }
    private sealed class TestPayload
    {
        public int Value { get; set; }
    }

    private sealed class EchoStrategy : ActiveStrategyJsonBase<TestPayload>
    {
        protected override object? Execute(
            Origo.Core.Abstractions.Entity.ISndEntity entity, IStrategyContext ctx, TestPayload? input) => input;
    }

    private sealed class StringResultStrategy : ActiveStrategyJsonBase<TestPayload>
    {
        protected override object? Execute(
            Origo.Core.Abstractions.Entity.ISndEntity entity, IStrategyContext ctx, TestPayload? input)
        {
            return input is { Value: >= 0 }
                ? ActiveStrategyResults.Ok()
                : ActiveStrategyResults.Err("invalid");
        }
    }

    private sealed class NullResultStrategy : ActiveStrategyJsonBase<TestPayload>
    {
        protected override object? Execute(
            Origo.Core.Abstractions.Entity.ISndEntity entity, IStrategyContext ctx, TestPayload? input) => null;
    }


    private sealed class IntResultStrategy : ActiveStrategyJsonBase<int>
    {
        protected override object? Execute(
            Origo.Core.Abstractions.Entity.ISndEntity entity, IStrategyContext ctx, int input) => input;
    }

    private sealed class EchoStringStrategy : ActiveStrategyJsonBase<string>
    {
        protected override object? Execute(
            Origo.Core.Abstractions.Entity.ISndEntity entity, IStrategyContext ctx, string input) => input;
    }
}
