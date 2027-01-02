using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Origo.Core.Abstractions.Console;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Logging;

namespace Origo.ConsoleBridge;

/// <summary>
///     TCP console bridge server. Single-connection mode: handles one
///     client connection at a time. The accept loop waits for the current
///     handler to finish before accepting the next connection;
///     new connections naturally wait in the OS backlog queue.
/// </summary>
public sealed class ConsoleBridgeServer : IDisposable
{
    private const int _maxPendingOutputLines = 1000;
    private const long _maxPendingOutputChars = 16L * 1024 * 1024;
    private const int _disposeGraceTimeoutMs = 50;
    private const int _disposeJoinTimeoutMs = 3000;
    private const int _wakeConnectTimeoutMs = 500;
    private static readonly UTF8Encoding _utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly IConsoleInputSource _input;
    private readonly ILogger _logger;
    private readonly ConsoleBridgeOptions _options;
    private readonly IConsoleOutputChannel _output;
    private readonly Queue<string> _pendingOutput = new();

    private readonly Lock _lifecycleLock = new();
    private readonly Lock _writerLock = new();
    private readonly CancellationTokenSource _cts = new();

    private TcpListener? _listener;
    private TcpClient? _activeClient;
    private int _outputSendTimeoutMs;
    private int _maxInputLineLength;
    private long _outputSubId;
    private int _started;
    private int _droppedLineCount;
    private long _pendingOutputChars;
    private Channel<byte>? _outputSignal;
    private bool _detachRequested;
    private int _disposeRequested;
    private Task? _acceptTask;

    /// <summary>
    ///     Creates a bridge server forwarding client console input to
    ///     <paramref name="input" /> and publishing server output on
    ///     <paramref name="output" />.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="input" /> or <paramref name="output" /> is null.</exception>
    public ConsoleBridgeServer(
        IConsoleInputSource input,
        IConsoleOutputChannel output,
        ConsoleBridgeOptions? options = null,
        ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        _input = input;
        _output = output;
        _options = options ?? new ConsoleBridgeOptions();
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    ///     The port the server is actually listening on (may differ from the
    ///     configured port when the configured one is 0/auto-assigned).
    /// </summary>
    public int ActualPort { get; private set; }

    /// <summary>
    ///     Stops accepting connections, joins the accept loop, closes the
    ///     listener, cancels active reads, and releases the output
    ///     subscription. A pending accept is woken before listener teardown
    ///     so no accept can be abandoned half-open. Idempotent.
    /// </summary>
    public void Dispose()
    {
        TcpListener? listener;
        Task? acceptTask;
        long outputSubId;
        int port;

        lock (_lifecycleLock)
        {
            if (Interlocked.Exchange(ref _disposeRequested, 1) != 0)
                return;

            // Cancel active reads first. The token must never be passed to
            // AcceptTcpClientAsync; a pending accept is woken separately below.
            _cts.Cancel();

            // Do not dispose the stream here: the connection handler owns the
            // NetworkStream and its reader/writer. _cts.Cancel() unblocks the
            // read/write loops, and its finally block closes the stream/client
            // once in order (a graceful FIN).
            Channel<byte>? outputSignal;
            lock (_writerLock)
            {
                outputSignal = _outputSignal;
                _outputSignal = null;
            }

            outputSignal?.Writer.TryComplete();

            listener = _listener;
            acceptTask = _acceptTask;
            outputSubId = _outputSubId;
            port = ActualPort;

            _listener = null;
            _acceptTask = null;
            _outputSubId = 0;
            ActualPort = 0;
            _started = 0;
        }

        // A pending accept cannot be stopped by just closing the listener:
        // the abort can race an accept that already completed at the OS level
        // and leave the peer connected to a socket nobody owns. Wake the
        // pending accept with a loopback connection instead, let the loop
        // observe the cancellation, and only then close the listener.
        TryWakePendingAccept(acceptTask, port);

        var acceptLoopCompleted = true;
        if (acceptTask is not null)
        {
            acceptLoopCompleted = false;
            try
            {
                // Give active connection handlers a brief grace window for
                // orderly teardown; if a handler is blocked in a synchronous
                // replay or output write to a stalled peer, close the active
                // client socket so Dispose completes well within the join cap.
                acceptLoopCompleted = acceptTask.Wait(_disposeGraceTimeoutMs);
                if (!acceptLoopCompleted)
                {
                    TcpClient? activeClient;
                    lock (_writerLock)
                    {
                        activeClient = _activeClient;
                    }

                    activeClient?.Close();
                    acceptLoopCompleted = acceptTask.Wait(_disposeJoinTimeoutMs - _disposeGraceTimeoutMs);
                }

                if (!acceptLoopCompleted)
                    _logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                        new LogMessageBuilder().Build("Accept loop did not stop within the join timeout."));
            }
            catch (AggregateException ex)
            {
                // Task.Wait only ever throws AggregateException; a faulted accept
                // loop is logged as an Error so the host can restart the server
                // (matching the documented exception-propagation strategy).
                // Cancellation during shutdown is normal and not an error.
                acceptLoopCompleted = true;
                foreach (var inner in ex.InnerExceptions)
                    if (inner is not OperationCanceledException)
                        _logger.Log(LogLevel.Error, nameof(ConsoleBridgeServer),
                            new LogMessageBuilder().Build($"Accept loop faulted: {inner.Message}"));
            }
        }

        // On the normal path the accept task completed, so no
        // AcceptTcpClientAsync call is in flight while the listening socket
        // is destroyed. If the bounded join timed out, the listener is still
        // torn down to release the port; a pending accept/peer from the
        // stuck loop is an accepted best-effort shutdown edge.
        listener?.Stop();
        listener?.Dispose();
        if (outputSubId != 0)
            _output.Unsubscribe(outputSubId);

        lock (_writerLock)
        {
            _pendingOutput.Clear();
            _pendingOutputChars = 0;
            _droppedLineCount = 0;
        }

        // Only dispose the CTS once the accept loop has actually stopped.
        // Disposing it while the loop is still running makes the task
        // register callbacks on a disposed token and surface a misleading
        // "non-cancellation error" log for a normal shutdown race.
        if (acceptLoopCompleted)
            _cts.Dispose();
    }

