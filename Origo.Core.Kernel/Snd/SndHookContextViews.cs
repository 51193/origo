using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Logging;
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
    private SndContentReadAccess? _content;

    protected SndHookContextViewBase(SndContext owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        Owner = owner;
    }

    protected SndContext Owner { get; }

    /// <summary>Read-only static content and template/entity-list resolution shared by all views.</summary>
    protected IStrategyContentReadAccess ContentView =>
        _content ??= new SndContentReadAccess(Owner.FileAccess, Owner.Template);

    public ILogger Logger => Owner.Runtime.Logger;

    public IBlackboard SystemBlackboard => Owner.StateFacet.SystemBlackboard;

    public IBlackboard? ProgressBlackboard => Owner.StateFacet.ProgressBlackboard;
}

/// <summary>
///     Shared delegation for hook views that can enqueue deferred work
///     (<see cref="IStrategyContext" /> and <see cref="IBeforeSaveContext" />).
/// </summary>
internal abstract class SndDeferredHookContextViewBase(SndContext owner) : SndHookContextViewBase(owner), ISndDeferredActions
{
    public void EnqueueBusinessDeferred(Action action) => Owner.RuntimeFacet.EnqueueBusinessDeferred(action);

    public int GetPendingPersistenceRequestCount() => Owner.RuntimeFacet.GetPendingPersistenceRequestCount();

    public bool IsPersistenceIdle => Owner.RuntimeFacet.IsPersistenceIdle;
}

/// <summary>
///     Runtime hook view: game state, deferred work, progress state machines,
///     and read-only content/archive access.
/// </summary>
internal sealed class SndStrategyContext(SndContext owner) : SndDeferredHookContextViewBase(owner), IStrategyContext
{
    private SndArchiveReadAccess? _archive;
    private SndPhaseCheckedStateMachineAccess? _progressStateMachines;

    public IStateMachineContainer? ProgressStateMachines =>
        Owner.StateFacet.ProgressStateMachines is null
            ? null
            : _progressStateMachines ??= new SndPhaseCheckedStateMachineAccess(
                Owner,
                () => Owner.StateFacet.ProgressStateMachines,
                "No progress run is active; progress state machines are unavailable.",
                "Progress");

    public IStrategyArchiveReadAccess ArchiveFiles =>
        _archive ??= new SndArchiveReadAccess(Owner.ArchiveFileAccess);

    public IStrategyContentReadAccess Content => ContentView;
}

/// <summary>
///     BeforeSave hook view: the save workflow owns the write, and save-scoped
///     extra files are writable only during the save window that created it.
/// </summary>
internal sealed class SndBeforeSaveContext(SndContext owner, long windowId) : SndDeferredHookContextViewBase(owner), IBeforeSaveContext
{
    private SndBeforeSaveArchiveAccess? _archive;

    public IStrategyArchiveWriteAccess ArchiveFiles =>
        _archive ??= new SndBeforeSaveArchiveAccess(Owner.ArchiveFileAccess, Owner, windowId);

    IStrategyArchiveReadAccess IStrategyReadContext.ArchiveFiles => ArchiveFiles;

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

/// <summary>
///     Phase-aware state-machine container exposed to hook views (progress or
///     session). Reads stay available; mutations are rejected while a BeforeSave
///     or BeforeQuit hook phase is active. The restriction is phase-wide: it
///     also covers runtime hooks invoked from a save/quit hook, so save/quit
///     work cannot drive game logic through a retained or fresh view.
/// </summary>
internal sealed class SndPhaseCheckedStateMachineAccess(
    SndContext owner,
    Func<IStateMachineContainer?> provider,
    string unavailableMessage,
    string scope) : IStateMachineContainer
{
    private readonly Dictionary<IStateMachine, SndStateMachineAccess> _machines =
        new(ReferenceEqualityComparer.Instance);
    private IStateMachineContainer? _container;

    public IStateMachine CreateOrGet(string machineKey, string pushStrategyIndex, string popStrategyIndex)
    {
        ThrowIfMutationForbidden();
        var machine = Require().CreateOrGet(machineKey, pushStrategyIndex, popStrategyIndex);
        return Wrap(machine);
    }

    public bool TryGet(string machineKey, out IStateMachine? machine)
    {
        if (!Require().TryGet(machineKey, out var inner))
        {
            machine = null;
            return false;
        }

        machine = Wrap(inner!);
        return true;
    }

    public void Remove(string machineKey)
    {
        ThrowIfMutationForbidden();
        Require().Remove(machineKey);
        _machines.Clear();
    }

    public void Clear()
    {
        ThrowIfMutationForbidden();
        Require().Clear();
        _machines.Clear();
    }

    private IStateMachineContainer Require()
    {
        var container = provider()
                        ?? throw new InvalidOperationException(unavailableMessage);
        if (!ReferenceEquals(container, _container))
        {
            _container = container;
            _machines.Clear();
        }

        return container;
    }

    private SndStateMachineAccess Wrap(IStateMachine machine)
    {
        if (!_machines.TryGetValue(machine, out var wrapped))
        {
            wrapped = new SndStateMachineAccess(owner, machine, scope);
            _machines[machine] = wrapped;
        }

        return wrapped;
    }

    private void ThrowIfMutationForbidden() =>
        owner.ThrowIfStateMachineMutationForbidden(scope);
}

/// <summary>
///     Phase-aware wrapper around one state machine. Mutating calls are rejected
///     during save/quit hook phases; reads and snapshots stay available.
/// </summary>
internal sealed class SndStateMachineAccess(SndContext owner, IStateMachine inner, string scope) : IStateMachine
{
    public string MachineKey => inner.MachineKey;

