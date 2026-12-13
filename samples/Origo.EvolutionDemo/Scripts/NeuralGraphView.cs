using System;
using System.Collections.Generic;
using Godot;
using Origo.EvolutionDemo.Logic.V4;

namespace Origo.EvolutionDemo;

/// <summary>
///     Self-drawn live visualization of a creature's V4 neural graph inside the
///     inspector. Sensors appear on the left, hidden interneurons in the center,
///     and action outputs on the right; synapse color and thickness encode weight
///     sign and magnitude.
/// </summary>
public partial class NeuralGraphView : Control
{
    private readonly List<(Vector2 Pos, int Layer, float Activation)> _nodes = [];
    private readonly List<(int FromIndex, int ToIndex, float Weight)> _edges = [];
    private string _summary = string.Empty;
    private ulong _cachedFingerprint;

    public void SetGraph(
        NeuralGraphV4? graph,
        IReadOnlyList<float>? sensorValues,
        IReadOnlyList<float>? outputValues)
    {
        if (graph is null || graph.Nodes.Count == 0)
        {
            Clear();
            return;
        }

        var sensors = new List<NeuralNodeV4>();
        var hidden = new List<NeuralNodeV4>();
        var outputs = new List<NeuralNodeV4>();
        foreach (var node in graph.Nodes)
        {
            switch (node.Kind)
            {
                case NeuronKindV4.Sensor:
                    sensors.Add(node);
                    break;
                case NeuronKindV4.Output:
                    outputs.Add(node);
                    break;
                default:
                    hidden.Add(node);
                    break;
            }
        }

        var size = Size;
        if (size.X < 40f || size.Y < 40f)
            size = CustomMinimumSize;

        var fingerprint = ComputeFingerprint(graph, size);
        if (fingerprint != _cachedFingerprint || _nodes.Count != graph.Nodes.Count)
        {
            _cachedFingerprint = fingerprint;
            RebuildLayout(sensors, hidden, outputs, graph.Edges, size);
            _summary = $"S:{sensors.Count}  H:{hidden.Count}  A:{outputs.Count}  E:{graph.Edges.Count}";
        }

        UpdateActivations(sensors.Count, hidden.Count, outputs.Count, sensorValues, outputValues);
        QueueRedraw();
    }

    public void Clear()
    {
        if (_nodes.Count == 0 && _edges.Count == 0)
            return;
        _nodes.Clear();
        _edges.Clear();
        _summary = string.Empty;
        _cachedFingerprint = 0;
        QueueRedraw();
    }

    private void RebuildLayout(
        List<NeuralNodeV4> sensors,
        List<NeuralNodeV4> hidden,
        List<NeuralNodeV4> outputs,
        IReadOnlyList<NeuralEdgeV4> edges,
        Vector2 size)
    {
        _nodes.Clear();
        _edges.Clear();

        var indexById = new Dictionary<ulong, int>(sensors.Count + hidden.Count + outputs.Count);
        const float padX = 16f;
        const float padTop = 18f;
        const float padBottom = 10f;
        var usableH = MathF.Max(16f, size.Y - padTop - padBottom);
        var leftX = padX;
        var rightX = MathF.Max(leftX + 20f, size.X - padX);
        var midX = (leftX + rightX) * 0.5f;

        void AddColumn(List<NeuralNodeV4> list, float x, int layer)
        {
            var count = list.Count;
            for (var i = 0; i < count; i++)
            {
                var t = count <= 1 ? 0.5f : i / (float)(count - 1);
                var y = padTop + (t * usableH);
                indexById[list[i].Id] = _nodes.Count;
                _nodes.Add((new Vector2(x, y), layer, 0.25f));
            }
        }

        AddColumn(sensors, leftX, 0);
        if (hidden.Count <= 8)
        {
            AddColumn(hidden, midX, 1);
        }
        else
        {
            var split = hidden.Count / 2;
            AddColumn(hidden.GetRange(0, split), Mathf.Lerp(leftX, rightX, 0.36f), 1);
            AddColumn(hidden.GetRange(split, hidden.Count - split), Mathf.Lerp(leftX, rightX, 0.64f), 1);
        }

        AddColumn(outputs, rightX, 2);

        // Cap rendered edges for clarity on very large evolved graphs.
        var maxEdges = Math.Min(edges.Count, 120);
        for (var i = 0; i < maxEdges; i++)
        {
            var edge = edges[i];
            if (indexById.TryGetValue(edge.From, out var fromIdx)
                && indexById.TryGetValue(edge.To, out var toIdx))
            {
                _edges.Add((fromIdx, toIdx, edge.Weight));
            }
        }
    }

