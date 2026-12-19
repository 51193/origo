using System;
using System.Collections.Generic;
using Godot;

namespace Origo.Match3Demo;

/// <summary>
///     Shared disposal and lazy-initialization helpers for static Godot
///     resource caches across Match-3 visual libraries.
/// </summary>
internal static class GodotResourceCache
{
    public static void Release<T>(ref T? slot) where T : GodotObject
    {
        if (slot is not null && GodotObject.IsInstanceValid(slot))
            slot.Dispose();
        slot = null;
    }

    public static T GetOrCreate<T>(ref T? slot, Func<T> factory) where T : GodotObject
    {
        if (slot is not null && GodotObject.IsInstanceValid(slot))
            return slot;
        slot = factory();
        return slot;
    }

    public static void ClearDictionary<TKey, TValue>(Dictionary<TKey, TValue> cache)
        where TKey : notnull
        where TValue : GodotObject?
    {
        foreach (var item in cache.Values)
            if (item is not null && GodotObject.IsInstanceValid(item))
                item.Dispose();
        cache.Clear();
    }
}
