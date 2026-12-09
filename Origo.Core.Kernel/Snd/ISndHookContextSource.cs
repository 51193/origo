using System;

namespace Origo.Core.Snd;

/// <summary>
///     Internal source of the three hook capability views for a created
///     entity. Scene hosts bind the full context at construction time and use
///     this source to hand the entity only the views its hooks need.
/// </summary>
internal interface ISndHookContextSource
{
    /// <summary>The runtime, save, and quit hook views for a new entity.</summary>
    SndHookContexts HookContexts { get; }
}

/// <summary>Resolves the hook views from a bound context with one fail-fast check.</summary>
internal static class SndHookContextSource
{
    /// <summary>
    ///     Returns the hook views for <paramref name="context" />; throws when
    ///     the context is not the kernel SND context (a foreign implementation
    ///     cannot supply the capability-scoped views).
    /// </summary>
    internal static SndHookContexts Require(ISndContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context is ISndHookContextSource source
            ? source.HookContexts
            : throw new InvalidOperationException(
                "The bound context does not expose strategy hook contexts; bind the Origo SndContext.");
    }
}