    private void UpdateActivations(
        int sensorCount,
        int hiddenCount,
        int outputCount,
        IReadOnlyList<float>? sensorValues,
        IReadOnlyList<float>? outputValues)
    {
        for (var i = 0; i < sensorCount && i < _nodes.Count; i++)
        {
            var val = sensorValues is not null && i < sensorValues.Count
                ? Mathf.Clamp(MathF.Abs(sensorValues[i]), 0f, 1f)
                : 0.2f;
            var node = _nodes[i];
            _nodes[i] = (node.Pos, node.Layer, val);
        }

        var outputStart = sensorCount + hiddenCount;
        for (var i = 0; i < outputCount && outputStart + i < _nodes.Count; i++)
        {
            var val = outputValues is not null && i < outputValues.Count
                ? Mathf.Clamp(MathF.Abs(outputValues[i]), 0f, 1f)
                : 0.2f;
            var node = _nodes[outputStart + i];
            _nodes[outputStart + i] = (node.Pos, node.Layer, val);
        }
    }

    public override void _Draw()
    {
        var size = Size;
        if (size.X <= 2f || size.Y <= 2f)
            return;

        DrawRect(new Rect2(Vector2.Zero, size), new Color(0.02f, 0.045f, 0.065f, 0.94f));
        DrawRect(new Rect2(Vector2.Zero, size), new Color(0.14f, 0.3f, 0.36f, 0.7f), false, 1f);

        if (_nodes.Count == 0)
            return;

        foreach (var (fromIdx, toIdx, weight) in _edges)
        {
            var a = _nodes[fromIdx].Pos;
            var b = _nodes[toIdx].Pos;
            var strength = Mathf.Clamp(MathF.Abs(weight) / 2.2f, 0.12f, 1f);
            var color = weight >= 0f
                ? new Color(0.28f, 0.88f, 0.76f, 0.18f + (0.55f * strength))
                : new Color(0.95f, 0.36f, 0.32f, 0.18f + (0.55f * strength));
            DrawLine(a, b, color, 0.8f + (1.4f * strength), true);
        }

        foreach (var (pos, layer, activation) in _nodes)
        {
            var baseColor = layer switch
            {
                0 => new Color(0.32f, 0.92f, 0.64f),
                2 => new Color(0.98f, 0.68f, 0.32f),
                _ => new Color(0.62f, 0.76f, 0.96f),
            };
            var lit = baseColor.Lerp(Colors.White, activation * 0.55f);
            var radius = layer == 1 ? 3f : 3.8f;
            DrawCircle(pos, radius, new Color(lit, 0.55f + (0.45f * activation)));
            DrawArc(pos, radius + 0.8f, 0f, Mathf.Tau, 12, new Color(1f, 1f, 1f, 0.35f), 0.8f, true);
        }

        var font = ThemeDB.FallbackFont;
        if (font is not null && _summary.Length > 0)
        {
            DrawString(font, new Vector2(8f, 12f), _summary, HorizontalAlignment.Left, -1f, 10,
                new Color(0.64f, 0.78f, 0.84f, 0.9f));
        }
    }

    private static ulong ComputeFingerprint(NeuralGraphV4 graph, Vector2 size)
    {
        var hash = 14695981039346656037UL;
        hash = (hash ^ (ulong)graph.Nodes.Count) * 1099511628211UL;
        hash = (hash ^ (ulong)graph.Edges.Count) * 1099511628211UL;
        hash = (hash ^ (ulong)(int)size.X) * 1099511628211UL;
        hash = (hash ^ (ulong)(int)size.Y) * 1099511628211UL;
        if (graph.Nodes.Count > 0)
            hash = (hash ^ graph.Nodes[0].Id) * 1099511628211UL;
        if (graph.Edges.Count > 0)
            hash = (hash ^ graph.Edges[0].From ^ graph.Edges[^1].To) * 1099511628211UL;
        return hash;
    }
}
