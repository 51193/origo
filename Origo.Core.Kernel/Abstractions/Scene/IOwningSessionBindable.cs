using Origo.Core.Abstractions.Lifecycle;

namespace Origo.Core.Abstractions.Scene;

/// <summary>
///     Scene hosts can use this interface to bind the owning session at
///     session construction time, so that subsequent entity creation
///     automatically binds <see cref="Origo.Core.Abstractions.Entity.ISndEntity.OwningSession" />.
/// </summary>
internal interface IOwningSessionBindable
{
    /// <summary>Binds the session that owns this host.</summary>
    /// <param name="session">The owning session.</param>
    void SetOwningSession(ISessionRun session);

    /// <summary>
    ///     Detaches <paramref name="session" /> if it is still the bound owning
    ///     session, preventing disposed sessions from being retained on the host.
    /// </summary>
    /// <param name="session">The session being disposed.</param>
    void ClearOwningSession(ISessionRun session);
}