    /// <summary>
    ///     Starts listening for a single console connection. Idempotent; a
    ///     failed start rolls back its acquired resources so the same
    ///     instance can be retried.
    /// </summary>
    /// <exception cref="ObjectDisposedException">
    ///     Thrown when called after <see cref="Dispose" />.
    /// </exception>
    public void Start()
    {
        lock (_lifecycleLock)
        {
            ObjectDisposedException.ThrowIf(IsDisposeRequested(), this);
            if (_started != 0)
                return;

            TcpListener? listener = null;
            try
            {
                // Socket.SendTimeout treats 0 as "infinite": a non-positive
                // configured timeout would silently reintroduce the frame-thread
                // stall the bounded send timeout exists to prevent.
                if (_options.OutputSendTimeoutMs <= 0)
                    throw new ArgumentOutOfRangeException(nameof(_options), _options.OutputSendTimeoutMs,
                        "OutputSendTimeoutMs must be positive; zero or negative values disable the " +
                        "bounded send timeout (Socket.SendTimeout semantics).");
                if (_options.MaxInputLineLength <= 0)
                    throw new ArgumentOutOfRangeException(nameof(_options), _options.MaxInputLineLength,
                        "MaxInputLineLength must be positive.");

                _outputSendTimeoutMs = _options.OutputSendTimeoutMs;
                _maxInputLineLength = _options.MaxInputLineLength;

                listener = new TcpListener(IPAddress.Loopback, _options.Port);
                // On POSIX, SO_REUSEADDR allows quick TIME_WAIT rebind without
                // allowing dual active listeners; on Windows it permits port
                // hijacking by another process, so keep it POSIX-only.
                if (!OperatingSystem.IsWindows())
                    listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                listener.Start();

                var boundPort = ((IPEndPoint)listener.LocalEndpoint).Port;
                if (_outputSubId == 0)
                    _outputSubId = _output.Subscribe(OnConsoleOutput);

                _listener = listener;
                ActualPort = boundPort;
                _started = 1;
                var ct = _cts.Token;
                _acceptTask = Task.Run(() => AcceptLoopAsync(listener, ct));
            }
            catch
            {
                // Roll back everything a failed Start acquired (listener, output
                // subscription) so a retry after the cause is resolved starts
                // from a clean state instead of leaking the socket or the
                // subscription.
                listener?.Stop();
                listener?.Dispose();
                _listener = null;
                ActualPort = 0;
                if (_outputSubId != 0)
                {
                    _output.Unsubscribe(_outputSubId);
                    _outputSubId = 0;
                }

                _acceptTask = null;
                _started = 0;
                throw;
            }
        }
    }

