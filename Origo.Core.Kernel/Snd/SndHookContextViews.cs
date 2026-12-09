using System;
using System.Collections.Generic;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.DataSource;
using Origo.Core.Snd.Metadata;

namespace Origo.Core.Snd;

/// <summary>
///     Shared delegation for the three strategy hook views. A view exposes only
///     the capabilities its phase owns and borrows the host components from the
///     owning <see cref="SndContext" />.
/// </summary>
internal abstract class SndHookContextViewBase
{
    private SndContentReadContext? _content;

    protected SndHookContextViewBase(SndContext owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        Owner = owner;
    }

    protected SndContext Owner { get; }

    /// <summary>Read-only static content and template/entity-list resolution shared by all views.</summary>
    protected IStrategyContentReadAccess ContentView =>
        _content ??= new SndContentReadContext(Owner.FileAccess, Owner.Template);

    public IBlackboard SystemBlackboard => Owner.Blackboard.SystemBlackboard;

    public IBlackboard? ProgressBlackboard => Owner.Blackboard.ProgressBlackboard;

    public void EnqueueBusinessDeferred(Action action) => Owner.Deferred.EnqueueBusinessDeferred(action);

    public int GetPendingPersistenceRequestCount() => Owner.Deferred.GetPendingPersistenceRequestCount();

    public bool IsPersistenceIdle => Owner.Deferred.IsPersistenceIdle;
}

/// <summary>
///     Runtime hook view: game state, deferred work, progress state machines,
///     read-only content/archive access, and save requests.
/// </summary>
internal sealed class SndStrategyContext(SndContext owner) : SndHookContextViewBase(owner), IStrategyContext
{
    private SndArchiveReadAccess? _archive;

    public IStateMachineContainer? ProgressStateMachines => Owner.StateMachines.GetProgressStateMachines();

    public IStrategyArchiveReadAccess ArchiveFiles =>
        _archive ??= new SndArchiveReadAccess(Owner.ArchiveFileAccess);

    public IStrategyContentReadAccess Content => ContentView;

    public void RequestSaveGame(string newSaveId) => Owner.Save.RequestSaveGame(newSaveId);

    public string RequestSaveGameAuto(string? newSaveId = null) => Owner.Save.RequestSaveGameAuto(newSaveId);
}

/// <summary>
///     BeforeSave hook view: the save workflow owns the write, and save-scoped
///     extra files are writable only while the hook executes.
/// </summary>
internal sealed class SndBeforeSaveContext(SndContext owner) : SndHookContextViewBase(owner), IBeforeSaveContext
{
    private SndBeforeSaveArchiveAccess? _archive;

    public IStrategyArchiveWriteAccess ArchiveFiles =>
        _archive ??= new SndBeforeSaveArchiveAccess(Owner.ArchiveFileAccess, Owner);

    public IStrategyContentReadAccess Content => ContentView;
}

/// <summary>
///     BeforeQuit hook view: teardown is read-only for save files and cannot
///     request a save.
/// </summary>
internal sealed class SndBeforeQuitContext(SndContext owner) : SndHookContextViewBase(owner), IBeforeQuitContext
{
    private SndArchiveReadAccess? _archive;

    public IStrategyArchiveReadAccess ArchiveFiles =>
        _archive ??= new SndArchiveReadAccess(Owner.ArchiveFileAccess);

    public IStrategyContentReadAccess Content => ContentView;
}

/// <summary>Read-only projection over the save archive for runtime and teardown hooks.</summary>
internal sealed class SndArchiveReadAccess(ISndArchiveFileAccess archive) : IStrategyArchiveReadAccess
{
    public DataSourceNode ReadFile(string relativePath) => archive.ReadFile(relativePath);

    public bool FileExists(string relativePath) => archive.FileExists(relativePath);

    public T ReadObject<T>(string relativePath) => archive.ReadObject<T>(relativePath);
}

/// <summary>Read-only projection over static content and template/entity-list resolution.</summary>
internal sealed class SndContentReadContext(ISndFileAccess files, ISndTemplateAccess templates)
    : IStrategyContentReadAccess
{
    public DataSourceNode ReadFile(string path) => files.ReadFile(path);

    public bool FileExists(string path) => files.FileExists(path);

    public T ReadObject<T>(string path) => files.ReadObject<T>(path);

    public SndMetaData CloneTemplate(string templateKey, string? overrideName = null) =>
        templates.CloneTemplate(templateKey, overrideName);

    public IReadOnlyList<SndMetaData> ResolveMetaListFromJsonArray(DataSourceNode root) =>
        templates.ResolveMetaListFromJsonArray(root);

    public IReadOnlyList<SndMetaData> LoadMetaListFromFile(string filePath) =>
        templates.LoadMetaListFromFile(filePath);
}
