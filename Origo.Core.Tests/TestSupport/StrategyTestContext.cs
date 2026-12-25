using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Node;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Runtime.Lifecycle;
using Origo.Core.Runtime.StateMachine;
using Origo.Core.Save.Meta;
using Origo.Core.Serialization;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;

namespace Origo.Core.Tests;

internal sealed class StrategyTestContext : ISndContext, ISndContextRuntime, ISndContextState, ISndContextPersistence, ISndContextContent,
    ISndTemplateAccess, ISndSaveOperations,
    ISndLifecycleOperations, IStateMachineContext,
    IStrategyContext, IBeforeSaveContext, IBeforeQuitContext, ISndHookContextSource
{
    private readonly Queue<Action> _deferred = new();
    private readonly Dictionary<string, SndMetaData> _templates = new(StringComparer.Ordinal);
    private readonly IFileMetaAccess _metaAccess;
    private readonly IDataSourceIoGateway _dataSourceIo;
    private readonly DataSourceConverterRegistry _converterRegistry;
    private readonly List<long> _beforeSaveWindowIds = [];
    private long _nextBeforeSaveWindowId;
    private StrategyBeforeSaveArchiveAccess? _defaultBeforeSaveArchiveAccess;
    private StrategyArchiveReadAccess? _readArchiveFileAccess;
    private StrategyContentReadAccess? _contentReadAccess;

    public StrategyTestContext()
    {
        var session = new TestSessionRun();
        SessionManager = new TestSessionManager(session);
        ((IOwningSessionBindable)session.SceneHost).SetOwningSession(session);

        var fileSystem = new MemoryFileSystem();
        _metaAccess = DataSourceFactory.CreateFileMetaAccess(fileSystem);
        _dataSourceIo = DataSourceFactory.CreateDefaultIoGateway(fileSystem);
        _converterRegistry = DataSourceFactory.CreateDefaultRegistry(new TypeStringMapping());

        FileAccess = new StrategyFileAccess(_dataSourceIo, _metaAccess, _converterRegistry);
        ArchiveFileAccess = new StrategyArchiveFileAccess(_dataSourceIo, _metaAccess, _converterRegistry);
    }

    public void Bootstrap()
    {
    }

    /// <inheritdoc />
    public void Shutdown()
    {
    }

    public string SaveRootPath => string.Empty;
    public string InitialSaveRootPath => string.Empty;
    public string EntryConfigPath => string.Empty;

    public ISndTemplateAccess Template => this;
    public ILogger Logger { get; set; } = NullLogger.Instance;
    public ISndContextRuntime Runtime => this;
    public ISndContextState State => this;
    public ISndContextPersistence Persistence => this;
    public ISndContextContent Content => this;
    public ISndSaveOperations Save => this;
    public ISndLifecycleOperations Lifecycle => this;
    public ISndFileAccess FileAccess { get; }
    public ISndArchiveFileAccess ArchiveFileAccess { get; }
    public IStateMachineContext StateMachineContext => this;
    public IStateMachineContainer? ProgressStateMachines => null;

    ISndArchiveReadAccess IStrategyHookContext.ArchiveFiles =>
        _readArchiveFileAccess ??= new StrategyArchiveReadAccess(ArchiveFileAccess);
    IStrategyContentReadAccess IStrategyHookContext.Content => ContentReadAccess;

    ISndArchiveFileAccess IBeforeSaveContext.ArchiveFiles =>
        _defaultBeforeSaveArchiveAccess ??= new StrategyBeforeSaveArchiveAccess(ArchiveFileAccess, this, windowId: 0);

    private SndHookContexts? _hookContexts;

    SndHookContexts ISndHookContextSource.HookContexts => _hookContexts ??= new(
        new StrategyRuntimeHookView(this),
        new StrategyBeforeSaveHookView(this),
        new StrategyBeforeQuitHookView(this));

    internal bool IsBeforeSaveWindowOpen(long windowId) =>
        windowId != 0 && _beforeSaveWindowIds.Contains(windowId);

    private IStrategyContentReadAccess ContentReadAccess =>
        _contentReadAccess ??= new StrategyContentReadAccess(this);

    internal (long WindowId, IBeforeSaveContext Context) BeginBeforeSaveWindow()
    {
        var id = ++_nextBeforeSaveWindowId;
        _beforeSaveWindowIds.Add(id);
        return (id, new StrategyBeforeSaveHookView(this, id));
    }

    internal void EndBeforeSaveWindow(long windowId)
    {
        if (_beforeSaveWindowIds.Count == 0 || _beforeSaveWindowIds[^1] != windowId)
            throw new InvalidOperationException("The test BeforeSave window is not open.");
        _beforeSaveWindowIds.RemoveAt(_beforeSaveWindowIds.Count - 1);
    }

    public int DeferredActionCount { get; private set; }

    public IBlackboard SystemBlackboard { get; } = new Blackboard.Blackboard();

    public IBlackboard ProgressBlackboard { get; } = new Blackboard.Blackboard();

    public ISessionManager SessionManager { get; }

    public void EnqueueBusinessDeferred(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _deferred.Enqueue(action);
    }

    public void FlushDeferredActionsForCurrentFrame()
    {
        while (_deferred.Count > 0)
        {
            _deferred.Dequeue()();
            DeferredActionCount++;
        }
    }

    public int GetPendingPersistenceRequestCount() => 0;

    public bool IsPersistenceIdle => true;

    public bool HasTemplate(string templateKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateKey);
        return _templates.ContainsKey(templateKey);
    }

    public SndMetaData CloneTemplate(string templateKey, string? overrideName = null)
    {
        if (!_templates.TryGetValue(templateKey, out var template))
            throw new InvalidOperationException($"Template '{templateKey}' is not registered in the test context.");
        var clone = template.DeepClone();
        if (overrideName is not null)
            clone.Name = overrideName;
        return clone;
    }

    public bool TryCloneTemplate(string templateKey, [NotNullWhen(true)] out SndMetaData? metaData) =>
        TryCloneTemplate(templateKey, null, out metaData);

    public bool TryCloneTemplate(string templateKey, string? overrideName, [NotNullWhen(true)] out SndMetaData? metaData)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateKey);
        if (!_templates.TryGetValue(templateKey, out var template))
        {
            metaData = null;
            return false;
        }

        var clone = template.DeepClone();
        if (!string.IsNullOrWhiteSpace(overrideName))
            clone.Name = overrideName;
        metaData = clone;
        return true;
    }

    public IReadOnlyList<SndMetaData> ResolveMetaListFromJsonArray(DataSourceNode root) =>
        throw new NotSupportedException("StrategyTestContext does not support file-based template lists.");

    public IReadOnlyList<SndMetaData> LoadMetaListFromFile(string filePath) =>
        throw new NotSupportedException("StrategyTestContext does not support file-based template lists.");

    public void LoadTemplates(string mapFilePath) =>
        throw new NotSupportedException("StrategyTestContext does not support template map loading.");

    public void LoadSceneAliases(string mapFilePath) =>
        throw new NotSupportedException("StrategyTestContext does not support scene alias loading.");

    public bool TrySubmitConsoleCommand(string commandLine) =>
        throw new NotSupportedException(
            "StrategyTestContext does not expose console submission; it is host-only.");

    public long SubscribeConsoleOutput(Action<string> onLine) =>
        throw new NotSupportedException(
            "StrategyTestContext does not expose console output; it is host-only.");

    public void UnsubscribeConsoleOutput(long subscriptionId) =>
        throw new NotSupportedException(
            "StrategyTestContext does not expose console output; it is host-only.");

    public event Action<string>? SaveCompleted { add { } remove { } }
    public event Action<string>? LoadCompleted { add { } remove { } }

    public IReadOnlyList<string> ListSaves() => [];

    public IReadOnlyList<SaveMetaDataEntry> ListSavesWithMetaData() => [];

    public void DeleteSave(string saveId) =>
        throw new NotSupportedException(
            "StrategyTestContext does not expose save deletion; it is host-only.");

    public void RequestLoadGame(string saveId) =>
        throw new NotSupportedException(
            "StrategyTestContext does not expose load requests; they are host-only.");

    public void RequestSaveGame(string newSaveId) =>
        throw new NotSupportedException(
            "StrategyTestContext does not expose save requests; persistence orchestration is host-only.");

    public string RequestSaveGameAuto(string? newSaveId = null) =>
        throw new NotSupportedException(
            "StrategyTestContext does not expose save requests; persistence orchestration is host-only.");

    public void SetContinueTarget(string saveId)
    {
    }

    public void RequestSwitchForegroundLevel(string newLevelId) =>
        throw new NotSupportedException(
            "StrategyTestContext does not expose level switches; they are host-only.");

    public void RequestSwapForegroundLevel(string newLevelId) =>
        throw new NotSupportedException(
            "StrategyTestContext does not expose level swaps; they are host-only.");

    public bool IsBootstrapCompleted => false;
    public bool HasContinueData() => false;

    public bool RequestContinueGame() => false;

    public void RequestLoadInitialSave()
    {
    }

    public void RequestLoadMainMenuEntrySave()
    {
    }

    public void RegisterSaveMetaContributor(ISaveMetaContributor contributor)
    {
    }

    public void RegisterSaveMetaContributor(Func<SaveMetaBuildContext, IReadOnlyDictionary<string, string>> contribute)
    {
    }

    public void RegisterTemplate(string key, SndMetaData template) => _templates[key] = template;

    ISndSceneReadAccess IStateMachineContext.SceneAccess => throw new InvalidOperationException(
        "SceneAccess unavailable in strategy unit tests. Use full SndContext integration tests for state machine scenarios.");

    IBlackboard? IStateMachineContext.SessionBlackboard => null;
}

