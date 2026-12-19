using System;
using System.Collections.Generic;
using Godot;

namespace Origo.Match3Demo;

/// <summary>Canonical sound-effect identifiers for Match3Demo.</summary>
public enum Match3Sfx
{
    TileSelect,
    TileSwap,
    TileRevert,
    TileDrop,
    MatchClear,
    SpecialForge,
    LaserBlast,
    BombBlast,
    ColorBombCharge,
    ColorBombShatter,
    GemDyeEmerald,
    CurseLock,
    PurifyLock,
    HeroShoot,
    EnemyHit,
    EnemyKill,
    SanctumHit,
    BoxLatchTurn,
    BoxOpen,
    BoxClose,
    ShopBuy,
    ShopEvolve,
    UiClick,
    ClothLift,
    PaperRustle,
    AstrolabeTurn,
    CandleSnuff
}

/// <summary>
///     Zero-dependency procedural 16-bit PCM Gothic sound synthesizer for Match3Demo.
///     Generates warm, tactile sound effects in memory with polyphony pooling and per-SFX
///     cooldown throttling so high combos stay rich and pleasant without ever clipping or feeling noisy.
/// </summary>
public partial class Match3AudioManager : Node
{
    private const int _sampleRate = 44100;
    private const int _poolSize = 8;

    private static Match3AudioManager? _instance;
    private static readonly float[] _pentatonicPitch = [1.0f, 1.122f, 1.260f, 1.498f, 1.682f, 2.0f, 2.245f];

    private readonly Dictionary<Match3Sfx, (AudioStreamWav Stream, float VolumeDb, double CooldownSec)> _bank = [];
    private readonly Dictionary<Match3Sfx, double> _lastPlayedTime = [];
    private readonly AudioStreamPlayer[] _pool = new AudioStreamPlayer[_poolSize];
    private int _nextChannel;

    /// <summary>Whether all game sound effects are currently muted.</summary>
    public static bool IsMuted { get; set; }

    /// <inheritdoc />
    public override void _Ready()
    {
        _instance = this;
        if (DisplayServer.GetName() == "headless")
            return;

        for (var i = 0; i < _poolSize; i++)
        {
            var p = new AudioStreamPlayer { Name = $"SfxChannel_{i}" };
            AddChild(p);
            _pool[i] = p;
        }

        BuildSoundBank();
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        if (ReferenceEquals(_instance, this))
            _instance = null;
    }

    /// <summary>Plays <paramref name="sfx" /> with optional pitch multiplier, respecting mute and cooldown throttling.</summary>
    public static void Play(Match3Sfx sfx, float pitchScale = 1.0f)
    {
        if (IsMuted || _instance is null || !GodotObject.IsInstanceValid(_instance))
            return;
        _instance.PlayInternal(sfx, pitchScale);
    }

    /// <summary>Plays a musical pentatonic match-clear chime scaled by <paramref name="combo" />.</summary>
    public static void PlayMatchCombo(int combo)
    {
        var idx = Math.Clamp(combo - 1, 0, _pentatonicPitch.Length - 1);
        Play(Match3Sfx.MatchClear, _pentatonicPitch[idx]);
    }

    private void PlayInternal(Match3Sfx sfx, float pitchScale)
    {
        if (!_bank.TryGetValue(sfx, out var entry))
            return;

        var now = Time.GetTicksMsec() * 0.001;
        if (_lastPlayedTime.TryGetValue(sfx, out var last) && (now - last) < entry.CooldownSec)
            return;
        _lastPlayedTime[sfx] = now;

        var player = _pool[_nextChannel];
        _nextChannel = (_nextChannel + 1) % _poolSize;
        if (player is null || !GodotObject.IsInstanceValid(player))
            return;

        player.Stream = entry.Stream;
        player.VolumeDb = entry.VolumeDb;
        player.PitchScale = Mathf.Clamp(pitchScale, 0.55f, 2.4f);
        player.Play();
    }

