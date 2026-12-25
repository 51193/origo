namespace Origo.Core.Abstractions.Entity;

/// <summary>Observer strategy lifecycle operations on an SND entity.</summary>
public interface ISndObserverStrategyAccess
{
    /// <summary>Mounts an observer strategy on an already resolved target entity.</summary>
    void MountObserverStrategy(ISndEntity target, string observerIndex);

    /// <summary>Unmounts an observer strategy from an already resolved target entity.</summary>
    void UnmountObserverStrategy(ISndEntity target, string observerIndex);
}
