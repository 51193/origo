using System;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Node;
using Origo.GodotAdapter.Snd;

namespace Origo.GodotAdapter;

/// <summary>
///     Adapter-layer convenience extensions for retrieving native Godot nodes
///     from SND node handles and entities.
/// </summary>
public static class SndEntityNodeExtensions
{
    /// <summary>
    ///     Gets the native Godot node from an SND node handle (adapter layer only).
    ///     Returns <c>null</c> when <paramref name="handle" /> is not a
    ///     <see cref="GodotNodeHandle" /> or the underlying Godot node has been freed.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="handle" /> is null.</exception>
    public static Node? GetNativeNode(this INodeHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);

        if (handle is GodotNodeHandle godotHandle)
            return godotHandle.UnsafeGetNode();
        return null;
    }

    /// <summary>
    ///     Godot adapter layer convenience method: resolves the node registered
    ///     under the given logical name in the entity's SND node registry and
    ///     casts it to the specified type. Returns null when the registered handle
    ///     is not a Godot handle (for example in a background session) or the
    ///     underlying Godot node has been freed, matching <see cref="GetNativeNode" />.
    /// </summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="entity" /> is null.</exception>
    public static TNode? GetNodeFromSnd<TNode>(this ISndEntity entity, string name) where TNode : Node
    {
        ArgumentNullException.ThrowIfNull(entity);

        if (entity is GodotSndEntity godotEntity)
            return godotEntity.GetNodeFromSnd<TNode>(name);

        return entity.GetNode(name).GetNativeNode() as TNode;
    }
}
