using System;
using System.Collections.Generic;
using Godot;
using Origo.Core.Abstractions.Node;

namespace Origo.GodotAdapter.Snd;

/// <summary>
///     Creates Godot nodes by loading <c>PackedScene</c> resources.
///     Scenes are cached by resource ID to avoid redundant disk I/O.
/// </summary>
public sealed class GodotPackedSceneNodeFactory : INodeFactory
{
    private readonly Node _parent;
    private readonly Dictionary<string, PackedScene> _cache;

    /// <summary>
    ///     Creates a factory that attaches newly created nodes to
    ///     <paramref name="parent" />.
    /// </summary>
    /// <exception cref="System.ArgumentNullException">
    ///     Thrown when <paramref name="parent" /> is null.
    /// </exception>
    public GodotPackedSceneNodeFactory(Node parent)
        : this(parent, new Dictionary<string, PackedScene>(StringComparer.Ordinal))
    {
    }

    internal GodotPackedSceneNodeFactory(Node parent, Dictionary<string, PackedScene> sharedCache)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(sharedCache);
        _parent = parent;
        _cache = sharedCache;
    }

    /// <summary>
    ///     Instantiates the scene identified by <paramref name="resourceId" />
    ///     as a child node named <paramref name="logicalName" />. Successful
    ///     loads are cached by resource id; failed loads are not cached, so a
    ///     missing resource can be retried after it becomes available.
    /// </summary>
    /// <exception cref="System.ArgumentNullException">
    ///     Thrown when <paramref name="logicalName" /> is null.
    /// </exception>
    /// <exception cref="System.ArgumentException">
    ///     Thrown when <paramref name="logicalName" /> is blank or contains
    ///     characters prohibited in Godot node names.
    /// </exception>
    /// <exception cref="System.InvalidOperationException">
    ///     Thrown when the <paramref name="resourceId" /> does not resolve to a
    ///     <see cref="PackedScene" /> resource.
    /// </exception>
    public INodeHandle Create(string logicalName, string resourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logicalName);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceId);

        // Godot's Node.Name setter silently replaces prohibited characters
        // with underscores. Reject them up front through the engine's own
        // node-name sanitizer, so framework-side validation can never drift
        // from the engine's rules or silently rename a node the caller asked
        // for by a different logical name.
        var sanitizedName = StringExtensions.ValidateNodeName(logicalName);
        if (!string.Equals(logicalName, sanitizedName, StringComparison.Ordinal))
            throw new ArgumentException(
                $"Logical node name '{logicalName}' contains characters prohibited in Godot node names. " +
                "Rename the logical node so it matches Godot's node-name rules.",
                nameof(logicalName));

        if (!_cache.TryGetValue(resourceId, out var scene) || !GodotObject.IsInstanceValid(scene))
        {
            scene = ResourceLoader.Load<PackedScene>(resourceId)
                ?? throw new InvalidOperationException(
                    $"PackedScene not found for logicalName='{logicalName}', resourceId='{resourceId}'.");
            // Cache only successful loads; a failed resource id stays out of
            // the cache so it can be retried after the resource becomes
            // available (negative caching would pin the failure forever).
            _cache[resourceId] = scene;
        }

        if (!GodotObject.IsInstanceValid(_parent))
            throw new ObjectDisposedException(
                nameof(GodotPackedSceneNodeFactory),
                $"Cannot attach node '{logicalName}' because the parent Godot node has been freed.");

        var node = scene.Instantiate<Node>()
            ?? throw new InvalidOperationException(
                $"Instantiation of PackedScene '{resourceId}' for logicalName='{logicalName}' " +
                "returned null (a script error inside the scene root).");
        try
        {
            node.Name = logicalName;
            _parent.AddChild(node);
            return new GodotNodeHandle(node);
        }
        catch
        {
            if (GodotObject.IsInstanceValid(node))
            {
                node.GetParent()?.RemoveChild(node);
                node.Free();
            }

            throw;
        }
    }
}
