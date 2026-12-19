using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Origo.Core.Runtime.Console;
using Origo.TestSupport;
using Xunit;

namespace Origo.ConsoleBridge.Tests;

public class ConsoleBridgeServerLifecycleTests
{
    [Fact]
    public void Start_Stop_NoExceptions()
    {
        var (server, _) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        Assert.True(server.ActualPort > 0, "server should bind to a port after Start");
        var ex = Record.Exception(() => server.Dispose());
        Assert.Null(ex);
    }

    [Fact]
    public void Start_AfterDispose_Throws()
    {
        var (server, _) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        server.Dispose();
        Assert.Throws<ObjectDisposedException>(() => server.Start());
    }

    [Fact]
    public void DoubleDispose_DoesNotThrow()
    {
        var (server, _) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        server.Dispose();
        var ex = Record.Exception(() => server.Dispose());
        Assert.Null(ex);
    }


    [Fact]
    public void Dispose_StopsAcceptingNewConnections()
    {
        var (server, _) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;
        server.Dispose();

        ConsoleBridgeTestInfrastructure.AssertConnectionRefused(port, 200);
    }

    [Fact]
    public async Task Dispose_WhileClientConnected_NoHang()
    {
        var (server, _) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);

        var disposed = false;
        var disposeTask = Task.Run(() =>
        {
            server.Dispose();
            disposed = true;
        }, TestContext.Current.CancellationToken);

