using System;
using System.Collections.Generic;
using Origo.Core.Abstractions.Logging;
using Xunit;

namespace Origo.Testing.Tests;

public class TestChannelsAndLoggerTests
{
    [Fact]
    public void TestLogger_RecordsByLevel_HonorsMinimumLevel_AndClears()
    {
        var logger = new TestLogger();
        logger.Log(LogLevel.Debug, "D", "dbg");
        logger.Log(LogLevel.Info, "I", "inf");
        logger.Log(LogLevel.Warning, "W", "wrn");
        logger.Log(LogLevel.Error, "E", "err");

        Assert.Equal(["D: dbg"], logger.SnapshotDebugs());
        Assert.Equal(["I: inf"], logger.SnapshotInfos());
        Assert.Equal(["W: wrn"], logger.SnapshotWarnings());
        Assert.Equal(["E: err"], logger.SnapshotErrors());

        logger.Clear();
        Assert.Empty(logger.SnapshotDebugs());
        Assert.Empty(logger.SnapshotInfos());
        Assert.Empty(logger.SnapshotWarnings());
        Assert.Empty(logger.SnapshotErrors());

        logger.MinimumLevel = LogLevel.Warning;
        Assert.Equal(LogLevel.Warning, logger.MinimumLevel);
        logger.Log(LogLevel.Debug, "D", "ignored");
        logger.Log(LogLevel.Info, "I", "ignored");
        logger.Log(LogLevel.Warning, "W", "kept");
        Assert.Empty(logger.SnapshotDebugs());
        Assert.Empty(logger.SnapshotInfos());
        Assert.Equal(["W: kept"], logger.SnapshotWarnings());
        Assert.Throws<ArgumentOutOfRangeException>(() => logger.Log((LogLevel)999, "X", "bad"));
    }

    [Fact]
    public void TestConsoleInput_QueuesTrimsIgnoresBlankAndClears()
    {
        var input = new TestConsoleInput();
        Assert.Equal(0, input.PendingCount);
        Assert.False(input.TryDequeueCommand(out var none));
        Assert.Null(none);

        input.Enqueue("   ");
        Assert.Equal(0, input.PendingCount);

        input.Enqueue("  help  ");
        input.Enqueue("status");
        Assert.Equal(2, input.PendingCount);

        Assert.True(input.TryDequeueCommand(out var first));
        Assert.Equal("help", first);
        Assert.Equal(1, input.PendingCount);

        input.Clear();
        Assert.Equal(0, input.PendingCount);
    }

    [Fact]
    public void TestConsoleOutput_FansOutRecordsAndUnsubscribes()
    {
        var output = new TestConsoleOutput();
        var received = new List<string>();
        var id = output.Subscribe(line => received.Add(line));

        output.Publish("line-1");
        Assert.Equal(["line-1"], received);
        Assert.Equal(["line-1"], output.SnapshotLines());

        Assert.True(output.Unsubscribe(id));
        Assert.False(output.Unsubscribe(id));

        output.Publish("line-2");
        Assert.Equal(["line-1"], received);
        Assert.Equal(["line-1", "line-2"], output.SnapshotLines());

        output.ClearLines();
        Assert.Empty(output.SnapshotLines());
        Assert.Throws<ArgumentNullException>(() => output.Subscribe(null!));
        Assert.Throws<ArgumentNullException>(() => output.Publish(null!));
    }
}
