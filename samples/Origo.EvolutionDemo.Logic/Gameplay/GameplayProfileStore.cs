using System;

namespace Origo.EvolutionDemo.Logic.Gameplay;

/// <summary>
///     Validated load and save of the account progression profile through a
///     storage boundary. A stored profile that cannot be decoded is corrupt
///     data, not a reason to reset silently.
/// </summary>
public static class GameplayProfileStore
{
    /// <summary>
    ///     Loads the stored profile into the runtime progression. Returns false
    ///     when no profile has been written; throws when the stored profile is
    ///     corrupt or uses an unsupported schema.
    /// </summary>
    public static bool TryLoad(GameplayRuntime runtime, IProfileStorage storage)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(storage);
        if (!storage.TryRead(out var json))
            return false;
        if (!GameplayProfileCodec.TryDeserialize(json, out var profile))
            throw new InvalidOperationException(
                "The stored gameplay profile is corrupt or uses an unsupported schema.");
        GameplayProfileCodec.Apply(profile!, runtime.Progression);
        runtime.RefreshContentGates();
        return true;
    }

    /// <summary>Serializes the progression and writes it through the storage boundary.</summary>
    public static void Save(GameplayProgression progression, IProfileStorage storage)
    {
        ArgumentNullException.ThrowIfNull(progression);
        ArgumentNullException.ThrowIfNull(storage);
        storage.Write(GameplayProfileCodec.Serialize(progression));
    }
}