        await disposeTask.WaitAsync(TimeSpan.FromMilliseconds(3000), TestContext.Current.CancellationToken);
        Assert.True(disposed);
    }

    [Fact]
    public void ActualPort_ReflectsAssignedPort()
    {
        var (server, _) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        Assert.True(server.ActualPort > 0);
        server.Dispose();
    }

    [Fact]
    public void Listener_BindsOnlyLoopback()
    {
        var (server, _) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        try
        {
            var field = typeof(ConsoleBridgeServer).GetField(
                "_listener", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var listener = (TcpListener)field.GetValue(server)!;
            Assert.Equal(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Address);
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public void SecondConnection_WhileFirstActive_FirstClientStillWorks()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client1 = new TcpClient();
        client1.Connect(IPAddress.Loopback, port);
        using var writer1 = new StreamWriter(client1.GetStream()) { AutoFlush = true };

        writer1.WriteLine("from_first");
        var ok1 = ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "from_first", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok1, "'from_first' should arrive from first client");

        // Single-connection model: a second connection is accepted into the OS
        // backlog but not serviced while the first client holds the slot.
        using (var client2 = new TcpClient())
        {
            client2.Connect(IPAddress.Loopback, port);
            using var writer2 = new StreamWriter(client2.GetStream()) { AutoFlush = true };
            writer2.WriteLine("from_second");
        }

        writer1.WriteLine("still_works");
        var ok2 = ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "still_works", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok2, "'still_works' should arrive - first client stays functional while a second connection waits");

        server.Dispose();
    }

    [Fact]
    public void SecondConnection_WhileFirstActive_CommandNotServiced()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client1 = new TcpClient();
        client1.Connect(IPAddress.Loopback, port);
        using var writer1 = new StreamWriter(client1.GetStream()) { AutoFlush = true };

        writer1.WriteLine("from_first");

        using (var client2 = new TcpClient())
        {
            client2.Connect(IPAddress.Loopback, port);
            using var writer2 = new StreamWriter(client2.GetStream()) { AutoFlush = true };
            writer2.WriteLine("from_second");
        }

        // Sentinel is written on the first (serviced) connection after the second
        // connection's command. Once the sentinel arrives, the server has processed
        // the first client's stream past this point, so a serviced 'from_second'
        // would already have been enqueued.
        writer1.WriteLine("sentinel");

        var received = new List<string>();
        var sawSentinel = ConsoleBridgeTestInfrastructure.SpinUntil(() =>
        {
            while (input.TryDequeueCommand(out var l))
                received.Add(l);
            return received.Contains("sentinel");
        }, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);

        Assert.True(sawSentinel, "sentinel from first client should be serviced");
        Assert.Contains("from_first", received);
        Assert.DoesNotContain("from_second", received);

        server.Dispose();
    }

    [Fact]
    public void ClientDisconnect_ServerAcceptsNewConnection()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using (var client = new TcpClient())
        {
            client.Connect(IPAddress.Loopback, port);
        }

        using var client2 = ConsoleBridgeTestInfrastructure.Connect(port, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        using var writer = new StreamWriter(client2.GetStream()) { AutoFlush = true };

        writer.WriteLine("after_reconnect");

        var ok = ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "after_reconnect", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok, "'after_reconnect' should arrive after disconnect/reconnect");

        server.Dispose();
    }

    [Fact]
    public void ClientDisconnect_ThenThirdAccepted()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using (var client = new TcpClient())
        {
            client.Connect(IPAddress.Loopback, port);
        }

        using (var client2 = ConsoleBridgeTestInfrastructure.Connect(port, ConsoleBridgeTestInfrastructure.CommandTimeoutMs))
        {
        }

        using var client3 = ConsoleBridgeTestInfrastructure.Connect(port, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        using var writer = new StreamWriter(client3.GetStream()) { AutoFlush = true };

        writer.WriteLine("third");

        var ok = ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "third", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok, "'third' should arrive after two disconnect/reconnect cycles");

        server.Dispose();
    }

    [Fact]
    public void ClientImmediateDisconnect_ServerRecovers()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using (var client = new TcpClient())
        {
            client.Connect(IPAddress.Loopback, port);
        }

        using var client2 = ConsoleBridgeTestInfrastructure.Connect(port, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        using var writer = new StreamWriter(client2.GetStream()) { AutoFlush = true };
        writer.WriteLine("after_immediate");

        var ok = ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "after_immediate", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok, "'after_immediate' should arrive after immediate disconnect/reconnect");

        server.Dispose();
    }

    [Fact]
    public void MidSession_ClientHardDisconnect_ServerRecovers()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.WriteLine("in_session");
        var ok1 = ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "in_session", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok1, "'in_session' should arrive from initial client");

        client.Client.Dispose();

        using var client2 = ConsoleBridgeTestInfrastructure.Connect(port, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        using var writer2 = new StreamWriter(client2.GetStream()) { AutoFlush = true };
        writer2.WriteLine("after_hard_disconnect");

        var ok2 = ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "after_hard_disconnect", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok2, "'after_hard_disconnect' should arrive after hard disconnect recovery");

        server.Dispose();
    }

    [Fact]
    public void MidSession_ClientAbort_NextConnectionAccepted()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using (var client = new TcpClient())
        {
            client.Connect(IPAddress.Loopback, port);
            using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
            writer.WriteLine("before_abort");
            var ok1 = ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "before_abort", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            Assert.True(ok1, "'before_abort' should arrive from initial client");
        }

        using var client2 = ConsoleBridgeTestInfrastructure.Connect(port, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        using var writer2 = new StreamWriter(client2.GetStream()) { AutoFlush = true };
        writer2.WriteLine("after_abort");

        var ok2 = ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "after_abort", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok2, "'after_abort' should arrive after abort recovery");

        server.Dispose();
        Assert.Equal(0, server.ActualPort);
    }

    [Fact]
    public async Task RapidDisconnectDuringOutputBroadcast_NoUnhandledDisposalException()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;
        try
        {
            for (var i = 0; i < 6; i++)
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken);
                var writeTask = Task.Run(() =>
                {
                    for (var j = 0; j < 20; j++)
                        output.Publish($"burst-{i}-{j}");
                }, TestContext.Current.CancellationToken);
                client.Client.Close(0);
                await writeTask;
            }
        }
        finally
        {
            server.Dispose();
        }

        Assert.Equal(0, server.ActualPort);
    }

    [Fact]
    public void RapidStartAndDispose_LogsNoErrors()
    {
        for (var i = 0; i < 10; i++)
        {
            var logger = new TestLogger();
            var server = new ConsoleBridgeServer(
                new ConsoleInputBuffer(),
                new ConsoleOutputChannel(),
                new ConsoleBridgeOptions { Port = 0 },
                logger);
            server.Start();
            server.Dispose();

            Assert.Empty(logger.Errors);
        }
    }

    [Fact]
    public async Task ConcurrentOutputDuringRepeatedDisconnects_NeverThrowsToPublisher()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;
        using var stop = new CancellationTokenSource();
        Exception? publishException = null;

        var publisher = Task.Run(() =>
        {
            try
            {
                var i = 0;
                while (!stop.IsCancellationRequested)
                    output.Publish($"line_{i++}");
            }
            catch (Exception ex)
            {
                publishException = ex;
            }
        }, TestContext.Current.CancellationToken);

        try
        {
            for (var round = 0; round < 15; round++)
            {
                using var client = new TcpClient();
                client.Connect(IPAddress.Loopback, port);
                var stream = client.GetStream();
                var ping = Encoding.UTF8.GetBytes("ping\n");
                stream.Write(ping, 0, ping.Length);
                await Task.Delay(5, TestContext.Current.CancellationToken);
            }
        }
        finally
        {
            await stop.CancelAsync();
            await publisher;
            server.Dispose();
        }

        Assert.Null(publishException);
    }

    [Fact]
    public void TelnetIacDontPrefixBytes_DoNotSwitchInputStreamToUtf16()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        try
        {
            using var client = new TcpClient();
            client.Connect(IPAddress.Loopback, server.ActualPort);
            var stream = client.GetStream();

            // 0xFF 0xFE matches the UTF-16LE BOM; with BOM auto-detection
            // disabled the stream stays UTF-8 so subsequent ASCII commands decode.
            byte[] payload = [0xFF, 0xFE, 0x01, (byte)'\n', .. Encoding.UTF8.GetBytes("help\n")];
            stream.Write(payload, 0, payload.Length);
            stream.Flush();

            var sawHelp = ConsoleBridgeTestInfrastructure.SpinUntil(
                () => input.TryDequeueCommand(out var line) && line == "help",
                ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            Assert.True(sawHelp, "UTF-8 command after 0xFF 0xFE prefix must decode normally.");
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public async Task BacklogReplay_PreservesFifoOrder_AndDoesNotBlockConcurrentPublishers()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var server = new ConsoleBridgeServer(
            input, output, new ConsoleBridgeOptions { Port = 0, OutputSendTimeoutMs = 200 }, new TestLogger());
        server.Start();
        try
        {
            // Seed backlog (including overflow) before any client connects.
            for (var i = 0; i < 1050; i++)
                output.Publish($"backlog_{i}");

            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, server.ActualPort, TestContext.Current.CancellationToken);
            using var reader = new StreamReader(client.GetStream(), Encoding.UTF8);

            var received = new List<string>(1011);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            // Synchronize on the first replayed line (overflow warning) so the
            // server has deterministically dequeued the initial 1000-line batch
            // before live lines are published (no race evicting backlog lines).
            var firstLine = await reader.ReadLineAsync(cts.Token);
            Assert.NotNull(firstLine);
            received.Add(firstLine);

            // Publish live lines concurrently while backlog replay is draining.
            for (var i = 0; i < 10; i++)
                output.Publish($"live_{i}");

            while (received.Count < 1011)
            {
                var line = await reader.ReadLineAsync(cts.Token);
                if (line is null)
                    break;
                received.Add(line);
            }

            Assert.Equal(1011, received.Count);
            Assert.Contains("50 output line(s) were dropped", firstLine, StringComparison.Ordinal);
            var lastBacklogIdx = received.FindIndex(l => l == "backlog_1049");
            var firstLiveIdx = received.FindIndex(l => l == "live_0");
            Assert.True(lastBacklogIdx >= 0, "Expected final backlog line.");
            Assert.True(firstLiveIdx > lastBacklogIdx, "Live output must arrive strictly after replayed backlog.");
            Assert.Equal("live_9", received[^1]);
        }
        finally
        {
            server.Dispose();
        }
    }

    [Fact]
    public void RequeueUnsentBacklog_PreservesFifoOrderAndCapWithOverflowAccounting()
    {
        var server = new ConsoleBridgeServer(new ConsoleInputBuffer(), new ConsoleOutputChannel());
        var pendingField = typeof(ConsoleBridgeServer).GetField(
            "_pendingOutput", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var droppedField = typeof(ConsoleBridgeServer).GetField(
            "_droppedLineCount", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var requeueMethod = typeof(ConsoleBridgeServer).GetMethod(
            "RequeueUnsentBacklog", BindingFlags.Instance | BindingFlags.NonPublic)!;

        var pending = (Queue<string>)pendingField.GetValue(server)!;
        pending.Enqueue("newer_1");
        pending.Enqueue("newer_2");

        var batch = new List<string> { "sent_0", "unsent_1", "unsent_2" };
        requeueMethod.Invoke(server, [3, batch, 1]);

        Assert.Equal(["unsent_1", "unsent_2", "newer_1", "newer_2"], [.. pending]);
        Assert.Equal(3, (int)droppedField.GetValue(server)!);

        // Overflow trim path: exceeds 1000-line cap and increments _droppedLineCount.
        var bigBatch = new List<string>(1005);
        for (var i = 0; i < 1005; i++)
            bigBatch.Add($"b_{i}");
        requeueMethod.Invoke(server, [0, bigBatch, 0]);
        Assert.Equal(1000, pending.Count);
        Assert.True((int)droppedField.GetValue(server)! >= 9);
        server.Dispose();
    }
}
