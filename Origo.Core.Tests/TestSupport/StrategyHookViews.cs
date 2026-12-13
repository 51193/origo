using System;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Logging;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Snd;

namespace Origo.Core.Tests;

/// <summary>
///     Test-only capability projections over <see cref="StrategyTestContext" />.
///     The harness hands a hook only the projection for its phase, matching the
///     production views where the three contexts are distinct objects and a
///     cross-view cast fails.
/// </summary>
internal sealed class StrategyRuntimeHookView(StrategyTestContext owner) : IStrategyContext
{
    public ILogger Logger => owner.Logger;

    public IStateMachineContainer? ProgressStateMachines => ((IStrategyContext)owner).ProgressStateMachines;

    public IStrategyArchiveReadAccess ArchiveFiles => ((IStrategyContext)owner).ArchiveFiles;

    public IStrategyContentReadAccess Content => ((IStrategyContext)owner).Content;

    public IBlackboard SystemBlackboard => owner.SystemBlackboard;

    public IBlackboard? ProgressBlackboard => owner.ProgressBlackboard;

    public void EnqueueBusinessDeferred(Action action) => owner.EnqueueBusinessDeferred(action);

    public int GetPendingPersistenceRequestCount() => owner.GetPendingPersistenceRequestCount();

    public bool IsPersistenceIdle => owner.IsPersistenceIdle;
}

/// <summary>Test-only BeforeSave projection: read-only content and the pass-scoped write-window archive view.</summary>
internal sealed class StrategyBeforeSaveHookView(StrategyTestContext owner, long windowId = 0) : IBeforeSaveContext
{
    public ILogger Logger => owner.Logger;

    public IStrategyArchiveWriteAccess ArchiveFiles { get; } =
        new StrategyBeforeSaveArchiveAccess(owner.ArchiveFileAccess, owner, windowId);

    public IStrategyContentReadAccess Content => ((IBeforeSaveContext)owner).Content;

    public IBlackboard SystemBlackboard => owner.SystemBlackboard;

    public IBlackboard? ProgressBlackboard => owner.ProgressBlackboard;

    public void EnqueueBusinessDeferred(Action action) => owner.EnqueueBusinessDeferred(action);

    public int GetPendingPersistenceRequestCount() => owner.GetPendingPersistenceRequestCount();

    public bool IsPersistenceIdle => owner.IsPersistenceIdle;
}

/// <summary>Test-only BeforeQuit projection: read-only content and archive access.</summary>
internal sealed class StrategyBeforeQuitHookView(StrategyTestContext owner) : IBeforeQuitContext
{
    public ILogger Logger => owner.Logger;

    public IStrategyArchiveReadAccess ArchiveFiles => ((IBeforeQuitContext)owner).ArchiveFiles;

    public IStrategyContentReadAccess Content => ((IBeforeQuitContext)owner).Content;

    public IBlackboard SystemBlackboard => owner.SystemBlackboard;

    public IBlackboard? ProgressBlackboard => owner.ProgressBlackboard;

    public void EnqueueBusinessDeferred(Action action) => owner.EnqueueBusinessDeferred(action);

    public int GetPendingPersistenceRequestCount() => owner.GetPendingPersistenceRequestCount();

    public bool IsPersistenceIdle => owner.IsPersistenceIdle;
}
