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
