using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Console;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Runtime;
using Origo.Core.Abstractions.Scene;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Runtime.Console;
using Origo.Core.Runtime.Lifecycle;
using Origo.Core.Scheduling;
using Origo.Core.Serialization;
using Origo.Core.Snd;
using Origo.Core.Snd.Scene;

namespace Origo.Core.Runtime;

/// <summary>
///     Unified runtime entry point for Origo within the host game.
///     Aggregates the SND subsystem and system-level blackboard.
///     <para>
///         Threading model: enqueue operations are thread-safe (they
///         synchronize through the internal concurrent queue), while frame
///         progression is single-threaded. <see cref="FlushEndOfFrameDeferred" />
///         and <see cref="IOrigoFrameDriver.DriveFrame" /> must run on the host
///         main thread (or the single-threaded game main loop).
///     </para>
/// </summary>
internal sealed class OrigoRuntime : IOrigoRuntime
{
    private readonly ConcurrentActionQueue _businessDeferredQueue;
    private readonly ConcurrentActionQueue _systemDeferredQueue;
    private readonly ISndSceneHost _adapterSceneHost;
    private readonly RuntimeSessionManagerProxy _sessionManagerProxy;
    private Func<ISessionManagerFrameDriver> _sessionManagerProvider = static () => EmptySessionManager.Instance;
    private Func<IBlackboard?> _progressBlackboardProvider = static () => null;
    private bool _isDrivingFrame;

    /// <summary>
    ///     Creates the runtime and wires the SND world over the given scene host
    ///     and I/O infrastructure.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when a required argument is null.</exception>
    internal OrigoRuntime(
        OrigoMeta meta,
        ILogger logger,
        ISndSceneHost sndSceneHost,
        TypeStringMapping typeStringMapping,
        DataSourceConverterRegistry converterRegistry,
        IDataSourceIoGateway dataSourceIo,
        IBlackboard? systemBlackboard = null,
        IConsoleInputSource? consoleInput = null,
        IConsoleOutputChannel? consoleOutputChannel = null)
    {
        ArgumentNullException.ThrowIfNull(meta);
        Meta = meta;
        ArgumentNullException.ThrowIfNull(logger);
        Logger = logger;
        Logger.Log(LogLevel.Info, nameof(OrigoRuntime), new LogMessageBuilder()
            .AddContext("version", meta.Version)
            .Build($"{meta.Name} runtime constructed."));
        Logger.Log(LogLevel.Debug, nameof(OrigoRuntime), meta.Banner);
        ArgumentNullException.ThrowIfNull(sndSceneHost);
        ArgumentNullException.ThrowIfNull(typeStringMapping);
        ArgumentNullException.ThrowIfNull(converterRegistry);
        ArgumentNullException.ThrowIfNull(dataSourceIo);
        SndWorld = new SndWorld(typeStringMapping, Logger, converterRegistry, dataSourceIo);
        _adapterSceneHost = sndSceneHost;
        _sessionManagerProxy = new RuntimeSessionManagerProxy(this);
        _businessDeferredQueue = new ConcurrentActionQueue(Logger);
        _systemDeferredQueue = new ConcurrentActionQueue(Logger);

        ArgumentNullException.ThrowIfNull(systemBlackboard);
        SystemBlackboard = systemBlackboard;

        if ((consoleInput is null) != (consoleOutputChannel is null))
            throw new ArgumentException(
                "Console input and output channels must be supplied together; " +
                "a command would otherwise be queued without a processor.");

        ConsoleInput = consoleInput;
        ConsoleOutputChannel = consoleOutputChannel;
        if (consoleInput is not null && consoleOutputChannel is not null)
            Console = new OrigoConsole(consoleInput, consoleOutputChannel, this);
    }

    /// <summary>
    ///     Logger service instance used throughout the runtime, available to all subsystems for logging.
    /// </summary>
    public ILogger Logger { get; }

    /// <summary>Framework metadata (name, version, banner).</summary>
    public OrigoMeta Meta { get; }

    /// <summary>
    ///     SND world instance that manages the strategy pool, type mapping, codecs, and template configuration.
    ///     Serves as the core data layer of the SND subsystem. Note: Snd.World points to the same instance as this property.
    /// </summary>
    public SndWorld SndWorld { get; }

    ISndWorldAccess IOrigoRuntime.SndWorld => SndWorld;

    /// <summary>
    ///     The scene host injected by the adapter layer. Read once by SndContext during bootstrap
    ///     and passed down the SessionManager construction chain.
    /// </summary>
    internal ISndSceneHost GetAdapterSceneHost() => _adapterSceneHost;