internal sealed class StrategyFileAccess(
    IDataSourceIoGateway dataSourceIo,
    IFileMetaAccess metaAccess,
    DataSourceConverterRegistry converterRegistry) : ISndFileAccess
{
    private readonly IDataSourceIoGateway _dataSourceIo = dataSourceIo;
    private readonly IFileMetaAccess _metaAccess = metaAccess;
    private readonly DataSourceConverterRegistry _converterRegistry = converterRegistry;

    public DataSourceNode ReadFile(string path) => _dataSourceIo.ReadTree(path);

    public void WriteFile(string path, DataSourceNode node, bool overwrite)
        => _dataSourceIo.WriteTree(path, node, overwrite);

    public bool FileExists(string path) => _metaAccess.FileExists(path);

    public T ReadObject<T>(string path)
    {
        var node = _dataSourceIo.ReadTree(path);
        return _converterRegistry.Read<T>(node);
    }

    public void WriteObject<T>(string path, T value, bool overwrite)
    {
        var node = _converterRegistry.Write(value);
        _dataSourceIo.WriteTree(path, node, overwrite);
    }
}

internal sealed class StrategyArchiveFileAccess(
    IDataSourceIoGateway dataSourceIo,
    IFileMetaAccess metaAccess,
    DataSourceConverterRegistry converterRegistry) : ISndArchiveFileAccess
{
    private readonly IDataSourceIoGateway _dataSourceIo = dataSourceIo;
    private readonly IFileMetaAccess _metaAccess = metaAccess;
    private readonly DataSourceConverterRegistry _converterRegistry = converterRegistry;

    public DataSourceNode ReadFile(string relativePath)
        => _dataSourceIo.ReadTree(ResolveExtraTestPath(relativePath));

    public void WriteFile(string relativePath, DataSourceNode node, bool overwrite)
        => _dataSourceIo.WriteTree(ResolveExtraTestPath(relativePath), node, overwrite);

    public bool FileExists(string relativePath)
        => _metaAccess.FileExists(ResolveExtraTestPath(relativePath));

    public T ReadObject<T>(string relativePath)
    {
        var node = _dataSourceIo.ReadTree(ResolveExtraTestPath(relativePath));
        return _converterRegistry.Read<T>(node);
    }

    public void WriteObject<T>(string relativePath, T value, bool overwrite)
    {
        var node = _converterRegistry.Write(value);
        _dataSourceIo.WriteTree(ResolveExtraTestPath(relativePath), node, overwrite);
    }

    public void DeleteFile(string relativePath)
    {
        var resolved = ResolveExtraTestPath(relativePath);
        if (!_metaAccess.FileExists(resolved))
            throw new InvalidOperationException($"File not found in archive: '{relativePath}'.");
        _metaAccess.Delete(resolved);
    }

    private static string ResolveExtraTestPath(string relativePath)
    {
        if (relativePath.Contains(".."))
            throw new ArgumentException("Path traversal '..' is not allowed.", nameof(relativePath));
        return $"extra/{relativePath}";
    }
}

