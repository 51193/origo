using System;
using Origo.Core.Abstractions.Blackboard;
using Origo.EvolutionDemo.Logic.Gameplay;

namespace Origo.EvolutionDemo;

/// <summary>
///     Stores the account progression profile in the framework's persistent
///     system blackboard (<c>system.json</c>), which survives New Game and
///     application restarts through the framework I/O path.
/// </summary>
internal sealed class BlackboardProfileStorage : IProfileStorage
{
    internal const string ProfileKey = "evolution.profile";

    private readonly IBlackboard _blackboard;

    public BlackboardProfileStorage(IBlackboard blackboard)
    {
        ArgumentNullException.ThrowIfNull(blackboard);
        _blackboard = blackboard;
    }

    public bool TryRead(out string json)
    {
        var (found, value) = _blackboard.TryGet<string>(ProfileKey);
        if (!found)
        {
            json = string.Empty;
            return false;
        }

        if (value is null)
            throw new InvalidOperationException(
                $"The system blackboard key '{ProfileKey}' is present but null.");

        json = value;
        return true;
    }

    public void Write(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        _blackboard.SetValue(ProfileKey, json);
    }
}
