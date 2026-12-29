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
///     Stereo 44.1 kHz physical-modeling &amp; layered-foley audio manager for Match3Demo.
///     Provides 16-channel smart voice pooling, multi-variant round-robin playback, dedicated
///     8-tier Battlefield-inspired combo escalation, per-SFX cooldown throttling, and master
///     bus peak limiting so high-combo cascades and dense battles stay crisp and punchy.
/// </summary>
public partial class Match3AudioManager : Node
{
    private const int _poolSize = 16;

    private static Match3AudioManager? _instance;

    private readonly Dictionary<Match3Sfx, SfxEntry> _bank = [];
    private readonly AudioStreamWav[][] _comboTiers = new AudioStreamWav[Match3SoundSynth.ComboTierCount][];
    private readonly Dictionary<Match3Sfx, double> _lastPlayedTime = [];
    private readonly Dictionary<Match3Sfx, int> _variantCursor = [];
    private readonly AudioStreamPlayer[] _pool = new AudioStreamPlayer[_poolSize];
    private AudioStreamPlayer? _bgmPlayer;
    private int _nextStealChannel;
    private int _comboVariantCursor;
    private double _lastComboTime;
    private static bool _isMuted;
    private static bool _isBgmMuted;

    /// <summary>Whether all game audio (SFX + BGM) is currently muted.</summary>
    public static bool IsMuted
    {
        get => _isMuted;
        set
        {
            _isMuted = value;
            SyncBgmPlayback();
        }
    }

    /// <summary>Whether the procedural ambient BGM loop is independently muted.</summary>
    public static bool IsBgmMuted
    {
        get => _isBgmMuted;
        set
        {
            _isBgmMuted = value;
            SyncBgmPlayback();
        }
    }

    /// <inheritdoc />
    public override void _Ready()
    {
        _instance = this;
        if (DisplayServer.GetName() == "headless")
            return;

        EnsureMasterLimiter();

        for (var i = 0; i < _poolSize; i++)
        {
            var p = new AudioStreamPlayer { Name = $"SfxChannel_{i}" };
            AddChild(p);
            _pool[i] = p;
        }

        var bgmStream = MakeLoopingAmbientWav(Match3SoundSynth.SynthGothicAmbientLoop());
        _bgmPlayer = new AudioStreamPlayer
        {
            Name = "GothicBgmLoop",
            Stream = bgmStream,
            VolumeDb = -16.5f
        };
        AddChild(_bgmPlayer);

        BuildSoundBank();
        if (!OS.HasFeature("web"))
            SyncBgmPlayback();
    }

    /// <inheritdoc />
    public override void _Input(InputEvent @event)
    {
        // On WebAssembly, browsers block audio until the first user gesture; start BGM smoothly on first click/key.
        if (@event is InputEventMouseButton { Pressed: true } or InputEventKey { Pressed: true })
            SyncBgmPlayback();
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        if (ReferenceEquals(_instance, this))
            _instance = null;
        _bgmPlayer = null;
        _bank.Clear();
        Array.Clear(_comboTiers);
    }

    /// <summary>Plays <paramref name="sfx" /> with optional pitch multiplier, respecting mute and cooldown throttling.</summary>
    public static void Play(Match3Sfx sfx, float pitchScale = 1.0f)
    {
        if (IsMuted || _instance is null || !GodotObject.IsInstanceValid(_instance))
            return;
        SyncBgmPlayback();
        _instance.PlayInternal(sfx, pitchScale);
    }

    /// <summary>
    ///     Plays a dedicated combo-escalating Match-3 clear impact + Battlefield-style silver-crystal
    ///     confirmation ring scaled by <paramref name="combo" /> and <paramref name="clearedCount" />.
    /// </summary>
    public static void PlayMatchCombo(int combo, int clearedCount = 3)
    {
        if (IsMuted || _instance is null || !GodotObject.IsInstanceValid(_instance))
            return;
        SyncBgmPlayback();
        _instance.PlayMatchComboInternal(combo, clearedCount);
    }

    private static void SyncBgmPlayback()
    {
        var player = _instance?._bgmPlayer;
        if (player is null || !GodotObject.IsInstanceValid(player))
            return;

        if (_isMuted || _isBgmMuted)
        {
            if (player.Playing)
                player.Stop();
        }
        else if (!player.Playing)
        {
            player.Play();
        }
    }

    private void PlayInternal(Match3Sfx sfx, float pitchScale)
    {
        if (!_bank.TryGetValue(sfx, out var entry) || entry.Streams.Length == 0)
            return;

        var now = Time.GetTicksMsec() * 0.001;
        if (_lastPlayedTime.TryGetValue(sfx, out var last) && (now - last) < entry.CooldownSec)
            return;
        _lastPlayedTime[sfx] = now;

        var cursor = _variantCursor.TryGetValue(sfx, out var cur) ? cur : 0;
        var stream = entry.Streams[cursor % entry.Streams.Length];
        _variantCursor[sfx] = cursor + 1;

        var player = AcquireChannel();
        if (player is null)
            return;

        player.Stream = stream;
        player.VolumeDb = entry.VolumeDb;
        player.PitchScale = Mathf.Clamp(pitchScale, 0.55f, 2.2f);
        player.Play();
    }