    private void BuildSoundBank()
    {
        _bank[Match3Sfx.TileSelect] = (SynthChime(0.06f, 760f, 1520f, 0.35f, decay: 38f), -16f, 0.045);
        _bank[Match3Sfx.TileSwap] = (SynthGlide(0.085f, 290f, 420f, noiseMix: 0.14f, decay: 22f), -15f, 0.06);
        _bank[Match3Sfx.TileRevert] = (SynthGlide(0.11f, 260f, 165f, noiseMix: 0.08f, decay: 18f), -14f, 0.08);
        _bank[Match3Sfx.TileDrop] = (SynthChime(0.045f, 380f, 640f, 0.25f, decay: 55f), -19f, 0.075);
        _bank[Match3Sfx.MatchClear] = (SynthChord(0.21f, [523.25f, 783.99f, 1046.5f], decay: 11f), -12f, 0.065);
        _bank[Match3Sfx.SpecialForge] = (SynthChord(0.28f, [880f, 1318.5f, 1760f, 2349f], decay: 9.5f), -10f, 0.09);
        _bank[Match3Sfx.LaserBlast] = (SynthGlide(0.22f, 940f, 240f, noiseMix: 0.22f, decay: 10f), -11f, 0.08);
        _bank[Match3Sfx.BombBlast] = (SynthGlide(0.28f, 150f, 44f, noiseMix: 0.32f, decay: 8.5f), -9f, 0.09);
        _bank[Match3Sfx.ColorBombCharge] = (SynthArpeggio(0.42f, [440f, 554.37f, 659.25f, 880f], decay: 6.5f), -10f, 0.20);
        _bank[Match3Sfx.ColorBombShatter] = (SynthChord(0.36f, [261.6f, 523.25f, 659.25f, 783.99f, 1046.5f, 1568f], decay: 7.5f), -9f, 0.15);
        _bank[Match3Sfx.GemDyeEmerald] = (SynthArpeggio(0.24f, [659.25f, 880f, 1174.66f], decay: 11f), -12f, 0.09);
        _bank[Match3Sfx.CurseLock] = (SynthMetallicClank(0.32f, 185f, 262f), -9f, 0.14);
        _bank[Match3Sfx.PurifyLock] = (SynthChord(0.28f, [1046.5f, 1568f, 2093f], decay: 10f), -11f, 0.10);
        _bank[Match3Sfx.HeroShoot] = (SynthGlide(0.075f, 620f, 280f, noiseMix: 0.24f, decay: 30f), -16f, 0.065);
        _bank[Match3Sfx.EnemyHit] = (SynthGlide(0.055f, 280f, 125f, noiseMix: 0.20f, decay: 38f), -18f, 0.06);
        _bank[Match3Sfx.EnemyKill] = (SynthGlide(0.16f, 420f, 160f, noiseMix: 0.26f, decay: 14f), -15f, 0.075);
        _bank[Match3Sfx.SanctumHit] = (SynthChord(0.38f, [196f, 293.66f, 392f], decay: 6.5f), -8f, 0.22);
        _bank[Match3Sfx.BoxLatchTurn] = (SynthArpeggio(0.18f, [1560f, 1180f, 2140f], decay: 38f), -10f, 0.14);
        _bank[Match3Sfx.BoxOpen] = (SynthGlide(0.28f, 140f, 240f, noiseMix: 0.25f, decay: 7.5f), -10f, 0.25);
        _bank[Match3Sfx.BoxClose] = (SynthGlide(0.22f, 210f, 92f, noiseMix: 0.28f, decay: 11f), -10f, 0.25);
        _bank[Match3Sfx.ShopBuy] = (SynthArpeggio(0.19f, [1318.5f, 1760f], decay: 14f), -11f, 0.07);
        _bank[Match3Sfx.ShopEvolve] = (SynthChord(0.46f, [440f, 554.37f, 659.25f, 880f, 1318.5f], decay: 5.5f), -8f, 0.20);
        _bank[Match3Sfx.UiClick] = (SynthChime(0.04f, 540f, 1080f, 0.22f, decay: 60f), -16f, 0.04);
        _bank[Match3Sfx.ClothLift] = (SynthClothSwoosh(0.72f), -9f, 0.30);
        _bank[Match3Sfx.PaperRustle] = (SynthPaperRustle(0.24f), -13f, 0.12);
        _bank[Match3Sfx.AstrolabeTurn] = (SynthArpeggio(0.36f, [392f, 587.33f, 880f, 1174.66f], decay: 8.5f), -10f, 0.18);
        _bank[Match3Sfx.CandleSnuff] = (SynthGlide(0.26f, 520f, 120f, noiseMix: 0.78f, decay: 9.0f), -11f, 0.25);
    }

