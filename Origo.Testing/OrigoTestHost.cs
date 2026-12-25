using System;
using Origo.Core;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Runtime;
using Origo.Core.Snd;

namespace Origo.Testing;

/// <summary>
///     In-memory shell-only test host wrapping <see cref="OrigoHost" /> with
///     deterministic virtual storage, structured log capture, and optional
///     console I/O.
/// </summary>
public sealed class OrigoTestHost : IOrigoFrameDriver, IDisposable
{
    internal OrigoTestHost(
        OrigoHost host,
        InMemoryFileSystem fileSystem,
        TestLogger logger,
        TestConsoleInput? consoleInput,
        TestConsoleOutput? consoleOutput)
    {
        Host = host;
        FileSystem = fileSystem;
        Logger = logger;
        ConsoleInput = consoleInput;
        ConsoleOutput = consoleOutput;
    }

    /// <summary>Underlying <see cref="OrigoHost" /> facade.</summary>
    public OrigoHost Host { get; }

    /// <summary>Stable runtime surface managed by <see cref="Host" />.</summary>
    public IOrigoRuntime Runtime => Host.Runtime;

    /// <summary>Stable SND context managed by <see cref="Host" />.</summary>
    public ISndContext Context => Host.Context;

    /// <summary>Current foreground session, or <c>null</c> before a level is mounted.</summary>
    public ISessionRun? ForegroundSession => Runtime.SessionManager.ForegroundSession;

    /// <summary>In-memory file system backing entry configuration, templates, and saves.</summary>
    public InMemoryFileSystem FileSystem { get; }

    /// <summary>Structured logger capturing runtime diagnostic messages.</summary>
    public TestLogger Logger { get; }

    /// <summary>Console input queue, or <c>null</c> when console support was not enabled.</summary>
    public TestConsoleInput? ConsoleInput { get; }

    /// <summary>Console output channel, or <c>null</c> when console support was not enabled.</summary>
    public TestConsoleOutput? ConsoleOutput { get; }

    /// <summary>Creates a new <see cref="OrigoTestHostBuilder" />.</summary>
    public static OrigoTestHostBuilder CreateBuilder() => new();

    /// <summary>Runs the standard SND bootstrap sequence on the underlying host.</summary>
    public void Bootstrap() => Host.Bootstrap();

    /// <summary>Drives a single runtime frame.</summary>
    public void DriveFrame(double delta = 1.0 / 60.0) => Host.DriveFrame(delta);

    /// <summary>Drives <paramref name="count" /> consecutive runtime frames.</summary>
    public void DriveFrames(int count, double delta = 1.0 / 60.0)
    {
        if (count < 0)
            throw new ArgumentOutOfRangeException(nameof(count), count, "Frame count cannot be negative.");

        for (var i = 0; i < count; i++)
            Host.DriveFrame(delta);
    }

    /// <summary>
    ///     Submits a console command line and optionally drives one frame so the
    ///     runtime processes it immediately.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the host was built without console support (<see cref="OrigoTestHostBuilder.WithConsole" />).
    /// </exception>
    public void SubmitConsoleCommand(string commandLine, bool driveFrame = true, double delta = 1.0 / 60.0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commandLine);
        if (ConsoleInput is null || !Context.Runtime.TrySubmitConsoleCommand(commandLine))
            throw new InvalidOperationException(
                "Console channels are not enabled on this OrigoTestHost. Call WithConsole() on OrigoTestHostBuilder.");

        if (driveFrame)
            DriveFrame(delta);
    }

    /// <inheritdoc />
    public void Dispose() => Host.Dispose();
}
