using System;
using Origo.Core.Abstractions.Entity;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo;

/// <summary>
///     Single persistence boundary for the two progression scopes:
///     the account-wide meta profile and the per-world controller mirror.
/// </summary>
public sealed class GameplayPersistence
{
    private readonly EvolutionGameSession _session;
    private readonly IProfileStorage _profileStorage;

    public GameplayPersistence(EvolutionGameSession session, IProfileStorage profileStorage)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(profileStorage);
        _session = session;
        _profileStorage = profileStorage;
    }

    public bool TryLoadProfile() => GameplayProfileStore.TryLoad(_session.Runtime, _profileStorage);

    public void Flush(ISndEntity? controller)
    {
        if (controller is null)
        {
            GameplayProfileStore.Save(_session.Runtime.Progression, _profileStorage);
            return;
        }

        GameplayStateSync.Save(controller, _session.Runtime, _profileStorage);
    }

    public void FlushProfile() => GameplayProfileStore.Save(_session.Runtime.Progression, _profileStorage);
}
