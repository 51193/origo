using System;
using System.Collections.Generic;
using System.Threading;
using Origo.Core.Abstractions.Logging;

namespace Origo.Testing;

/// <summary>
///     Thread-safe in-memory <see cref="ILogger" /> that records structured log
///     messages by severity for test assertions.
/// </summary>
public sealed class TestLogger : ILogger
{
    private readonly Lock _lock = new();
    private readonly List<string> _debugs = [];
    private readonly List<string> _infos = [];
    private readonly List<string> _warnings = [];
    private readonly List<string> _errors = [];
    private LogLevel _minimumLevel = LogLevel.Debug;

    /// <summary>Minimum severity recorded; lower severities are discarded.</summary>
    public LogLevel MinimumLevel
    {
        get
        {
            lock (_lock)
            {
                return _minimumLevel;
            }
        }
        set
        {
            lock (_lock)
            {
                _minimumLevel = value;
            }
        }
    }

    /// <summary>Returns a thread-safe snapshot of recorded debug messages.</summary>
    public IReadOnlyList<string> SnapshotDebugs()
    {
        lock (_lock)
        {
            return [.. _debugs];
        }
    }

    /// <summary>Returns a thread-safe snapshot of recorded informational messages.</summary>
    public IReadOnlyList<string> SnapshotInfos()
    {
        lock (_lock)
        {
            return [.. _infos];
        }
    }

    /// <summary>Returns a thread-safe snapshot of recorded warning messages.</summary>
    public IReadOnlyList<string> SnapshotWarnings()
    {
        lock (_lock)
        {
            return [.. _warnings];
        }
    }

    /// <summary>Returns a thread-safe snapshot of recorded error messages.</summary>
    public IReadOnlyList<string> SnapshotErrors()
    {
        lock (_lock)
        {
            return [.. _errors];
        }
    }

    /// <inheritdoc />
    public void Log(LogLevel level, string tag, string message)
    {
        var entry = $"{tag}: {message}";
        lock (_lock)
        {
            if (level < _minimumLevel)
                return;

            switch (level)
            {
                case LogLevel.Debug:
                    _debugs.Add(entry);
                    break;
                case LogLevel.Info:
                    _infos.Add(entry);
                    break;
                case LogLevel.Warning:
                    _warnings.Add(entry);
                    break;
                case LogLevel.Error:
                    _errors.Add(entry);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(level), level, "Unsupported log level.");
            }
        }
    }

    /// <summary>Removes every recorded log entry.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _debugs.Clear();
            _infos.Clear();
            _warnings.Clear();
            _errors.Clear();
        }
    }
}
