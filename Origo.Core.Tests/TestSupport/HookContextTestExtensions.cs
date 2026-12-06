using System;
using Origo.Core.Snd;

namespace Origo.Core.Tests;

/// <summary>
///     Projects the full test context onto the three entity-facing hook views.
///     Production hooks never receive <see cref="ISndContext" />.
/// </summary>
internal static class HookContextTestExtensions
{
    /// <summary>Returns the entity-facing hook views for the full context.</summary>
    public static SndHookContexts Hooks(this ISndContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context is ISndHookContextSource source
            ? source.HookContexts
            : throw new InvalidOperationException(
                $"Context '{context.GetType().Name}' does not expose strategy hook contexts.");
    }

    /// <summary>Runtime hook view for direct hook invocation in tests.</summary>
    public static IStrategyContext Strategy(this ISndContext context) => context.Hooks().Strategy;

    /// <summary>BeforeSave hook view for direct hook invocation in tests.</summary>
    public static IBeforeSaveContext BeforeSave(this ISndContext context) => context.Hooks().BeforeSave;

    /// <summary>BeforeQuit hook view for direct hook invocation in tests.</summary>
    public static IBeforeQuitContext BeforeQuit(this ISndContext context) => context.Hooks().BeforeQuit;
}
