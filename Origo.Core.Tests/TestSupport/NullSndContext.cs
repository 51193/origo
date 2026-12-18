using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Lifecycle;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Logging;
using Origo.Core.Runtime.Lifecycle;
using Origo.Core.Save.Meta;
using Origo.Core.Snd;
using Origo.Core.Snd.Metadata;

namespace Origo.Core.Tests;

/// <summary>
///     用于纯运行时单测场景的空上下文实现。
///     变更操作（存读档、关卡切换等）显式失败以满足 fail-fast 原则。
///     静态成员是空对象模式的正常设计——忽略 CA1822 警告。
/// </summary>
#pragma warning disable CA1822
#pragma warning disable IDE0060
public sealed class NullSndContext : ISndContext, ISndContextRuntime, ISndContextState, ISndContextPersistence, ISndContextContent, ISndBlackboardAccess, ISndDeferredActions,
    ISndTemplateAccess, ISndConsoleAccess, ISndStateMachineAccess, ISndSaveOperations,
    ISndLifecycleOperations, IStateMachineContext,
    IStrategyContext, IBeforeSaveContext, IBeforeQuitContext, ISndHookContextSource
{
    public static readonly NullSndContext Instance = new();
    private static readonly IBlackboard _emptyBlackboard = new Blackboard.Blackboard();

    private NullSndContext()
    {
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

    public ISndBlackboardAccess Blackboard => this;
    public ISndDeferredActions Deferred => this;
    public ISndTemplateAccess Template => this;
    public ISndConsoleAccess ConsoleAccess => this;
    public ILogger Logger => NullLogger.Instance;
    public ISndContextRuntime Runtime => this;
    public ISndContextState State => this;
    public ISndContextPersistence Persistence => this;
    public ISndContextContent Content => this;
    public ISndStateMachineAccess StateMachines => this;
    public ISndSaveOperations Save => this;
    public ISndLifecycleOperations Lifecycle => this;
    public ISndFileAccess FileAccess => NullFileAccess.Instance;
    public ISndArchiveFileAccess ArchiveFileAccess => NullArchiveFileAccess.Instance;
    public IStateMachineContext StateMachineContext => this;
    IStateMachineContainer? IStrategyContext.ProgressStateMachines => GetProgressStateMachines();

    IStrategyArchiveReadAccess IStrategyReadContext.ArchiveFiles => NullArchiveReadAccess.Instance;
    IStrategyContentReadAccess IStrategyReadContext.Content => NullContentReadAccess.Instance;
    IStrategyArchiveWriteAccess IBeforeSaveContext.ArchiveFiles => NullArchiveFileAccess.Instance;

    SndHookContexts ISndHookContextSource.HookContexts => new(this, this, this);

    public IBlackboard SystemBlackboard => _emptyBlackboard;
    public IBlackboard? ProgressBlackboard => null;

    public void EnqueueBusinessDeferred(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        action();
    }

    public void FlushDeferredActionsForCurrentFrame()
    {
    }

    public int GetPendingPersistenceRequestCount() => 0;

    public bool IsPersistenceIdle => true;

    public bool HasTemplate(string templateKey) => false;

    public SndMetaData CloneTemplate(string templateKey, string? overrideName = null) =>
        throw new InvalidOperationException("NullSndContext does not support templates.");

    public bool TryCloneTemplate(string templateKey, [NotNullWhen(true)] out SndMetaData? metaData)
    {
        metaData = null;
        return false;
    }

    public bool TryCloneTemplate(string templateKey, string? overrideName, [NotNullWhen(true)] out SndMetaData? metaData)
    {
        metaData = null;
        return false;
    }

    public IReadOnlyList<SndMetaData> ResolveMetaListFromJsonArray(DataSourceNode root) =>
        throw new InvalidOperationException("NullSndContext does not support templates.");

    public IReadOnlyList<SndMetaData> LoadMetaListFromFile(string filePath) =>
        throw new InvalidOperationException("NullSndContext does not support templates.");

    public void LoadTemplates(string mapFilePath) =>
        throw new InvalidOperationException("NullSndContext does not support templates.");

    public void LoadSceneAliases(string mapFilePath) =>
        throw new InvalidOperationException("NullSndContext does not support templates.");

    public bool TrySubmitConsoleCommand(string commandLine) => false;

    public long SubscribeConsoleOutput(Action<string> onLine) => 0;

    public void UnsubscribeConsoleOutput(long subscriptionId)
    {
    }

    public IStateMachineContainer? GetProgressStateMachines() => null;

    public IReadOnlyList<string> ListSaves() => [];

    public IReadOnlyList<SaveMetaDataEntry> ListSavesWithMetaData() => [];

    public void DeleteSave(string saveId) =>
        throw new InvalidOperationException("NullSndContext does not support save deletion.");

    public void RequestLoadGame(string saveId) =>
        throw new InvalidOperationException("NullSndContext does not support load operations.");

    public void RequestSaveGame(string newSaveId) =>
        throw new InvalidOperationException("NullSndContext does not support save operations.");

    public string RequestSaveGameAuto(string? newSaveId = null) =>
        throw new InvalidOperationException("NullSndContext does not support save operations.");

    public void SetContinueTarget(string saveId) =>
        throw new InvalidOperationException("NullSndContext does not support continue target operations.");

    public void RequestSwitchForegroundLevel(string newLevelId) =>
        throw new InvalidOperationException("NullSndContext does not support level switching.");

    public void RequestSwapForegroundLevel(string newLevelId) =>
        throw new InvalidOperationException("NullSndContext does not support level swapping.");

    public bool IsBootstrapCompleted => false;
    public bool HasContinueData() => false;

    public bool RequestContinueGame() => false;

    public void RequestLoadInitialSave() =>
        throw new InvalidOperationException("NullSndContext does not support load operations.");

    public void RequestLoadMainMenuEntrySave() =>
        throw new InvalidOperationException("NullSndContext does not support load operations.");

    public void RegisterSaveMetaContributor(ISaveMetaContributor contributor) =>
        throw new InvalidOperationException("NullSndContext does not support save meta registration.");

    public void RegisterSaveMetaContributor(Func<SaveMetaBuildContext, IReadOnlyDictionary<string, string>> contribute) =>
        throw new InvalidOperationException("NullSndContext does not support save meta registration.");

    ISndSceneReadAccess IStateMachineContext.SceneAccess =>
        throw new InvalidOperationException("NullSndContext does not support scene access.");

    IBlackboard? IStateMachineContext.SessionBlackboard => null;

    private sealed class NullFileAccess : ISndFileAccess
    {
        public static readonly NullFileAccess Instance = new();

        public DataSourceNode ReadFile(string path) =>
            throw new InvalidOperationException("NullSndContext does not support file access.");

        public void WriteFile(string path, DataSourceNode node, bool overwrite) =>
            throw new InvalidOperationException("NullSndContext does not support file access.");

        public bool FileExists(string path) => false;

        public T ReadObject<T>(string path) =>
            throw new InvalidOperationException("NullSndContext does not support file access.");

        public void WriteObject<T>(string path, T value, bool overwrite) =>
            throw new InvalidOperationException("NullSndContext does not support file access.");
    }

    private sealed class NullArchiveFileAccess : ISndArchiveFileAccess, IStrategyArchiveWriteAccess
    {
        public static readonly NullArchiveFileAccess Instance = new();

        public DataSourceNode ReadFile(string relativePath) =>
            throw new InvalidOperationException("NullSndContext does not support archive file access.");

        public void WriteFile(string relativePath, DataSourceNode node, bool overwrite) =>
            throw new InvalidOperationException("NullSndContext does not support archive file access.");

        public bool FileExists(string relativePath) => false;

        public T ReadObject<T>(string relativePath) =>
            throw new InvalidOperationException("NullSndContext does not support archive file access.");

        public void WriteObject<T>(string relativePath, T value, bool overwrite) =>
            throw new InvalidOperationException("NullSndContext does not support archive file access.");

        public void DeleteFile(string relativePath) =>
            throw new InvalidOperationException("NullSndContext does not support archive file access.");
    }

    private sealed class NullContentReadAccess : IStrategyContentReadAccess
    {
        public static readonly NullContentReadAccess Instance = new();

        public DataSourceNode ReadFile(string path) => NullFileAccess.Instance.ReadFile(path);

        public bool FileExists(string path) => NullFileAccess.Instance.FileExists(path);

        public T ReadObject<T>(string path) => NullFileAccess.Instance.ReadObject<T>(path);

        public bool HasTemplate(string templateKey) => false;

        public SndMetaData CloneTemplate(string templateKey, string? overrideName = null) =>
            throw new InvalidOperationException("NullSndContext does not support templates.");

        public bool TryCloneTemplate(string templateKey, [NotNullWhen(true)] out SndMetaData? metaData)
        {
            metaData = null;
            return false;
        }

        public bool TryCloneTemplate(string templateKey, string? overrideName, [NotNullWhen(true)] out SndMetaData? metaData)
        {
            metaData = null;
            return false;
        }

        public IReadOnlyList<SndMetaData> ResolveMetaListFromJsonArray(DataSourceNode root) =>
            throw new InvalidOperationException("NullSndContext does not support templates.");

        public IReadOnlyList<SndMetaData> LoadMetaListFromFile(string filePath) =>
            throw new InvalidOperationException("NullSndContext does not support templates.");
    }

    private sealed class NullArchiveReadAccess : IStrategyArchiveReadAccess
    {
        public static readonly NullArchiveReadAccess Instance = new();

        public DataSourceNode ReadFile(string relativePath) => NullArchiveFileAccess.Instance.ReadFile(relativePath);

        public bool FileExists(string relativePath) => NullArchiveFileAccess.Instance.FileExists(relativePath);

        public T ReadObject<T>(string relativePath) => NullArchiveFileAccess.Instance.ReadObject<T>(relativePath);
    }
}