internal sealed class StrategyArchiveReadAccess(ISndArchiveFileAccess inner) : ISndArchiveReadAccess
{
    public DataSourceNode ReadFile(string relativePath) => inner.ReadFile(relativePath);

    public bool FileExists(string relativePath) => inner.FileExists(relativePath);

    public T ReadObject<T>(string relativePath) => inner.ReadObject<T>(relativePath);
}

/// <summary>
///     Test-only phase projection over static content. Unlike the full
///     <see cref="StrategyTestContext" />, it does not implement
///     <see cref="ISndTemplateAccess" />, so a test hook cannot cast the view to
///     the host template mutation surface.
/// </summary>
internal sealed class StrategyContentReadAccess(StrategyTestContext owner) : IStrategyContentReadAccess
{
    public DataSourceNode ReadFile(string path) => owner.FileAccess.ReadFile(path);

    public bool FileExists(string path) => owner.FileAccess.FileExists(path);

    public T ReadObject<T>(string path) => owner.FileAccess.ReadObject<T>(path);

    public bool HasTemplate(string templateKey) => owner.HasTemplate(templateKey);

    public SndMetaData CloneTemplate(string templateKey, string? overrideName = null) =>
        owner.CloneTemplate(templateKey, overrideName);

    public bool TryCloneTemplate(string templateKey, [NotNullWhen(true)] out SndMetaData? metaData) =>
        owner.TryCloneTemplate(templateKey, out metaData);

