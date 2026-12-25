using System.Collections.Generic;
using Origo.Core.Abstractions.Entity;

namespace Origo.Core.Abstractions.Scene;

/// <summary>
///     Read-only scene access exposed to business-facing contexts such as
///     state-machine hooks and save-meta contributors. It allows querying the
///     current session's entities but provides no mutation, serialization, or
///     recovery operations; those framework orchestration paths are internal.
/// </summary>
public interface ISndSceneReadAccess
{
    /// <summary>Gets a snapshot of all currently alive entities in the scene.</summary>
    IReadOnlyCollection<IReadOnlySndEntity> GetEntities();

    /// <summary>Looks up an entity by its stable name; returns null when not found.</summary>
    IReadOnlySndEntity? FindByName(string name);

    /// <summary>
    ///     Finds all entities whose typed data entry for <paramref name="dataKey" />
    ///     equals <paramref name="expectedValue" />.
    /// </summary>
    IReadOnlyList<IReadOnlySndEntity> FindByData<T>(string dataKey, T expectedValue);

    /// <summary>
    ///     Finds all entities that currently have the lifecycle strategy
    ///     <paramref name="strategyIndex" /> mounted.
    /// </summary>
    IReadOnlyList<IReadOnlySndEntity> FindByStrategy(string strategyIndex);
}
