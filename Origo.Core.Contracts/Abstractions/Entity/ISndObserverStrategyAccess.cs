namespace Origo.Core.Abstractions.Entity;

/// <summary>Observer strategy lifecycle operations on an SND entity.</summary>
public interface ISndObserverStrategyAccess
{
    /// <summary>Mounts an observer strategy on an already resolved target entity.</summary>
    void MountObserverStrategy(ISndEntity target, string observerIndex);

    /// <summary>Unmounts an observer strategy from an already resolved target entity.</summary>
    void UnmountObserverStrategy(ISndEntity target, string observerIndex);

    /// <summary>
    ///     Returns whether this entity currently has the observer strategy
    ///     <paramref name="observerIndex" /> mounted on <paramref name="target" />.
    /// </summary>
    /// <exception cref="System.ArgumentNullException">
    ///     Thrown when <paramref name="target" /> is null.
    /// </exception>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="observerIndex" /> is null or whitespace.
    /// </exception>
    bool HasObserverStrategy(ISndEntity target, string observerIndex);
}
