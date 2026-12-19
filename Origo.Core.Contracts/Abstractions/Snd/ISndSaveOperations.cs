using System;
using System.Collections.Generic;
using Origo.Core.Save.Meta;

namespace Origo.Core.Abstractions.Snd;

/// <summary>
///     Persistence-related operations: save/load and level switching.
/// </summary>
public interface ISndSaveOperations
{
    /// <summary>
    ///     Raised on the frame thread after a save operation finishes writing
    ///     its snapshot, updating the active save slot, and releasing its
    ///     pending persistence request count (so <see cref="ISndDeferredActions.IsPersistenceIdle" />
    ///     and <see cref="DeleteSave" /> observe the completed state when no
    ///     other request is queued). Parameter is the committed save ID.
    /// </summary>
    event Action<string>? SaveCompleted;

    /// <summary>
    ///     Raised on the frame thread after a load workflow (load, continue,
    ///     initial save, or main-menu entry) mounts the new progress run and
    ///     releases its pending persistence request count. Parameter is the
    ///     loaded save ID, or <see cref="string.Empty" /> for a synthetic
    ///     main-menu entry load that is not backed by a save slot.
    /// </summary>
    event Action<string>? LoadCompleted;

    /// <summary>List available save slots.</summary>
    IReadOnlyList<string> ListSaves();

    /// <summary>
    ///     Lists available save slots with their display metadata read from
    ///     each snapshot's <c>meta.map</c>. Framework-reserved <c>origo.*</c>
    ///     keys are stripped from the returned metadata.
    /// </summary>
    IReadOnlyList<SaveMetaDataEntry> ListSavesWithMetaData();

    /// <summary>
    ///     Deletes an inactive save slot. The save currently backing the
    ///     current progress run, the continue target, and a running or pending
    ///     persistence workflow are protected.
    /// </summary>
    /// <exception cref="System.ArgumentException">Thrown when <paramref name="saveId" /> is not a valid save ID token.</exception>
    /// <exception cref="System.InvalidOperationException">
    ///     Thrown when the slot is missing, is the save backing the current
    ///     progress run, is the continue target, or a persistence workflow is
    ///     running or pending.
    /// </exception>
    void DeleteSave(string saveId);

    /// <summary>Request to load a specific save.</summary>
    void RequestLoadGame(string saveId);

    /// <summary>Request to save to a specific slot.</summary>
    void RequestSaveGame(string newSaveId);

    /// <summary>
    ///     Auto-save, returning the actual saveId used. Generated ids are unique
    ///     per operations instance; multiple contexts sharing one save root must
    ///     pass explicit ids.
    /// </summary>
    string RequestSaveGameAuto(string? newSaveId = null);

    /// <summary>
    ///     Set the continue target save. This changes the save loaded by the
    ///     next continue request; it does not change the save currently backing
    ///     the progress run.
    /// </summary>
    void SetContinueTarget(string saveId);

    /// <summary>Request to switch the foreground level.</summary>
    void RequestSwitchForegroundLevel(string newLevelId);

    /// <summary>
    ///     Request to swap the foreground with an existing background level.
    ///     The old foreground is persisted and remounted as a background session;
    ///     the target background becomes the new foreground.
    /// </summary>
    void RequestSwapForegroundLevel(string newLevelId);

    /// <summary>
    ///     Register a display <c>meta.map</c> contributor, executed on every
    ///     <see cref="RequestSaveGame" />.
    /// </summary>
    void RegisterSaveMetaContributor(ISaveMetaContributor contributor);

    /// <summary>
    ///     Register a display <c>meta.map</c> contributor via delegate.
    /// </summary>
    void RegisterSaveMetaContributor(Func<SaveMetaBuildContext, IReadOnlyDictionary<string, string>> contribute);
}