    private static AudioStreamWav SynthClothSwoosh(float duration)
    {
        var count = Math.Max(1, (int)(duration * _sampleRate));
        var data = new byte[count * 2];
        var rng = new Random(9021);
        var lp1 = 0f;
        var lp2 = 0f;
        for (var i = 0; i < count; i++)
        {
            var t = (float)i / _sampleRate;
            var u = t / MathF.Max(0.001f, duration);
            // Smooth velvet billow swell peaking around 38% then trailing off like heavy silk/velvet sliding off walnut
            var env = MathF.Sin(MathF.PI * MathF.Pow(u, 0.72f)) * (1f - 0.35f * u);
            var cutoff = 0.04f + 0.14f * MathF.Sin(MathF.PI * u);
            var n = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp1 += (n - lp1) * cutoff;
            lp2 += (lp1 - lp2) * (cutoff * 0.75f);
            var sub = MathF.Sin(MathF.Tau * (95f + 55f * u) * t) * 0.12f;
            WriteSample(data, i, (lp2 * 1.65f + sub) * env * 0.62f);
        }

        return MakeWav(data);
    }

    private static AudioStreamWav SynthPaperRustle(float duration)
    {
        var count = Math.Max(1, (int)(duration * _sampleRate));
        var data = new byte[count * 2];
        var rng = new Random(4411);
        var prev = 0f;
        var lp = 0f;
        for (var i = 0; i < count; i++)
        {
            var t = (float)i / _sampleRate;
            var u = t / MathF.Max(0.001f, duration);
            var env = MathF.Min(1f, t / 0.015f) * MathF.Exp(-t * 11f) * (0.65f + 0.35f * MathF.Sin(u * MathF.Tau * 3f));
            var n = (float)(rng.NextDouble() * 2.0 - 1.0);
            var hp = n - prev * 0.82f;
            prev = n;
            lp += (hp - lp) * 0.42f;
            WriteSample(data, i, lp * env * 0.42f);
        }

        return MakeWav(data);
    }

    private static AudioStreamWav SynthChime(float duration, float f1, float f2, float overtone, float decay)
    {
        var count = Math.Max(1, (int)(duration * _sampleRate));
        var data = new byte[count * 2];
        for (var i = 0; i < count; i++)
        {
            var t = (float)i / _sampleRate;
            var env = MathF.Min(1f, t / 0.004f) * MathF.Exp(-t * decay);
            var s = (MathF.Sin(MathF.Tau * f1 * t) + MathF.Sin(MathF.Tau * f2 * t) * overtone) * 0.45f * env;
            WriteSample(data, i, s);
        }

        return MakeWav(data);
    }

