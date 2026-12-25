using System;
using System.Collections.Generic;
using System.Threading;
using Origo.Core.Abstractions.Console;

namespace Origo.Testing;

/// <summary>
///     Thread-safe in-memory <see cref="IConsoleOutputChannel" /> that fans out
///     published lines to subscribers while retaining a queryable history for
///     test assertions.
/// </summary>
public sealed class TestConsoleOutput : IConsoleOutputChannel
{
    private readonly Lock _lock = new();
    private readonly List<string> _lines = [];
    private readonly Dictionary<long, Action<string>> _subscribers = [];
    private long _nextSubscriptionId;

    /// <summary>Returns a thread-safe snapshot of all published console lines.</summary>
    public IReadOnlyList<string> SnapshotLines()
    {
        lock (_lock)
        {
            return [.. _lines];
        }
    }

    /// <summary>Clears the recorded output history without removing subscribers.</summary>
    public void ClearLines()
    {
        lock (_lock)
        {
            _lines.Clear();
        }
    }

    /// <inheritdoc />
    public long Subscribe(Action<string> listener)
    {
        ArgumentNullException.ThrowIfNull(listener);
        lock (_lock)
        {
            var id = ++_nextSubscriptionId;
            _subscribers[id] = listener;
            return id;
        }
    }

    /// <inheritdoc />
    public bool Unsubscribe(long subscriptionId)
    {
        lock (_lock)
        {
            return _subscribers.Remove(subscriptionId);
        }
    }

    /// <inheritdoc />
    public void Publish(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        Action<string>[] snapshot;
        lock (_lock)
        {
            _lines.Add(line);
            snapshot = [.. _subscribers.Values];
        }

        foreach (var listener in snapshot)
            listener(line);
    }
}
