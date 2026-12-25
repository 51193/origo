using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Origo.Core.Runtime.Console;
using Xunit;

namespace Origo.ConsoleBridge.Tests;

public class ConsoleBridgeServerCommunicationTests
{
    [Fact]
    public void ClientSendCommand_ArrivesInInputQueue()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.WriteLine("help");

        string? cmd = null;
        var ok = ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out cmd), ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok, "Command should arrive in input queue");
        Assert.Equal("help", cmd);

        server.Dispose();
    }

    [Fact]
    public void ClientSendMultipleCommands_ArriveInFifoOrder()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.WriteLine("first");
        writer.WriteLine("second");
        writer.WriteLine("third");

        var lines = new List<string>();
        ConsoleBridgeTestInfrastructure.SpinUntil(() =>
        {
            while (input.TryDequeueCommand(out var l))
                lines.Add(l);
            return lines.Count >= 3;
        }, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);

        Assert.Equal(3, lines.Count);
        Assert.Equal("first", lines[0]);
        Assert.Equal("second", lines[1]);
        Assert.Equal("third", lines[2]);

        server.Dispose();
    }

    [Fact]
    public void ClientSendCommand_ManyCommands_StressTest()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        for (var i = 0; i < ConsoleBridgeTestInfrastructure.StressCommandCount; i++)
            writer.WriteLine($"cmd_{i}");

        var count = 0;
        ConsoleBridgeTestInfrastructure.SpinUntil(() =>
        {
            while (input.TryDequeueCommand(out _))
                count++;
            return count >= ConsoleBridgeTestInfrastructure.StressCommandCount;
        }, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);

        Assert.True(count >= ConsoleBridgeTestInfrastructure.StressCommandCount, $"Expected >= {ConsoleBridgeTestInfrastructure.StressCommandCount}, got {count}");

        server.Dispose();
    }

    [Fact]
    public void ClientSendCommand_LongLine_Arrives()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        var longCmd = new string('x', 4096);
        writer.WriteLine(longCmd);

        string? cmd = null;
        ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out cmd) && cmd == longCmd, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
        Assert.Equal(longCmd, cmd);

        server.Dispose();
    }

    [Fact]
    public void ClientSendCommand_LineOverConfiguredLimit_IsRejected()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        using var server = new ConsoleBridgeServer(input, output,
            new ConsoleBridgeOptions { MaxInputLineLength = 32 });
        server.Start();

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, server.ActualPort);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.WriteLine(new string('x', 100));

        // The server must close the connection rather than enqueue the
        // over-limit line. Reading blocks until close; a timeout means the
        // connection stayed open and the line was accepted.
        client.GetStream().ReadTimeout = 2000;
        var buffer = new byte[1];
        Assert.Equal(0, client.GetStream().Read(buffer, 0, 1));
        Assert.False(input.TryDequeueCommand(out _));
    }

    [Fact]
    public void ClientSendCommand_CrlfAtExactLimit_Arrives()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        using var server = new ConsoleBridgeServer(input, output,
            new ConsoleBridgeOptions { MaxInputLineLength = 32 });
        server.Start();

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, server.ActualPort);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        var line = new string('x', 32);
        writer.Write(line + "\r\n");

        string? cmd = null;
        var ok = ConsoleBridgeTestInfrastructure.SpinUntil(
            () => input.TryDequeueCommand(out cmd), ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok, "An exact-limit CRLF line should be accepted.");
        Assert.Equal(line, cmd);
    }

    [Fact]
    public void ClientSendCommand_LoneCr_DispatchesImmediately()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, server.ActualPort);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.Write("help\r");

        string? cmd = null;
        var ok = ConsoleBridgeTestInfrastructure.SpinUntil(
            () => input.TryDequeueCommand(out cmd), ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok, "A lone CR must terminate the line without waiting for another byte.");
        Assert.Equal("help", cmd);

        server.Dispose();
    }

    [Fact]
    public void ClientSendCommand_UnterminatedLineAtEof_IsDiscarded()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, server.ActualPort);
        using var stream = client.GetStream();

        // A valid command without its CR/LF terminator, followed by a
        // half-close: the server must discard it instead of executing it.
        var bytes = System.Text.Encoding.UTF8.GetBytes("snd_count");
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
        client.Client.Shutdown(SocketShutdown.Send);

        // A graceful server close surfaces as a zero-byte read; a timeout means
        // the connection stayed open.
        stream.ReadTimeout = 2000;
        var buffer = new byte[1];
        Assert.Equal(0, stream.Read(buffer, 0, 1));
        Assert.False(input.TryDequeueCommand(out var line),
            $"An unterminated line must not be executed; got '{line}'.");

        server.Dispose();
    }

    [Fact]
    public void ClientSendCommand_TerminatedLineThenUnterminatedTail_ExecutesOnlyTerminated()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, server.ActualPort);
        using var stream = client.GetStream();

        // One CRLF-framed command followed by an unterminated tail on the same
        // connection: the half-close must dispatch exactly the framed line.
        var bytes = System.Text.Encoding.UTF8.GetBytes("snd_count\r\nkill_all");
        stream.Write(bytes, 0, bytes.Length);
        stream.Flush();
        client.Client.Shutdown(SocketShutdown.Send);

        // A graceful server close surfaces as a zero-byte read; a timeout means
        // the connection stayed open.
        stream.ReadTimeout = 2000;
        var buffer = new byte[1];
        Assert.Equal(0, stream.Read(buffer, 0, 1));

        Assert.True(input.TryDequeueCommand(out var line));
        Assert.Equal("snd_count", line);
        Assert.False(input.TryDequeueCommand(out var tail),
            $"The unterminated tail must not be executed; got '{tail}'.");

        server.Dispose();
    }

    [Fact]
    public void ClientSendCommand_Unicode_Arrives()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.WriteLine("héllo 世界 🌍");

        string? cmd = null;
        ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out cmd) && cmd == "héllo 世界 🌍", ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
        Assert.Equal("héllo 世界 🌍", cmd);

        server.Dispose();
    }

    [Fact]
    public void ClientSendCommand_LeadingAndTrailingWhitespace_Trimmed()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.WriteLine("  \t  hello  \t  ");

        string? cmd = null;
        ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out cmd) && cmd == "hello", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.Equal("hello", cmd);

        server.Dispose();
    }

    [Fact]
    public void TelnetIacNegotiationPrefix_IsStrippedFromFirstCommand()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        var stream = client.GetStream();

        // Standard Telnet IAC negotiation: DO TERMINAL-TYPE (FF FD 18),
        // WILL NAWS (FF FB 1F), subnegotiation (FF FA 18 00 FF F0), then "help\r\n".
        byte[] payload =
        [
            0xFF, 0xFD, 0x18,
            0xFF, 0xFB, 0x1F,
            0xFF, 0xFA, 0x18, 0x00, 0xFF, 0xF0,
            (byte)'h', (byte)'e', (byte)'l', (byte)'p', (byte)'\r', (byte)'\n'
        ];
        stream.Write(payload, 0, payload.Length);
        stream.Flush();

        string? cmd = null;
        var ok = ConsoleBridgeTestInfrastructure.SpinUntil(
            () => input.TryDequeueCommand(out cmd),
            ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok, "Expected command after Telnet IAC negotiation bytes.");
        Assert.Equal("help", cmd);

        // Escaped IAC IAC (FF FF) followed by literal 0xF0 inside SB..SE must NOT
        // terminate subnegotiation early.
        byte[] escapedSubneg =
        [
            0xFF, 0xFA, 0x18, 0xFF, 0xFF, 0xF0, (byte)'x', (byte)'y', 0xFF, 0xF0,
            (byte)'p', (byte)'i', (byte)'n', (byte)'g', (byte)'\r', (byte)'\n'
        ];
        stream.Write(escapedSubneg, 0, escapedSubneg.Length);
        stream.Flush();

        string? cmd2 = null;
        var ok2 = ConsoleBridgeTestInfrastructure.SpinUntil(
            () => input.TryDequeueCommand(out cmd2),
            ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok2, "Expected command after escaped IAC IAC inside subnegotiation.");
        Assert.Equal("ping", cmd2);

        server.Dispose();
    }

    [Fact]
    public void BlankLines_AreNotEnqueued()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.WriteLine("   ");
        writer.WriteLine("");
        writer.WriteLine("valid");

        var ok = ConsoleBridgeTestInfrastructure.SpinUntil(() =>
        {
            while (input.TryDequeueCommand(out var l))
                if (l == "valid")
                    return true;
            return false;
        }, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        Assert.True(ok, "Only 'valid' should appear in input queue (blank/whitespace lines filtered)");

        server.Dispose();
    }

    [Fact]
    public void ClientSendCommand_OnlyWhitespace_NothingEnqueued()
    {
        var (server, (input, _)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        writer.WriteLine("\t  ");
        writer.WriteLine("    ");
        writer.WriteLine("__SENTINEL__");

        ConsoleBridgeTestInfrastructure.SpinUntil(() => input.TryDequeueCommand(out var l) && l == "__SENTINEL__", ConsoleBridgeTestInfrastructure.CommandTimeoutMs);

        Assert.False(input.TryDequeueCommand(out _));

        server.Dispose();
    }

    [Fact]
    public void OutputChannel_Publish_ArrivesAtClient()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        output.Publish("hello from console");

        var line = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
        Assert.NotNull(line);
        Assert.Equal("hello from console", line);

        server.Dispose();
    }

    [Fact]
    public void OutputChannel_MultiplePublishes_AllDelivered()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        output.Publish("line1");
        output.Publish("line2");
        output.Publish("line3");

        var received = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var line = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
            Assert.NotNull(line);
            received.Add(line!);
        }

        Assert.Equal(3, received.Count);
        Assert.Equal("line1", received[0]);
        Assert.Equal("line2", received[1]);
        Assert.Equal("line3", received[2]);

        server.Dispose();
    }

    [Fact]
    public void OutputChannel_PublishNullString_Throws()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();

        Assert.Throws<ArgumentNullException>(() => output.Publish(null!));

        server.Dispose();
    }

    [Fact]
    public void OutputChannel_LargeVolume_ManyLines_AllDelivered()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        for (var i = 0; i < ConsoleBridgeTestInfrastructure.StressCommandCount; i++)
            output.Publish($"out_{i}");

        var count = 0;
        for (var i = 0; i < ConsoleBridgeTestInfrastructure.StressCommandCount; i++)
        {
            var line = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
            if (line is null)
                break;
            count++;
        }

        Assert.True(count >= ConsoleBridgeTestInfrastructure.StressCommandCount, $"Expected >= {ConsoleBridgeTestInfrastructure.StressCommandCount}, got {count}");

        server.Dispose();
    }

    [Fact]
    public async Task OutputChannel_ConcurrentPublish_AllDelivered()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        const int concurrentCount = 10;
        var tasks = new Task[concurrentCount];
        for (var t = 0; t < concurrentCount; t++)
        {
            var prefix = t;
            tasks[t] = Task.Run(() =>
            {
                for (var i = 0; i < 10; i++)
                    output.Publish($"t{prefix}_{i}");
            }, TestContext.Current.CancellationToken);
        }

        await Task.WhenAll(tasks);

        var received = new List<string>();
        string? line;
        while ((line = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs)) is not null)
            received.Add(line);

        Assert.True(received.Count >= concurrentCount * 10,
            $"Expected >= {concurrentCount * 10}, got {received.Count}");

        server.Dispose();
    }

    [Fact]
    public async Task ClientDisconnect_OutputLineBufferedForNextConnection()
    {
        var input = new ConsoleInputBuffer();
        var output = new ConsoleOutputChannel();
        var server = new ConsoleBridgeServer(input, output);
        server.Start();
        var port = server.ActualPort;

        // Connect a client and confirm the server accepted it (the read loop
        // is active, so the output writer is attached).
        using (var client = new TcpClient())
        {
            client.Connect(IPAddress.Loopback, port);
            using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };
            using var reader = new StreamReader(client.GetStream());
            writer.WriteLine("warmup");
            Assert.True(ConsoleBridgeTestInfrastructure.SpinUntil(
                () => input.TryDequeueCommand(out var cmd) && cmd == "warmup",
                ConsoleBridgeTestInfrastructure.CommandTimeoutMs));

            // Gracefully disconnect (FIN) and wait for the server's EOF. The
            // server exits its read loop and closes the connection only after
            // detaching the writer, so EOF guarantees the disconnect is fully
            // processed. Publishing before that confirmation is a race — the
            // write can succeed into the void and the line is lost with the
            // closing connection.
            client.Client.Shutdown(SocketShutdown.Send);
            using var cts = new CancellationTokenSource(ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
            Assert.Null(await reader.ReadLineAsync(cts.Token));
        }

        // The writer is detached, so the line is buffered and must be
        // delivered to the next connection.
        output.Publish("orphaned_line");

        using var client2 = ConsoleBridgeTestInfrastructure.Connect(port,
            ConsoleBridgeTestInfrastructure.CommandTimeoutMs);
        using var reader2 = new StreamReader(client2.GetStream());

        var received = new List<string>();
        ConsoleBridgeTestInfrastructure.SpinUntil(() =>
        {
            var line = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader2,
                ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
            if (line is null)
                return false;
            received.Add(line);
            return received.Contains("orphaned_line");
        }, ConsoleBridgeTestInfrastructure.CommandTimeoutMs);

        Assert.Contains("orphaned_line", received);

        server.Dispose();
    }

    [Fact]
    public void PendingOutput_BufferOverflow_DropsOldestLines()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        var bufferLimit = 1000;
        var totalLines = bufferLimit + 1;
        for (var i = 0; i < totalLines; i++)
            output.Publish($"pending_{i}");

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        using var writer = new StreamWriter(client.GetStream()) { AutoFlush = true };

        var received = new List<string>();
        for (var i = 0; i < totalLines + 1; i++)
        {
            var line = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
            if (line is null)
                break;
            received.Add(line);
        }

        Assert.Equal(bufferLimit + 1, received.Count);
        Assert.Contains("dropped due to buffer overflow", received[0]);
        Assert.Equal("pending_1", received[1]);
        Assert.Equal($"pending_{bufferLimit}", received[^1]);
        Assert.DoesNotContain("pending_0", received);

        server.Dispose();
    }

    [Fact]
    public void PendingOutput_WithinLimit_AllDeliveredOnConnect()
    {
        var (server, (_, output)) = ConsoleBridgeTestInfrastructure.CreateStartedServer();
        var port = server.ActualPort;

        var lineCount = 500;
        for (var i = 0; i < lineCount; i++)
            output.Publish($"pending_{i}");

        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());

        var received = new List<string>();
        for (var i = 0; i < lineCount; i++)
        {
            var line = ConsoleBridgeTestInfrastructure.ReadLineWithTimeout(reader, ConsoleBridgeTestInfrastructure.OutputTimeoutMs);
            if (line is null)
                break;
            received.Add(line);
        }

        Assert.Equal(lineCount, received.Count);
        Assert.Equal("pending_0", received[0]);
        Assert.Equal($"pending_{lineCount - 1}", received[^1]);

        server.Dispose();
    }
}