    public string PushStrategyIndex => inner.PushStrategyIndex;

    public string PopStrategyIndex => inner.PopStrategyIndex;

    public void Push(string value)
    {
        ThrowIfMutationForbidden();
        inner.Push(value);
    }

    public bool TryPopRuntime(out string? popped)
    {
        ThrowIfMutationForbidden();
        return inner.TryPopRuntime(out popped);
    }

    public bool TryPopOnQuit(out string? popped)
    {
        ThrowIfMutationForbidden();
        return inner.TryPopOnQuit(out popped);
    }

    public (bool found, string? top) Peek() => inner.Peek();

    public IReadOnlyList<string> Snapshot() => inner.Snapshot();

    public void FlushAfterLoad()
    {
        ThrowIfMutationForbidden();
        inner.FlushAfterLoad();
    }

    void IStateMachine.RestoreStackWithoutHooks(IReadOnlyList<string> stackBottomToTop)
    {
        ThrowIfMutationForbidden();
        ((IStateMachine)inner).RestoreStackWithoutHooks(stackBottomToTop);
    }

    private void ThrowIfMutationForbidden() =>
        owner.ThrowIfStateMachineMutationForbidden(scope);
}

/// <summary>Read-only projection over the save archive for runtime and teardown hooks.</summary>
internal sealed class SndArchiveReadAccess(IStrategyArchiveReadAccess archive) : IStrategyArchiveReadAccess
{
    public DataSourceNode ReadFile(string relativePath) => archive.ReadFile(relativePath);

    public bool FileExists(string relativePath) => archive.FileExists(relativePath);

    public T ReadObject<T>(string relativePath) => archive.ReadObject<T>(relativePath);
}

/// <summary>Read-only projection over static content and template/entity-list resolution.</summary>
internal sealed class SndContentReadAccess(ISndFileAccess files, ISndTemplateAccess templates)
    : IStrategyContentReadAccess
{
    public DataSourceNode ReadFile(string path) => files.ReadFile(path);

    public bool FileExists(string path) => files.FileExists(path);

    public T ReadObject<T>(string path) => files.ReadObject<T>(path);

    public bool HasTemplate(string templateKey) => templates.HasTemplate(templateKey);

    public SndMetaData CloneTemplate(string templateKey, string? overrideName = null) =>
        templates.CloneTemplate(templateKey, overrideName);

    public bool TryCloneTemplate(string templateKey, [NotNullWhen(true)] out SndMetaData? metaData) =>
        templates.TryCloneTemplate(templateKey, out metaData);

    public bool TryCloneTemplate(string templateKey, string? overrideName, [NotNullWhen(true)] out SndMetaData? metaData) =>
        templates.TryCloneTemplate(templateKey, overrideName, out metaData);

    public IReadOnlyList<SndMetaData> ResolveMetaListFromJsonArray(DataSourceNode root) =>
        templates.ResolveMetaListFromJsonArray(root);

    public IReadOnlyList<SndMetaData> LoadMetaListFromFile(string filePath) =>
        templates.LoadMetaListFromFile(filePath);
}