    public bool TryCloneTemplate(string templateKey, string? overrideName, [NotNullWhen(true)] out SndMetaData? metaData) =>
        owner.TryCloneTemplate(templateKey, overrideName, out metaData);

    public IReadOnlyList<SndMetaData> ResolveMetaListFromJsonArray(DataSourceNode root) =>
        owner.ResolveMetaListFromJsonArray(root);

    public IReadOnlyList<SndMetaData> LoadMetaListFromFile(string filePath) =>
        owner.LoadMetaListFromFile(filePath);
}

internal sealed class StrategyBeforeSaveArchiveAccess(
    ISndArchiveFileAccess inner,
    StrategyTestContext owner,
    long windowId) : ISndArchiveFileAccess
{
    public DataSourceNode ReadFile(string relativePath) => inner.ReadFile(relativePath);

    public bool FileExists(string relativePath) => inner.FileExists(relativePath);

    public T ReadObject<T>(string relativePath) => inner.ReadObject<T>(relativePath);

    public void WriteFile(string relativePath, DataSourceNode node, bool overwrite = true)
    {
        ThrowIfWriteWindowClosed();
        inner.WriteFile(relativePath, node, overwrite);
    }

    public void WriteObject<T>(string relativePath, T value, bool overwrite = true)
    {
        ThrowIfWriteWindowClosed();
        inner.WriteObject(relativePath, value, overwrite);
    }

    public void DeleteFile(string relativePath)
    {
        ThrowIfWriteWindowClosed();
        inner.DeleteFile(relativePath);
    }

    private void ThrowIfWriteWindowClosed()
    {
        if (owner.IsBeforeSaveWindowOpen(windowId))
            return;

        throw new InvalidOperationException(
            "Save archive writes are only allowed while a BeforeSave hook is executing. " +
            "A retained IBeforeSaveContext cannot write after the save snapshot is installed.");
    }
}

internal sealed class MinimalTestEntity : ISndEntity
{
    public ISessionRun OwningSession { get; set; } = null!;
    private readonly Dictionary<string, object?> _data = new(StringComparer.Ordinal);
    private readonly Dictionary<string, object> _transients = new(StringComparer.Ordinal);

    internal Func<string, object?, object?>? InvokeStrategyHandler { get; set; }

    public string Name { get; set; } = string.Empty;

    public void SetData<T>(string name, T value) => _data[name] = value;

