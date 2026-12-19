using System;

namespace Origo.Core.Snd.Strategy;

/// <summary>
///     Required strategy index declaration. During the auto-discovery phase, this attribute
///     is read first to avoid instantiating strategies solely for reading their Index.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class StrategyIndexAttribute : Attribute
{
    /// <summary>Declares the strategy's unique index in the pool.</summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="index" /> is null or whitespace.</exception>
    public StrategyIndexAttribute(string index)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(index);
        Index = index;
    }

    /// <summary>The unique index of the strategy in the strategy pool.</summary>
    public string Index { get; }

    /// <summary>
    ///     Scene-level execution phase for lifecycle strategies (default <c>0</c>).
    ///     During per-frame <c>Process(delta)</c> updates, lower phases execute
    ///     across all entities in a session before higher phases (for example
    ///     simulation at <c>0</c>, visual sync at <c>100</c>). Batch lifecycle
    ///     hooks (<c>AfterSpawn</c>, <c>AfterLoad</c>, <c>BeforeSave</c>,
    ///     <c>BeforeDead</c>, <c>BeforeQuit</c>) run per entity ordered by
    ///     <c>(Phase, Before/After)</c>.
    /// </summary>
    public int Phase { get; set; }

    /// <summary>Indices of same-phase lifecycle strategies on the same entity that must execute after this strategy.</summary>
    public string[] Before { get; set; } = [];

    /// <summary>Indices of same-phase lifecycle strategies on the same entity that must execute before this strategy.</summary>
    public string[] After { get; set; } = [];
}
