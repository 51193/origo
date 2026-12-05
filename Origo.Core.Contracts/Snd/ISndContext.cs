using Origo.Core.Abstractions.Snd;
using Origo.Core.Abstractions.StateMachine;

namespace Origo.Core.Snd;

/// <summary>
///     Unified business facade interface for strategies and the game layer.
///     Does not inherit any role interfaces; all capabilities are accessed
///     through typed companion properties.
///     <para>
///         Companion properties by responsibility:
///         <see cref="Runtime" /> (deferred actions and console access),
///         <see cref="State" /> (blackboards, state machines, and the state-machine context),
///         <see cref="Persistence" /> (save operations, lifecycle entry points, save paths, and save-internal file access),
///         <see cref="Template" /> (template cloning),
///         <see cref="FileAccess" /> (static resource file access).
///         Strategy hooks receive the full <c>ISndContext ctx</c> parameter and
///         access capabilities through secondary access like <c>ctx.Blackboard.SystemBlackboard</c>.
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

    /// <summary>Entry configuration path.</summary>
    string EntryConfigPath { get; }

    /// <summary>Frame-adjacent runtime capabilities: deferred actions and console access.</summary>
    ISndContextRuntime Runtime { get; }

    /// <summary>State capabilities: blackboards, state machines, and the state-machine context.</summary>
    ISndContextState State { get; }

    /// <summary>Persistence capabilities: save operations, lifecycle entry points, save paths, and save-internal file access.</summary>
    ISndContextPersistence Persistence { get; }

    /// <summary>Template cloning.</summary>
    ISndTemplateAccess Template { get; }

    /// <summary>Static resource file access (strategy scope, paths relative to project config directory).</summary>
    ISndFileAccess FileAccess { get; }

}
