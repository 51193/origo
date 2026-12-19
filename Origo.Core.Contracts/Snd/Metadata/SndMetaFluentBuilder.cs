using System;
using System.Collections.Generic;
using System.Linq;

namespace Origo.Core.Snd.Metadata;

/// <summary>
///     Fluent builder for <see cref="SndMetaData" />, eliminating repetitive
///     <c>??= new DataMetaData()</c> and manual <see cref="TypedData" /> construction.
/// </summary>
public sealed class SndMetaFluentBuilder
{
    private readonly SndMetaData _meta;

    /// <summary>Creates a builder for a new entity metadata named <paramref name="name" />.</summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="name" /> is null or whitespace.</exception>
    public SndMetaFluentBuilder(string name) : this(CreateRecoverableMeta(ValidateName(name)))
    {
    }

    private SndMetaFluentBuilder(SndMetaData meta)
    {
        _meta = meta ?? throw new ArgumentNullException(nameof(meta));
    }

    /// <summary>
    ///     Create a builder mutating an existing <see cref="SndMetaData" /> in place (for
    ///     example from <c>ctx.Content.CloneTemplate</c> in a strategy hook, or
    ///     <c>ISndContext.Content.Template.CloneTemplate</c> in host code),
    ///     allowing additional data to be set fluently.
    /// </summary>
    public static SndMetaFluentBuilder From(SndMetaData meta) => new(meta);

    /// <summary>
    ///     Sets a node handle value under the given key. Both the logical
    ///     node name and the resource id must be non-blank: blank values
    ///     would otherwise fail later during entity recovery or node lookup.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="key" /> or <paramref name="value" />
    ///     is null or whitespace.
    /// </exception>
    public SndMetaFluentBuilder SetNode(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        _meta.NodeMetaData ??= new NodeMetaData();
        _meta.NodeMetaData.Pairs[key] = value;
        return this;
    }