    public T GetData<T>(string name) where T : notnull
    {
        if (_data.TryGetValue(name, out var value) && value is T cast)
            return cast;
        throw new InvalidOperationException($"Data key '{name}' not found or type mismatch.");
    }

    public bool TryGetData<T>(string name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out T? value)
    {
        if (_data.TryGetValue(name, out var raw) && raw is T cast)
        {
            value = cast;
            return true;
        }

        value = default;
        return false;
    }

    public bool RemoveData(string name) => _data.Remove(name);

    public bool ContainsData(string name) => _data.ContainsKey(name);

    public IReadOnlyCollection<string> GetDataKeys() => [.. _data.Keys];

    public bool IsPendingKill { get; set; }

    public void MountObserverStrategy(Origo.Core.Abstractions.Entity.ISndEntity target, string observerIndex) { }
    public void UnmountObserverStrategy(Origo.Core.Abstractions.Entity.ISndEntity target, string observerIndex) { }
    public bool HasObserverStrategy(Origo.Core.Abstractions.Entity.IReadOnlySndEntity target, string observerIndex) => false;

    public INodeHandle GetNode(string name) =>
        throw new NotSupportedException("GetNode is not supported in strategy unit tests.");

    public IReadOnlyCollection<string> GetNodeNames() => [];

    public void AddStrategy(string index)
    {
    }

    public void RemoveStrategy(string index)
    {
    }

    public bool HasStrategy(string index) => false;

    public void AddActiveStrategy(string index)
    {
    }

    public void RemoveActiveStrategy(string index)
    {
    }

    public bool HasActiveStrategy(string index) => false;

    public object? InvokeStrategy(string strategyIndex, object? input = null)
    {
        if (InvokeStrategyHandler is not null)
            return InvokeStrategyHandler(strategyIndex, input);
        throw new InvalidOperationException(
            "InvokeStrategy is not configured. Use StrategyTestScenario.ForActive<T>(...) to test ActiveStrategy subclasses.");
    }

    public void SetTransient<T>(string key, T value) where T : notnull => _transients[key] = value;

    public bool TryGetTransient<T>(string key, [NotNullWhen(true)] out T? value)
    {
        if (_transients.TryGetValue(key, out var stored) && stored is T typed)
        {
            value = typed;
            return true;
        }

        value = default;
        return false;
    }

    public bool RemoveTransient(string key) => _transients.Remove(key);
}

internal sealed class TestSessionManager : ISessionManager
{
    public event Action<ISessionRun?>? ForegroundSessionChanged { add { } remove { } }
    private readonly Dictionary<string, ISessionRun> _sessions = new(StringComparer.Ordinal);

    public TestSessionManager(ISessionRun foregroundSession)
    {
        ArgumentNullException.ThrowIfNull(foregroundSession);
        _sessions[ISessionManager.ForegroundKey] = foregroundSession;
        ((TestSessionRun)foregroundSession)._sessionManager = this;
    }

    public bool CanCreateSessions => true;

    public ISessionRun? ForegroundSession => TryGet(ISessionManager.ForegroundKey);

    public IReadOnlyCollection<string> Keys => _sessions.Keys;

    public ISessionRun? TryGet(string key) =>
        _sessions.TryGetValue(key, out var session) ? session : null;

    public bool Contains(string key) => _sessions.ContainsKey(key);

    public ISessionRun CreateBackgroundSession(string key, string levelId, bool syncProcess = false) =>
        throw new NotSupportedException(
            "CreateBackgroundSession is not supported in strategy unit tests. " +
            "Use full SndContext integration tests for multi-session scenarios.");

    public void DestroySession(string key) => _sessions.Remove(key);

}

internal sealed class TestSessionRun : ISessionRun, IDisposable
{
    internal ISessionManager? _sessionManager;
    private readonly Dictionary<Type, object> _runtimeServices = [];

    public IBlackboard SessionBlackboard { get; } = new Blackboard.Blackboard();

    public ISndSceneHost SceneHost { get; } = new TestSceneHost();

    public string LevelId => "test_level";

    public bool IsFrontSession => true;

    public ISessionManager SessionManager => _sessionManager ?? throw new InvalidOperationException(
        "SessionManager is not initialized. Ensure TestSessionManager sets the back-reference.");

