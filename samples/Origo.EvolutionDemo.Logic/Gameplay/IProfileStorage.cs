namespace Origo.EvolutionDemo.Logic.Gameplay;

/// <summary>
///     Storage boundary for the serialized account progression profile.
///     The demo supplies a framework system-blackboard implementation; tests
///     supply an in-memory one.
/// </summary>
public interface IProfileStorage
{
    /// <summary>Reads the stored profile JSON; false when no profile has been written.</summary>
    bool TryRead(out string json);

    /// <summary>Writes the profile JSON, replacing any previous value.</summary>
    void Write(string json);
}
