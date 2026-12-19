using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Origo.Core.Snd.Metadata;

/// <summary>
///     Framework-level metadata aggregation for SND entities.
///     Engine-agnostic; contains only name, node metadata, strategy lists, and data.
/// </summary>
public sealed class SndMetaData
{
    /// <summary>Unique name identifier of the entity within its session; enforced by spawn/load orchestration.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Node metadata (logical name → resource ID mapping), used by the engine adapter layer to create nodes.</summary>
    public NodeMetaData? NodeMetaData { get; set; }

    /// <summary>Strategy metadata containing a list of strategy indices.</summary>
    public StrategyMetaData? StrategyMetaData { get; set; }

    /// <summary>Data metadata containing entity key-value data (TypedData mapping).</summary>
    public DataMetaData? DataMetaData { get; set; } = new();

    /// <summary>
    ///     Deep-clones the metadata container (new dictionaries, lists, and
    ///     recursively cloned arrays and string dictionaries stored in
    ///     <see cref="TypedData" /> so template cloning does not alias those
    ///     mutable collections across entities).
    /// </summary>
    public SndMetaData DeepClone()
    {
        Dictionary<string, TypedData>? clonedData = null;
        if (DataMetaData is not null)
        {
            clonedData = new Dictionary<string, TypedData>(DataMetaData.Pairs.Count, StringComparer.Ordinal);
            Dictionary<object, object>? visited = null;
            foreach (var (key, value) in DataMetaData.Pairs)
                clonedData[key] = CloneTypedData(value, ref visited);
        }

        return new SndMetaData
        {
            Name = Name,
            NodeMetaData = NodeMetaData is null
                ? null
                : new NodeMetaData
                {
                    Pairs = new Dictionary<string, string>(NodeMetaData.Pairs, StringComparer.Ordinal)
                },
            StrategyMetaData = StrategyMetaData is null
                ? null
                : new StrategyMetaData
                {
                    LifecycleIndices = [.. StrategyMetaData.LifecycleIndices],
                    ActiveIndices = [.. StrategyMetaData.ActiveIndices],
                    ObserverIndices = StrategyMetaData.ObserverIndices
                        .ConvertAll(b => new StrategyMetaData.ObserverBinding
                        {
                            Target = b.Target,
                            ObserverIndices = [.. b.ObserverIndices]
                        })
                },
            DataMetaData = clonedData is null
                ? null
                : new DataMetaData
                {
                    Pairs = clonedData
                }
        };
    }

    private static TypedData CloneTypedData(TypedData value, ref Dictionary<object, object>? visited)
    {
        if (value._ref is null)
            return value;

        var clonedRef = CloneReferenceValue(value._ref, ref visited);
        return ReferenceEquals(clonedRef, value._ref)
            ? value
            : new TypedData(value._kind, value._inlineBits, clonedRef);
    }

    private static object CloneReferenceValue(object source, ref Dictionary<object, object>? visited)
    {
        return source switch
        {
            Array array => CloneArray(array, ref visited),
            TypedData td => CloneBoxedTypedData(td, source, ref visited),
            Dictionary<string, string> dict when dict.GetType() == typeof(Dictionary<string, string>) =>
                new Dictionary<string, string>(dict, dict.Comparer),
            SortedDictionary<string, string> sorted when sorted.GetType() == typeof(SortedDictionary<string, string>) =>
                new SortedDictionary<string, string>(sorted, sorted.Comparer),
            ConcurrentDictionary<string, string> concurrent when concurrent.GetType() == typeof(ConcurrentDictionary<string, string>) =>
                new ConcurrentDictionary<string, string>(concurrent, concurrent.Comparer),
            _ => source
        };
    }

    private static object CloneBoxedTypedData(
        TypedData value, object originalBox, ref Dictionary<object, object>? visited)
    {
        if (value._ref is null)
            return originalBox;

        var clonedRef = CloneReferenceValue(value._ref, ref visited);
        return ReferenceEquals(clonedRef, value._ref)
            ? originalBox
            : new TypedData(value._kind, value._inlineBits, clonedRef);
    }

    private static Array CloneArray(Array source, ref Dictionary<object, object>? visited)
    {
        visited ??= new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
        if (visited.TryGetValue(source, out var existing))
            return (Array)existing;

        var clone = (Array)source.Clone();
        visited[source] = clone;

        var elementType = source.GetType().GetElementType();
        if (elementType is null
            || elementType.IsPrimitive
            || elementType == typeof(string)
            || elementType == typeof(decimal))
            return clone;

        if (clone is TypedData[] tdArray)
        {
            for (var i = 0; i < tdArray.Length; i++)
                tdArray[i] = CloneTypedData(tdArray[i], ref visited);
            return clone;
        }

        if (clone is object?[] objArray)
        {
            for (var i = 0; i < objArray.Length; i++)
            {
                if (objArray[i] is { } item)
                    objArray[i] = CloneReferenceValue(item, ref visited);
            }

            return clone;
        }

        var isTypedDataElement = elementType == typeof(TypedData);
        if (clone.Length == 0 || (elementType.IsValueType && !isTypedDataElement))
            return clone;

        var rank = clone.Rank;
        var indices = new int[rank];
        var lowerBounds = new int[rank];
        var upperBounds = new int[rank];
        for (var d = 0; d < rank; d++)
        {
            lowerBounds[d] = clone.GetLowerBound(d);
            upperBounds[d] = clone.GetUpperBound(d);
            indices[d] = lowerBounds[d];
        }

        while (true)
        {
            if (isTypedDataElement)
            {
                var td = (TypedData)clone.GetValue(indices)!;
                clone.SetValue(CloneTypedData(td, ref visited), indices);
            }
            else if (clone.GetValue(indices) is { } item)
            {
                var clonedItem = CloneReferenceValue(item, ref visited);
                if (!ReferenceEquals(clonedItem, item))
                    clone.SetValue(clonedItem, indices);
            }

            var dim = rank - 1;
            while (dim >= 0)
            {
                indices[dim]++;
                if (indices[dim] <= upperBounds[dim])
                    break;
                indices[dim] = lowerBounds[dim];
                dim--;
            }

            if (dim < 0)
                break;
        }

        return clone;
    }
}