    private static AudioStreamWav SynthGlide(float duration, float fStart, float fEnd, float noiseMix, float decay)
    {
        var count = Math.Max(1, (int)(duration * _sampleRate));
        var data = new byte[count * 2];
        var rng = new Random(1337);
        var phase = 0f;
        var lp = 0f;
        for (var i = 0; i < count; i++)
        {
            var t = (float)i / _sampleRate;
            var u = t / MathF.Max(0.001f, duration);
            var freq = fStart + (fEnd - fStart) * u;
            phase += MathF.Tau * freq / _sampleRate;
            var env = MathF.Min(1f, t / 0.005f) * MathF.Exp(-t * decay);
            var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (noise - lp) * 0.18f;
            var s = (MathF.Sin(phase) * (1f - noiseMix) + lp * noiseMix) * 0.55f * env;
            WriteSample(data, i, s);
        }

        return MakeWav(data);
    }

    private static AudioStreamWav SynthChord(float duration, float[] freqs, float decay)
    {
        var count = Math.Max(1, (int)(duration * _sampleRate));
        var data = new byte[count * 2];
        var inv = 0.52f / MathF.Max(1, freqs.Length);
        for (var i = 0; i < count; i++)
        {
            var t = (float)i / _sampleRate;
            var env = MathF.Min(1f, t / 0.008f) * MathF.Exp(-t * decay);
            var sum = 0f;
            for (var k = 0; k < freqs.Length; k++)
                sum += MathF.Sin(MathF.Tau * freqs[k] * t) * (1f - k * 0.08f);
            WriteSample(data, i, sum * inv * env);
        }

        return MakeWav(data);
    }

    private static AudioStreamWav SynthArpeggio(float duration, float[] notes, float decay)
    {
        var count = Math.Max(1, (int)(duration * _sampleRate));
        var data = new byte[count * 2];
        var step = duration / MathF.Max(1, notes.Length);
        for (var i = 0; i < count; i++)
        {
            var t = (float)i / _sampleRate;
            var sum = 0f;
            for (var k = 0; k < notes.Length; k++)
            {
                var nt = t - k * step * 0.55f;
                if (nt < 0f)
                    continue;
                var env = MathF.Min(1f, nt / 0.006f) * MathF.Exp(-nt * decay);
                sum += (MathF.Sin(MathF.Tau * notes[k] * nt) + 0.3f * MathF.Sin(MathF.Tau * notes[k] * 2f * nt)) * env;
            }

            WriteSample(data, i, sum * (0.42f / MathF.Max(1, notes.Length)));
        }

        return MakeWav(data);
    }

    private static AudioStreamWav SynthMetallicClank(float duration, float f1, float f2)
    {
        var count = Math.Max(1, (int)(duration * _sampleRate));
        var data = new byte[count * 2];
        var rng = new Random(404);
        var lp = 0f;
        for (var i = 0; i < count; i++)
        {
            var t = (float)i / _sampleRate;
            var env = MathF.Min(1f, t / 0.004f) * MathF.Exp(-t * 9.5f);
            var clank2 = t > 0.09f ? MathF.Exp(-(t - 0.09f) * 18f) * 0.7f : 0f;
            var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (noise - lp) * 0.35f;
            var tone = MathF.Sin(MathF.Tau * f1 * t) * 0.5f
                     + MathF.Sin(MathF.Tau * f2 * t) * 0.35f
                     + MathF.Sin(MathF.Tau * 620f * t) * 0.25f * MathF.Exp(-t * 28f);
            var s = (tone + lp * 0.35f) * (env + clank2) * 0.42f;
            WriteSample(data, i, s);
        }

        return MakeWav(data);
    }

    private static void WriteSample(byte[] data, int index, float sample)
    {
        var clamped = Math.Clamp(sample, -0.95f, 0.95f);
        var pcm = (short)(clamped * 32767f);
        data[index * 2] = (byte)(pcm & 0xFF);
        data[index * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
    }

    private static AudioStreamWav MakeWav(byte[] pcm) => new()
    {
        Format = AudioStreamWav.FormatEnum.Format16Bits,
        MixRate = _sampleRate,
        Stereo = false,
        Data = pcm
    };
}
