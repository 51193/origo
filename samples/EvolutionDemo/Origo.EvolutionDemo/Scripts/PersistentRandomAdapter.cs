using System;
using System.Globalization;
using System.Text;
using Origo.Core.Abstractions.Blackboard;

namespace Origo.EvolutionDemo;

/// <summary>
///     Save-safe XorShift128+ PRNG whose 16-byte state is stored in Origo's
///     <see cref="IBlackboard" /> (per-box <c>SessionBlackboard</c>). Adapts
///     to <see cref="Random" /> so pure logic helpers in
///     <c>Origo.EvolutionDemo.Logic</c> consume deterministic, persisted streams.
/// </summary>
internal sealed class PersistentRandomAdapter : Random
{
    private readonly IBlackboard _blackboard;
    private readonly string _state1Key;
    private readonly string _state2Key;

    private PersistentRandomAdapter(IBlackboard blackboard, string state1Key, string state2Key)
    {
        _blackboard = blackboard;
        _state1Key = state1Key;
        _state2Key = state2Key;
    }

    public static Random CreateOrResume(
        IBlackboard blackboard,
        string domain,
        int seed,
        bool reset = false)
    {
        ArgumentNullException.ThrowIfNull(blackboard);
        ArgumentException.ThrowIfNullOrWhiteSpace(domain);

        var key1 = $"evo.rng.{domain}.s1";
        var key2 = $"evo.rng.{domain}.s2";
        if (reset || !blackboard.TryGet<ulong>(key1).found || !blackboard.TryGet<ulong>(key2).found)
        {
            var seedText = string.Create(CultureInfo.InvariantCulture, $"{domain}:{seed}");
            var (s0, s1) = CreateStateFromSeed(seedText);
            blackboard.SetValue(key1, s0);
            blackboard.SetValue(key2, s1);
        }

        return new PersistentRandomAdapter(blackboard, key1, key2);
    }

    public override int Next() => NextInt32(0, int.MaxValue);

    public override int Next(int maxValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxValue);
        return maxValue <= 1 ? 0 : NextInt32(0, maxValue);
    }

    public override int Next(int minValue, int maxValue)
    {
        if (minValue > maxValue)
            throw new ArgumentOutOfRangeException(nameof(minValue), "minValue must not exceed maxValue.");
        return minValue == maxValue ? minValue : NextInt32(minValue, maxValue);
    }

    public override double NextDouble() => NextFloat();

    public override float NextSingle() => NextFloat();

    protected override double Sample() => NextFloat();

    private int NextInt32(int minInclusive, int maxExclusive)
    {
        var range = (long)maxExclusive - minInclusive;
        var limit = ((1L << 32) - range) % range;
        while (true)
        {
            var r = NextUInt32();
            if (r >= limit)
                return (int)((r % range) + minInclusive);
        }
    }

    private float NextFloat()
    {
        var result = (float)(NextUInt32() / 4294967296.0);
        return result >= 1.0f ? MathF.BitDecrement(1.0f) : result;
    }

    private uint NextUInt32()
    {
        var (f1, s0) = _blackboard.TryGet<ulong>(_state1Key);
        var (f2, s1) = _blackboard.TryGet<ulong>(_state2Key);
        if (!f1 || !f2)
            throw new InvalidOperationException("Persistent random state is not initialized.");

        var t = s0;
        var s = s1;
        s0 = s;
        t ^= t << 23;
        t ^= t >> 17;
        t ^= s ^ (s >> 26);
        s1 = t;
        _blackboard.SetValue(_state1Key, s0);
        _blackboard.SetValue(_state2Key, s1);
        return (uint)((t + s) >> 32);
    }

    private static (ulong S0, ulong S1) CreateStateFromSeed(string seed)
    {
        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var h1 = offsetBasis;
        var h2 = offsetBasis ^ 0x9E3779B97F4A7C15UL;
        foreach (var b in Encoding.UTF8.GetBytes(seed))
        {
            h1 = (h1 ^ b) * prime;
            h2 = (h2 ^ (ulong)(b + 31)) * prime;
        }

        if (h1 == 0 && h2 == 0)
            h1 = 1;
        return (h1, h2);
    }
}
