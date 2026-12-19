using System;

namespace Origo.Core.Snd;

/// <summary>
///     Narrow internal phase-guard contract exposed by <see cref="SndContext" />
///     to runtime lifecycle layers (<c>ProgressRun</c>, <c>SessionRun</c>) so
///     lower layers coordinate BeforeSave windows, BeforeQuit phases, and
///     switch-teardown guards without downcasting to the concrete
///     <see cref="SndContext" /> coordinator.
/// </summary>
internal interface ISndHookPhaseGuard
{
    bool IsSessionSetMutationForbidden { get; }

    SndBeforeSaveHookWindow BeginBeforeSaveHookWindow();

    void EndBeforeSaveHookWindow(long windowId);

    void RunBeforeQuitHookPhase(Action body);

    void EnterBeforeQuitHookGuard();

    void ExitBeforeQuitHookGuard();

    void BeginSwitchTeardown();

    void EndSwitchTeardown();

    void ThrowIfShutdown();

    void ThrowIfStateMachineMutationForbidden(string scope);
}