    public ISndEntity? FindByName(string name) => SceneHost.FindByName(name);
    public IReadOnlyCollection<ISndEntity> GetEntities() => SceneHost.GetEntities();
    public IReadOnlyList<ISndEntity> FindByData<T>(string dataKey, T expectedValue) => SceneHost.FindByData(dataKey, expectedValue);
    public IReadOnlyList<ISndEntity> FindByStrategy(string strategyIndex) => SceneHost.FindByStrategy(strategyIndex);

    public void SetRuntimeService<TService>(TService service) where TService : class
    {
        ArgumentNullException.ThrowIfNull(service);
        _runtimeServices[typeof(TService)] = service;
    }

    public bool TryGetRuntimeService<TService>([NotNullWhen(true)] out TService? service) where TService : class
    {
        if (_runtimeServices.TryGetValue(typeof(TService), out var found))
        {
            service = (TService)found;
            return true;
        }

        service = null;
        return false;
    }

    public bool RemoveRuntimeService<TService>() where TService : class =>
        _runtimeServices.Remove(typeof(TService));

    public ISndEntity Spawn(SndMetaData meta) =>
        throw new NotSupportedException("Spawn not supported in strategy unit tests.");

    public void SpawnMany(params SndMetaData[] metaList) =>
        throw new NotSupportedException("SpawnMany not supported in strategy unit tests.");

    public void RequestSpawn(SndMetaData meta) =>
        throw new NotSupportedException("RequestSpawn not supported in strategy unit tests.");

    public void RequestSpawnMany(params SndMetaData[] metaList) =>
        throw new NotSupportedException("RequestSpawnMany not supported in strategy unit tests.");

    public void RequestKillEntity(string entityName) =>
        SceneHost.RequestKillEntity(entityName);

    public StateMachineContainer GetSessionStateMachines() =>
        throw new NotSupportedException(
            "GetSessionStateMachines is not supported in strategy unit tests. " +
            "Use StateMachineStrategyTestScenario for state machine strategy testing.");

    IStateMachineContainer ISessionRun.SessionStateMachines => GetSessionStateMachines();

    public void Dispose()
    {
    }
}

internal sealed class TestSceneHost : ISndSceneHost, IOwningSessionBindable
{
    private readonly List<ISndEntity> _entities = [];
    private ISessionRun? _owningSession;

    public void SetOwningSession(ISessionRun session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _owningSession = session;
    }

    public void ClearOwningSession(ISessionRun session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (ReferenceEquals(_owningSession, session))
            _owningSession = null;
    }

    public ISndEntity CreateEntity(SndMetaData metaData)
    {
        var entity = new MinimalTestEntity { Name = metaData.Name, OwningSession = _owningSession! };
        _entities.Add(entity);
        return entity;
    }

    public IReadOnlyCollection<ISndEntity> GetEntities() => _entities;

    public ISndEntity? FindByName(string name) =>
        _entities.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.Ordinal));

    public IReadOnlyList<ISndEntity> FindByData<T>(string dataKey, T expectedValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataKey);
        var comparer = EqualityComparer<T>.Default;
        return [.. _entities.Where(e => e.TryGetData<T>(dataKey, out var actual) && comparer.Equals(actual, expectedValue))];
    }

    public IReadOnlyList<ISndEntity> FindByStrategy(string strategyIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(strategyIndex);
        return [.. _entities.Where(e => e.HasStrategy(strategyIndex))];
    }

    public void ProcessAll(double delta)
    {
    }

    public IReadOnlyList<SndMetaData> BuildMetaList() => [];

    public void RecoverFromMetaList(IEnumerable<SndMetaData> metaList)
    {
    }

    public void RemoveAllEntities() => _entities.Clear();

    public void RemoveEntity(string name)
    {
        var entity = _entities.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.Ordinal));
        if (entity is not null)
            _entities.Remove(entity);
    }

    public void RequestKillEntity(string name)
    {
        var entity = _entities.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.Ordinal));
        if (entity is not MinimalTestEntity testEntity)
            throw new InvalidOperationException($"No entity with name '{name}'.");
        if (testEntity.IsPendingKill)
            throw new InvalidOperationException($"Entity '{name}' is already pending kill.");
        testEntity.IsPendingKill = true;
    }
}