    /// <summary>
    ///     System-level blackboard whose lifetime spans the entire application run.
    ///     Stores global state (e.g., continue slot ID, active save ID).
    ///     Points to the same instance as SndContext.Blackboard.SystemBlackboard.
    /// </summary>
    internal IBlackboard SystemBlackboard { get; }

    /// <summary>
    ///     Console input queue. Null if not injected at startup. Thread-safe.
    ///     The adapter layer posts command lines via Enqueue; Core consumes them via Console.ProcessPending().
    /// </summary>
    public IConsoleInputSource? ConsoleInput { get; }

    /// <summary>
    ///     Console output publishing channel. Null if not injected at startup.
    ///     Core publishes messages; the adapter layer / strategies subscribe and receive.
    /// </summary>
    public IConsoleOutputChannel? ConsoleOutputChannel { get; }

    /// <summary>
    ///     Console facade instance, created only when both the input queue and output channel are injected.
    ///     Internally holds references to ConsoleInput and ConsoleOutputChannel.
    /// </summary>
    public OrigoConsole? Console { get; }

    /// <summary>Registers a console command handler through the stable runtime contract.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handler" /> is null.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the runtime was created without both console channels.
    /// </exception>
    public void RegisterConsoleCommandHandler(IConsoleCommandHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var console = Console
            ?? throw new InvalidOperationException(
                "Console command registration requires both console input and output channels to be supplied before the runtime is created.");
        console.RegisterHandler(handler);
    }

    /// <summary>
    ///     Enqueues a business-logic deferred action to be executed on the next
    ///     <see cref="FlushEndOfFrameDeferred" />.
    ///     Suitable for game logic that should run at end of frame.
    /// </summary>
    internal void EnqueueBusinessDeferred(Action action) => _businessDeferredQueue.Enqueue(action);

    /// <summary>
    ///     Enqueues a system-level deferred action to be executed on the next
    ///     <see cref="FlushEndOfFrameDeferred" /> (after the business queue).
    ///     Suitable for system orchestration operations such as saving and level transitions.
    /// </summary>
    internal void EnqueueSystemDeferred(Action action) => _systemDeferredQueue.Enqueue(action);

    internal void EnqueueSystemDeferred(Action action, Action onDiscard) =>
        _systemDeferredQueue.Enqueue(action, onDiscard);

    /// <summary>
    ///     Injects a provider for the current session manager's frame-driver view.
    ///     Frame driver and session-scoped operations resolve
    ///     <see cref="ISessionManagerFrameDriver" /> through this, ensuring the Runtime
    ///     only reaches SessionManager (which in turn resolves SessionRun) without
    ///     directly touching any SceneHost. The public
    ///     <see cref="ISessionManager" /> property upcasts this view.
    ///     Injected by <see cref="Snd.SndContext" /> during bootstrap.
    /// </summary>
    internal void SetSessionManagerProvider(Func<ISessionManagerFrameDriver> provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _sessionManagerProvider = provider;
    }

    /// <summary>
    ///     Injects a provider for the active progress run's blackboard.
    ///     Returns <see langword="null" /> when no progress run is active.
    ///     Injected by <see cref="Snd.SndContext" /> during construction.
    /// </summary>
    internal void SetProgressBlackboardProvider(Func<IBlackboard?> provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _progressBlackboardProvider = provider;
    }

    internal IBlackboard? ActiveProgressBlackboard => _progressBlackboardProvider();

    /// <summary>
    ///     Stable runtime-lifetime facade over the current progress run's session manager.
    ///     Subscriptions to <see cref="ISessionManager.ForegroundSessionChanged" /> on this
    ///     instance remain active across progress-run replacements (bootstrap, load, shutdown).
    /// </summary>
    public ISessionManager SessionManager => _sessionManagerProxy;

    internal void NotifyForegroundSessionChanged(ISessionRun? foreground, ref List<Exception>? failures) =>
        _sessionManagerProxy.RaiseForegroundSessionChanged(foreground, ref failures);

    /// <summary>
    ///     Executes all pending actions in the business deferred queue and system deferred queue
    ///     in sequence. Typically called by the host main loop at the end of each frame.
    /// </summary>
    internal void FlushEndOfFrameDeferred()
    {
        _businessDeferredQueue.ExecuteAll();
        _sessionManagerProvider().KillPendingAllSessions();
        _sessionManagerProvider().SpawnPendingAllSessions();
        _systemDeferredQueue.ExecuteAll();
    }