    private void OnConsoleOutput(string line)
    {
        Channel<byte>? signal;
        lock (_writerLock)
        {
            while (_pendingOutput.Count >= _maxPendingOutputLines
                   || (_pendingOutput.Count > 0 && _pendingOutputChars + line.Length > _maxPendingOutputChars))
            {
                var dropped = _pendingOutput.Dequeue();
                _pendingOutputChars -= dropped.Length;
                _droppedLineCount++;
            }

            _pendingOutput.Enqueue(line);
            _pendingOutputChars += line.Length;
            signal = _outputSignal;
        }

        signal?.Writer.TryWrite(0);
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && !IsDisposeRequested())
        {
            TcpClient client;
            try
            {
                // The cancellation token is deliberately not passed here.
                // Socket cancellation can race an accept that already
                // completed at the OS level: the canceled operation then
                // throws without returning the accepted TcpClient, leaving
                // the peer connected to a server socket nobody owns or
                // closes. The wake-up connection from Dispose ends this
                // await instead; the returned client is closed below.
                client = await listener.AcceptTcpClientAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (IsDisposeRequested() || ct.IsCancellationRequested)
                {
                    // Dispose stopped the listener before/while an accept
                    // was pending; the stop can surface as a plain socket
                    // or object-disposed error. Treat it as a normal
                    // shutdown rather than a genuine failure.
                    break;
                }

                if (IsTransientPeerAcceptError(ex))
                {
                    // On Windows (Winsock AcceptEx), a peer that resets or
                    // aborts a queued connection before AcceptTcpClientAsync
                    // dequeues it surfaces as ConnectionReset or
                    // ConnectionAborted while the listener stays healthy.
                    _logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                        new LogMessageBuilder().Build(
                            $"Peer disconnected before accept completed: {ex.Message}"));
                    continue;
                }

                // Anything else not caused by Dispose is a genuine
                // system-level socket error — stop the listener so the host
                // can restart the server (Start rolls the started flag back
                // and is retryable).
                _logger.Log(LogLevel.Error, nameof(ConsoleBridgeServer),
                    new LogMessageBuilder().Build(
                        $"Accept loop stopped after a non-cancellation error: {ex.Message}"));
                try
                {
                    listener.Stop();
                    listener.Dispose();
                }
                catch (Exception stopEx)
                {
                    _logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                        new LogMessageBuilder().Build($"Failed to stop listener: {stopEx.Message}"));
                }

                long outputSubIdToUnsubscribe = 0;
                lock (_lifecycleLock)
                {
                    if (ReferenceEquals(_listener, listener))
                    {
                        _listener = null;
                        ActualPort = 0;
                        _started = 0;
                        outputSubIdToUnsubscribe = _outputSubId;
                        _outputSubId = 0;
                    }
                }

