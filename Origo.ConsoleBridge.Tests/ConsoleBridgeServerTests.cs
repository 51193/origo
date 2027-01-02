using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Origo.Core.Runtime.Console;
using Origo.TestSupport;
using Xunit;

namespace Origo.ConsoleBridge.Tests;

public class ConsoleBridgeServerTests
{
    [Fact]
    public void Concurrent_PublishWhileReading_NoDeadlock()
    {
        var (server, (input, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        var pubDone = new ManualResetEventSlim(false);
        var pubTask = Task.Run(() =>
        {
            for (var i = 0; i < 50; i++)
                output.Publish($"pub_{i}");

            pubDone.Set();
        }, TestContext.Current.CancellationToken);

        for (var i = 0; i < 20; i++)
            writer.WriteLine($"cmd_{i}");

        Assert.True(pubDone.Wait(ConsoleBridgeTestInfrastructure.CommandTimeoutMs, TestContext.Current.CancellationToken), "Publisher should complete");

        ConsoleBridgeTestInfrastructure.SpinUntil(() =>
        {
            var count = 0;
            while (input.TryDequeueCommand(out _))
                count++;
            return count >= 20;
        }, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);

        server.Dispose();
    }

    [Fact]
    public async Task PendingFlushDuringConcurrentPublish_DeliversIntactLines()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        const int backlog = 50;
        const int burst = 200;
        for (var i = 0; i < backlog; i++)
            output.Publish($"pre_{i}");

        var publisher = Task.Run(() =>
        {
            for (var i = 0; i < burst; i++)
                output.Publish($"live_{i}");
        }, TestContext.Current.CancellationToken);

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());

        var pre = new HashSet<string>();
        var live = new HashSet<string>();
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < ConsoleBridgeTestInfrastructure.OutputTimeoutMs && pre.Count + live.Count < backlog + burst)
        {
            var line = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
            if (line is null)
                break;

            Assert.Matches(@"^(pre|live)_\d+$", line);
            if (line[0] == 'p')
                pre.Add(line);
            else
                live.Add(line);
        }

        await publisher.WaitAsync(TimeSpan.FromMilliseconds(ConsoleBridgeTestInfrastructure.CommandTimeoutMs), TestContext.Current.CancellationToken);

        Assert.Equal(backlog, pre.Count);
        Assert.Equal(burst, live.Count);

