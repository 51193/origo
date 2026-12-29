using System;

namespace Origo.Match3Demo;

/// <summary>
///     High-craft stereo 44.1 kHz physical-modeling &amp; layered-foley PCM synthesizer for Match3Demo.
///     Replaces bare sine/glide beeps with multi-layer acoustic synthesis: RBJ biquad filtering,
///     inharmonic modal resonator banks (crystal, silver bell, walnut wood, wrought iron, bronze),
///     Karplus-Strong plucked strings, micro-timed transient cracks, subtle stereo early reflections,
///     and warm tape saturation.
/// </summary>
internal static class Match3SoundSynth
{
    public const int SampleRate = 44100;
    public const int AmbientSampleRate = 22050;

    /// <summary>
    ///     Synthesizes a seamless 16-second stereo dark-Gothic organ/pad ambient loop
    ///     (Dm -> Bb -> Gm -> A7 at 22.05 kHz) with zero external audio assets.
    ///     Uses integer-cycle phase-locked harmonics so the loop boundary is click-free.
    /// </summary>
    public static byte[] SynthGothicAmbientLoop()
    {
        const float durationSec = 16f;
        var frames = (int)(AmbientSampleRate * durationSec);
        var left = new float[frames];
        var right = new float[frames];

        // Four 4-second Gothic dark-minor chords: Dm, Bb, Gm, A7 (root + fifth + minor/major 3rd + octave drone)
        ReadOnlySpan<(float Root, float Third, float Fifth)> chords =
        [
            (73.42f, 87.31f, 110.00f),  // D2, F2, A2
            (58.27f, 73.42f, 87.31f),   // Bb1, D2, F2
            (98.00f, 116.54f, 146.83f), // G2, Bb2, D3
            (55.00f, 69.30f, 82.41f)    // A1, C#2, E2
        ];

        // Snap continuous drone frequencies to exact integer cycles over 16s for seamless looping.
        static float SnapCycle(float hz) => MathF.Round(hz * durationSec) / durationSec;
        var droneD1 = SnapCycle(36.71f);
        var droneA1 = SnapCycle(55.00f);
        var lfoRate = SnapCycle(0.125f); // 2 smooth swell cycles per 16s

        for (var i = 0; i < frames; i++)
        {
            var t = i / (float)AmbientSampleRate;
            var swell = 0.78f + 0.22f * MathF.Sin(MathF.Tau * lfoRate * t);

            // Deep cathedral sub-drone (continuous across chord changes)
            var drone = 0.24f * MathF.Sin(MathF.Tau * droneD1 * t)
                + 0.14f * MathF.Sin(MathF.Tau * droneD1 * 2f * t + 0.4f)
                + 0.12f * MathF.Sin(MathF.Tau * droneA1 * t);

            // Smoothly crossfaded 4-second organ pad chords
            var chordPos = t / 4f;
            var idx = (int)chordPos % chords.Length;
            var localT = chordPos - MathF.Floor(chordPos);
            var env = MathF.Sin(MathF.PI * localT);
            env = MathF.Pow(MathF.Max(0f, env), 0.65f);

            var (r, th, fi) = chords[idx];
            var padL = 0.18f * MathF.Sin(MathF.Tau * r * 2f * t)
                + 0.11f * MathF.Sin(MathF.Tau * th * 2f * t + 0.2f)
                + 0.13f * MathF.Sin(MathF.Tau * fi * 2f * t + 0.5f)
                + 0.05f * MathF.Sin(MathF.Tau * r * 4f * t);
            var padR = 0.18f * MathF.Sin(MathF.Tau * (r * 2f + 0.25f) * t + 0.3f)
                + 0.11f * MathF.Sin(MathF.Tau * (th * 2f - 0.18f) * t + 0.9f)
                + 0.13f * MathF.Sin(MathF.Tau * (fi * 2f + 0.22f) * t + 1.2f)
                + 0.05f * MathF.Sin(MathF.Tau * (r * 4f - 0.30f) * t);

            // Subtle distant silver bell chime at the start of bar 1 and bar 3
            var bell = 0f;
            var barT = t % 8f;
            if (barT < 3.5f)
            {
                var bellFreq = t < 8f ? 587.33f : 440.00f; // D5 then A4
                var bEnv = MathF.Exp(-barT * 1.45f) * MathF.Min(1f, barT / 0.03f);
                bell = 0.055f * bEnv * (MathF.Sin(MathF.Tau * bellFreq * barT)
                    + 0.35f * MathF.Sin(MathF.Tau * bellFreq * 2.004f * barT));
            }

            left[i] = MathF.Tanh((drone + padL * env + bell * 0.85f) * swell * 0.85f);
            right[i] = MathF.Tanh((drone + padR * env + bell * 1.15f) * swell * 0.85f);
        }

        // Gentle 1-pole low-pass for warm cathedral acoustics
        float lpL = 0f, lpR = 0f;
        const float alpha = 0.16f;
        for (var i = 0; i < frames; i++)
        {
            lpL += alpha * (left[i] - lpL);
            lpR += alpha * (right[i] - lpR);
            left[i] = lpL;
            right[i] = lpR;
        }

        var pcm = new byte[frames * 4];
        for (var i = 0; i < frames; i++)
        {
            var sL = (short)Math.Clamp(left[i] * 30000f, short.MinValue, short.MaxValue);
            var sR = (short)Math.Clamp(right[i] * 30000f, short.MinValue, short.MaxValue);
            var o = i * 4;
            pcm[o] = (byte)(sL & 0xFF);
            pcm[o + 1] = (byte)((sL >> 8) & 0xFF);
            pcm[o + 2] = (byte)(sR & 0xFF);
            pcm[o + 3] = (byte)((sR >> 8) & 0xFF);
        }

        return pcm;
    }

    // Battlefield-inspired silver-steel / crystal confirmation ping pitches for Combo 1..8+
    // Sits in the hyper-addictive 1865Hz -> 3729Hz metallic sweet spot (never toy-xylophone!).
    private static readonly float[] _comboBellHz =
    [
        1864.66f, // C1: Bb6
        2093.00f, // C2: C7
        2217.46f, // C3: C#7 / Db7 -> shifts to crisp major lift
        2489.02f, // C4: Eb7
        2793.83f, // C5: F7
        3135.96f, // C6: G7
        3322.44f, // C7: Ab7
        3729.31f  // C8+: Bb7
    ];

    public static int ComboTierCount => _comboBellHz.Length;