    /// <summary>Adds a passive lifecycle strategy index to the metadata.</summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="index" /> is blank or already present.</exception>
    public SndMetaFluentBuilder AddLifecycleStrategy(string index)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(index);
        _meta.StrategyMetaData ??= new StrategyMetaData();
        if (_meta.StrategyMetaData.LifecycleIndices.Contains(index, StringComparer.Ordinal))
            throw new ArgumentException($"Lifecycle strategy '{index}' is already added.", nameof(index));
        _meta.StrategyMetaData.LifecycleIndices.Add(index);
        return this;
    }

    /// <summary>Adds an active strategy index to the metadata.</summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="index" /> is blank or already present.</exception>
    public SndMetaFluentBuilder AddActiveStrategy(string index)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(index);
        _meta.StrategyMetaData ??= new StrategyMetaData();
        if (_meta.StrategyMetaData.ActiveIndices.Contains(index, StringComparer.Ordinal))
            throw new ArgumentException($"Active strategy '{index}' is already added.", nameof(index));
        _meta.StrategyMetaData.ActiveIndices.Add(index);
        return this;
    }

    /// <summary>
    ///     Adds an observer binding to the metadata. Multiple calls with the
    ///     same target append observer indices to the existing binding; a
    ///     duplicate observer index is rejected so the recovered topology
    ///     never attempts a double mount.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     Thrown when <paramref name="target" /> or an observer index is
    ///     blank, or when <paramref name="observerIndices" /> is empty.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     Thrown when <paramref name="observerIndices" /> is null.
    /// </exception>
    public SndMetaFluentBuilder AddObserverBinding(string target, params string[] observerIndices)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        ArgumentNullException.ThrowIfNull(observerIndices);
        if (observerIndices.Length == 0)
            throw new ArgumentException(
                "Observer binding requires at least one observer index.",
                nameof(observerIndices));

        var existingBinding = _meta.StrategyMetaData?.ObserverIndices
            .FirstOrDefault(b => string.Equals(b.Target, target, StringComparison.Ordinal));
        var seen = new HashSet<string>(
            existingBinding?.ObserverIndices ?? Enumerable.Empty<string>(),
            StringComparer.Ordinal);
        foreach (var observerIndex in observerIndices)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(observerIndex);
            if (!seen.Add(observerIndex))
                throw new ArgumentException(
                    $"Observer index '{observerIndex}' is already bound to target '{target}'.",
                    nameof(observerIndices));
        }

        _meta.StrategyMetaData ??= new StrategyMetaData();
        var binding = existingBinding;
        if (binding is null)
        {
            binding = new StrategyMetaData.ObserverBinding { Target = target };
            _meta.StrategyMetaData.ObserverIndices.Add(binding);
        }

        binding.ObserverIndices.AddRange(observerIndices);

        return this;
    }

    /// <summary>Sets an <see cref="int" /> data value under the given key.</summary>
    public SndMetaFluentBuilder SetInt(string key, int value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        EnsureDataMetaData();
        _meta.DataMetaData!.Pairs[key] = (TypedData)value;
        return this;
    }

    /// <summary>Sets a <see cref="float" /> data value under the given key.</summary>
    public SndMetaFluentBuilder SetFloat(string key, float value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        EnsureDataMetaData();
        _meta.DataMetaData!.Pairs[key] = (TypedData)value;
        return this;
    }

    /// <summary>Sets a <see cref="double" /> data value under the given key.</summary>
    public SndMetaFluentBuilder SetDouble(string key, double value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        EnsureDataMetaData();
        _meta.DataMetaData!.Pairs[key] = (TypedData)value;
        return this;
    }

    /// <summary>Sets a <see cref="long" /> data value under the given key.</summary>
    public SndMetaFluentBuilder SetLong(string key, long value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        EnsureDataMetaData();
        _meta.DataMetaData!.Pairs[key] = (TypedData)value;
        return this;
    }

    /// <summary>Sets a <see cref="bool" /> data value under the given key.</summary>
    public SndMetaFluentBuilder SetBool(string key, bool value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        EnsureDataMetaData();
        _meta.DataMetaData!.Pairs[key] = (TypedData)value;
        return this;
    }

    /// <summary>Sets a <see cref="string" /> data value under the given key.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value" /> is null.</exception>
    public SndMetaFluentBuilder SetString(string key, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        EnsureDataMetaData();
        _meta.DataMetaData!.Pairs[key] = new TypedData(TypedData.KindMap.String, 0, value);
        return this;
    }

    /// <summary>Sets a raw <see cref="byte" /> array data value under the given key.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value" /> is null.</exception>
    public SndMetaFluentBuilder SetBytes(string key, byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        EnsureDataMetaData();
        _meta.DataMetaData!.Pairs[key] = TypedData.From(value);
        return this;
    }

    /// <summary>
    ///     Sets any non-null typed data value under the given key, including
    ///     adapter-registered inline types (such as Godot <c>Vector3</c> or <c>Color</c>).
    /// </summary>
    /// <typeparam name="T">The value type.</typeparam>
    /// <exception cref="ArgumentException">Thrown when <paramref name="key" /> is null or whitespace.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="value" /> is null.</exception>
    public SndMetaFluentBuilder SetData<T>(string key, T value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (value is null)
            throw new ArgumentNullException(nameof(value));
        var typed = TypedData.From(value);
        EnsureDataMetaData();
        _meta.DataMetaData!.Pairs[key] = typed;
        return this;
    }

    /// <summary>Returns the fully-built <see cref="SndMetaData" />.</summary>
    public SndMetaData Build() => _meta;

    private static string ValidateName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return name;
    }

    private static SndMetaData CreateRecoverableMeta(string name)
    {
        return new SndMetaData
        {
            Name = name,
            NodeMetaData = new NodeMetaData(),
            StrategyMetaData = new StrategyMetaData(),
            DataMetaData = new DataMetaData()
        };
    }

    private void EnsureDataMetaData() => _meta.DataMetaData ??= new DataMetaData();
}