    private void PlayMatchComboInternal(int combo, int clearedCount)
    {
        var now = Time.GetTicksMsec() * 0.001;
        if ((now - _lastComboTime) < 0.055)
            return;
        _lastComboTime = now;

        var tier = Math.Clamp(combo - 1, 0, _comboTiers.Length - 1);
        var variants = _comboTiers[tier];
        if (variants is null || variants.Length == 0)
            return;

        var stream = variants[_comboVariantCursor++ % variants.Length];
        var player = AcquireChannel();
        if (player is null)
            return;

        // Larger clears (4+, 6+, 9+ gems) gain crisp presence boost while staying well under limiter ceiling
        var sizeBoostDb = clearedCount >= 9 ? 2.0f : clearedCount >= 6 ? 1.2f : clearedCount >= 4 ? 0.6f : 0f;
        player.Stream = stream;
        player.VolumeDb = -6.5f + sizeBoostDb;
        player.PitchScale = 1.0f;
        player.Play();
    }

    private AudioStreamPlayer? AcquireChannel()
    {
        // Prefer an idle channel so active combo bells and explosions never get truncated early
        for (var i = 0; i < _poolSize; i++)
        {
            var idx = (_nextStealChannel + i) % _poolSize;
            var candidate = _pool[idx];
            if (candidate is not null && GodotObject.IsInstanceValid(candidate) && !candidate.Playing)
            {
                _nextStealChannel = (idx + 1) % _poolSize;
                return candidate;
            }
        }

        var stolen = _pool[_nextStealChannel];
        _nextStealChannel = (_nextStealChannel + 1) % _poolSize;
        return stolen is not null && GodotObject.IsInstanceValid(stolen) ? stolen : null;
    }

    private static void EnsureMasterLimiter()
    {
        var masterIdx = AudioServer.GetBusIndex("Master");
        if (masterIdx < 0)
            return;

        var count = AudioServer.GetBusEffectCount(masterIdx);
        for (var i = 0; i < count; i++)
        {
            if (AudioServer.GetBusEffect(masterIdx, i) is AudioEffectHardLimiter)
                return;
        }

        AudioServer.AddBusEffect(masterIdx, new AudioEffectHardLimiter
        {
            CeilingDb = -0.5f,
            Release = 0.08f
        });
    }

