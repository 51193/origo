using System;
using System.Collections.Generic;
using System.Linq;

namespace Origo.Core.Snd.Strategy;

/// <summary>
///     Validates startup ordering declarations and builds a deterministic order over
///     the complete lifecycle registry. Entity managers project this order onto their
///     mounted strategies, retaining constraints through unmounted intermediate types.
/// </summary>
internal static class LifecycleStrategyOrder
{
    internal sealed record Declaration(bool IsLifecycle, int Phase, string[] Before, string[] After);

    internal readonly record struct CompiledOrder(
        Dictionary<string, int> Order,
        Dictionary<string, int> Phases,
        int[] DistinctPhases);

    internal static Declaration ReadDeclaration(Type type, StrategyIndexAttribute attribute, string index)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(attribute);
        var before = ValidateIndices(attribute.Before, index, nameof(attribute.Before));
        var after = ValidateIndices(attribute.After, index, nameof(attribute.After));
        var isLifecycle = typeof(LifecycleStrategyBase).IsAssignableFrom(type);
        if (!isLifecycle && (before.Length > 0 || after.Length > 0 || attribute.Phase != 0))
            throw new InvalidOperationException(
                $"Strategy '{index}' is not a lifecycle strategy and cannot declare ordering constraints or a non-zero Phase.");
        return new Declaration(isLifecycle, attribute.Phase, before, after);
    }

    private static string[] ValidateIndices(string[] indices, string owner, string relation)
    {
        if (indices is null)
            throw new InvalidOperationException($"Strategy '{owner}' has a null {relation} declaration.");
        foreach (var index in indices)
        {
            if (string.IsNullOrWhiteSpace(index))
                throw new InvalidOperationException($"Strategy '{owner}' has a blank {relation} target.");
            if (index == owner)
                throw new InvalidOperationException($"Strategy '{owner}' cannot order itself through {relation}.");
        }
        return [.. indices.Distinct(StringComparer.Ordinal)];
    }

    internal static CompiledOrder Build(IReadOnlyDictionary<string, Declaration> declarations)
    {
        var edges = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        var incoming = new Dictionary<string, int>(StringComparer.Ordinal);
        var phases = new Dictionary<string, int>(StringComparer.Ordinal);
        var distinctPhases = new SortedSet<int>();
        foreach (var (index, declaration) in declarations)
            if (declaration.IsLifecycle)
            {
                edges.Add(index, new SortedSet<string>(StringComparer.Ordinal));
                incoming.Add(index, 0);
                phases.Add(index, declaration.Phase);
                distinctPhases.Add(declaration.Phase);
            }

        foreach (var (index, declaration) in declarations.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            foreach (var target in declaration.Before)
                AddEdge(index, target, index, target, declaration.Phase);
            foreach (var target in declaration.After)
                AddEdge(target, index, index, target, declaration.Phase);
        }

        var comparer = Comparer<string>.Create((a, b) =>
        {
            var phaseCmp = phases[a].CompareTo(phases[b]);
            return phaseCmp != 0 ? phaseCmp : StringComparer.Ordinal.Compare(a, b);
        });
        var ready = new SortedSet<string>(
            incoming.Where(pair => pair.Value == 0).Select(pair => pair.Key),
            comparer);
        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        while (ready.Count > 0)
        {
            var index = ready.Min!;
            ready.Remove(index);
            order.Add(index, order.Count);
            foreach (var next in edges[index])
                if (--incoming[next] == 0)
                    ready.Add(next);
        }
        if (order.Count != edges.Count)
            throw new InvalidOperationException($"Lifecycle strategy ordering cycle: {FindCycle(edges)}.");
        return new CompiledOrder(order, phases, [.. distinctPhases]);

        void AddEdge(string from, string to, string owner, string target, int ownerPhase)
        {
            if (!declarations.TryGetValue(target, out var referenced))
                throw new InvalidOperationException($"Lifecycle strategy '{owner}' references unregistered ordering target '{target}'.");
            if (!referenced.IsLifecycle)
                throw new InvalidOperationException($"Lifecycle strategy '{owner}' references non-lifecycle ordering target '{target}'.");
            if (referenced.Phase != ownerPhase)
                throw new InvalidOperationException(
                    $"Lifecycle strategy '{owner}' (Phase={ownerPhase}) cannot declare Before/After ordering against " +
                    $"'{target}' (Phase={referenced.Phase}). Use Phase for cross-phase ordering and Before/After only within the same phase.");
            if (edges[from].Add(to))
                incoming[to]++;
        }
    }

    private static string FindCycle(IReadOnlyDictionary<string, SortedSet<string>> edges)
    {
        var state = new Dictionary<string, int>(StringComparer.Ordinal);
        var path = new List<string>();
        foreach (var index in edges.Keys.Order(StringComparer.Ordinal))
        {
            var cycle = Visit(index);
            if (cycle is not null)
                return cycle;
        }
        throw new InvalidOperationException("An inconsistent ordering graph did not contain a cycle.");

        string? Visit(string index)
        {
            if (state.TryGetValue(index, out var visited))
                return visited == 1 ? string.Join(" -> ", path.Skip(path.IndexOf(index)).Append(index)) : null;
            state[index] = 1;
            path.Add(index);
            foreach (var next in edges[index])
            {
                var cycle = Visit(next);
                if (cycle is not null)
                    return cycle;
            }
            path.RemoveAt(path.Count - 1);
            state[index] = 2;
            return null;
        }
    }
}
