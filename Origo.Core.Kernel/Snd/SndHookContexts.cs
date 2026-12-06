namespace Origo.Core.Snd;

/// <summary>
///     The three capability views a spawned entity needs: runtime hooks,
///     serialization hooks, and teardown hooks. The entity holds the views so
///     a hook cannot reach the host orchestration surface.
/// </summary>
internal readonly record struct SndHookContexts(
    IStrategyContext Strategy,
    IBeforeSaveContext BeforeSave,
    IBeforeQuitContext BeforeQuit);