    private void BuildSoundBank()
    {
        for (var tier = 0; tier < _comboTiers.Length; tier++)
        {
            _comboTiers[tier] =
            [
                MakeStereoWav(Match3SoundSynth.SynthMatchClearCombo(tier, 0)),
                MakeStereoWav(Match3SoundSynth.SynthMatchClearCombo(tier, 1))
            ];
        }

        _bank[Match3Sfx.TileSelect] = new(
            [MakeStereoWav(Match3SoundSynth.SynthTileSelect(0)), MakeStereoWav(Match3SoundSynth.SynthTileSelect(1)), MakeStereoWav(Match3SoundSynth.SynthTileSelect(2))],
            -12.5f, 0.04);
        _bank[Match3Sfx.TileSwap] = new(
            [MakeStereoWav(Match3SoundSynth.SynthTileSwap(0)), MakeStereoWav(Match3SoundSynth.SynthTileSwap(1)), MakeStereoWav(Match3SoundSynth.SynthTileSwap(2))],
            -11.5f, 0.055);
        _bank[Match3Sfx.TileRevert] = new([MakeStereoWav(Match3SoundSynth.SynthTileRevert())], -10.5f, 0.08);
        _bank[Match3Sfx.TileDrop] = new(
            [MakeStereoWav(Match3SoundSynth.SynthTileDrop(0)), MakeStereoWav(Match3SoundSynth.SynthTileDrop(1)), MakeStereoWav(Match3SoundSynth.SynthTileDrop(2))],
            -16.0f, 0.065);
        _bank[Match3Sfx.MatchClear] = new(_comboTiers[0], -6.5f, 0.055);
        _bank[Match3Sfx.SpecialForge] = new([MakeStereoWav(Match3SoundSynth.SynthSpecialForge())], -7.0f, 0.085);
        _bank[Match3Sfx.LaserBlast] = new([MakeStereoWav(Match3SoundSynth.SynthLaserBlast())], -7.5f, 0.075);
        _bank[Match3Sfx.BombBlast] = new([MakeStereoWav(Match3SoundSynth.SynthBombBlast())], -6.5f, 0.085);
        _bank[Match3Sfx.ColorBombCharge] = new([MakeStereoWav(Match3SoundSynth.SynthColorBombCharge())], -7.5f, 0.18);
        _bank[Match3Sfx.ColorBombShatter] = new([MakeStereoWav(Match3SoundSynth.SynthColorBombShatter())], -5.5f, 0.14);
        _bank[Match3Sfx.GemDyeEmerald] = new([MakeStereoWav(Match3SoundSynth.SynthGemDyeEmerald())], -9.5f, 0.085);
        _bank[Match3Sfx.CurseLock] = new([MakeStereoWav(Match3SoundSynth.SynthCurseLock())], -8.0f, 0.13);
        _bank[Match3Sfx.PurifyLock] = new([MakeStereoWav(Match3SoundSynth.SynthPurifyLock())], -8.0f, 0.095);
        _bank[Match3Sfx.HeroShoot] = new(
            [MakeStereoWav(Match3SoundSynth.SynthHeroShoot(0)), MakeStereoWav(Match3SoundSynth.SynthHeroShoot(1)), MakeStereoWav(Match3SoundSynth.SynthHeroShoot(2))],
            -13.5f, 0.06);
        _bank[Match3Sfx.EnemyHit] = new(
            [MakeStereoWav(Match3SoundSynth.SynthEnemyHit(0)), MakeStereoWav(Match3SoundSynth.SynthEnemyHit(1)), MakeStereoWav(Match3SoundSynth.SynthEnemyHit(2))],
            -15.5f, 0.055);
        _bank[Match3Sfx.EnemyKill] = new(
            [MakeStereoWav(Match3SoundSynth.SynthEnemyKill(0)), MakeStereoWav(Match3SoundSynth.SynthEnemyKill(1)), MakeStereoWav(Match3SoundSynth.SynthEnemyKill(2))],
            -11.5f, 0.065);
        _bank[Match3Sfx.SanctumHit] = new([MakeStereoWav(Match3SoundSynth.SynthSanctumHit())], -6.0f, 0.22);
        _bank[Match3Sfx.BoxLatchTurn] = new([MakeStereoWav(Match3SoundSynth.SynthBoxLatchTurn())], -8.5f, 0.14);
        _bank[Match3Sfx.BoxOpen] = new([MakeStereoWav(Match3SoundSynth.SynthBoxOpen())], -8.5f, 0.25);
        _bank[Match3Sfx.BoxClose] = new([MakeStereoWav(Match3SoundSynth.SynthBoxClose())], -8.0f, 0.25);
        _bank[Match3Sfx.ShopBuy] = new([MakeStereoWav(Match3SoundSynth.SynthShopBuy())], -8.5f, 0.07);
        _bank[Match3Sfx.ShopEvolve] = new([MakeStereoWav(Match3SoundSynth.SynthShopEvolve())], -6.0f, 0.20);
        _bank[Match3Sfx.UiClick] = new(
            [MakeStereoWav(Match3SoundSynth.SynthUiClick(0)), MakeStereoWav(Match3SoundSynth.SynthUiClick(1)), MakeStereoWav(Match3SoundSynth.SynthUiClick(2))],
            -12.5f, 0.04);
        _bank[Match3Sfx.ClothLift] = new([MakeStereoWav(Match3SoundSynth.SynthClothLift())], -8.0f, 0.30);
        _bank[Match3Sfx.PaperRustle] = new(
            [MakeStereoWav(Match3SoundSynth.SynthPaperRustle(0)), MakeStereoWav(Match3SoundSynth.SynthPaperRustle(1))],
            -11.0f, 0.11);
        _bank[Match3Sfx.AstrolabeTurn] = new([MakeStereoWav(Match3SoundSynth.SynthAstrolabeTurn())], -8.5f, 0.14);
        _bank[Match3Sfx.CandleSnuff] = new([MakeStereoWav(Match3SoundSynth.SynthCandleSnuff())], -9.5f, 0.25);
    }

    private static AudioStreamWav MakeStereoWav(byte[] pcm) => new()
    {
        Format = AudioStreamWav.FormatEnum.Format16Bits,
        MixRate = Match3SoundSynth.SampleRate,
        Stereo = true,
        Data = pcm
    };

    private static AudioStreamWav MakeLoopingAmbientWav(byte[] pcm) => new()
    {
        Format = AudioStreamWav.FormatEnum.Format16Bits,
        MixRate = Match3SoundSynth.AmbientSampleRate,
        Stereo = true,
        LoopMode = AudioStreamWav.LoopModeEnum.Forward,
        LoopBegin = 0,
        LoopEnd = pcm.Length / 4,
        Data = pcm
    };

    private sealed record SfxEntry(AudioStreamWav[] Streams, float VolumeDb, double CooldownSec);
}
