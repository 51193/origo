using System;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Scene;

namespace Origo.Core.Save.Meta;

/// <summary>
///     Read-only context passed to <see cref="ISaveMetaContributor" /> during
///     a single save operation (for display meta.map, unrelated to business
///     payload serialization).
/// </summary>
public readonly struct SaveMetaBuildContext
{
    /// <summary>
    ///     Creates the read-only context for a save operation.
    /// </summary>
    public SaveMetaBuildContext(
        string saveId,
        string currentLevelId,
        IReadOnlyBlackboard progress,
        IReadOnlyBlackboard session,
        ISndSceneReadAccess sceneAccess)
    {
        ArgumentNullException.ThrowIfNull(saveId);
        ArgumentNullException.ThrowIfNull(currentLevelId);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(sceneAccess);
        SaveId = saveId;
        CurrentLevelId = currentLevelId;
        Progress = progress is ReadOnlyBlackboard ? progress : new ReadOnlyBlackboard(progress);
        Session = session is ReadOnlyBlackboard ? session : new ReadOnlyBlackboard(session);
        SceneAccess = sceneAccess is ReadOnlySceneAccess ? sceneAccess : new ReadOnlySceneAccess(sceneAccess);
    }

    /// <summary>The target slot ID of the current save operation.</summary>
    public string SaveId { get; }

    /// <summary>The currently active level ID.</summary>
    public string CurrentLevelId { get; }

    /// <summary>The progress-level blackboard (compile-time read-only view).</summary>
    public IReadOnlyBlackboard Progress { get; }

    /// <summary>The current session-level blackboard (compile-time read-only view).</summary>
    public IReadOnlyBlackboard Session { get; }

    /// <summary>Read-only entity view for the current session; callers can
    /// query but not mutate or serialize the scene.</summary>
    public ISndSceneReadAccess SceneAccess { get; }
}