                if (outputSubIdToUnsubscribe != 0)
                {
                    try
                    {
                        _output.Unsubscribe(outputSubIdToUnsubscribe);
                    }
                    catch (Exception unsubEx)
                    {
                        _logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                            new LogMessageBuilder().Build($"Failed to unsubscribe output on accept failure: {unsubEx.Message}"));
                    }
                }

                break;
            }

            if (ct.IsCancellationRequested || IsDisposeRequested())
            {
                // This client was accepted by the wake-up connection (or
                // arrived in the same race window as Dispose); close it
                // directly instead of starting a handler that can no longer
                // serve it.
                client.Close();
                break;
            }

            try
            {
                await HandleConnectionAsync(client, ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                    new LogMessageBuilder().Build($"Connection handler failed: {ex}"));
            }
        }
    }

    private static bool IsTransientPeerAcceptError(Exception ex) =>
        ex is SocketException
        {
            SocketErrorCode: SocketError.ConnectionReset or SocketError.ConnectionAborted
        };

    private async Task HandleConnectionAsync(TcpClient client, CancellationToken ct)
    {
        NetworkStream? stream = null;
        StreamWriter? writer = null;
        Channel<byte>? outputSignal = null;
        CancellationTokenSource? connCts = null;
        Task? writeTask = null;
        try
        {
            // A bounded send timeout keeps background output writes from
            // stalling forever on a client that stops reading: once the TCP
            // send buffer stays full past the timeout, the write fails and the
            // connection is detached so the single slot is freed.
            client.Client.SendTimeout = _outputSendTimeoutMs;
            stream = client.GetStream();

            lock (_writerLock)
            {
                if (ct.IsCancellationRequested || IsDisposeRequested())
                    return;
                _activeClient = client;
            }
            var lineReader = new ConnectionLineReader(stream, _maxInputLineLength, _logger);
            writer = new StreamWriter(stream, _utf8NoBom,
                bufferSize: 1024, leaveOpen: true)
            {
                AutoFlush = true
            };

            string? flushWarningMessage = null;
            var detachedDuringFlush = false;
            var cancelledBeforeBind = false;
            var budget = TimeSpan.FromMilliseconds(Math.Clamp(_outputSendTimeoutMs * 4L, 200, 1000));
            var flushTimer = Stopwatch.StartNew();
            var batch = new List<string>();

            while (true)
            {
                int droppedToReport;
                batch.Clear();
                lock (_writerLock)
                {
                    if (ct.IsCancellationRequested || IsDisposeRequested())
                    {
                        cancelledBeforeBind = true;
                        break;
                    }

                    if (_droppedLineCount == 0 && _pendingOutput.Count == 0)
                    {
                        // Backlog is fully drained: publish the wake signal
                        // atomically so live OnConsoleOutput enqueues strictly
                        // after all replayed lines and drains on the background
                        // writer task without ever blocking the publisher thread.
                        outputSignal = Channel.CreateBounded<byte>(new BoundedChannelOptions(1)
                        {
                            SingleReader = true,
                            SingleWriter = false,
                            FullMode = BoundedChannelFullMode.DropWrite
                        });
                        _outputSignal = outputSignal;
                        break;
                    }

                    DrainPendingBatchLocked(batch, out droppedToReport);
                }

                var warningSent = droppedToReport == 0;
                var writtenCount = 0;
                try
                {
                    if (droppedToReport > 0)
                    {
                        if (ct.IsCancellationRequested || IsDisposeRequested())
                        {
                            cancelledBeforeBind = true;
                        }
                        else if (flushTimer.Elapsed >= budget)
                        {
                            flushWarningMessage =
                                "Backlog replay aborted at its time budget; slow connection detached and remaining lines stay buffered.";
                            detachedDuringFlush = true;
                        }
                        else
                        {
                            writer.WriteLine(
                                $"[ConsoleBridge] Warning: {droppedToReport} output line(s) were dropped due to buffer overflow.");
                            warningSent = true;
                        }
                    }

                    if (!cancelledBeforeBind && !detachedDuringFlush)
                    {
                        for (; writtenCount < batch.Count; writtenCount++)
                        {
                            if (ct.IsCancellationRequested || IsDisposeRequested())
                            {
                                cancelledBeforeBind = true;
                                break;
                            }

                            if (flushTimer.Elapsed >= budget)
                            {
                                flushWarningMessage =
                                    "Backlog replay aborted at its time budget; slow connection detached and remaining lines stay buffered.";
                                detachedDuringFlush = true;
                                break;
                            }

                            writer.WriteLine(batch[writtenCount]);
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException)
                {
                    if (ct.IsCancellationRequested || IsDisposeRequested())
                    {
                        cancelledBeforeBind = true;
                    }
                    else
                    {
                        flushWarningMessage = $"Initial output flush failed; connection detached: {ex.Message}";
                        detachedDuringFlush = true;
                    }
                }

                if (cancelledBeforeBind || detachedDuringFlush)
                {
                    var preserveDropped = !warningSent || (batch.Count > 0 && writtenCount == 0);
                    RequeueUnsentBacklog(
                        preserveDropped ? droppedToReport : 0,
                        batch,
                        writtenCount);
                    break;
                }
            }

            if (flushWarningMessage is not null)
                _logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                    new LogMessageBuilder().Build(flushWarningMessage));
            if (detachedDuringFlush || cancelledBeforeBind)
                return;

            connCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var connCt = connCts.Token;
            writeTask = Task.Run(() => WriteLoopAsync(writer, client, outputSignal!, connCt), CancellationToken.None);

            var firstLineChecked = false;
            while (!connCt.IsCancellationRequested)
            {
                string? line;
                try
                {
                    line = await lineReader.ReadLineAsync(connCt).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException)
                {
                    // The connection was deliberately closed after an output
                    // write failure (the dead-client detach); end the handler
                    // silently instead of reporting a false read failure.
                    if (IsDetachRequested())
                        break;

                    // Client disconnect or stream reset: end this connection.
                    // Surfaces the I/O failure instead of swallowing it silently
                    // (documented exception-propagation strategy).
                    _logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                        new LogMessageBuilder().Build(
                            $"Client read failed, ending connection: {ex}"));
                    break;
                }

                if (line is null)
                    break;

                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var trimmed = line.Trim();
                if (!firstLineChecked)
                {
                    firstLineChecked = true;
                    if (IsHttpRequestLine(trimmed))
                    {
                        _logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                            new LogMessageBuilder().Build(
                                "Rejected HTTP request on ConsoleBridge TCP port; closing connection."));
                        break;
                    }
                }

                _input.Enqueue(trimmed);
            }
        }
        finally
        {
            // Detach the wake signal and wait for the background writer task
            // BEFORE disposing writer/reader/stream/client so WriteLoopAsync
            // never races StreamWriter.Dispose. Wrap the wait in try/finally so
            // cleanup and _detachRequested reset always execute even if
            // WriteLoopAsync faults unexpectedly.
            lock (_writerLock)
            {
                if (ReferenceEquals(_outputSignal, outputSignal))
                    _outputSignal = null;
            }

            outputSignal?.Writer.TryComplete();
            connCts?.Cancel();

            try
            {
                if (writeTask is not null)
                {
                    // On server shutdown, if WriteLoopAsync is blocked in a
                    // synchronous socket send to a stalled peer with a large
                    // OutputSendTimeoutMs, close the client after a brief grace
                    // window so Dispose() stays well within _disposeJoinTimeoutMs.
                    if ((ct.IsCancellationRequested || IsDisposeRequested()) && !writeTask.IsCompleted)
                    {
                        var finished = await Task.WhenAny(writeTask, Task.Delay(50, CancellationToken.None))
                            .ConfigureAwait(false);
                        if (!ReferenceEquals(finished, writeTask))
                            client.Close();
                    }

                    try
                    {
                        await writeTask.ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        // Expected during connection teardown.
                    }
                }
            }
            finally
            {
                connCts?.Dispose();

                lock (_writerLock)
                {
                    if (ReferenceEquals(_activeClient, client))
                        _activeClient = null;
                    _detachRequested = false;
                }

                try
                {
                    writer?.Dispose();
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException)
                {
                    // Expected when tearing down an already-detached or reset peer.
                }

                stream?.Dispose();
                client.Close();
            }
        }
    }

    private async Task WriteLoopAsync(
        StreamWriter writer,
        TcpClient client,
        Channel<byte> signal,
        CancellationToken ct)
    {
        var batch = new List<string>();
        while (await signal.Reader.WaitToReadAsync(ct).ConfigureAwait(false))
        {
            while (signal.Reader.TryRead(out _))
            {
            }

            while (!ct.IsCancellationRequested && !IsDisposeRequested())
            {
                int droppedToReport;
                batch.Clear();
                lock (_writerLock)
                {
                    if (_droppedLineCount == 0 && _pendingOutput.Count == 0)
                        break;

                    DrainPendingBatchLocked(batch, out droppedToReport);
                }

                var warningSent = droppedToReport == 0;
                var writtenCount = 0;
                string? detachFailureMessage = null;
                try
                {
                    if (droppedToReport > 0)
                    {
                        if (ct.IsCancellationRequested || IsDisposeRequested())
                            break;
                        writer.WriteLine(
                            $"[ConsoleBridge] Warning: {droppedToReport} output line(s) were dropped due to buffer overflow.");
                        warningSent = true;
                    }

                    for (; writtenCount < batch.Count; writtenCount++)
                    {
                        if (ct.IsCancellationRequested || IsDisposeRequested())
                            break;
                        writer.WriteLine(batch[writtenCount]);
                    }
                }
                catch (Exception ex) when (ex is IOException or ObjectDisposedException or SocketException)
                {
                    if (!ct.IsCancellationRequested && !IsDisposeRequested())
                        detachFailureMessage = ex.Message;
                }

                if (detachFailureMessage is not null || ct.IsCancellationRequested || IsDisposeRequested())
                {
                    var preserveDropped = !warningSent || (batch.Count > 0 && writtenCount == 0);
                    if (detachFailureMessage is not null)
                    {
                        lock (_writerLock)
                        {
                            if (ReferenceEquals(_outputSignal, signal))
                                _outputSignal = null;
                            _detachRequested = true;
                        }

                        signal.Writer.TryComplete();
                        RequeueUnsentBacklog(preserveDropped ? droppedToReport : 0, batch, writtenCount);
                        client.Close();
                        _logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                            new LogMessageBuilder().Build(
                                $"Output write failed; connection considered dead and detached: {detachFailureMessage}"));
                    }
                    else
                    {
                        RequeueUnsentBacklog(preserveDropped ? droppedToReport : 0, batch, writtenCount);
                    }

                    return;
                }
            }
        }
    }

    private void DrainPendingBatchLocked(List<string> batch, out int droppedToReport)
    {
        droppedToReport = _droppedLineCount;
        _droppedLineCount = 0;
        while (_pendingOutput.Count > 0)
            batch.Add(_pendingOutput.Dequeue());
        _pendingOutputChars = 0;
    }

    private void RequeueUnsentBacklog(int unsentDropped, List<string> batch, int writtenCount)
    {
        lock (_writerLock)
        {
            _droppedLineCount += unsentDropped;
            var unsentCount = batch.Count - writtenCount;
            if (unsentCount <= 0)
                return;

            // Preserve FIFO order: unsent backlog lines come ahead of any newer
            // lines that arrived while we were writing, trimmed to both line
            // and character budgets.
            var newer = _pendingOutput.Count > 0 ? _pendingOutput.ToArray() : [];
            _pendingOutput.Clear();
            _pendingOutputChars = 0;

            var combinedCount = unsentCount + newer.Length;
            var combined = new string[combinedCount];
            for (var i = 0; i < unsentCount; i++)
                combined[i] = batch[writtenCount + i];
            Array.Copy(newer, 0, combined, unsentCount, newer.Length);

            var start = Math.Max(0, combinedCount - _maxPendingOutputLines);
            long keptChars = 0;
            var keepFrom = combinedCount;
            for (var i = combinedCount - 1; i >= start; i--)
            {
                var nextChars = keptChars + combined[i].Length;
                if (keepFrom < combinedCount && nextChars > _maxPendingOutputChars)
                    break;
                keptChars = nextChars;
                keepFrom = i;
            }

            _droppedLineCount += keepFrom;
            for (var i = keepFrom; i < combinedCount; i++)
            {
                _pendingOutput.Enqueue(combined[i]);
                _pendingOutputChars += combined[i].Length;
            }
        }
    }

    private static bool IsHttpRequestLine(string trimmedLine)
    {
        // RFC 9110 request-line structure: "<method> <target> HTTP/<digit>..."
        // Covers standard verbs, custom Fetch/WebDAV methods, and the HTTP/2
        // cleartext preface ("PRI * HTTP/2.0") without false positives on
        // console commands that mention "HTTP/" inside an argument.
        var firstSpace = trimmedLine.IndexOf(' ');
        if (firstSpace <= 0)
            return false;

        var lastSpace = trimmedLine.LastIndexOf(' ');
        if (lastSpace <= firstSpace + 1 || lastSpace == trimmedLine.Length - 1)
            return false;

        // Require exactly 3 space-separated segments (no spaces in request-target).
        if (trimmedLine.IndexOf(' ', firstSpace + 1) != lastSpace)
            return false;

        var version = trimmedLine.AsSpan(lastSpace + 1);
        if (version.Length < 6
            || !version.StartsWith("HTTP/", StringComparison.OrdinalIgnoreCase)
            || !char.IsAsciiDigit(version[5]))
            return false;

        var method = trimmedLine.AsSpan(0, firstSpace);
        foreach (var ch in method)
        {
            if (!IsHttpTokenChar(ch))
                return false;
        }

        return true;
    }

    private static bool IsHttpTokenChar(char ch) =>
        char.IsAsciiLetterOrDigit(ch)
        || ch is '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '-' or '.' or '^' or '_' or '`' or '|' or '~';

    private static void TryWakePendingAccept(Task? acceptTask, int port)
    {
        if (acceptTask is null || acceptTask.IsCompleted || port <= 0)
            return;

        try
        {
            using var wake = new TcpClient();
            using var connectCts = new CancellationTokenSource(_wakeConnectTimeoutMs);
            wake.ConnectAsync(IPAddress.Loopback, port, connectCts.Token)
                .AsTask()
                .GetAwaiter()
                .GetResult();
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or InvalidOperationException or OperationCanceledException)
        {
            // The accept loop already faulted, timed out, or the listener is no
            // longer accepting; the join below handles the remaining shutdown.
        }
    }

    private bool IsDetachRequested()
    {
        lock (_writerLock)
        {
            return _detachRequested;
        }
    }

    private bool IsDisposeRequested()
    {
        return Volatile.Read(ref _disposeRequested) != 0;
    }

    private enum TelnetState
    {
        Data,
        Iac,
        Option,
        Subnegotiation,
        SubnegotiationIac
    }

    /// <summary>
    ///     Reads CR/LF-framed UTF-8 lines from a TCP stream while stripping RFC 854
    ///     Telnet IAC negotiation sequences (WILL/WONT/DO/DONT, SB..SE, and 2-byte
    ///     commands) so standard telnet clients do not corrupt the first command.
    /// </summary>
    private sealed class ConnectionLineReader(NetworkStream stream, int maxLineLength, ILogger logger)
    {
        private readonly byte[] _buffer = new byte[256];
        private readonly char[] _charBuffer = new char[2];
        private readonly Decoder _decoder = _utf8NoBom.GetDecoder();
        private int _offset;
        private int _count;
        private TelnetState _telnetState = TelnetState.Data;
        private int _subnegotiationBytes;
        private bool _expectingCrFollowup;

        public async Task<string?> ReadLineAsync(CancellationToken ct)
        {
            var builder = new StringBuilder();
            while (true)
            {
                if (_offset >= _count)
                {
                    _count = await stream.ReadAsync(_buffer.AsMemory(), ct).ConfigureAwait(false);
                    _offset = 0;
                    if (_count == 0)
                    {
                        if (builder.Length > 0)
                        {
                            // Commands are framed by CR/LF, so a line is dispatched only
                            // after its terminator. Dropping the unterminated remainder
                            // keeps a half-sent command from executing as if submitted.
                            logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                                new LogMessageBuilder()
                                    .AddContext("discardedCharacters", builder.Length)
                                    .Build("Console input connection closed with an unterminated line; discarding it instead of executing it."));
                        }

                        return null;
                    }
                }

                while (_offset < _count)
                {
                    var b = _buffer[_offset++];
                    if (ConsumeTelnetByte(b, out var exceededLimit))
                    {
                        if (exceededLimit)
                        {
                            logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                                new LogMessageBuilder().Build(
                                    $"Telnet subnegotiation exceeded the configured {maxLineLength}-byte limit; closing the connection."));
                            return null;
                        }

                        continue;
                    }

                    var charCount = _decoder.GetChars(_buffer.AsSpan(_offset - 1, 1), _charBuffer, flush: false);
                    for (var i = 0; i < charCount; i++)
                    {
                        var ch = _charBuffer[i];
                        if (_expectingCrFollowup)
                        {
                            _expectingCrFollowup = false;
                            // RFC 854 NVT sends a bare CR as CR NUL (\r\0) and
                            // standard newlines as CR LF (\r\n); consume the
                            // trailing NUL or LF so it never leaks into the
                            // next command line.
                            if (ch is '\0' or '\n')
                                continue;
                        }

                        if (ch == '\r')
                        {
                            _expectingCrFollowup = true;
                            return builder.ToString();
                        }

                        if (ch == '\n')
                            return builder.ToString();

                        if (builder.Length >= maxLineLength)
                        {
                            logger.Log(LogLevel.Warning, nameof(ConsoleBridgeServer),
                                new LogMessageBuilder().Build(
                                    $"Console input line exceeded the configured {maxLineLength}-character limit; closing the connection."));
                            return null;
                        }

                        builder.Append(ch);
                    }
                }
            }
        }

        private bool ConsumeTelnetByte(byte b, out bool exceededLimit)
        {
            exceededLimit = false;
            switch (_telnetState)
            {
                case TelnetState.Data:
                    if (b == 0xFF)
                    {
                        _telnetState = TelnetState.Iac;
                        return true;
                    }
                    return false;

                case TelnetState.Iac:
                    if (b is 0xFB or 0xFC or 0xFD or 0xFE)
                        _telnetState = TelnetState.Option;
                    else if (b == 0xFA)
                    {
                        _telnetState = TelnetState.Subnegotiation;
                        _subnegotiationBytes = 0;
                    }
                    else
                        _telnetState = TelnetState.Data;
                    return true;

                case TelnetState.Option:
                    _telnetState = TelnetState.Data;
                    return true;

                case TelnetState.Subnegotiation:
                    if (b == 0xFF)
                        _telnetState = TelnetState.SubnegotiationIac;
                    else if (++_subnegotiationBytes > maxLineLength)
                        exceededLimit = true;
                    return true;

                case TelnetState.SubnegotiationIac:
                    if (b == 0xF0)
                    {
                        _telnetState = TelnetState.Data;
                    }
                    else
                    {
                        // RFC 854 escapes literal 0xFF inside SB..SE as IAC IAC;
                        // transition back to Subnegotiation and count the byte so
                        // repeated 0xFF cannot bypass the subnegotiation limit.
                        _telnetState = TelnetState.Subnegotiation;
                        if (++_subnegotiationBytes > maxLineLength)
                            exceededLimit = true;
                    }
                    return true;

                default:
                    throw new System.Diagnostics.UnreachableException(
                        $"Unexpected TelnetState value: {_telnetState}");
            }
        }
    }
}
