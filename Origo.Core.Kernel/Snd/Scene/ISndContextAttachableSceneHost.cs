using System;

namespace Origo.Core.Snd.Scene;

/// <summary>
///     A scene host that receives the full SND context and the three strategy
///     hook views at bind time. The views are bound explicitly so the host
///     never derives capabilities from the facade at runtime.
/// </summary>
internal interface ISndContextAttachableSceneHost
{
    /// <summary>Binds the full context and the strategy hook views used to create entities.</summary>
    void BindContext(ISndContext context, SndHookContexts hookContexts);
}

/// <summary>
///     Convenience binder for callers that already hold the full context: it
///     resolves the hook views through the single internal source and fails
///     fast when a foreign context implementation is bound.
/// </summary>
internal static class SndContextAttachableSceneHostExtensions
{
    internal static void BindContext(this ISndContextAttachableSceneHost host, ISndContext context)
    {
        ArgumentNullException.ThrowIfNull(host);
        host.BindContext(context, SndHookContextSource.Require(context));
    }
}
