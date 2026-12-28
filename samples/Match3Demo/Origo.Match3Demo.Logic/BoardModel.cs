using System;
using Origo.Core.Abstractions.Blackboard;
using Origo.Core.Snd.Metadata;

namespace Origo.Match3Demo.Logic;

/// <summary>Grid cell coordinate on the vertical XY Match-3 board (X: left-to-right, Y: bottom-to-top).</summary>
[SndDataModel("match3.cell_pos")]
public readonly partial record struct CellPos(int X, int Y)
{
    /// <summary>Returns true when <paramref name="other" /> is orthogonally adjacent (Manhattan distance 1).</summary>
    public bool IsAdjacentTo(CellPos other) =>
        Math.Abs(X - other.X) + Math.Abs(Y - other.Y) == 1;
}

/// <summary>Special tile archetypes produced by multi-matches.</summary>
public enum SpecialKind
{
    /// <summary>Ordinary colored tile.</summary>
    None = 0,

    /// <summary>4-in-a-row horizontal match: clears the entire row when triggered.</summary>
    LineH = 1,

    /// <summary>4-in-a-row vertical match: clears the entire column when triggered.</summary>
    LineV = 2,

    /// <summary>L/T-shaped match: clears a 3x3 area centered on the tile when triggered.</summary>
    Bomb3x3 = 3,

    /// <summary>5-in-a-row match: clears all tiles of a target color when triggered.</summary>
    ColorBomb = 4
}

/// <summary>Immutable snapshot of one tile occupying a board cell.</summary>
public readonly record struct TileCell(string EntityName, int Color, SpecialKind Special);

/// <summary>Typed visual/audio event emitted whenever a gem is forged, transformed, cursed, or purified.</summary>
public sealed class BoardGemEvent
{
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>Event kind: forge_special, forge_augment, dye_emerald, prism_alchemy, chaos_recast, curse_lock, purify_lock.</summary>
    public string Kind { get; set; } = string.Empty;
    public int Color { get; set; } = -1;
}

/// <summary>
///     Deterministic XorShift128+ PRNG persisted directly into an <see cref="IBlackboard" />
///     so every tile spawn and deadlock shuffle is save-safe and reproducible.
/// </summary>
public static class BoardRng
{
    private const ulong _fnvOffset = 14695981039346656037UL;
    private const ulong _fnvPrime = 1099511628211UL;

    /// <summary>Initializes the PRNG state on <paramref name="blackboard" /> from a string seed.</summary>
    public static void InitSeed(IBlackboard blackboard, string seed)
    {
        ArgumentNullException.ThrowIfNull(blackboard);
        ArgumentException.ThrowIfNullOrWhiteSpace(seed);

        var s0 = HashFnv1a(seed);
        var s1 = HashFnv1a(seed + ":origo-match3");
        if (s0 == 0 && s1 == 0)
            s0 = 0x9E3779B97F4A7C15UL;

        blackboard.SetValue(Match3Keys.RngState0, s0);
        blackboard.SetValue(Match3Keys.RngState1, s1);
    }

    /// <summary>Returns the next non-negative integer in <c>[0, maxExclusive)</c>.</summary>
    public static int NextInt(IBlackboard blackboard, int maxExclusive)
    {
        ArgumentNullException.ThrowIfNull(blackboard);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxExclusive);

        if (!blackboard.TryGet<ulong>(Match3Keys.RngState0, out var s0)
            || !blackboard.TryGet<ulong>(Match3Keys.RngState1, out var s1))
        {
            InitSeed(blackboard, Match3Keys.DefaultSeed);
            blackboard.TryGet<ulong>(Match3Keys.RngState0, out s0);
            blackboard.TryGet<ulong>(Match3Keys.RngState1, out s1);
        }

        var (raw, next0, next1) = Step(s0, s1);
        blackboard.SetValue(Match3Keys.RngState0, next0);
        blackboard.SetValue(Match3Keys.RngState1, next1);
        return (int)(raw % (ulong)maxExclusive);
    }

    private static (ulong value, ulong next0, ulong next1) Step(ulong s0, ulong s1)
    {
        var x = s0;
        var y = s1;
        s0 = y;
        x ^= x << 23;
        x ^= x >> 17;
        x ^= y ^ (y >> 26);
        s1 = x;
        return (s0 + s1, s0, s1);
    }

    private static ulong HashFnv1a(string text)
    {
        var hash = _fnvOffset;
        foreach (var ch in text)
        {
            hash ^= ch;
            hash *= _fnvPrime;
        }

        return hash;
    }
}
