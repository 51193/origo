using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using Origo.Core.Abstractions.Console;

namespace Origo.Testing;

/// <summary>
///     Thread-safe in-memory <see cref="IConsoleInputSource" /> for driving
///     console commands in tests.
/// </summary>
public sealed class TestConsoleInput : IConsoleInputSource
{
    private readonly Lock _lock = new();
    private readonly Queue<string> _queue = new();

    /// <summary>Number of queued command lines waiting to be dequeued.</summary>
    public int PendingCount
    {
        get
        {
            lock (_lock)
            {
                return _queue.Count;
            }
        }
    }

    /// <inheritdoc />
    public bool TryDequeueCommand([NotNullWhen(true)] out string? line)
    {
        lock (_lock)
            return _queue.TryDequeue(out line);
    }

    /// <inheritdoc />
    public void Enqueue(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
            return;

        lock (_lock)
        {
            _queue.Enqueue(line.Trim());
        }
    }

    /// <inheritdoc />
    public void Clear()
    {
        lock (_lock)
        {
            _queue.Clear();
        }
    }
}
