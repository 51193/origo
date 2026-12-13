using Origo.Core.Abstractions.Lifecycle;

namespace Origo.Core.Runtime.Lifecycle;

/// <summary>
///     Kernel-internal frame-step access to the session manager. The public
///     <see cref="ISessionManager" /> contract exposes session lifecycle only;
///     frame processing and the end-of-frame kill sweep are driven by
///     <see cref="OrigoRuntime" /> through this interface.
/// </summary>
internal interface ISessionManagerFrameDriver : ISessionManager
{
    /// <summary>
    ///     Perform frame updates for all sessions configured to participate in Process.
    /// </summary>
    void ProcessAllSessions(double delta, bool includeForeground = false);

    /// <summary>
    ///     Harvest entities marked for removal across all sessions (including foreground):
    ///     tear down observer bindings, fire BeforeDead hooks, then physically remove.
    ///     Called once per frame-end so foreground and background sessions share
    ///     identical kill-pending semantics.
    /// </summary>
    void KillPendingAllSessions();

    /// <summary>
    ///     Drain deferred entity spawn requests queued via <c>RequestSpawn</c> / <c>RequestSpawnMany</c>
    ///     across all sessions (including foreground). Runs after <see cref="KillPendingAllSessions" />
    ///     and before system deferred actions so replacements never collide with dying entity names
    ///     and are captured by same-frame saves.
    /// </summary>
    void SpawnPendingAllSessions();
}
