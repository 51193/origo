namespace Origo.Core.Snd;

/// <summary>
///     Unified host/UI facade for the game layer. Does not inherit any role
///     interfaces; all capabilities are accessed through typed companion
///     properties.
///     <para>
///         Companion properties by responsibility:
///         <see cref="Runtime" /> (deferred actions and console access),
///         <see cref="State" /> (blackboards, state machines, and the state-machine context),
///         <see cref="Persistence" /> (save operations, lifecycle entry points, save paths, and save-internal file access),
///         <see cref="Content" /> (template cloning, static file access, and the entry configuration path).
///         Strategy hooks receive one of the capability-scoped
///         <see cref="IStrategyContext" />, <see cref="IBeforeSaveContext" />,
///         or <see cref="IBeforeQuitContext" /> views instead of this full
///         facade.
///     </para>
/// </summary>
public interface ISndContext
{
    /// <summary>Boot sequence: strategy discovery → alias/template loading → entry save loading.</summary>
    void Bootstrap();

    /// <summary>
    ///     Stops the active progress run and cleans the temporary
    ///     <c>current/</c> working directory. Session and progress quit hooks
    ///     run while their resources are still available. Idempotent; after
    ///     shutdown, bootstrap and persistence mutations (save/load/delete/continue/level-switch) fail explicitly.
    ///     Throws <see cref="InvalidOperationException" /> when called while a
    ///     lifecycle workflow (load/save/change-level) is in progress, from a
    ///     <c>BeforeSave</c> hook (the save workflow owns the session set), while
    ///     a level switch is tearing down the old foreground, or while session
    ///     entities are being processed, spawned, killed, or torn down; the
    ///     switch aborts before mounting a new foreground or recreating
    ///     <c>current/</c>.
    /// </summary>
    void Shutdown();

    /// <summary>Frame-adjacent runtime capabilities: deferred actions and console access.</summary>
    ISndContextRuntime Runtime { get; }

    /// <summary>State capabilities: blackboards, state machines, and the state-machine context.</summary>
    ISndContextState State { get; }

    /// <summary>Persistence capabilities: save operations, lifecycle entry points, save paths, and save-internal file access.</summary>
    ISndContextPersistence Persistence { get; }

    /// <summary>Content capabilities: template cloning, static file access, and the entry configuration path.</summary>
    ISndContextContent Content { get; }

}
