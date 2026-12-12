using System;

namespace Origo.Core.Snd;

/// <summary>
///     The three capability views a spawned entity needs: runtime hooks,
///     serialization hooks, and teardown hooks. The entity holds the views so
///     a hook cannot reach the host orchestration surface.
/// </summary>
internal readonly record struct SndHookContexts(
    IStrategyContext Strategy,
    IBeforeSaveContext BeforeSave,
    IBeforeQuitContext BeforeQuit)
{
    /// <summary>
    ///     Fails fast when any view is missing. Scene-host binding and entity
    ///     creation share this check so a partially populated carrier is
    ///     rejected at the bind/creation boundary instead of at the first hook.
    /// </summary>
    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Strategy);
        ArgumentNullException.ThrowIfNull(BeforeSave);
        ArgumentNullException.ThrowIfNull(BeforeQuit);
    }
}