    /// <summary>
    ///     Core Match-3 clear sound — authentic Battlefield 1/V headshot dopamine architecture:
    ///     (1) Multi-tap visceral bone/crystal fracture crunch ("KCHK!") at t=0..15ms,
    ///     (2) Grounded chest-punch thwack (190Hz -> 50Hz) at t=0..55ms,
    ///     (3) Micro-delayed (+11ms) razor-crisp metallic-crystal "CHING!" confirmation ping
    ///         climbing cleanly across Combo 1..8+ with staggered double-ping streak on high combos,
    ///     (4) Fine glass-shard scatter tail + subtle oak-study early reflections.
    /// </summary>
    public static byte[] SynthMatchClearCombo(int comboIndex, int variant)
    {
        var tier = Math.Clamp(comboIndex, 0, _comboBellHz.Length - 1);
        var tierNorm = tier / (float)(_comboBellHz.Length - 1);
        var duration = 0.30f + tierNorm * 0.14f;
        var buf = new StereoBuffer(duration);
        var rng = new XorRng(1001 + tier * 97 + variant * 31);
        var basePing = _comboBellHz[tier] * (1.0f + (variant - 0.5f) * 0.008f);

        // Layer 1 (0..18ms): Visceral multi-micro-tap "KCHK!" crystal/helm fracture crunch
        // Three tightly staggered broadband snaps create unmistakable physical crunch instead of a soft puff!
        AddSharpImpulse(buf, startSec: 0.000f, hpHz: 1900f, gain: 0.58f, rng);
        AddTransientCrack(buf, startSec: 0.000f, durSec: 0.011f, bpHz: 2400f, q: 0.9f, gain: 0.56f, rng);
        AddTransientCrack(buf, startSec: 0.0045f, durSec: 0.013f, bpHz: 4600f + tier * 150f, q: 1.0f, gain: 0.52f, rng);
        AddTransientCrack(buf, startSec: 0.0095f, durSec: 0.014f, bpHz: 6800f, q: 1.2f, gain: 0.36f, rng);
        // Tight mid-wood/crystal snap body (1150 -> 340Hz in 14ms)
        AddPitchDrop(buf, startSec: 0f, durSec: 0.016f, fStart: 1180f, fEnd: 340f, decay: 175f, gain: 0.34f, pan: (variant - 0.5f) * 0.10f, warmth: 0.25f);

        // Layer 2 (0..58ms): Authoritative chest-punch thwack (always grounded, scales deeper on high combos)
        var punchGain = 0.62f + tierNorm * 0.18f;
        AddPitchDrop(buf, startSec: 0f, durSec: 0.062f, fStart: 185f, fEnd: 46f, decay: 44f, gain: punchGain, pan: 0f, warmth: 0.32f);

        // Layer 3 (+11ms): The iconic Battlefield metallic-crystal "CHING!" confirmation ping!
        // 11ms delay separates Impact ("KCHK!") from Reward ("CHING!!") for maximum dopamine clarity.
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> headshotPingModes =
        [
            (1.000f, 1.00f, 12.5f - tierNorm * 2.5f), // Crisp silver-steel core ring
            (1.498f, 0.44f, 16.5f - tierNorm * 2.5f), // Bright metallic fifth
            (2.003f, 0.30f, 22.0f),
            (2.756f, 0.52f, 24.0f),                   // Signature brass/helm ping overtone!
            (3.980f, 0.28f, 36.0f),                   // Razor silver edge
            (5.420f, 0.14f, 52.0f)
        ];
        // Tiny metallic strike click right at ping onset (+11ms)
        AddSharpImpulse(buf, startSec: 0.0105f, hpHz: 3200f, gain: 0.34f, rng);
        AddModalStrike(
            buf,
            startSec: 0.011f,
            baseFreq: basePing,
            modes: headshotPingModes,
            gain: 0.68f + tierNorm * 0.08f,
            stereoDetuneHz: 4.5f + tierNorm * 2.5f,
            attackSec: 0.0004f,
            pan: 0f);

        // Combo 2+ streak energy: tight double-ping silver ricochet (+28ms)
        if (tier >= 1)
        {
            var streakGain = Math.Clamp(0.16f + tier * 0.042f, 0.16f, 0.42f);
            ReadOnlySpan<(float Ratio, float Amp, float Decay)> streakModes =
            [
                (1.000f, 1.00f, 14.0f),
                (2.002f, 0.36f, 24.0f),
                (2.760f, 0.42f, 28.0f)
            ];
            var streakFreq = MathF.Min(basePing * 1.4983f, 5600f);
            AddModalStrike(
                buf,
                startSec: 0.028f,
                baseFreq: streakFreq,
                modes: streakModes,
                gain: streakGain,
                stereoDetuneHz: 5.5f,
                attackSec: 0.0005f,
                pan: (tier % 2 == 0) ? 0.24f : -0.24f);
        }

        // Combo 5+ mega-streak: soaring octave silver-glass sparkle (+48ms)
        if (tier >= 4)
        {
            ReadOnlySpan<(float Ratio, float Amp, float Decay)> apexModes =
            [
                (1.000f, 0.90f, 11.0f),
                (1.500f, 0.38f, 18.0f)
            ];
            AddModalStrike(
                buf,
                startSec: 0.048f,
                baseFreq: MathF.Min(basePing * 1.998f, 6400f),
                modes: apexModes,
                gain: 0.22f + (tier - 4) * 0.03f,
                stereoDetuneHz: 7.0f,
                attackSec: 0.0008f,
                pan: (tier % 2 == 0) ? -0.28f : 0.28f);
        }

        // Layer 4 (12..135ms): Crisp crystalline shard scatter tail
        AddFilteredNoiseBurst(
            buf,
            startSec: 0.012f,
            durSec: 0.12f + tierNorm * 0.04f,
            bpHz: 8200f + tier * 200f,
            q: 1.6f,
            attackSec: 0.002f,
            decay: 30f - tierNorm * 5f,
            gain: 0.14f + tierNorm * 0.05f,
            rng,
            stereoSpread: 0.75f);

        buf.ApplyHighPass(34f);
        buf.ApplyEarlyReflections(wet: 0.14f, roomScale: 0.80f);
        buf.MasterNormalize(targetPeak: 0.94f, drive: 1.24f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp tactile gemstone touch click (short dry crystal-on-wood tap).</summary>
    public static byte[] SynthTileSelect(int variant)
    {
        var buf = new StereoBuffer(0.065f);
        var rng = new XorRng(2101 + variant * 53);
        var pitch = 1.0f + (variant - 1) * 0.035f;

        AddTransientCrack(buf, 0f, 0.008f, 4400f * pitch, q: 1.8f, gain: 0.34f, rng);
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> gemTap =
        [
            (1.00f, 0.90f, 88f),
            (2.31f, 0.45f, 115f),
            (3.84f, 0.22f, 150f)
        ];
        AddModalStrike(buf, 0f, 1680f * pitch, gemTap, gain: 0.36f, stereoDetuneHz: 4f, attackSec: 0.0005f, pan: (variant - 1) * 0.08f);
        AddPitchDrop(buf, 0f, 0.016f, 460f * pitch, 240f * pitch, decay: 160f, gain: 0.18f, pan: 0f);

        buf.ApplyHighPass(120f);
        buf.ApplyEarlyReflections(wet: 0.08f, roomScale: 0.6f);
        buf.MasterNormalize(0.76f, drive: 1.05f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Clean gemstone glide on polished walnut tray + crisp seat click.</summary>
    public static byte[] SynthTileSwap(int variant)
    {
        var buf = new StereoBuffer(0.095f);
        var rng = new XorRng(2203 + variant * 41);
        var pitch = 1.0f + (variant - 1) * 0.04f;

        // Short filtered velvet/walnut slide
        AddSweptNoise(buf, 0f, 0.068f, fStart: 900f * pitch, fEnd: 2600f * pitch, q: 2.0f, attackSec: 0.010f, decay: 38f, gain: 0.32f, rng, panStart: -0.25f, panEnd: 0.25f);
        // Subtle crisp stone seating click at 32ms
        AddTransientCrack(buf, 0.032f, 0.010f, 3600f * pitch, q: 1.6f, gain: 0.26f, rng);
        AddPitchDrop(buf, 0.030f, 0.024f, 520f * pitch, 280f * pitch, decay: 130f, gain: 0.22f, pan: 0.10f);

        buf.ApplyHighPass(90f);
        buf.ApplyEarlyReflections(wet: 0.10f, roomScale: 0.7f);
        buf.MasterNormalize(0.78f, drive: 1.05f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp muted double wooden knock ("tok-tuk") signaling invalid swap without buzzing.</summary>
    public static byte[] SynthTileRevert()
    {
        var buf = new StereoBuffer(0.145f);
        var rng = new XorRng(2309);

        ReadOnlySpan<(float Ratio, float Amp, float Decay)> woodKnock =
        [
            (1.00f, 1.00f, 68f),
            (1.61f, 0.42f, 95f),
            (2.47f, 0.20f, 130f)
        ];
        // First knock (higher)
        AddTransientCrack(buf, 0f, 0.008f, 1800f, q: 1.4f, gain: 0.26f, rng);
        AddModalStrike(buf, 0f, 310f, woodKnock, gain: 0.55f, stereoDetuneHz: 1.5f, attackSec: 0.0008f, pan: -0.08f);
        // Second knock (+54ms, slightly lower)
        AddTransientCrack(buf, 0.054f, 0.009f, 1450f, q: 1.4f, gain: 0.28f, rng);
        AddModalStrike(buf, 0.054f, 235f, woodKnock, gain: 0.60f, stereoDetuneHz: 1.5f, attackSec: 0.0008f, pan: 0.08f);

        buf.ApplyHighPass(60f);
        buf.ApplyEarlyReflections(wet: 0.11f, roomScale: 0.75f);
        buf.MasterNormalize(0.80f, drive: 1.08f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp mahjong/gemstone settling "tock" into walnut tray.</summary>
    public static byte[] SynthTileDrop(int variant)
    {
        var buf = new StereoBuffer(0.058f);
        var rng = new XorRng(2411 + variant * 67);
        var pitch = 1.0f + (variant - 1) * 0.05f;

        AddTransientCrack(buf, 0f, 0.006f, 3200f * pitch, q: 1.6f, gain: 0.30f, rng);
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> trayTock =
        [
            (1.00f, 1.00f, 95f),
            (1.64f, 0.44f, 120f),
            (3.12f, 0.26f, 160f)
        ];
        AddModalStrike(buf, 0f, 620f * pitch, trayTock, gain: 0.45f, stereoDetuneHz: 2.5f, attackSec: 0.0005f, pan: (variant - 1) * 0.14f);
        AddPitchDrop(buf, 0f, 0.018f, 260f * pitch, 130f * pitch, decay: 150f, gain: 0.28f, pan: 0f);

        buf.ApplyHighPass(80f);
        buf.ApplyEarlyReflections(wet: 0.08f, roomScale: 0.65f);
        buf.MasterNormalize(0.74f, drive: 1.05f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp blacksmith-crystal anvil strike + shimmering forged overtone bloom.</summary>
    public static byte[] SynthSpecialForge()
    {
        var buf = new StereoBuffer(0.46f);
        var rng = new XorRng(2521);

        // Crisp anvil/crystal strike transient + tight sub weight
        AddTransientCrack(buf, 0f, 0.016f, 4600f, q: 1.7f, gain: 0.45f, rng);
        AddPitchDrop(buf, 0f, 0.075f, 155f, 52f, decay: 38f, gain: 0.42f, pan: 0f, warmth: 0.20f);

        // Two-step rising forged crystal-silver strike (t=0, t=55ms)
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> anvilModes =
        [
            (1.000f, 1.00f, 8.0f),
            (1.500f, 0.50f, 11.5f),
            (2.756f, 0.46f, 16.0f),
            (4.120f, 0.25f, 24.0f)
        ];
        AddModalStrike(buf, 0.004f, 1318.51f, anvilModes, gain: 0.46f, stereoDetuneHz: 3.5f, attackSec: 0.001f, pan: -0.15f);
        AddModalStrike(buf, 0.058f, 1975.53f, anvilModes, gain: 0.56f, stereoDetuneHz: 4.5f, attackSec: 0.001f, pan: 0.15f);
        AddFilteredNoiseBurst(buf, 0.02f, 0.20f, 8200f, q: 2.4f, attackSec: 0.012f, decay: 18f, gain: 0.13f, rng, stereoSpread: 0.7f);

        buf.ApplyHighPass(36f);
        buf.ApplyEarlyReflections(wet: 0.20f, roomScale: 0.95f);
        buf.MasterNormalize(0.90f, drive: 1.15f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Brutal crisp railgun/blade cleave (LineH / LineV): whip crack + broadband air rip + steel ring.</summary>
    public static byte[] SynthLaserBlast()
    {
        var buf = new StereoBuffer(0.32f);
        var rng = new XorRng(2633);

        // Razor whip-crack impulse + crunch
        AddSharpImpulse(buf, 0f, hpHz: 2000f, gain: 0.62f, rng);
        AddTransientCrack(buf, 0f, 0.018f, 3800f, q: 0.85f, gain: 0.62f, rng);
        // Tight energetic chest kick
        AddPitchDrop(buf, 0f, 0.095f, 195f, 44f, decay: 28f, gain: 0.72f, pan: 0f, warmth: 0.34f);
        // Wide broadband air-cleave (low Q=0.72 so it sounds like raw supersonic air rip, ZERO synth whistle!)
        AddSweptNoise(buf, 0.002f, 0.22f, fStart: 4200f, fEnd: 1100f, q: 0.72f, attackSec: 0.003f, decay: 15f, gain: 0.44f, rng, panStart: -0.60f, panEnd: 0.60f);
        // Crisp steel-crystal cleave ring (+8ms)
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> bladeRing =
        [
            (1.000f, 0.90f, 16f),
            (1.502f, 0.45f, 22f),
            (2.760f, 0.42f, 28f)
        ];
        AddModalStrike(buf, 0.008f, 2217f, bladeRing, gain: 0.40f, stereoDetuneHz: 5.5f, attackSec: 0.0006f, pan: 0f);

        buf.ApplyHighPass(34f);
        buf.ApplyEarlyReflections(wet: 0.16f, roomScale: 0.9f);
        buf.MasterNormalize(0.93f, drive: 1.24f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Controlled concussive 3x3 bomb thump: dry crack + deep chest sub-drop + short filtered rumble.</summary>
    public static byte[] SynthBombBlast()
    {
        var buf = new StereoBuffer(0.46f);
        var rng = new XorRng(2741);

        // Initial shock crack
        AddTransientCrack(buf, 0f, 0.024f, 2600f, q: 1.1f, gain: 0.58f, rng);
        // Deep punchy sub-bass drop (140Hz -> 34Hz)
        AddPitchDrop(buf, 0f, 0.24f, 145f, 34f, decay: 13.5f, gain: 0.85f, pan: 0f, warmth: 0.38f);
        // Mid-low concussive body burst
        AddFilteredNoiseBurst(buf, 0.004f, 0.36f, bpHz: 260f, q: 0.85f, attackSec: 0.003f, decay: 10.5f, gain: 0.62f, rng, stereoSpread: 0.55f);
        // Crisp crystal/stone debris scatter (+18ms)
        AddFilteredNoiseBurst(buf, 0.018f, 0.22f, bpHz: 4200f, q: 1.5f, attackSec: 0.005f, decay: 18f, gain: 0.22f, rng, stereoSpread: 0.80f);

        buf.ApplyHighPass(30f);
        buf.ApplyEarlyReflections(wet: 0.20f, roomScale: 1.1f);
        buf.MasterNormalize(0.94f, drive: 1.32f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Cinematic crystalline vacuum-inhale + accelerating brass astrolabe ticks for Color Bomb charge.</summary>
    public static byte[] SynthColorBombCharge()
    {
        var buf = new StereoBuffer(0.52f);
        var rng = new XorRng(2851);

        // Smooth broadband air-suction swell (low Q=0.95 — natural airflow inhale, zero synth whistle!)
        AddSweptNoise(buf, 0f, 0.48f, fStart: 420f, fEnd: 3800f, q: 0.95f, attackSec: 0.18f, decay: 2.8f, gain: 0.42f, rng, panStart: -0.35f, panEnd: 0.35f);
        // Subtle rising low-end pressure swell
        AddPitchDrop(buf, 0.06f, 0.42f, 68f, 155f, decay: 2.2f, gain: 0.30f, pan: 0f, warmth: 0.15f);

        // Accelerating precision brass/crystal clockwork ticks (physical astrolabe locking in!)
        float[] times = [0.00f, 0.11f, 0.20f, 0.27f, 0.33f, 0.38f, 0.42f];
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> tickModes =
        [
            (1.00f, 1.00f, 32f),
            (2.75f, 0.45f, 45f)
        ];
        for (var i = 0; i < times.Length; i++)
        {
            var freq = 1480f + i * 240f;
            var pan = (i % 2 == 0 ? -0.20f : 0.20f) * (1f - i * 0.10f);
            AddSharpImpulse(buf, times[i], hpHz: 2600f, gain: 0.22f + i * 0.03f, rng);
            AddModalStrike(buf, times[i] + 0.001f, freq, tickModes, gain: 0.22f + i * 0.035f, stereoDetuneHz: 3.5f, attackSec: 0.0005f, pan: pan);
        }

        buf.ApplyHighPass(42f);
        buf.ApplyEarlyReflections(wet: 0.20f, roomScale: 1.0f);
        buf.MasterNormalize(0.86f, drive: 1.08f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Ultimate multi-headshot crystal shatter climax for Color Bomb detonation.</summary>
    public static byte[] SynthColorBombShatter()
    {
        var buf = new StereoBuffer(0.72f);
        var rng = new XorRng(2963);

        // Deep authoritative sub-drop + massive impact crack
        AddTransientCrack(buf, 0f, 0.025f, 3800f, q: 1.2f, gain: 0.62f, rng);
        AddPitchDrop(buf, 0f, 0.28f, 150f, 32f, decay: 11f, gain: 0.82f, pan: 0f, warmth: 0.35f);
        AddFilteredNoiseBurst(buf, 0.005f, 0.32f, bpHz: 320f, q: 0.9f, attackSec: 0.004f, decay: 10f, gain: 0.45f, rng, stereoSpread: 0.6f);

        // Cascading stereo Battlefield silver-crystal pings (rapid euphoric shatter chord!)
        float[] chord = [1174.66f, 1479.98f, 1760.00f, 2349.32f, 2959.96f];
        float[] offsets = [0.008f, 0.024f, 0.042f, 0.062f, 0.084f];
        float[] pans = [-0.38f, 0.38f, -0.22f, 0.22f, 0f];
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> shatterModes =
        [
            (1.000f, 1.00f, 6.5f),
            (1.502f, 0.45f, 10.0f),
            (2.758f, 0.38f, 15.0f),
            (4.060f, 0.20f, 24.0f)
        ];
        for (var i = 0; i < chord.Length; i++)
        {
            AddTransientCrack(buf, offsets[i], 0.012f, 5200f + i * 350f, q: 1.8f, gain: 0.22f, rng);
            AddModalStrike(buf, offsets[i], chord[i], shatterModes, gain: 0.36f, stereoDetuneHz: 5.0f, attackSec: 0.0012f, pan: pans[i]);
        }

        // Sparkling glass rain tail
        AddFilteredNoiseBurst(buf, 0.02f, 0.45f, bpHz: 8400f, q: 1.8f, attackSec: 0.015f, decay: 9.5f, gain: 0.18f, rng, stereoSpread: 0.85f);

        buf.ApplyHighPass(30f);
        buf.ApplyEarlyReflections(wet: 0.24f, roomScale: 1.15f);
        buf.MasterNormalize(0.95f, drive: 1.25f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp alchemical crystal droplet shimmer for Emerald gem conversion.</summary>
    public static byte[] SynthGemDyeEmerald()
    {
        var buf = new StereoBuffer(0.32f);
        var rng = new XorRng(3011);

        // Quick liquid-crystal rising droplets (3 crisp taps)
        float[] notes = [1046.50f, 1318.51f, 1975.53f];
        float[] times = [0.00f, 0.048f, 0.096f];
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> glassDrop =
        [
            (1.00f, 1.00f, 16f),
            (2.32f, 0.38f, 26f),
            (3.86f, 0.18f, 38f)
        ];
        for (var i = 0; i < notes.Length; i++)
        {
            AddPitchDrop(buf, times[i], 0.022f, notes[i] * 0.72f, notes[i] * 1.18f, decay: 110f, gain: 0.18f, pan: (i - 1) * 0.22f);
            AddModalStrike(buf, times[i] + 0.003f, notes[i], glassDrop, gain: 0.38f, stereoDetuneHz: 3.0f, attackSec: 0.001f, pan: (i - 1) * 0.22f);
        }

        AddFilteredNoiseBurst(buf, 0.02f, 0.16f, 7600f, q: 2.5f, attackSec: 0.01f, decay: 22f, gain: 0.09f, rng, stereoSpread: 0.6f);
        buf.ApplyHighPass(140f);
        buf.ApplyEarlyReflections(wet: 0.16f, roomScale: 0.85f);
        buf.MasterNormalize(0.84f, drive: 1.08f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp chain-link rattle + heavy wrought-iron shackle bolt SNAP for Curse Lock.</summary>
    public static byte[] SynthCurseLock()
    {
        var buf = new StereoBuffer(0.32f);
        var rng = new XorRng(3121);

        ReadOnlySpan<(float Ratio, float Amp, float Decay)> chainLink =
        [
            (1.00f, 0.90f, 45f),
            (1.73f, 0.55f, 60f),
            (2.91f, 0.32f, 80f)
        ];
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> heavyBolt =
        [
            (1.00f, 0.95f, 18f),
            (1.48f, 0.62f, 24f),
            (2.27f, 0.44f, 32f),
            (3.42f, 0.26f, 44f)
        ];

        // Quick 3-link dry iron chain rattle (0ms, 18ms, 34ms)
        AddSharpImpulse(buf, 0.000f, hpHz: 2800f, gain: 0.26f, rng);
        AddModalStrike(buf, 0.001f, 1920f, chainLink, gain: 0.24f, stereoDetuneHz: 3f, attackSec: 0.0004f, pan: -0.20f);
        AddSharpImpulse(buf, 0.019f, hpHz: 3100f, gain: 0.28f, rng);
        AddModalStrike(buf, 0.020f, 2260f, chainLink, gain: 0.26f, stereoDetuneHz: 3f, attackSec: 0.0004f, pan: 0.12f);

        // Heavy wrought-iron padlock SNAP at 58ms
        AddSharpImpulse(buf, 0.058f, hpHz: 1800f, gain: 0.56f, rng);
        AddTransientCrack(buf, 0.058f, 0.016f, 2600f, q: 1.0f, gain: 0.52f, rng);
        AddPitchDrop(buf, 0.058f, 0.055f, 165f, 54f, decay: 44f, gain: 0.58f, pan: 0f, warmth: 0.22f);
        AddModalStrike(buf, 0.060f, 560f, heavyBolt, gain: 0.46f, stereoDetuneHz: 2.5f, attackSec: 0.0005f, pan: 0.06f);

        buf.ApplyHighPass(42f);
        buf.ApplyEarlyReflections(wet: 0.15f, roomScale: 0.85f);
        buf.MasterNormalize(0.88f, drive: 1.15f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp curse-seal shatter + pure silver purification bell.</summary>
    public static byte[] SynthPurifyLock()
    {
        var buf = new StereoBuffer(0.36f);
        var rng = new XorRng(3231);

        // Sharp brittle seal crack
        AddTransientCrack(buf, 0f, 0.015f, 4900f, q: 1.6f, gain: 0.44f, rng);
        AddFilteredNoiseBurst(buf, 0.004f, 0.11f, 6400f, q: 1.7f, attackSec: 0.002f, decay: 30f, gain: 0.24f, rng, stereoSpread: 0.7f);

        // Pure silver release chime (+10ms)
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> silverModes =
        [
            (1.000f, 1.00f, 10.5f),
            (1.502f, 0.42f, 15.0f),
            (2.756f, 0.32f, 22.0f)
        ];
        AddModalStrike(buf, 0.010f, 1760.0f, silverModes, gain: 0.48f, stereoDetuneHz: 3.8f, attackSec: 0.0012f, pan: -0.10f);
        AddModalStrike(buf, 0.032f, 2349.32f, silverModes, gain: 0.34f, stereoDetuneHz: 4.5f, attackSec: 0.0015f, pan: 0.12f);

        buf.ApplyHighPass(90f);
        buf.ApplyEarlyReflections(wet: 0.18f, roomScale: 0.9f);
        buf.MasterNormalize(0.86f, drive: 1.10f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp taut crossbow release: Karplus-Strong bowstring snap + wooden nut click + fast air zip.</summary>
    public static byte[] SynthHeroShoot(int variant)
    {
        var buf = new StereoBuffer(0.11f);
        var rng = new XorRng(3343 + variant * 71);
        var pitch = 1.0f + (variant - 1) * 0.045f;

        // Mechanical trigger/nut click
        AddTransientCrack(buf, 0f, 0.007f, 4100f * pitch, q: 1.5f, gain: 0.36f, rng);
        // Real Karplus-Strong plucked bowstring twang
        AddPluckedString(buf, startSec: 0.001f, durSec: 0.075f, freqHz: 215f * pitch, damping: 0.965f, brightness: 0.45f, gain: 0.56f, rng, pan: (variant - 1) * 0.10f);
        // Fast bolt air-whip
        AddSweptNoise(buf, 0.002f, 0.055f, fStart: 4600f * pitch, fEnd: 1600f * pitch, q: 1.8f, attackSec: 0.002f, decay: 48f, gain: 0.30f, rng, panStart: 0f, panEnd: 0.25f);

        buf.ApplyHighPass(75f);
        buf.ApplyEarlyReflections(wet: 0.09f, roomScale: 0.7f);
        buf.MasterNormalize(0.80f, drive: 1.15f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Ultra-tight dry tactile hitmarker thud-tick (18ms, clean &amp; non-fatiguing in hordes).</summary>
    public static byte[] SynthEnemyHit(int variant)
    {
        var buf = new StereoBuffer(0.055f);
        var rng = new XorRng(3457 + variant * 59);
        var pitch = 1.0f + (variant - 1) * 0.06f;

        AddTransientCrack(buf, 0f, 0.008f, 2900f * pitch, q: 1.5f, gain: 0.42f, rng);
        AddPitchDrop(buf, 0f, 0.028f, 220f * pitch, 82f * pitch, decay: 110f, gain: 0.54f, pan: (variant - 1) * 0.12f, warmth: 0.20f);

        buf.ApplyHighPass(55f);
        buf.ApplyEarlyReflections(wet: 0.06f, roomScale: 0.6f);
        buf.MasterNormalize(0.76f, drive: 1.12f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp mini-confirmation pop-snap for enemy kills (tactile, distinct from Match-3 bell).</summary>
    public static byte[] SynthEnemyKill(int variant)
    {
        var buf = new StereoBuffer(0.135f);
        var rng = new XorRng(3571 + variant * 47);
        var pitch = 1.0f + (variant - 1) * 0.045f;

        // Crisp dry snap + tight punch
        AddTransientCrack(buf, 0f, 0.012f, 3600f * pitch, q: 1.4f, gain: 0.46f, rng);
        AddPitchDrop(buf, 0f, 0.045f, 185f * pitch, 64f * pitch, decay: 62f, gain: 0.54f, pan: 0f, warmth: 0.24f);
        // Subtle crisp metallic confirmation tick (+6ms, short decay so it never competes with MatchClear)
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> killTick =
        [
            (1.00f, 0.85f, 38f),
            (2.74f, 0.36f, 55f)
        ];
        AddModalStrike(buf, 0.006f, 1480f * pitch, killTick, gain: 0.30f, stereoDetuneHz: 3f, attackSec: 0.0008f, pan: (variant - 1) * 0.14f);

        buf.ApplyHighPass(46f);
        buf.ApplyEarlyReflections(wet: 0.10f, roomScale: 0.75f);
        buf.MasterNormalize(0.82f, drive: 1.18f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Deep dramatic Gothic cathedral bronze ward gong + clean heavy stone impact for Sanctum damage.</summary>
    public static byte[] SynthSanctumHit()
    {
        var buf = new StereoBuffer(0.82f);
        var rng = new XorRng(3691);

        // Clean heavy stone/shield impact + deep sub shock (t=0)
        AddSharpImpulse(buf, 0f, hpHz: 1400f, gain: 0.52f, rng);
        AddTransientCrack(buf, 0f, 0.022f, 1600f, q: 0.9f, gain: 0.50f, rng);
        AddPitchDrop(buf, 0f, 0.22f, 118f, 36f, decay: 12f, gain: 0.80f, pan: 0f, warmth: 0.18f);

        // Clean, majestic deep cathedral bronze bell toll (+10ms, zero buzz!)
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> gothicBell =
        [
            (0.500f, 0.55f, 3.6f),  // Deep hum
            (1.000f, 1.00f, 4.4f),  // Prime (E3 = 164.8Hz)
            (1.200f, 0.58f, 5.8f),  // Dark minor-third tierce
            (1.500f, 0.44f, 7.2f),  // Fifth
            (2.000f, 0.36f, 9.5f),  // Octave nominal
            (2.996f, 0.18f, 15.0f)
        ];
        AddModalStrike(buf, 0.010f, 164.81f, gothicBell, gain: 0.56f, stereoDetuneHz: 1.4f, attackSec: 0.0025f, pan: 0f);

        buf.ApplyHighPass(30f);
        buf.ApplyEarlyReflections(wet: 0.24f, roomScale: 1.25f);
        buf.MasterNormalize(0.92f, drive: 1.06f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp 3-stage brass lock-tumbler ratchet ("tik-tik-CLACK!") for collector's box clasp.</summary>
    public static byte[] SynthBoxLatchTurn()
    {
        var buf = new StereoBuffer(0.24f);
        var rng = new XorRng(3797);

        ReadOnlySpan<(float Ratio, float Amp, float Decay)> brassTick =
        [
            (1.00f, 0.90f, 65f),
            (1.86f, 0.55f, 88f),
            (3.24f, 0.32f, 120f)
        ];

        // Detent 1
        AddTransientCrack(buf, 0.000f, 0.006f, 4600f, q: 1.8f, gain: 0.34f, rng);
        AddModalStrike(buf, 0.000f, 2150f, brassTick, gain: 0.32f, stereoDetuneHz: 2f, attackSec: 0.0004f, pan: -0.10f);
        // Detent 2
        AddTransientCrack(buf, 0.056f, 0.006f, 5100f, q: 1.8f, gain: 0.38f, rng);
        AddModalStrike(buf, 0.056f, 2480f, brassTick, gain: 0.36f, stereoDetuneHz: 2f, attackSec: 0.0004f, pan: 0.05f);
        // Final bolt release CLACK
        AddTransientCrack(buf, 0.118f, 0.011f, 3400f, q: 1.4f, gain: 0.52f, rng);
        AddPitchDrop(buf, 0.118f, 0.025f, 420f, 180f, decay: 110f, gain: 0.34f, pan: 0f);
        AddModalStrike(buf, 0.119f, 1680f, brassTick, gain: 0.48f, stereoDetuneHz: 3f, attackSec: 0.0005f, pan: 0.12f);

        buf.ApplyHighPass(85f);
        buf.ApplyEarlyReflections(wet: 0.12f, roomScale: 0.75f);
        buf.MasterNormalize(0.84f, drive: 1.12f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Warm hinged walnut chest opening (soft wood lift + brass hinge sweep + gentle stop).</summary>
    public static byte[] SynthBoxOpen()
    {
        var buf = new StereoBuffer(0.36f);
        var rng = new XorRng(3889);

        // Initial wood unseal pop
        AddPitchDrop(buf, 0f, 0.045f, 195f, 92f, decay: 58f, gain: 0.46f, pan: 0f);
        // Smooth rising air/wood sweep as lid swings open
        AddSweptNoise(buf, 0.01f, 0.28f, fStart: 380f, fEnd: 1450f, q: 1.4f, attackSec: 0.04f, decay: 9.5f, gain: 0.42f, rng, panStart: -0.25f, panEnd: 0.25f);
        // Subtle brass hinge stop tap at end
        AddTransientCrack(buf, 0.21f, 0.010f, 2200f, q: 1.6f, gain: 0.22f, rng);

        buf.ApplyHighPass(48f);
        buf.ApplyEarlyReflections(wet: 0.16f, roomScale: 0.9f);
        buf.MasterNormalize(0.84f, drive: 1.08f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Solid walnut lid thud + crisp brass latch click.</summary>
    public static byte[] SynthBoxClose()
    {
        var buf = new StereoBuffer(0.26f);
        var rng = new XorRng(3967);

        // Quick downward air whoosh before impact
        AddSweptNoise(buf, 0f, 0.065f, fStart: 1200f, fEnd: 320f, q: 1.2f, attackSec: 0.015f, decay: 32f, gain: 0.28f, rng, panStart: 0.15f, panEnd: -0.15f);
        // Heavy walnut box lid thump at 48ms
        AddTransientCrack(buf, 0.048f, 0.014f, 1400f, q: 1.1f, gain: 0.45f, rng);
        AddPitchDrop(buf, 0.048f, 0.095f, 165f, 52f, decay: 30f, gain: 0.78f, pan: 0f, warmth: 0.30f);
        // Crisp brass clasp catch at 78ms
        AddTransientCrack(buf, 0.078f, 0.008f, 4200f, q: 1.8f, gain: 0.32f, rng);

        buf.ApplyHighPass(38f);
        buf.ApplyEarlyReflections(wet: 0.16f, roomScale: 0.9f);
        buf.MasterNormalize(0.88f, drive: 1.18f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp authentic heavy gold-coin clink + micro-settle bounce for Black Market purchases.</summary>
    public static byte[] SynthShopBuy()
    {
        var buf = new StereoBuffer(0.32f);
        var rng = new XorRng(4073);

        ReadOnlySpan<(float Ratio, float Amp, float Decay)> coinModes =
        [
            (1.000f, 1.00f, 14.5f),
            (1.525f, 0.52f, 18.5f),
            (2.265f, 0.36f, 24.0f),
            (3.110f, 0.20f, 34.0f)
        ];
        // Coin 1 impact + warm brassy gold ring
        AddSharpImpulse(buf, 0f, hpHz: 3400f, gain: 0.38f, rng);
        AddPitchDrop(buf, 0f, 0.015f, 480f, 220f, decay: 160f, gain: 0.20f, pan: -0.15f);
        AddModalStrike(buf, 0.001f, 2680f, coinModes, gain: 0.46f, stereoDetuneHz: 4.5f, attackSec: 0.0004f, pan: -0.18f);
        // Coin 2 (+46ms, brighter gold clink)
        AddSharpImpulse(buf, 0.046f, hpHz: 3800f, gain: 0.42f, rng);
        AddModalStrike(buf, 0.047f, 3360f, coinModes, gain: 0.52f, stereoDetuneHz: 5.5f, attackSec: 0.0004f, pan: 0.18f);
        // Tiny coin settle bounce (+98ms)
        AddSharpImpulse(buf, 0.098f, hpHz: 4200f, gain: 0.20f, rng);
        AddModalStrike(buf, 0.099f, 3680f, coinModes, gain: 0.22f, stereoDetuneHz: 4.0f, attackSec: 0.0004f, pan: 0.08f);

        buf.ApplyHighPass(160f);
        buf.ApplyEarlyReflections(wet: 0.14f, roomScale: 0.8f);
        buf.MasterNormalize(0.84f, drive: 1.08f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Visceral Blood-Moon Forge evolution: heavy hammer-on-anvil ring + steam quench hiss + golden bloom.</summary>
    public static byte[] SynthShopEvolve()
    {
        var buf = new StereoBuffer(0.82f);
        var rng = new XorRng(4177);

        // Heavy blacksmith hammer impact + deep chest punch
        AddSharpImpulse(buf, 0f, hpHz: 2000f, gain: 0.62f, rng);
        AddTransientCrack(buf, 0f, 0.020f, 3400f, q: 1.1f, gain: 0.56f, rng);
        AddPitchDrop(buf, 0f, 0.20f, 145f, 38f, decay: 14f, gain: 0.78f, pan: 0f, warmth: 0.28f);

        // Pure steel anvil fundamental + shimmering harmonic fifth (+4ms & +55ms)
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> anvilSteel =
        [
            (1.000f, 1.00f, 5.2f),
            (1.500f, 0.48f, 8.2f),
            (2.756f, 0.42f, 13.0f),
            (4.080f, 0.20f, 22.0f)
        ];
        AddModalStrike(buf, 0.003f, 880.00f, anvilSteel, gain: 0.52f, stereoDetuneHz: 3.5f, attackSec: 0.0006f, pan: -0.14f);
        AddModalStrike(buf, 0.056f, 1318.51f, anvilSteel, gain: 0.44f, stereoDetuneHz: 4.5f, attackSec: 0.0008f, pan: 0.16f);
        AddModalStrike(buf, 0.105f, 1760.00f, anvilSteel, gain: 0.36f, stereoDetuneHz: 5.5f, attackSec: 0.0010f, pan: 0f);

        // Realistic hot-steel forge quench steam hiss (+75ms)
        AddSweptNoise(buf, 0.075f, 0.42f, fStart: 5800f, fEnd: 2400f, q: 0.95f, attackSec: 0.025f, decay: 7.5f, gain: 0.30f, rng, panStart: -0.35f, panEnd: 0.35f);

        buf.ApplyHighPass(32f);
        buf.ApplyEarlyReflections(wet: 0.22f, roomScale: 1.15f);
        buf.MasterNormalize(0.92f, drive: 1.14f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Ultra-crisp 18ms dry mechanical brass/wood detent tick (zero electronic beep).</summary>
    public static byte[] SynthUiClick(int variant)
    {
        var buf = new StereoBuffer(0.036f);
        var rng = new XorRng(4289 + variant * 37);
        var pitch = 1.0f + (variant - 1) * 0.04f;

        AddTransientCrack(buf, 0f, 0.005f, 3800f * pitch, q: 1.6f, gain: 0.42f, rng);
        AddPitchDrop(buf, 0f, 0.012f, 680f * pitch, 290f * pitch, decay: 220f, gain: 0.36f, pan: 0f);

        buf.ApplyHighPass(140f);
        buf.MasterNormalize(0.72f, drive: 1.05f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Natural heavy velvet cloth sweep (sculpted stereo airflow, zero sine hum).</summary>
    public static byte[] SynthClothLift()
    {
        var buf = new StereoBuffer(0.68f);
        var rng = new XorRng(4391);

        // Low body fabric billow
        AddSweptNoise(buf, 0f, 0.64f, fStart: 220f, fEnd: 680f, q: 0.9f, attackSec: 0.16f, decay: 4.2f, gain: 0.56f, rng, panStart: -0.35f, panEnd: 0.35f);
        // Mid-high velvet silk rustle shimmer
        AddSweptNoise(buf, 0.04f, 0.56f, fStart: 1400f, fEnd: 2900f, q: 1.4f, attackSec: 0.14f, decay: 5.0f, gain: 0.26f, rng, panStart: 0.25f, panEnd: -0.25f);

        buf.ApplyHighPass(55f);
        buf.ApplyEarlyReflections(wet: 0.16f, roomScale: 1.0f);
        buf.MasterNormalize(0.84f, drive: 1.05f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Crisp parchment page turn / scroll rustle (2 micro-variants).</summary>
    public static byte[] SynthPaperRustle(int variant)
    {
        var buf = new StereoBuffer(0.22f);
        var rng = new XorRng(4493 + variant * 61);
        var pitch = 1.0f + (variant - 0.5f) * 0.08f;

        AddSweptNoise(buf, 0f, 0.19f, fStart: 2400f * pitch, fEnd: 4600f * pitch, q: 1.5f, attackSec: 0.018f, decay: 15f, gain: 0.44f, rng, panStart: -0.25f, panEnd: 0.25f);
        AddFilteredNoiseBurst(buf, 0.035f, 0.12f, bpHz: 6200f * pitch, q: 1.8f, attackSec: 0.008f, decay: 24f, gain: 0.24f, rng, stereoSpread: 0.6f);

        buf.ApplyHighPass(320f);
        buf.ApplyEarlyReflections(wet: 0.10f, roomScale: 0.75f);
        buf.MasterNormalize(0.76f, drive: 1.05f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Precision brass orrery gear detent click + subtle lunar bronze resonance.</summary>
    public static byte[] SynthAstrolabeTurn()
    {
        var buf = new StereoBuffer(0.22f);
        var rng = new XorRng(4597);

        // Crisp brass gear notch click
        AddTransientCrack(buf, 0f, 0.007f, 4400f, q: 1.8f, gain: 0.42f, rng);
        AddPitchDrop(buf, 0f, 0.018f, 520f, 240f, decay: 140f, gain: 0.28f, pan: -0.06f);
        // Subtle antique-brass resonance ring (+4ms)
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> brassRing =
        [
            (1.000f, 0.90f, 16f),
            (1.505f, 0.42f, 22f),
            (2.752f, 0.30f, 30f)
        ];
        AddModalStrike(buf, 0.004f, 1568f, brassRing, gain: 0.34f, stereoDetuneHz: 3.0f, attackSec: 0.0008f, pan: 0.08f);

        buf.ApplyHighPass(110f);
        buf.ApplyEarlyReflections(wet: 0.14f, roomScale: 0.85f);
        buf.MasterNormalize(0.82f, drive: 1.08f);
        return buf.ToPcm16Stereo();
    }

    /// <summary>Brass candle snuffer cap drop + short breathy steam hiss.</summary>
    public static byte[] SynthCandleSnuff()
    {
        var buf = new StereoBuffer(0.32f);
        var rng = new XorRng(4703);

        // Soft brass bell-cap placement "tink"
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> capModes =
        [
            (1.00f, 0.85f, 36f),
            (2.18f, 0.40f, 52f)
        ];
        AddModalStrike(buf, 0f, 1920f, capModes, gain: 0.24f, stereoDetuneHz: 2.5f, attackSec: 0.001f, pan: -0.08f);
        // Gentle extinguishing steam/smoke hiss (+18ms)
        AddSweptNoise(buf, 0.018f, 0.26f, fStart: 5200f, fEnd: 2100f, q: 1.3f, attackSec: 0.012f, decay: 11.5f, gain: 0.48f, rng, panStart: 0.05f, panEnd: -0.05f);

        buf.ApplyHighPass(180f);
        buf.ApplyEarlyReflections(wet: 0.12f, roomScale: 0.8f);
        buf.MasterNormalize(0.78f, drive: 1.05f);
        return buf.ToPcm16Stereo();
    }

    // -------------------------------------------------------------------------
    // Physical-Modeling DSP Primitives
    // -------------------------------------------------------------------------

    /// <summary>Adds a razor-sharp 2.5ms high-passed micro-impulse for visceral physical contact snap.</summary>
    private static void AddSharpImpulse(StereoBuffer buf, float startSec, float hpHz, float gain, XorRng rng)
    {
        var startIdx = (int)(startSec * SampleRate);
        var len = Math.Max(8, (int)(0.0032f * SampleRate));
        var endIdx = Math.Min(buf.Frames, startIdx + len);
        if (startIdx >= endIdx)
            return;

        var hpL = Biquad.HighPass(hpHz, 0.707f);
        var hpR = Biquad.HighPass(hpHz * 1.04f, 0.707f);
        for (var i = startIdx; i < endIdx; i++)
        {
            var t = (i - startIdx) / (float)SampleRate;
            var env = MathF.Exp(-t * 1450f);
            var sL = hpL.Process(rng.NextSigned() * env) * gain;
            var sR = hpR.Process(rng.NextSigned() * env) * gain;
            buf.Left[i] += sL;
            buf.Right[i] += sR;
        }
    }

    private static void AddTransientCrack(
        StereoBuffer buf,
        float startSec,
        float durSec,
        float bpHz,
        float q,
        float gain,
        XorRng rng)
    {
        var startIdx = (int)(startSec * SampleRate);
        var len = Math.Max(1, (int)(durSec * SampleRate));
        var endIdx = Math.Min(buf.Frames, startIdx + len);
        if (startIdx >= endIdx)
            return;

        var fL = Biquad.BandPass(bpHz, q);
        var fR = Biquad.BandPass(bpHz * 1.03f, q);
        var decay = 6.0f / MathF.Max(0.004f, durSec);

        for (var i = startIdx; i < endIdx; i++)
        {
            var t = (i - startIdx) / (float)SampleRate;
            var env = MathF.Min(1f, t / 0.0005f) * MathF.Exp(-t * decay);
            var nL = rng.NextSigned();
            var nR = nL * 0.65f + rng.NextSigned() * 0.35f;
            buf.Left[i] += fL.Process(nL) * env * gain;
            buf.Right[i] += fR.Process(nR) * env * gain;
        }
    }

    private static void AddPitchDrop(
        StereoBuffer buf,
        float startSec,
        float durSec,
        float fStart,
        float fEnd,
        float decay,
        float gain,
        float pan,
        float warmth = 0f)
    {
        var startIdx = (int)(startSec * SampleRate);
        var len = Math.Max(1, (int)(durSec * SampleRate));
        var endIdx = Math.Min(buf.Frames, startIdx + len);
        if (startIdx >= endIdx)
            return;

        var (gL, gR) = PanGains(pan, gain);
        var phase = 0f;
        var ratio = MathF.Max(0.01f, fEnd / MathF.Max(1f, fStart));

        for (var i = startIdx; i < endIdx; i++)
        {
            var t = (i - startIdx) / (float)SampleRate;
            var u = t / MathF.Max(0.001f, durSec);
            // Exponential pitch drop sounds physical & punchy (unlike linear arcade sweeps!)
            var freq = fStart * MathF.Pow(ratio, MathF.Pow(u, 0.55f));
            phase += MathF.Tau * freq / SampleRate;
            var env = MathF.Min(1f, t / 0.0012f) * MathF.Exp(-t * decay);
            var s = MathF.Sin(phase);
            if (warmth > 0f)
                s = MathF.Tanh(s * (1f + warmth * 2.2f)) / MathF.Tanh(1f + warmth * 2.2f);
            s *= env;
            buf.Left[i] += s * gL;
            buf.Right[i] += s * gR;
        }
    }

    private static void AddModalStrike(
        StereoBuffer buf,
        float startSec,
        float baseFreq,
        ReadOnlySpan<(float Ratio, float Amp, float Decay)> modes,
        float gain,
        float stereoDetuneHz,
        float attackSec,
        float pan)
    {
        var startIdx = (int)(startSec * SampleRate);
        if (startIdx >= buf.Frames)
            return;

        var (gL, gR) = PanGains(pan, gain);
        var norm = 0f;
        for (var m = 0; m < modes.Length; m++)
            norm += modes[m].Amp;
        if (norm <= 0f)
            return;
        var invNorm = 1f / norm;

        for (var m = 0; m < modes.Length; m++)
        {
            var (ratio, amp, decay) = modes[m];
            var freq = baseFreq * ratio;
            if (freq >= SampleRate * 0.45f)
                continue;

            var detune = (m % 2 == 0 ? 1f : -1f) * stereoDetuneHz * (0.5f + 0.25f * m);
            var wL = MathF.Tau * (freq - detune * 0.5f) / SampleRate;
            var wR = MathF.Tau * (freq + detune * 0.5f) / SampleRate;
            var a = amp * invNorm;
            var phaseShift = m * 0.618f;

            // Stop early once mode drops below -72 dB
            var modeMaxFrames = (int)((8.5f / MathF.Max(1f, decay)) * SampleRate);
            var endIdx = Math.Min(buf.Frames, startIdx + modeMaxFrames);

            for (var i = startIdx; i < endIdx; i++)
            {
                var n = i - startIdx;
                var t = n / (float)SampleRate;
                var env = (t < attackSec ? t / MathF.Max(0.0002f, attackSec) : 1f) * MathF.Exp(-t * decay);
                var sL = MathF.Sin(wL * n + phaseShift) * env * a;
                var sR = MathF.Sin(wR * n + phaseShift) * env * a;
                buf.Left[i] += sL * gL;
                buf.Right[i] += sR * gR;
            }
        }
    }

    private static void AddPluckedString(
        StereoBuffer buf,
        float startSec,
        float durSec,
        float freqHz,
        float damping,
        float brightness,
        float gain,
        XorRng rng,
        float pan)
    {
        var startIdx = (int)(startSec * SampleRate);
        var len = Math.Max(1, (int)(durSec * SampleRate));
        var endIdx = Math.Min(buf.Frames, startIdx + len);
        if (startIdx >= endIdx)
            return;

        var period = Math.Clamp((int)MathF.Round(SampleRate / MathF.Max(40f, freqHz)), 16, 2048);
        var delayLine = new float[period];
        var lp = 0f;
        for (var k = 0; k < period; k++)
        {
            var raw = rng.NextSigned();
            lp += (raw - lp) * Math.Clamp(brightness, 0.1f, 0.95f);
            delayLine[k] = lp;
        }

        var (gL, gR) = PanGains(pan, gain);
        var ptr = 0;
        var envDecay = 4.5f / MathF.Max(0.02f, durSec);
        for (var i = startIdx; i < endIdx; i++)
        {
            var next = (ptr + 1) % period;
            var sample = delayLine[ptr];
            delayLine[ptr] = 0.5f * (sample + delayLine[next]) * damping;
            ptr = next;

            var t = (i - startIdx) / (float)SampleRate;
            var env = MathF.Exp(-t * envDecay);
            buf.Left[i] += sample * env * gL;
            buf.Right[i] += sample * env * gR;
        }
    }

    private static void AddFilteredNoiseBurst(
        StereoBuffer buf,
        float startSec,
        float durSec,
        float bpHz,
        float q,
        float attackSec,
        float decay,
        float gain,
        XorRng rng,
        float stereoSpread)
    {
        var startIdx = (int)(startSec * SampleRate);
        var len = Math.Max(1, (int)(durSec * SampleRate));
        var endIdx = Math.Min(buf.Frames, startIdx + len);
        if (startIdx >= endIdx)
            return;

        var fL = Biquad.BandPass(bpHz, q);
        var fR = Biquad.BandPass(bpHz * 1.02f, q);
        var decorr = Math.Clamp(stereoSpread, 0f, 1f);

        for (var i = startIdx; i < endIdx; i++)
        {
            var t = (i - startIdx) / (float)SampleRate;
            var env = MathF.Min(1f, t / MathF.Max(0.0005f, attackSec)) * MathF.Exp(-t * decay);
            var nL = rng.NextSigned();
            var nR = nL * (1f - decorr) + rng.NextSigned() * decorr;
            buf.Left[i] += fL.Process(nL) * env * gain;
            buf.Right[i] += fR.Process(nR) * env * gain;
        }
    }

    private static void AddSweptNoise(
        StereoBuffer buf,
        float startSec,
        float durSec,
        float fStart,
        float fEnd,
        float q,
        float attackSec,
        float decay,
        float gain,
        XorRng rng,
        float panStart,
        float panEnd)
    {
        var startIdx = (int)(startSec * SampleRate);
        var len = Math.Max(1, (int)(durSec * SampleRate));
        var endIdx = Math.Min(buf.Frames, startIdx + len);
        if (startIdx >= endIdx)
            return;

        var fL = Biquad.BandPass(fStart, q);
        var fR = Biquad.BandPass(fStart, q);
        var ratio = MathF.Max(0.05f, fEnd / MathF.Max(20f, fStart));

        for (var i = startIdx; i < endIdx; i++)
        {
            var n = i - startIdx;
            var t = n / (float)SampleRate;
            var u = t / MathF.Max(0.001f, durSec);
            if ((n & 31) == 0)
            {
                var fc = Math.Clamp(fStart * MathF.Pow(ratio, u), 40f, SampleRate * 0.42f);
                fL.SetBandPass(fc, q);
                fR.SetBandPass(Math.Min(fc * 1.025f, SampleRate * 0.42f), q);
            }

            var env = MathF.Min(1f, t / MathF.Max(0.0008f, attackSec)) * MathF.Exp(-t * decay) * (1f - u * u * 0.25f);
            var pan = panStart + (panEnd - panStart) * u;
            var (gL, gR) = PanGains(pan, gain * env);
            var sL = fL.Process(rng.NextSigned());
            var sR = fR.Process(rng.NextSigned());
            buf.Left[i] += sL * gL;
            buf.Right[i] += sR * gR;
        }
    }

    private static (float L, float R) PanGains(float pan, float gain)
    {
        var p = Math.Clamp(pan, -1f, 1f);
        var angle = (p + 1f) * 0.25f * MathF.PI;
        return (MathF.Cos(angle) * gain, MathF.Sin(angle) * gain);
    }

    private sealed class StereoBuffer
    {
        public readonly float[] Left;
        public readonly float[] Right;
        public int Frames => Left.Length;

        public StereoBuffer(float durationSec)
        {
            var frames = Math.Max(64, (int)MathF.Ceiling(durationSec * SampleRate));
            Left = new float[frames];
            Right = new float[frames];
        }

        public void ApplyHighPass(float cutoffHz)
        {
            var hpL = Biquad.HighPass(cutoffHz, 0.707f);
            var hpR = Biquad.HighPass(cutoffHz, 0.707f);
            for (var i = 0; i < Frames; i++)
            {
                Left[i] = hpL.Process(Left[i]);
                Right[i] = hpR.Process(Right[i]);
            }
        }

        /// <summary>Subtle oak-and-stone study early reflections for acoustic realism (never hollow or cavernous).</summary>
        public void ApplyEarlyReflections(float wet, float roomScale)
        {
            if (wet <= 0.001f)
                return;

            ReadOnlySpan<(int DelaySamples, float GainL, float GainR)> taps =
            [
                ((int)(0.0085f * roomScale * SampleRate), 0.34f, 0.16f),
                ((int)(0.0145f * roomScale * SampleRate), 0.14f, 0.30f),
                ((int)(0.0225f * roomScale * SampleRate), 0.22f, 0.18f),
                ((int)(0.0315f * roomScale * SampleRate), 0.12f, 0.19f)
            ];

            var wetL = new float[Frames];
            var wetR = new float[Frames];
            foreach (var (delay, gL, gR) in taps)
            {
                if (delay <= 0 || delay >= Frames)
                    continue;
                for (var i = delay; i < Frames; i++)
                {
                    wetL[i] += Left[i - delay] * gL + Right[i - delay] * (gL * 0.35f);
                    wetR[i] += Right[i - delay] * gR + Left[i - delay] * (gR * 0.35f);
                }
            }

            // Damp reflections gently at 4.2 kHz like wood & velvet surfaces
            var dampL = Biquad.LowPass(4200f, 0.707f);
            var dampR = Biquad.LowPass(4200f, 0.707f);
            for (var i = 0; i < Frames; i++)
            {
                Left[i] += dampL.Process(wetL[i]) * wet;
                Right[i] += dampR.Process(wetR[i]) * wet;
            }
        }

        public void MasterNormalize(float targetPeak, float drive)
        {
            // Micro fade-out on final 4ms to guarantee zero end-of-buffer clicks
            var fadeFrames = Math.Min(Frames / 4, (int)(0.004f * SampleRate));
            for (var k = 0; k < fadeFrames; k++)
            {
                var g = k / (float)fadeFrames;
                var idx = Frames - 1 - k;
                Left[idx] *= g;
                Right[idx] *= g;
            }

            var peak = 0f;
            for (var i = 0; i < Frames; i++)
            {
                peak = MathF.Max(peak, MathF.Max(MathF.Abs(Left[i]), MathF.Abs(Right[i])));
            }

            if (peak < 1e-6f)
                return;

            var scale = (targetPeak / peak) * drive;
            var invDrive = 1f / MathF.Tanh(drive);
            for (var i = 0; i < Frames; i++)
            {
                Left[i] = Math.Clamp(MathF.Tanh(Left[i] * scale) * invDrive * targetPeak, -0.96f, 0.96f);
                Right[i] = Math.Clamp(MathF.Tanh(Right[i] * scale) * invDrive * targetPeak, -0.96f, 0.96f);
            }
        }

        public byte[] ToPcm16Stereo()
        {
            var data = new byte[Frames * 4];
            for (var i = 0; i < Frames; i++)
            {
                var l = (short)(Math.Clamp(Left[i], -0.96f, 0.96f) * 32767f);
                var r = (short)(Math.Clamp(Right[i], -0.96f, 0.96f) * 32767f);
                var o = i * 4;
                data[o] = (byte)(l & 0xFF);
                data[o + 1] = (byte)((l >> 8) & 0xFF);
                data[o + 2] = (byte)(r & 0xFF);
                data[o + 3] = (byte)((r >> 8) & 0xFF);
            }

            return data;
        }
    }

    private struct Biquad
    {
        private float _b0, _b1, _b2, _a1, _a2;
        private float _z1, _z2;

        public static Biquad LowPass(float freqHz, float q)
        {
            var b = new Biquad();
            b.SetLowPass(freqHz, q);
            return b;
        }

        public static Biquad HighPass(float freqHz, float q)
        {
            var b = new Biquad();
            b.SetHighPass(freqHz, q);
            return b;
        }

        public static Biquad BandPass(float freqHz, float q)
        {
            var b = new Biquad();
            b.SetBandPass(freqHz, q);
            return b;
        }

        public void SetLowPass(float freqHz, float q)
        {
            var w0 = MathF.Tau * Math.Clamp(freqHz, 20f, SampleRate * 0.45f) / SampleRate;
            var cos = MathF.Cos(w0);
            var alpha = MathF.Sin(w0) / (2f * MathF.Max(0.1f, q));
            var a0 = 1f + alpha;
            _b0 = (1f - cos) * 0.5f / a0;
            _b1 = (1f - cos) / a0;
            _b2 = (1f - cos) * 0.5f / a0;
            _a1 = (-2f * cos) / a0;
            _a2 = (1f - alpha) / a0;
        }

        public void SetHighPass(float freqHz, float q)
        {
            var w0 = MathF.Tau * Math.Clamp(freqHz, 15f, SampleRate * 0.45f) / SampleRate;
            var cos = MathF.Cos(w0);
            var alpha = MathF.Sin(w0) / (2f * MathF.Max(0.1f, q));
            var a0 = 1f + alpha;
            _b0 = (1f + cos) * 0.5f / a0;
            _b1 = -(1f + cos) / a0;
            _b2 = (1f + cos) * 0.5f / a0;
            _a1 = (-2f * cos) / a0;
            _a2 = (1f - alpha) / a0;
        }

        public void SetBandPass(float freqHz, float q)
        {
            var w0 = MathF.Tau * Math.Clamp(freqHz, 20f, SampleRate * 0.45f) / SampleRate;
            var cos = MathF.Cos(w0);
            var alpha = MathF.Sin(w0) / (2f * MathF.Max(0.1f, q));
            var a0 = 1f + alpha;
            _b0 = alpha / a0;
            _b1 = 0f;
            _b2 = -alpha / a0;
            _a1 = (-2f * cos) / a0;
            _a2 = (1f - alpha) / a0;
        }

        public float Process(float x)
        {
            var y = _b0 * x + _z1;
            _z1 = _b1 * x - _a1 * y + _z2;
            _z2 = _b2 * x - _a2 * y;
            return y;
        }
    }

    private sealed class XorRng
    {
        private uint _state;

        public XorRng(int seed)
        {
            _state = (uint)(seed == 0 ? 0x6D2B79F5 : seed);
        }

        public float NextSigned()
        {
            var x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return (x / (float)uint.MaxValue) * 2f - 1f;
        }
    }
}
