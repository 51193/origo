using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Origo.Core.Abstractions.Lifecycle;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo;

/// <summary>Per-progress-run gameplay host owning all ecology boxes.</summary>
public sealed class EvolutionGameSession
{
    private const int MaxQueuedEvents = 16;
    private readonly ConcurrentQueue<string> _events = new();
    private readonly Func<ISessionManager> _sessionsProvider;
    private readonly BoxUnlockProfile _defaultProfile;
    private readonly List<EcologyBox> _boxes = [];
    private IReadOnlyList<string>? _externalPackTexts;
    private EcologyBox? _foreground;
    private int _nextRootBase = 1_000_000;

    /// <summary>Creates a host bound to the live session manager of its progress run.</summary>
    /// <param name="sessionsProvider">Returns the current progress run's session manager.</param>
    public EvolutionGameSession(Func<ISessionManager> sessionsProvider)
    {
        _sessionsProvider = sessionsProvider;
        var content = GameplayRuntime.CreateDefault([new CoreEvolutionModule()], GameplayMode.Profile).Content;
        _defaultProfile = BoxUnlockProfile.All(content);
    }

    private ISessionManager LiveSessions => _sessionsProvider();
    /// <summary>All registered boxes, including loaded background sessions.</summary>
    public IReadOnlyList<EcologyBox> Boxes => _boxes;

    /// <summary>All-enabled profile used as the default for new boxes.</summary>
    public BoxUnlockProfile DefaultProfile => _defaultProfile;
    /// <summary>Foreground box resolved from the current session manager.</summary>
    public EcologyBox ForegroundBox => EnsureForegroundBox();
    /// <summary>Foreground box runtime used by the visible UI.</summary>
    public GameplayRuntime Runtime => _foreground?.Runtime
        ?? throw new InvalidOperationException("No foreground ecology box is registered.");

    /// <summary>Returns the foreground box runtime when a foreground box is registered.</summary>
    public bool TryGetRuntime([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out GameplayRuntime? runtime)
    {
        runtime = _foreground?.Runtime;
        return runtime is not null;
    }
    public double WallSeconds { get; set; }
    public bool EnrichmentSuppressed { get; set; }
    internal SimulationProfiler Profiler { get; } = SimulationProfiler.CreateFromEnvironment();

    public void PushEvent(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;
        while (_events.Count >= MaxQueuedEvents)
            _events.TryDequeue(out _);
        _events.Enqueue(message);
    }

    public bool TryDequeueEvent(out string? message) => _events.TryDequeue(out message);

    public static bool TryForSession(ISessionRun session, out EvolutionGameSession? value)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.TryGetRuntimeService(out value);
    }

