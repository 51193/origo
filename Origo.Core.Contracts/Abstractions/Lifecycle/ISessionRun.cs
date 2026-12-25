using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Scene;
using Origo.Core.Abstractions.StateMachine;
using Origo.Core.Snd.Metadata;

namespace Origo.Core.Abstractions.Lifecycle;

/// <summary>
///     Session-level runtime facade for a single level.
///     Provides mutable entity queries, spawn/kill orchestration, the session
///     blackboard, state machines, non-serialized runtime services, and
///     cross-session access through <see cref="SessionManager" />.
/// </summary>
public interface ISessionRun
{
    /// <summary>Gets a snapshot of all currently alive entities in the session.</summary>
    IReadOnlyCollection<ISndEntity> GetEntities();

    /// <summary>Looks up an entity by its stable name; returns null when not found.</summary>
    ISndEntity? FindByName(string name);

    /// <summary>
    ///     Finds all entities whose typed data entry for <paramref name="dataKey" />
    ///     equals <paramref name="expectedValue" />.
    /// </summary>
    IReadOnlyList<ISndEntity> FindByData<T>(string dataKey, T expectedValue);

    /// <summary>
    ///     Finds all entities that currently have the lifecycle strategy
    ///     <paramref name="strategyIndex" /> mounted.
    /// </summary>
    IReadOnlyList<ISndEntity> FindByStrategy(string strategyIndex);

    /// <summary>Session-scoped blackboard, isolated from other sessions.</summary>
    IBlackboard SessionBlackboard { get; }

    /// <summary>Level identifier for this session.</summary>
    string LevelId { get; }

    /// <summary>Whether this session is the active foreground session.</summary>
    bool IsFrontSession { get; }

    /// <summary>
    ///     Session-level state machine container. Mutations are phase-checked:
    ///     while a BeforeSave or BeforeQuit hook phase is active, including
    ///     runtime hooks invoked from that phase, the container and its machines
    ///     are read-only.
    /// </summary>
    IStateMachineContainer SessionStateMachines { get; }

    /// <summary>
    ///     The <see cref="ISessionManager" /> that owns this session.
    ///     Strategies use this for cross-session access to other sessions.
    /// </summary>
    ISessionManager SessionManager { get; }

    // ── Non-serialized session runtime services ──

    /// <summary>
    ///     Registers or replaces a non-serialized, session-scoped runtime
    ///     service or cache object keyed by <typeparamref name="TService" />.
    ///     Cleared automatically when the session is disposed or reset on load failure.
    /// </summary>
    void SetRuntimeService<TService>(TService service) where TService : class;

    /// <summary>
    ///     Retrieves a previously registered session-scoped runtime service.
    /// </summary>
    bool TryGetRuntimeService<TService>([NotNullWhen(true)] out TService? service) where TService : class;

    /// <summary>
    ///     Removes a session-scoped runtime service if present.
    /// </summary>
    bool RemoveRuntimeService<TService>() where TService : class;

    // ── Entity spawn / kill orchestration ──

    /// <summary>Spawn a new entity from metadata into this session.</summary>
    ISndEntity Spawn(SndMetaData meta);

    /// <summary>Spawn multiple entities from metadata into this session.</summary>
    void SpawnMany(params SndMetaData[] metaList);

    /// <summary>
    ///     Queue an entity to be spawned into this session at the end of the current frame,
    ///     after pending kills are drained and before system deferred requests (such as save) execute.
    ///     Safe to call during entity <c>Process</c>.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="meta" /> is null.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="meta" /> has a null or whitespace name.</exception>
    void RequestSpawn(SndMetaData meta);

    /// <summary>
    ///     Queue multiple entities to be spawned into this session at the end of the current frame,
    ///     after pending kills are drained and before system deferred requests execute.
    ///     Validates every entry before enqueueing any. Safe to call during entity <c>Process</c>.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="metaList" /> or any element is null.</exception>
    /// <exception cref="ArgumentException">Thrown when any element has a null or whitespace name.</exception>
    void RequestSpawnMany(params SndMetaData[] metaList);

    /// <summary>Mark an entity for deferred removal at the end of the current frame.</summary>
    void RequestKillEntity(string entityName);
}