        server.Dispose();
    }

    [Fact]
    public void FullRoundTrip_CommandResponsePattern()
    {
        var (server, (input, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.WriteLine("cmd1");
        ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "cmd1", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        output.Publish("response1");

        var response1 = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
        Assert.NotNull(response1);
        Assert.Equal("response1", response1);

        writer.WriteLine("cmd2");
        ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "cmd2", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        output.Publish("response2");

        var response2 = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
        Assert.NotNull(response2);
        Assert.Equal("response2", response2);

        server.Dispose();
    }

    [Fact]
    public async Task AgentLoop_OutputArrivesDuringReadWait()
    {
        var (server, (input, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.WriteLine("help");
        ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "help", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);

        var readerBlocked = new ManualResetEventSlim(false);
        var readTask = Task.Run(() =>
        {
            readerBlocked.Set();
            return ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
        }, TestContext.Current.CancellationToken);

        Assert.True(readerBlocked.Wait(ConsoleBridgeTestInfrastructure.CommandTimeoutMs, TestContext.Current.CancellationToken));

        output.Publish("command result here");

        var response = await readTask;
        Assert.NotNull(response);
        Assert.Equal("command result here", response);

        server.Dispose();
    }

    [Fact]
    public void AgentLoop_SendRead_SendRead_NoTriggerNeeded()
    {
        var (server, (input, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        for (var round = 1; round <= 5; round++)
        {
            writer.WriteLine($"cmd_{round}");
            ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == $"cmd_{round}", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);

            output.Publish($"result_{round}");

            var response = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
            Assert.NotNull(response);
            Assert.Equal($"result_{round}", response);
        }

        server.Dispose();
    }

    [Fact]
    public void AgentLoop_MultipleOutputLines_PerCommand()
    {
        var (server, (input, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.WriteLine("list");
        ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "list", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);

        output.Publish("entity_1");
        output.Publish("entity_2");
        output.Publish("entity_3");

        var r1 = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
        var r2 = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
        var r3 = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
        Assert.Equal("entity_1", r1);
        Assert.Equal("entity_2", r2);
        Assert.Equal("entity_3", r3);

        server.Dispose();
    }

    [Fact]
    public void AgentLoop_OutputBeforeConnect_DeliveredOnConnect()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        output.Publish("startup log 1");
        output.Publish("startup log 2");

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());

        var r1 = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
        var r2 = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
        Assert.Equal("startup log 1", r1);
        Assert.Equal("startup log 2", r2);

        server.Dispose();
    }

    [Fact]
    public void AgentLoop_Disconnect_Reconnect_FullFlow()
    {
        var (server, (input, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using (var client = new TcpClient())
        {
            client.Connect(IPAddress.Loopback, port);
            using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
            using var reader = new StreamReader(client.GetStream());

            writer.WriteLine("session1_cmd");
            ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "session1_cmd", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            output.Publish("session1_result");

            var response = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
            Assert.Equal("session1_result", response);
        }

        using (var client = ConsoleBridgeTestInfrastructure.Connect(port, ConsoleBridgeTestInfrastructure.CommandTimeoutMs))
        {
            using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
            using var reader = new StreamReader(client.GetStream());

            writer.WriteLine("session2_cmd");
            ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "session2_cmd", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            output.Publish("session2_result");

            var response = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
            Assert.Equal("session2_result", response);
        }

        server.Dispose();
    }

    [Fact]
    public async Task AgentLoop_ConcurrentPublish_DuringReadWait()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());

        var readerAboutToBlock = new ManualResetEventSlim(false);
        var readTask = Task.Run(() =>
        {
            var lines = new List<string>();
            string? line;
            readerAboutToBlock.Set();
            while ((line = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs)) is not null)
                lines.Add(line);
            return lines;
        }, TestContext.Current.CancellationToken);

        Assert.True(readerAboutToBlock.Wait(ConsoleBridgeTestInfrastructure.CommandTimeoutMs, TestContext.Current.CancellationToken));
        output.Publish("log_a");
        output.Publish("log_b");
        output.Publish("log_c");

        var result = await readTask;
        Assert.Contains("log_a", result);
        Assert.Contains("log_b", result);
        Assert.Contains("log_c", result);

        server.Dispose();
    }

    [Fact]
    public void AgentLoop_Stress_50Rounds_NoDeadlock()
    {
        var (server, (input, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        for (var round = 0; round < 50; round++)
        {
            writer.WriteLine($"stress_{round}");
            ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == $"stress_{round}", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            output.Publish($"pong_{round}");

            var response = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
            Assert.NotNull(response);
            Assert.Equal($"pong_{round}", response);
        }

        server.Dispose();
    }

    [Fact]
    public async Task AgentLoop_Dispose_WhileAgentWaitingForOutput()
    {
        var (server, _) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);

        var readerAboutToBlock = new ManualResetEventSlim(false);
        var readTask = Task.Run(() =>
        {
            using var reader = new StreamReader(client.GetStream());
            readerAboutToBlock.Set();
            try
            {
                // Disposing the server unblocks the blocked read. Both a graceful
                // close (ReadLine returns null) and an abrupt reset
                // (IOException: connection reset by peer) satisfy the contract that
                // the agent's read does not hang. Only a hang — caught below by the
                // WaitAsync timeout — is a failure.
                reader.ReadLine();
            }
            catch (IOException)
            {
            }
        }, TestContext.Current.CancellationToken);

        Assert.True(readerAboutToBlock.Wait(ConsoleBridgeTestInfrastructure.CommandTimeoutMs, TestContext.Current.CancellationToken));
        server.Dispose();

        await readTask.WaitAsync(TimeSpan.FromMilliseconds(3000), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void Constructor_NullInput_Throws()
    {
        var output = new ConsoleOutputChannel();

        Assert.Throws<ArgumentNullException>(() =>
            new ConsoleBridgeServer(null!, output));
    }

    [Fact]
    public void Constructor_NullOutput_Throws()
    {
        var input = new ConsoleInputBuffer();

        Assert.Throws<ArgumentNullException>(() =>
            new ConsoleBridgeServer(input, null!));
    }

    [Fact]
    public void Constructor_DefaultOptions_HasExpectedPort()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();

        var server = new ConsoleBridgeServer(input, output);
        server.Start();
        Assert.True(server.ActualPort > 0);
        server.Dispose();
    }

    [Fact]
    public void Constructor_EphemeralPort_StartAssignsActualPort()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        // Port 0 selects an ephemeral port; the ActualPort reflects the
        // configured value while avoiding collisions with other processes.
        var options = new ConsoleBridgeOptions { Port = 0 };

        var server = new ConsoleBridgeServer(input, output, options);
        server.Start();
        Assert.True(server.ActualPort > 0);
        server.Dispose();
    }

    [Fact]
    public void Start_CalledTwice_DoesNotThrow()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var server = new ConsoleBridgeServer(input, output);
        server.Start();
        var ex = Record.Exception(() => server.Start());
        Assert.Null(ex);
        server.Dispose();
    }

    [Fact]
    public void Start_CalledTwice_PortRemainsSame()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var server = new ConsoleBridgeServer(input, output);
        server.Start();
        var port1 = server.ActualPort;
        server.Start();
        var port2 = server.ActualPort;
        Assert.Equal(port1, port2);
        server.Dispose();
    }

    [Fact]
    public void Dispose_BeforeStart_DoesNotThrow()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var server = new ConsoleBridgeServer(input, output);

        var ex = Record.Exception(() => server.Dispose());

        Assert.Null(ex);
    }

    [Fact]
    public async Task OutputToNonReadingClient_DoesNotBlockPublish()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        try
        {
            using var client = new TcpClient { ReceiveBufferSize = 1024 };
            client.Connect(IPAddress.Loopback, server.ActualPort);
            // Never read from the stream: a client that stops consuming data
            // fills the server's send buffer. Publishing must not block the
            // caller (the game frame thread) indefinitely — the dead
            // connection is detached after a send timeout and the remaining
            // lines are buffered for the next connection.
            var longLine = new string('x', 60);
            var publish = Task.Run(() =>
            {
                for (var i = 0; i < 200_000; i++)
                    output.Publish($"line {i}: {longLine}");
            }, TestContext.Current.CancellationToken);

            var completed = await Task.WhenAny(publish,
                Task.Delay(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.Same(publish, completed);
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public void Options_OutputSendTimeoutMs_DefaultsAndCustom()
    {
        Assert.Equal(ConsoleBridgeOptions.DefaultOutputSendTimeoutMs,
            new ConsoleBridgeOptions().OutputSendTimeoutMs);
        Assert.Equal(250, new ConsoleBridgeOptions { OutputSendTimeoutMs = 250 }.OutputSendTimeoutMs);
    }

    [Fact]
    public void Start_NonPositiveOutputSendTimeout_Throws()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var server = new ConsoleBridgeServer(input, output,
            new ConsoleBridgeOptions { OutputSendTimeoutMs = 0 });

        // Socket.SendTimeout treats 0 as "infinite": accepting it would
        // silently reintroduce the frame-thread stall the timeout exists to
        // prevent.
        Assert.Throws<ArgumentOutOfRangeException>(() => server.Start());
    }

    [Fact]
    public async Task BacklogReplayToNonReadingClient_DetachesConnectionAndKeepsBacklog()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var logger = new TestLogger();
        var server = new ConsoleBridgeServer(input, output, new ConsoleBridgeOptions { Port = 0 }, logger);
        server.Start();
        try
        {
            // Fill the pending-output backlog while no client is connected
            // (8MB total — well beyond the kernel socket buffers).
            var longLine = new string('x', 8000);
            for (var i = 0; i < 1000; i++)
                output.Publish($"line {i}: {longLine}");

            // Connect without reading: the backlog replay stalls until the
            // send timeout detaches the connection; the remaining backlog
            // stays queued for a later connection instead of blocking the
            // caller (and the connection is closed).
            using var client = new TcpClient { ReceiveBufferSize = 1024 };
            client.Connect(IPAddress.Loopback, server.ActualPort);

            // Poll for the detach instead of a fixed delay: on a slow machine
            // the send timeout may not have fired yet, and publishing too
            // early would route the marker line through the still-connected
            // handler instead of the buffered backlog this test exercises.
            Assert.True(ConsoleBridgeTestInfrastructure.SpinUntil(
                () => logger.Warnings.Any(w => w.Contains("flush failed")),
                ConsoleBridgeTestInfrastructure.OutputTimeoutMs),
                "the stalled replay must detach the connection");
            output.Publish("after-detach");
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public async Task DeadNonReadingClient_IsClosed_NextClientConnectsAndReplaysBacklog()
    {
        // A client that stops reading must be actually closed once the send
        // timeout detaches it — otherwise it occupies the single connection
        // slot forever and the buffered lines can never reach a "next
        // connection" (the documented replay mechanism).
        //
        // The detach is observed through two platform-independent signals:
        // the server's detach warning in the log, and — decisively — a new
        // connection being accepted and receiving the buffered backlog. In
        // single-connection mode the accept loop only reaches the next
        // client after the dead connection's handler has ended, which only
        // happens when the server closed it; a detached-but-open connection
        // would make the new connection time out instead.
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var logger = new TestLogger();
        var server = new ConsoleBridgeServer(input, output,
            new ConsoleBridgeOptions { Port = 0, OutputSendTimeoutMs = 50 }, logger);
        server.Start();
        try
        {
            // 64MB of backlog — far beyond any platform's socket send buffer
            // and receive-window tuning, so the send timeout is guaranteed to
            // fire on every OS (Windows auto-tuning can absorb several MB).
            var longLine = new string('x', 64 * 1024);
            for (var i = 0; i < 1000; i++)
                output.Publish($"line {i}: {longLine}");

            using var deadClient = new TcpClient { ReceiveBufferSize = 1024 };
            deadClient.Connect(IPAddress.Loopback, server.ActualPort);

            Assert.True(ConsoleBridgeTestInfrastructure.SpinUntil(
                () => logger.SnapshotWarnings().Any(w =>
                    w.Contains("flush failed", StringComparison.Ordinal)
                    || w.Contains("Output write failed", StringComparison.Ordinal)),
                ConsoleBridgeTestInfrastructure.OutputTimeoutMs),
                "the server must detach the dead connection after the send timeout");

            // With the slot freed, a new client connects and receives the
            // buffered backlog: the documented replay-on-next-connection.
            using var nextClient = ConsoleBridgeTestInfrastructure.Connect(
                server.ActualPort, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            using var reader = new StreamReader(nextClient.GetStream());
            Assert.NotNull(ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(
                reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs));
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public async Task DeadClientAfterEstablishedConnection_IsClosed_NextClientConnectsAndReplaysBacklog()
    {
        // The original defect: after a connection was established (flush
        // succeeded) and the client stopped reading, a subsequent output
        // write failed inside OnConsoleOutput — the writer was detached but
        // the connection stayed open, occupying the single connection slot
        // forever. This test drives exactly that path: a small seed backlog
        // (flush succeeds), the client stops reading, then a large publish
        // makes the frame-thread write fail; the server must close the dead
        // client so the next connection can arrive and replay the backlog.
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var logger = new TestLogger();
        var server = new ConsoleBridgeServer(input, output,
            new ConsoleBridgeOptions { Port = 0, OutputSendTimeoutMs = 50 }, logger);
        server.Start();
        try
        {
            // Seed one line: the connection's initial flush succeeds and the
            // read loop starts.
            output.Publish("seed");

            using var deadClient = new TcpClient { ReceiveBufferSize = 1024 };
            deadClient.Connect(IPAddress.Loopback, server.ActualPort);
            using (var seedReader = new StreamReader(
                       deadClient.GetStream(),
                       System.Text.Encoding.UTF8,
                       false,
                       1024,
                       leaveOpen: true))
            {
                Assert.Equal("seed", ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(
                    seedReader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs));
            }

            // Confirm the server exited the initial flush loop and entered
            // the live read/write loops before publishing the flood; otherwise
            // the flood can race into the initial flush loop and log an initial
            // flush warning instead of "Output write failed".
            using (var seedWriter = new StreamWriter(
                       deadClient.GetStream(),
                       new System.Text.UTF8Encoding(false),
                       1024,
                       leaveOpen: true)
            { AutoFlush = true })
            {
                await seedWriter.WriteLineAsync("established");
            }

            Assert.True(ConsoleBridgeTestInfrastructure.SpinUntil(
                () => input.TryDequeueCommand(out var cmd) && cmd == "established",
                ConsoleBridgeTestInfrastructure.CommandTimeoutMs),
                "the server must enter the read loop after the initial flush");

            // The client stops reading; a large publish now fills the send
            // buffer and the background writer fails on the send timeout.
            var longLine = new string('x', 64 * 1024);
            for (var i = 0; i < 1000; i++)
                output.Publish($"line {i}: {longLine}");

            Assert.True(ConsoleBridgeTestInfrastructure.SpinUntil(
                () => logger.SnapshotWarnings().Any(w =>
                    w.Contains("Output write failed", StringComparison.Ordinal)),
                ConsoleBridgeTestInfrastructure.OutputTimeoutMs),
                "the server must detach the dead connection after an output write failure");

            // With the slot freed, a new client connects and receives the
            // buffered backlog (the documented replay-on-next-connection);
            // under the original defect this connection would never be
            // serviced.
            using var nextClient = ConsoleBridgeTestInfrastructure.Connect(
                server.ActualPort, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            using var reader = new StreamReader(nextClient.GetStream());
            Assert.NotNull(ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(
                reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs));
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public async Task BacklogReplayToSlowClient_AbortsAtBudget_RemainingLinesReplayOnNextConnection()
    {
        // A slow-but-reading client drains the backlog below the per-line
        // send timeout, so the replay would otherwise hold the writer lock
        // for the full backlog duration and stall the game frame thread for
        // seconds. The flush runs on a bounded time budget: the remaining
        // lines stay buffered and replay on the next connection.
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var logger = new TestLogger();
        // A very large send timeout keeps per-line writes from ever timing
        // out (a timed-out line may already be half-delivered and would
        // replay duplicated on the next connection); with the flush budget
        // capped at one second, the budget abort is then the only mechanism
        // that ends the flush.
        var server = new ConsoleBridgeServer(input, output,
            new ConsoleBridgeOptions { Port = 0, OutputSendTimeoutMs = 10_000 }, logger);
        server.Start();
        try
        {
            // 8MB of backlog: the socket send buffer absorbs the first chunk
            // instantly; the rest blocks on every line (the client drains
            // slowly but continuously), so the time budget must end the
            // replay far below the per-line send timeout.
            const int lineCount = 1000;
            var longLine = new string('x', 8000);
            for (var i = 0; i < lineCount; i++)
                output.Publish($"line {i}: {longLine}");

            using var slowClient = ConsoleBridgeTestInfrastructure.Connect(
                server.ActualPort, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            var firstClientLineCount = 0;
            var budgetAbortSeen = false;
            using (var reader = new StreamReader(slowClient.GetStream()))
            {
                // Drain slowly and continuously (5ms per line, polling the
                // socket with a short timeout when the receive buffer is
                // empty): every replay write then blocks a few milliseconds
                // instead of timing out, so the time budget is the only
                // mechanism that ends the flush. Reading stops once the
                // budget abort has been observed and the buffer is drained
                // (EOF means the server detached the connection, which fails
                // the budget-abort assertion below).
                while (true)
                {
                    string? line;
                    try
                    {
                        reader.BaseStream.ReadTimeout = 100;
                        line = reader.ReadLine();
                    }
                    catch (IOException)
                    {
                        // Receive buffer empty: if the server's budget abort
                        // has been observed (either on a previous line or
                        // just now — the abort log races the client's last
                        // read), the flush is over; otherwise keep polling.
                        if (budgetAbortSeen
                            || logger.SnapshotWarnings().Any(w => w.Contains("time budget", StringComparison.Ordinal)))
                            break;
                        continue;
                    }

                    if (line is null)
                        break;

                    firstClientLineCount++;
                    if (logger.SnapshotWarnings().Any(w => w.Contains("time budget", StringComparison.Ordinal)))
                        budgetAbortSeen = true;
                    await Task.Delay(5, TestContext.Current.CancellationToken);
                    if (firstClientLineCount >= lineCount)
                        break;
                }
            }

            // The replay aborted at its time budget: not everything was sent.
            Assert.True(firstClientLineCount < lineCount,
                "the backlog replay must abort at its time budget for a slow reader");
            Assert.True(logger.SnapshotWarnings().Any(w => w.Contains("time budget", StringComparison.Ordinal)),
                "the replay must end via the budget abort, not a write failure");

            // Reconnect: the remaining lines replay on the next connection.
            using var nextClient = ConsoleBridgeTestInfrastructure.Connect(
                server.ActualPort, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            var replayedLineCount = 0;
            using (var reader = new StreamReader(nextClient.GetStream()))
            {
                while (ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(
                           reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs) is not null)
                {
                    replayedLineCount++;
                }
            }

            Assert.True(replayedLineCount > 100,
                "at least the tail of the backlog must survive for the next connection");
            Assert.Equal(lineCount, firstClientLineCount + replayedLineCount);
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public void EstablishedNonReadingClient_DoesNotBlockPublisherThread()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var logger = new TestLogger();
        var server = new ConsoleBridgeServer(
            input, output,
            new ConsoleBridgeOptions { Port = 0, OutputSendTimeoutMs = 500 }, logger);
        server.Start();

        try
        {
            using var deadClient = new TcpClient { ReceiveBufferSize = 1024 };
            deadClient.Connect(IPAddress.Loopback, server.ActualPort);

            // Confirm the connection is established and live output is flowing.
            using var deadReader = new StreamReader(deadClient.GetStream());
            output.Publish("probe_established");
            Assert.Equal("probe_established",
                ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(
                    deadReader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs));

            // Stop reading on deadClient and flood large payloads from the publisher thread.
            // Pre-build lines outside the timed window so GC allocations are not measured.
            var payload = new string('X', 64 * 1024);
            var lines = new string[1000];
            for (var i = 0; i < lines.Length; i++)
                lines[i] = $"flood_{i}_{payload}";

            var maxPublishMs = 0L;
            var sw = new Stopwatch();
            for (var i = 0; i < lines.Length; i++)
            {
                sw.Restart();
                output.Publish(lines[i]);
                sw.Stop();
                if (sw.ElapsedMilliseconds > maxPublishMs)
                    maxPublishMs = sw.ElapsedMilliseconds;
            }

            Assert.True(maxPublishMs < 150,
                $"Publisher thread stalled for {maxPublishMs} ms (OutputSendTimeoutMs=500); output writes must not block the publisher.");

            // The background writer still detaches the stalled client within the timeout.
            Assert.True(ConsoleBridgeTestInfrastructure.SpinUntil(
                    () => logger.SnapshotWarnings().Any(w => w.Contains("detached", StringComparison.Ordinal)),
                    timeoutMs: 5000),
                "Background writer should detach the non-reading client after OutputSendTimeoutMs.");
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public void TelnetCrNul_DoesNotInjectNullCharacterCommands()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        try
        {
            using var client = ConsoleBridgeTestInfrastructure.Connect(
                server.ActualPort, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            var stream = client.GetStream();

            // RFC 854 NVT sends bare CR as CR NUL (\r\0).
            var payload = Encoding.UTF8.GetBytes("first\r\0second\r\0\r\0third\r\n");
            stream.Write(payload, 0, payload.Length);
            stream.Flush();

            var received = new List<string>();
            Assert.True(ConsoleBridgeTestInfrastructure.SpinUntil(() =>
            {
                while (input.TryDequeueCommand(out var cmd))
                    received.Add(cmd);
                return received.Count >= 3;
            }, ConsoleBridgeTestInfrastructure.CommandTimeoutMs));

            Assert.Equal(["first", "second", "third"], received);
            Assert.False(input.TryDequeueCommand(out _));
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public void HttpPostRequest_IsRejectedAndClosesConnectionWithoutExecutingBody()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var logger = new TestLogger();
        var server = new ConsoleBridgeServer(
            input, output,
            new ConsoleBridgeOptions { Port = 0 }, logger);
        server.Start();

        try
        {
            foreach (var request in new[]
                     {
                         "POST / HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Length: 10\r\n\r\nsmuggled\r\n",
                         "CUSTOM / HTTP/1.1\r\nHost: 127.0.0.1\r\n\r\nsmuggled_custom\r\n",
                         "PRI * HTTP/2.0\r\n\r\nSM\r\n\r\nsmuggled_h2\r\n"
                     })
            {
                var beforeCount = logger.SnapshotWarnings()
                    .Count(w => w.Contains("Rejected HTTP request", StringComparison.Ordinal));
                using var httpClient = ConsoleBridgeTestInfrastructure.Connect(
                    server.ActualPort, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
                var rawHttp = Encoding.UTF8.GetBytes(request);
                httpClient.GetStream().Write(rawHttp, 0, rawHttp.Length);
                httpClient.GetStream().Flush();

                Assert.True(ConsoleBridgeTestInfrastructure.SpinUntil(
                    () => logger.SnapshotWarnings()
                        .Count(w => w.Contains("Rejected HTTP request", StringComparison.Ordinal)) > beforeCount,
                    ConsoleBridgeTestInfrastructure.CommandTimeoutMs));
            }

            // A legitimate follow-up client connects cleanly and only its command executes.
            using var normalClient = ConsoleBridgeTestInfrastructure.Connect(
                server.ActualPort, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            using var writer = new StreamWriter(normalClient.GetStream()) { AutoFlush = true };
            writer.WriteLine("legit_cmd");

            var received = new List<string>();
            Assert.True(ConsoleBridgeTestInfrastructure.SpinUntil(() =>
            {
                while (input.TryDequeueCommand(out var cmd))
                    received.Add(cmd);
                return received.Contains("legit_cmd");
            }, ConsoleBridgeTestInfrastructure.CommandTimeoutMs));

            Assert.Equal(["legit_cmd"], received);
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public void OutputBuffer_EnforcesCharacterBudgetWithOverflowWarning()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var server = new ConsoleBridgeServer(input, output, new ConsoleBridgeOptions { Port = 0 });
        server.Start();

        try
        {
            // Publish fewer than 1000 lines whose total size exceeds the 16M-char budget.
            var huge = new string('A', 2 * 1024 * 1024);
            for (var i = 0; i < 10; i++)
                output.Publish($"chunk_{i}_{huge}");

            using var client = ConsoleBridgeTestInfrastructure.Connect(
                server.ActualPort, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            using var reader = new StreamReader(client.GetStream());

            var firstLine = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(
                reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
            Assert.NotNull(firstLine);
            Assert.Contains("dropped due to buffer overflow", firstLine, StringComparison.Ordinal);
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public void Dispose_DuringStalledInitialReplay_CompletesPromptlyWithoutTimeoutWarning()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var logger = new TestLogger();
        var server = new ConsoleBridgeServer(
            input, output,
            new ConsoleBridgeOptions { Port = 0, OutputSendTimeoutMs = 10_000 }, logger);
        server.Start();

        try
        {
            // Fill the backlog past the loopback TCP send buffer so initial replay blocks.
            var line = new string('Z', 16 * 1024);
            for (var i = 0; i < 600; i++)
                output.Publish($"replay_{i}_{line}");

            using var stalledClient = new TcpClient { ReceiveBufferSize = 1024 };
            stalledClient.Connect(IPAddress.Loopback, server.ActualPort);

            // Wait until the server has entered initial replay and pushed bytes into the peer's receive buffer.
            Assert.True(ConsoleBridgeTestInfrastructure.SpinUntil(
                () => stalledClient.Available > 0,
                ConsoleBridgeTestInfrastructure.OutputTimeoutMs));
            Thread.Sleep(50);

            var sw = Stopwatch.StartNew();
            server.Dispose();
            sw.Stop();

            Assert.True(sw.ElapsedMilliseconds < 2000,
                $"Dispose stalled for {sw.ElapsedMilliseconds} ms during blocked initial replay.");
            Assert.DoesNotContain(
                logger.SnapshotWarnings(),
                w => w.Contains("did not stop within the join timeout", StringComparison.Ordinal));
        }
        finally
        {
            server.Dispose();
        }
    }
}