    /// <summary>Binds a session to its owning box host.</summary>
    /// <param name="run">Mounted session.</param>
    /// <param name="session">Owning host.</param>
    public static void RegisterSession(ISessionRun run, EvolutionGameSession session)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(session);
        run.SetRuntimeService(session);
    }

    /// <summary>Resolves the host registered for a session.</summary>
    /// <param name="session">Mounted session.</param>
    public static EvolutionGameSession ForSession(ISessionRun session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.TryGetRuntimeService<EvolutionGameSession>(out var value)
            ? value
            : throw new InvalidOperationException($"No evolution gameplay session is registered for level '{session.LevelId}'.");
    }

    /// <summary>Creates the foreground box runtime around an existing controller session.</summary>
    /// <param name="profile">Box unlock profile.</param>
    /// <param name="seed">Simulation seed.</param>
    /// <param name="session">Foreground session.</param>
    public void RegisterForeground(BoxUnlockProfile profile, int seed, ISessionRun session)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(session);
        var runtime = CreateBoxRuntime(profile);
        var box = new EcologyBox("pond", session.LevelId, profile, runtime, session, seed, NextRootBase());
        RegisterBox(box, foreground: true);
        if (box.Controller is { } controller)
        {
            if (!GameplayStateSync.Load(controller, runtime))
                GameplayStateSync.Save(controller, runtime);
            BoxProfileCodec.Save(session, box);
        }
    }

    /// <summary>Rebuilds a box from a loaded session profile.</summary>
    /// <param name="session">Loaded box session.</param>
    public EcologyBox AttachLoadedBox(ISessionRun session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!BoxProfileCodec.TryRead(session, out var id, out var profile, out var seed, out var rootBase))
        {
            if (!session.IsFrontSession)
                throw new InvalidOperationException($"Session '{session.LevelId}' has no valid box profile.");
            id = "pond";
            profile = _defaultProfile;
            seed = session.FindByName(DemoEntry.ControllerName) is { } controllerEntity
                && controllerEntity.TryGetData<int>(DemoKeys.Seed, out var value)
                ? value : 0;
            rootBase = NextRootBase();
        }
        else
        {
            rootBase = UseRootBase(rootBase);
        }

        var runtime = CreateBoxRuntime(profile);
        var box = new EcologyBox(id, session.LevelId, profile, runtime, session, seed, rootBase);
        RegisterBox(box, foreground: session.IsFrontSession);
        if (box.Controller is { } controller)
        {
            if (!GameplayStateSync.Load(controller, runtime))
                GameplayStateSync.Save(controller, runtime);
            BoxProfileCodec.Save(session, box);
        }

        return box;
    }

    /// <summary>Creates and mounts a background ecology session.</summary>
    /// <param name="id">Stable box id.</param>
    /// <param name="profile">Box unlock profile.</param>
    /// <param name="seed">Simulation seed.</param>
    /// <param name="manualInitialPopulation">Skip default founders; the caller seeds the box.</param>
    public EcologyBox CreateBackgroundBox(
        string id,
        BoxUnlockProfile profile,
        int seed,
        bool manualInitialPopulation = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(profile);
        var levelId = "box_" + id.ToLowerInvariant();
        if (LiveSessions.TryGet(levelId) is not null)
            throw new InvalidOperationException($"Box session '{levelId}' already exists.");
        var runtime = CreateBoxRuntime(profile);
        var session = LiveSessions.CreateBackgroundSession(levelId, levelId, syncProcess: true);
        try
        {
            var box = new EcologyBox(id, levelId, profile, runtime, session, seed, NextRootBase());
            RegisterBox(box, foreground: false);
            var controller = session.Spawn(EvolutionEntityFactory.Controller(seed));
            GameplayStateSync.Save(controller, runtime);
            if (manualInitialPopulation)
                controller.SetData(DemoKeys.BoxManualStart, true);
            BoxProfileCodec.Save(session, box);
            return box;
        }
        catch
        {
            _boxes.RemoveAll(existing => string.Equals(existing.LevelId, levelId, StringComparison.Ordinal));
            LiveSessions.DestroySession(levelId);
            throw;
        }
    }

    /// <summary>Attaches live box sessions and optionally restores the default background box.</summary>
    /// <param name="createDefaultBackground">Create the meadow when no background box is live.</param>
    public void EnsureTopology(bool createDefaultBackground = false)
    {
        PurgeStaleBoxes();
        if (LiveSessions.ForegroundSession is null)
            return;
        _ = EnsureForegroundBox();
        foreach (var key in LiveSessions.Keys)
        {
            var run = LiveSessions.TryGet(key);
            if (run is null || run.IsFrontSession || TryGetBox(run) is not null)
                continue;
            AttachLoadedBox(run);
        }

        var hasLiveBackground = _boxes.Any(box =>
            !box.IsForeground && ReferenceEquals(LiveSessions.TryGet(box.LevelId), box.Session));
        if (createDefaultBackground && !hasLiveBackground)
            CreateBackgroundBox("meadow", _defaultProfile, ForegroundBox.Seed + 1);
    }

    /// <summary>Destroys and unregisters a background box.</summary>
    /// <param name="id">Box id.</param>
    public void RemoveBox(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var box = _boxes.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));
        if (box is null)
            return;
        if (box.IsForeground)
            throw new InvalidOperationException("The foreground box cannot be removed.");
        try
        {
            LiveSessions.DestroySession(box.Session.LevelId);
        }
        finally
        {
            if (!ReferenceEquals(LiveSessions.TryGet(box.Session.LevelId), box.Session))
                _boxes.Remove(box);
        }
    }

    /// <summary>Finds a box by stable id.</summary>
    /// <param name="id">Box id.</param>
    public EcologyBox? TryGetBox(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return _boxes.FirstOrDefault(box => string.Equals(box.Id, id, StringComparison.Ordinal));
    }

    private void PurgeStaleBoxes()
    {
        var foreground = LiveSessions.ForegroundSession;
        for (var index = _boxes.Count - 1; index >= 0; index--)
        {
            var box = _boxes[index];
            var live = foreground is not null && ReferenceEquals(box.Session, foreground)
                || ReferenceEquals(LiveSessions.TryGet(box.LevelId), box.Session);
            if (live)
                continue;
            if (ReferenceEquals(box, _foreground))
                _foreground = null;
            _boxes.RemoveAt(index);
        }
    }

    /// <summary>Finds a box registered for a session.</summary>
    /// <param name="session">Mounted session.</param>
    public EcologyBox? TryGetBox(ISessionRun session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return _boxes.FirstOrDefault(box => ReferenceEquals(box.Session, session));
    }

    /// <summary>Resolves a box, rebuilding it from a loaded session when needed.</summary>
    /// <param name="session">Mounted session.</param>
    public EcologyBox BoxFor(ISessionRun session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return TryGetBox(session) ?? AttachLoadedBox(session);
    }

    private EcologyBox EnsureForegroundBox()
    {
        var foreground = LiveSessions.ForegroundSession
            ?? throw new InvalidOperationException("The foreground session is not mounted.");
        var box = BoxFor(foreground);
        _foreground = box;
        return box;
    }

    private int NextRootBase()
    {
        var value = _nextRootBase;
        _nextRootBase += 1_000_000;
        return value;
    }

    private int UseRootBase(int rootBase)
    {
        if (rootBase <= 0)
            return NextRootBase();
        _nextRootBase = Math.Max(_nextRootBase, rootBase + 1_000_000);
        return rootBase;
    }

    /// <summary>Applies external content packs to all live boxes and caches them for future boxes.</summary>
    /// <param name="packTexts">Raw JSON content pack texts.</param>
    public void SetExternalPacks(IReadOnlyList<string> packTexts)
    {
        ArgumentNullException.ThrowIfNull(packTexts);
        var snapshot = packTexts.ToArray();
        foreach (var box in _boxes)
            box.Runtime.ApplyExternalPacks(snapshot, DemoMechanicHandlers.Validate);
        _externalPackTexts = snapshot;
    }

    private GameplayRuntime CreateBoxRuntime(BoxUnlockProfile profile)
    {
        var runtime = GameplayRuntime.CreateDefault([new CoreEvolutionModule()], GameplayMode.Profile);
        if (_externalPackTexts is not null)
            runtime.ApplyExternalPacks(_externalPackTexts, DemoMechanicHandlers.Validate);
        runtime.ApplyBoxProfile(profile);
        return runtime;
    }

    private void RegisterBox(EcologyBox box, bool foreground)
    {
        _boxes.RemoveAll(existing => string.Equals(existing.LevelId, box.LevelId, StringComparison.Ordinal));
        _boxes.Add(box);
        if (foreground)
            _foreground = box;
        RegisterSession(box.Session, this);
    }
}