    /// <summary>
    ///     Discards every queued deferred action in the business and system queues,
    ///     running each action's discard cleanup (used for persistence-request
    ///     accounting) before this method returns. Called by
    ///     <see cref="Snd.SndContext.Shutdown" /> and by the workflow teardown
    ///     path that commits a deferred shutdown request, so requests queued
    ///     before a shutdown can neither run against the terminal context nor
    ///     leave the persistence-request counter non-zero. Both queues are
    ///     cleared even when one discard callback throws; the first failure is
    ///     rethrown afterwards.
    ///     Only actions still queued are cancelled: a batch that is already being
    ///     executed keeps running, including its remaining actions, so callers
    ///     that cancel from inside a batch must not assume the batch stops. If
    ///     the current action throws, fail-fast still abandons the rest of that
    ///     batch.
    /// </summary>
    internal void CancelPendingDeferredRequests()
    {
        Exception? firstFailure = null;
        try
        {
            _businessDeferredQueue.Clear();
        }
        catch (Exception ex)
        {
            firstFailure = ex;
        }

        try
        {
            _systemDeferredQueue.Clear();
        }
        catch (Exception ex)
        {
            firstFailure ??= ex;
        }

        if (firstFailure is not null)
            ExceptionDispatchInfo.Capture(firstFailure).Throw();
    }

    /// <summary>
    ///     Triggered by the host environment's frame boundary. Core internally drives in a fixed order:
    ///     entity frame processing → business deferred queue → cleanup of pending-kill entities →
    ///     deferred spawns → system deferred queue → console pump.
    ///     Adapters should not directly call FlushEndOfFrameDeferred, ProcessAll, or ProcessPending;
    ///     they should only call this method to hand frame control to Core.
    /// </summary>
    void IOrigoFrameDriver.DriveFrame(double delta)
    {
        if (_isDrivingFrame)
            throw new InvalidOperationException(
                "IOrigoFrameDriver.DriveFrame cannot be re-entered while a frame is already executing.");

        _isDrivingFrame = true;
        try
        {
            _sessionManagerProvider().ProcessAllSessions(delta, includeForeground: true);
            FlushEndOfFrameDeferred();
            Console?.ProcessPending();
        }
        finally
        {
            _isDrivingFrame = false;
        }
    }

    /// <summary>
    ///     Resets console state by clearing the pending input queue.
    ///     Console output is publish-subscribe; Core retains no output history.
    /// </summary>
    internal void ResetConsoleState() => ConsoleInput?.Clear();

    private sealed class RuntimeSessionManagerProxy(OrigoRuntime runtime) : ISessionManagerFrameDriver
    {
        public event Action<ISessionRun?>? ForegroundSessionChanged;

        public bool CanCreateSessions => runtime._sessionManagerProvider().CanCreateSessions;
        public ISessionRun? ForegroundSession => runtime._sessionManagerProvider().ForegroundSession;
        public IReadOnlyCollection<string> Keys => runtime._sessionManagerProvider().Keys;
        public ISessionRun? TryGet(string key) => runtime._sessionManagerProvider().TryGet(key);
        public bool Contains(string key) => runtime._sessionManagerProvider().Contains(key);

        public ISessionRun CreateBackgroundSession(string key, string levelId, bool syncProcess = false) =>
            runtime._sessionManagerProvider().CreateBackgroundSession(key, levelId, syncProcess);

        public void DestroySession(string key) => runtime._sessionManagerProvider().DestroySession(key);

        public void ProcessAllSessions(double delta, bool includeForeground = true) =>
            runtime._sessionManagerProvider().ProcessAllSessions(delta, includeForeground);

        public void KillPendingAllSessions() => runtime._sessionManagerProvider().KillPendingAllSessions();

        public void SpawnPendingAllSessions() => runtime._sessionManagerProvider().SpawnPendingAllSessions();

        internal void RaiseForegroundSessionChanged(ISessionRun? foreground, ref List<Exception>? failures)
        {
            var handlers = ForegroundSessionChanged;
            if (handlers is null)
                return;

            foreach (var entry in handlers.GetInvocationList())
            {
                if (!ReferenceEquals(ForegroundSession, foreground))
                    break;

                try
                {
                    ((Action<ISessionRun?>)entry)(foreground);
                }
                catch (Exception ex)
                {
                    failures ??= [];
                    failures.Add(ex);
                    runtime.Logger.Log(LogLevel.Warning, nameof(OrigoRuntime),
                        new LogMessageBuilder()
                            .AddContext("levelId", foreground?.LevelId ?? "none")
                            .Build($"ForegroundSessionChanged subscriber failed: {ex.Message}"));
                }
            }
        }
    }
}

/// <summary>
///     Internal delegate forwarding <see cref="ISessionManager.ForegroundSessionChanged" />
///     notifications to the runtime facade while collecting subscriber exceptions
///     without unwrapping any <see cref="AggregateException" /> thrown by a single subscriber.
/// </summary>
internal delegate void ForegroundChangedNotifier(ISessionRun? foreground, ref List<Exception>? failures);
