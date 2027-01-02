# Origo.ConsoleBridge

> [↑ Back to Origo Manual](../README.md) · [↔ Core: Console abstractions](../Origo.Core.Contracts/Abstractions/Console/README.md)

## Overview

A TCP remote console bridge server. Allows connecting via telnet/nc (default port 9876) to remotely execute Origo console commands and receive output. Single-connection mode: only one client connection is allowed at a time. The package compiles against `Origo.Core.Contracts` only and couples to `IConsoleInputSource` / `IConsoleOutputChannel`; it does not reference the Core shell, kernel, Godot, or Adapter assemblies.

## Files

| File | Responsibility |
|------|------|
| `ConsoleBridgeOptions.cs` | Configuration options: port number (default 9876), output send timeout, maximum input line length (default 8192), and loopback-only behavior |
| `ConsoleBridgeServer.cs` | TCP console bridge: internal async I/O for accepting connections and reading commands |

## Architecture

```
telnet client ──TCP:9876──> ConsoleBridgeServer
                                ├── input:  ConsoleInputBuffer.Enqueue(line)
                                └── output: ConsoleOutputChannel.Subscribe(OnConsoleOutput)
                                              → bounded queue → background writer → StreamWriter.WriteLine
```

**Threading model**:
- **Async I/O**: `AcceptTcpClientAsync` and the bounded line reader run on the ThreadPool without occupying dedicated threads. CancellationToken replaces `Monitor.Wait` polling and `ReceiveTimeout`, enabling immediate cancellation response.
- **Output path is decoupled onto a background writer with a bounded send timeout**: `OnConsoleOutput` only enqueues into the bounded `_pendingOutput` queue and signals the active connection's background writer task, so publishing console output never performs socket I/O on the game frame thread. Every connection gets a **bounded send timeout** (`ConsoleBridgeOptions.OutputSendTimeoutMs`, default 100ms): a single send that stays blocked past the timeout detaches the connection — **the detach actually closes the client connection** (releasing the single connection slot; a dead connection must not occupy it forever, otherwise the buffered lines can never reach a "next connection"), and the undelivered lines are re-queued in FIFO order for replay by the next connection. **The initial backlog replay runs outside `_writerLock` on a bounded time budget**: concurrent `OnConsoleOutput` publishers keep enqueueing into `_pendingOutput` without blocking on slow replay I/O, and the live wake signal is published atomically under `_writerLock` only once the initial backlog and dropped-line counter drain to zero (preserving strict FIFO ordering). If a slow-but-reading client exceeds the replay budget (4x the send timeout, clamped to [200ms, 1000ms]) or disconnects mid-replay, the server detaches the client and re-queues unsent lines ahead of newer arrivals in FIFO order. A single-line write failure (send timeout) ends the connection.
- **Input is bounded**: `ConsoleBridgeOptions.MaxInputLineLength` (default 8192) caps one newline-less line; a longer line disconnects the client before the reader allocates without bound. Commands are framed by CR/LF, so a connection that closes in the middle of a line (client crash, Ctrl-D before Enter, truncated write) discards the unterminated remainder with a logged warning instead of executing it. The Core `ConsoleInputBuffer` holds at most 4096 pending commands and drops the oldest when full (exposed as `DroppedCommandCount`). `OrigoConsole` executes at most 256 commands per frame, leaving the rest queued for the next frame.

## Usage

```bash
# Start the server (in Godot project code)
var server = new ConsoleBridgeServer(consoleInput, consoleOutput);
server.Start();

# Client connection
nc localhost 9876
> help
> spawn my_entity template_basic
> snd_count
```

## Security Boundary

> ⚠️ **No authentication, no encryption.** `ConsoleBridgeServer` is a plaintext
> TCP protocol: it does not verify client identity, does not encrypt commands
> or output, and single-connection mode is first-come-first-served (a client
> that holds the connection can execute any console command).

- **Cross-protocol HTTP rejection**: If the first non-empty line of a new
  connection is an HTTP request line (e.g., `POST / HTTP/1.1` from a browser
  `no-cors` fetch), the bridge logs a warning and closes the connection
  immediately without executing any headers or body lines.
- **Intended use**: local (`localhost`) development/debugging, agent-driven
  development, and automated testing. The listener binds only to
  `IPAddress.Loopback`, so direct LAN connections are not possible — remote
  access requires an existing secure channel such as an SSH tunnel (below).
- **Forbidden**: exposing the port directly to the public internet or an
  untrusted network.
- **For remote access**: tunnel through existing secure channels such as SSH
  (`ssh -L 9876:localhost:9876 ...`), a VPN, or a reverse proxy; let the outer
  channel provide authentication and encryption.
- If a product needs authentication/encryption, it should be implemented as a
  separate security layer; this module keeps its debugging-oriented scope.

## Design Decisions

### Why single-connection mode

Origo's game frame loop is single-threaded. Multiple connections mean multiple command streams enter `ConsoleInputBuffer` concurrently, but command execution is serial within a frame — in a multi-client scenario, the order of command execution is indeterminate, leading to unpredictable results.

### Why output uses publish-subscribe instead of writing directly to the socket

`ConsoleBridgeServer` subscribes to `IConsoleOutputChannel`, so all logs and console output (not just command output from the bridge-connected client) are pushed to the connection. This lets the remote operator see the full game log stream for easier debugging.

### Why async I/O instead of manual threading

`AcceptTcpClientAsync` and the bounded line reader wait at the OS level via IOCP without occupying dedicated thread stacks.

- Zero CPU overhead when idle (no 100ms wake-up to check state)
- `Dispose()` shutdown latency reduced from worst-case 6 seconds (two `Thread.Join(3000)`); `Dispose` joins the accept loop with a worst-case timeout of 3 seconds (`_disposeJoinTimeoutMs`), logging a warning if the loop has not stopped
- `Dispose()` cancels active reads, wakes a pending accept with a loopback connection, and joins the accept loop. On the normal path the listener is closed only after the loop stops, so a connection accepted in the teardown race is returned and closed instead of being discarded half-open. If the 3-second bound expires, the listener is torn down anyway to release the port; the remaining pending accept/peer from the stuck loop is an accepted best-effort shutdown edge
- No `ReceiveTimeout` read timeout fallback is needed — cancellation tokens directly interrupt pending reads

The `OnConsoleOutput` callback remains a synchronous `Action<string>` (keeping `IConsoleOutputChannel` unchanged) that enqueues into the bounded queue and signals the per-connection background writer, avoiding both interface pollution and frame-thread socket stalls.

### Exception propagation strategy (fail-fast)

`ConsoleBridgeServer` does not swallow I/O exceptions for silent degradation, but distinguishes fault levels: connection-level exceptions (client disconnect, read I/O errors, and pre-accept peer resets/aborts such as Windows `ConnectionReset`/`ConnectionAborted`) are isolated and logged as `Warning` before the server continues accepting; a non-cancellation system-level socket error in the accept loop is logged as `Error` and stops the listener (to be restarted by the host process); `Dispose` checks the accept task state and logs an `Error` instead of swallowing a fault. A failed `Start` (e.g. port in use) rolls back its internal state, so the same instance can be retried once the cause is resolved.

### Output buffer overflow

When no client is connected, console output is buffered in an in-memory queue (bounded by both 1000 lines and 16M characters). When either limit is exceeded, the oldest lines are dropped, and a warning message (`[ConsoleBridge] Warning: N output line(s) were dropped due to buffer overflow.`) is prepended to the output stream when the client next connects, ensuring data loss is observable.

---
[↑ Back to Origo Manual](../README.md)
