using System;
using System.Collections.Generic;
using Godot;
using Origo.Core.Abstractions.Lifecycle;
using Origo.GodotAdapter;
using Origo.Match3Demo.Logic;

namespace Origo.Match3Demo;

/// <summary>
///     Top-down 2D Gothic Sanctum Plaza presentation renderer next to the Match-3
///     board. Places the Vampire Hunter on the central physical Sanctum Bastion, orbits
///     hired Gothic mercenaries along the inner parapet, and drives 360-degree converging
///     undead hordes, per-species movement animations, anti-jitter FiringStance poses,
///     facing hysteresis, and bespoke Gothic projectile VFX from the SND <c>battle</c> entity.
/// </summary>
public partial class BattleArenaRenderer : Node
{
    private const float _plazaCenterX = 11.10f;
    private const float _plazaCenterY = 0.0f;
    private const float _plazaWorldZ = -0.35f;
    private const float _plazaSize = 9.35f;
    private const float _dividerX = 5.55f;
    private const float _plazaScale = 0.65f; // Maps 2D arena [-6.6, +6.6] -> [-4.29, +4.29] inside the 9.35x9.35 plaza

    /// <summary>True while combat projectiles or death bursts are still animating (used by the post-stage barrier).</summary>
    public static bool HasActiveCombatProjectiles { get; private set; }

    private readonly Match3Entry _entry;
    private readonly Dictionary<int, EnemyVisual> _enemyVisuals = [];
    private readonly List<MercVisual> _mercVisuals = [];
    private readonly List<ActiveProjectile> _projectiles = [];
    private readonly List<ActiveDeathBurst> _bursts = [];
    private readonly List<ActiveSmitePillar> _smites = [];
    private readonly List<ActiveShockRing> _rings = [];
    private readonly List<ActiveOrbitBlade> _orbitBlades = [];
    private readonly List<TimedFxNode> _timedFx = [];
    private readonly Random _rng = new(20261214);

    private ISessionRun? _trackedSession;
    private int _lastAttackSeq;
    private int _lastMeteorSeq;
    private int _lastCurseSeq;
    private int _lastVfxSeq;
    private int _lastSanctumHitSeq;
    private string _renderedMercsKey = string.Empty;
    private float _elapsed;
    private float _heroRecoilX;
    private float _heroRecoilY;
    private float _heroRecoilVelX;
    private float _heroRecoilVelY;
    private float _heroAttackGlow;
    private float _heroFiringStanceTimer;
    private float _heroFacingLockTimer;
    private float _heroTurnCooldown;
    private bool _heroFacingLeft;
    private bool _heroShowingAction;
    private OmniLight3D? _muzzleFlashLight;

    private Node3D? _arenaRoot;
    private GothicCharacterFactory.ArenaStageHandles? _stageHandles;
    private GothicCharacterFactory.HeroRig? _heroRig;
    private Node3D? _mercsRoot;
    private Node3D? _enemiesRoot;
    private Node3D? _fxRoot;
    private Node3D? _bossBarRoot;
    private MeshInstance3D? _bossBarFill;
    private Label3D? _bossBarLabel;
    private const float _bossBarHalfWidth = 2.06f;

    /// <summary>Creates the battle arena renderer bound to <paramref name="entry" />.</summary>
    public BattleArenaRenderer(Match3Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entry = entry;
    }

    /// <inheritdoc />
    public override void _ExitTree() => ResetVisuals();

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!_entry.Context.Persistence.Lifecycle.IsBootstrapCompleted)
            return;

        var dt = (float)Math.Clamp(delta, 0.0, 0.1);
        _elapsed += dt;

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || board is null || battle is null)
            return;

        var stage = board.GetNodeFromSnd<Node3D>("main");
        if (stage is null || !GodotObject.IsInstanceValid(stage))
            return;

        var arenaHost = stage.GetNodeOrNull<Node3D>("BattleArenaRoot");
        if (arenaHost is null || !GodotObject.IsInstanceValid(arenaHost))
            return;

        if (!ReferenceEquals(session, _trackedSession) || !ReferenceEquals(arenaHost, _arenaRoot))
        {
            _trackedSession = session;
            _arenaRoot = arenaHost;
            _lastAttackSeq = battle.TryGetData<int>(Match3Keys.BattleLastAttackSeq).value;
            _lastMeteorSeq = battle.TryGetData<int>(Match3Keys.BattleMeteorSeq).value;
            _lastCurseSeq = battle.TryGetData<int>(Match3Keys.BattleCurseCastSeq).value;
            _lastVfxSeq = battle.TryGetData<int>(Match3Keys.BattleVfxSeq).value;
            _lastSanctumHitSeq = battle.TryGetData<int>(Match3Keys.BattleSanctumHitSeq).value;
            _renderedMercsKey = string.Empty;
            _heroRecoilX = 0f;
            _heroRecoilY = 0f;
            _heroRecoilVelX = 0f;
            _heroRecoilVelY = 0f;
            _heroAttackGlow = 0f;
            _heroFiringStanceTimer = 0f;
            _heroFacingLockTimer = 0f;
            _heroTurnCooldown = 0f;
            _heroFacingLeft = false;
            _heroShowingAction = false;
            ResetVisuals();
            BuildArenaStage(arenaHost);
        }

        var enemies = BattleRules.DeserializeEnemies(battle.TryGetData<string>(Match3Keys.BattleEnemiesJson).value);
        var mercsJson = battle.TryGetData<string>(Match3Keys.BattleMercenariesJson).value ?? "[]";
        var gameOver = battle.TryGetData<bool>(Match3Keys.BattleGameOver).value;
        var frozen = battle.TryGetData<float>(Match3Keys.AugmentsFreezeTimer).value > 0.01f;
        var sanctumHp = battle.TryGetData<int>(Match3Keys.BattleSanctumHp).value;
        var sanctumMaxHp = Math.Max(1, battle.TryGetData<int>(Match3Keys.BattleSanctumMaxHp).value);
        var combo = board.TryGetData<int>(Match3Keys.BoardCombo).value;
        var attackSeq = battle.TryGetData<int>(Match3Keys.BattleLastAttackSeq).value;
        var attackDamage = battle.TryGetData<int>(Match3Keys.BattleLastAttackDamage).value;
        var attackTargetId = battle.TryGetData<int>(Match3Keys.BattleLastAttackTargetId).value;
        var meteorSeq = battle.TryGetData<int>(Match3Keys.BattleMeteorSeq).value;
        var curseSeq = battle.TryGetData<int>(Match3Keys.BattleCurseCastSeq).value;
        var vfxSeq = battle.TryGetData<int>(Match3Keys.BattleVfxSeq).value;
        var sanctumHitSeq = battle.TryGetData<int>(Match3Keys.BattleSanctumHitSeq).value;

        SyncMercenaries(mercsJson);

        // Resolve hero crossbow bolt target BEFORE SyncEnemies removes enemies slain by this exact shot.
        if (attackSeq > _lastAttackSeq)
        {
            _lastAttackSeq = attackSeq;
            var isHeavy = attackDamage >= 120;
            _heroAttackGlow = 1.0f;
            _heroFiringStanceTimer = 0.68f;

            Vector3 targetPos;
            bool hitRealEnemy;
            if (attackTargetId > 0 && _enemyVisuals.TryGetValue(attackTargetId, out var hitVis))
            {
                targetPos = new Vector3(hitVis.VisualX, hitVis.VisualY + 0.22f, hitVis.VisualZ + 0.08f);
                hitRealEnemy = true;
            }
            else if (enemies.Count > 0)
            {
                var closest = GetClosestEnemy(enemies);
                var p = ArenaToWorld(closest.PosX, closest.PosY);
                targetPos = p + new Vector3(0f, 0.22f, 0.08f);
                hitRealEnemy = true;
            }
            else
            {
                var dirSign = _heroFacingLeft ? -1f : 1f;
                targetPos = new Vector3(_plazaCenterX + dirSign * 3.6f, _plazaCenterY, _plazaWorldZ + 0.22f);
                hitRealEnemy = false;
            }

            var dxToTarget = targetPos.X - _plazaCenterX;
            if (MathF.Abs(dxToTarget) > 0.25f)
            {
                _heroFacingLeft = dxToTarget < 0f;
                _heroFacingLockTimer = 0.45f;
            }

            var heroOrigin = GetHeroMuzzleWorldPos();
            var dirX = targetPos.X - heroOrigin.X;
            var dirY = targetPos.Y - heroOrigin.Y;
            var dirLen = MathF.Max(0.01f, MathF.Sqrt(dirX * dirX + dirY * dirY));
            var kick = isHeavy ? 1.55f : 0.95f;
            _heroRecoilVelX = -(dirX / dirLen) * kick;
            _heroRecoilVelY = -(dirY / dirLen) * kick;

            SpawnSilverBolt(heroOrigin, targetPos, attackDamage, hitRealEnemy, targetEnemyId: hitRealEnemy ? attackTargetId : 0);
            Match3AudioManager.Play(Match3Sfx.HeroShoot, isHeavy ? 0.88f : 1.04f);
        }
        else if (attackSeq < _lastAttackSeq)
        {
            _lastAttackSeq = attackSeq;
        }

        if (vfxSeq > _lastVfxSeq)
        {
            _lastVfxSeq = vfxSeq;
            var cues = BattleRules.DeserializeVfxCues(battle.TryGetData<string>(Match3Keys.BattleVfxEventsJson).value);
            foreach (var cue in cues)
                SpawnWeaponOrMercVfx(cue);
        }
        else if (vfxSeq < _lastVfxSeq)
        {
            _lastVfxSeq = vfxSeq;
        }

        if (sanctumHitSeq > _lastSanctumHitSeq)
        {
            _lastSanctumHitSeq = sanctumHitSeq;
            var wardPos = new Vector3(_plazaCenterX, _plazaCenterY, _plazaWorldZ + 0.22f);
            SpawnShockRing(wardPos, new Color(0.55f, 0.85f, 1.0f), maxScale: 6.2f, lifetime: 0.36f);
            SpawnTimedParticleBurst(wardPos, Colors.White, new Color(0.45f, 0.80f, 1.0f), amount: 22, speed: 4.0f);
            Match3AudioManager.Play(Match3Sfx.SanctumHit);
        }
        else if (sanctumHitSeq < _lastSanctumHitSeq)
        {
            _lastSanctumHitSeq = sanctumHitSeq;
        }

        SyncEnemies(enemies, frozen, dt);

        if (curseSeq > _lastCurseSeq)
        {
            _lastCurseSeq = curseSeq;
            SpawnCurseHexBolt(enemies);
        }
        else if (curseSeq < _lastCurseSeq)
        {
            _lastCurseSeq = curseSeq;
        }

        if (meteorSeq > _lastMeteorSeq)
        {
            _lastMeteorSeq = meteorSeq;
            SpawnHolySmitePillar(enemies);
        }
        else if (meteorSeq < _lastMeteorSeq)
        {
            _lastMeteorSeq = meteorSeq;
        }

        AnimateHero(enemies, gameOver, dt);
        AnimateMercenaries(dt);
        AnimatePlazaAtmosphere(sanctumHp, sanctumMaxHp, combo);
        UpdateProjectiles(dt);
        UpdateDeathBursts(dt);
        UpdateSmitePillars(dt);
        UpdateShockRings(dt);
        UpdateOrbitBlades(dt);
        UpdateTimedFx(dt);
        HasActiveCombatProjectiles = _projectiles.Count > 0 || _bursts.Count > 0;
    }

    private void BuildArenaStage(Node3D root)
    {
        foreach (var child in root.GetChildren())
            child.QueueFree();

        var wardRadiusWorld = Match3Keys.BattleHeroContactDistance * _plazaScale;
        _stageHandles = GothicCharacterFactory.BuildGothicPlaza(
            root, _plazaCenterX, _plazaCenterY, _plazaWorldZ, _plazaSize, wardRadiusWorld, _dividerX);

        _heroRig = GothicCharacterFactory.BuildVampireHunter();
        _heroRig.Root.Position = new Vector3(_plazaCenterX, _plazaCenterY, _plazaWorldZ + 0.16f);
        root.AddChild(_heroRig.Root);

        _muzzleFlashLight = new OmniLight3D
        {
            Name = "HeroMuzzleFlashLight",
            Position = new Vector3(_plazaCenterX, _plazaCenterY + 0.30f, _plazaWorldZ + 0.80f),
            LightColor = new Color(0.75f, 0.92f, 1.0f),
            LightEnergy = 0f,
            OmniRange = 3.8f,
            OmniAttenuation = 1.5f
        };
        root.AddChild(_muzzleFlashLight);

        _mercsRoot = new Node3D { Name = "Mercenaries" };
        root.AddChild(_mercsRoot);

        _enemiesRoot = new Node3D { Name = "Enemies" };
        root.AddChild(_enemiesRoot);

        _fxRoot = new Node3D { Name = "BattleFx" };
        root.AddChild(_fxRoot);

        // Dedicated ornate gilded Top-of-Plaza Boss Health Bar centered cleanly between the upper corner braziers!
        BuildArenaBossBar(root);
    }

    private void BuildArenaBossBar(Node3D root)
    {
        const float barWidth = _bossBarHalfWidth * 2f + 0.04f;
        const float barHeight = 0.22f;
        _bossBarRoot = new Node3D
        {
            Name = "ArenaBossBarRoot",
            Position = new Vector3(_plazaCenterX, _plazaCenterY + _plazaSize * 0.432f, _plazaWorldZ + 0.72f),
            Visible = false
        };
        root.AddChild(_bossBarRoot);

        var shadowMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.01f, 0.004f, 0.012f, 0.84f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var frameMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.88f, 0.68f, 0.30f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var bgMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.055f, 0.015f, 0.025f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var fillMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.98f, 0.66f, 0.16f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };

        // Dark backdrop plaque behind title + bar (compact vertical profile & negative RenderPriority so it NEVER sorts over Label3D or crowds upper enemies!)
        _bossBarRoot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(barWidth + 0.64f, 0.64f) },
            MaterialOverride = shadowMat,
            Position = new Vector3(0f, 0.08f, -0.024f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        shadowMat.RenderPriority = -2;
        // Gilded outer bevel + diamond finials
        _bossBarRoot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(barWidth + 0.10f, barHeight + 0.08f) },
            MaterialOverride = frameMat,
            Position = new Vector3(0f, -0.08f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        foreach (var sign in new[] { -1f, 1f })
        {
            _bossBarRoot.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(0.18f, 0.18f) },
                MaterialOverride = frameMat,
                Position = new Vector3(sign * (barWidth * 0.5f + 0.08f), -0.08f, 0.004f),
                RotationDegrees = new Vector3(0f, 0f, 45f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        _bossBarRoot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(barWidth, barHeight) },
            MaterialOverride = bgMat,
            Position = new Vector3(0f, -0.08f, 0.004f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        _bossBarFill = new MeshInstance3D
        {
            Name = "BossBarFill",
            Mesh = new QuadMesh { Size = new Vector2(_bossBarHalfWidth * 2f, barHeight - 0.04f) },
            MaterialOverride = fillMat,
            Position = new Vector3(0f, -0.08f, 0.008f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _bossBarRoot.AddChild(_bossBarFill);

        _bossBarLabel = new Label3D
        {
            Name = "BossBarTitle",
            Font = Match3Loc.CreateLocalizedTheme().DefaultFont,
            FontSize = 32,
            PixelSize = 0.0074f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Modulate = new Color(1.0f, 0.90f, 0.46f),
            OutlineModulate = new Color(0.03f, 0.01f, 0.02f),
            OutlineSize = 6,
            Position = new Vector3(0f, 0.22f, 0.024f),
            RenderPriority = 8,
            Shaded = false
        };
        _bossBarRoot.AddChild(_bossBarLabel);
    }

    private void SyncMercenaries(string mercsJson)
    {
        if (_mercsRoot is null || !GodotObject.IsInstanceValid(_mercsRoot))
            return;

        var mercs = ArsenalCatalog.DeserializeMercenaries(mercsJson);
        var key = string.Join("|", mercs.ConvertAll(static m => $"{m.Id}:{m.Star}:{m.WingSlot}"));
        if (string.Equals(key, _renderedMercsKey, StringComparison.Ordinal))
            return;

        _renderedMercsKey = key;
        foreach (var child in _mercsRoot.GetChildren())
            child.QueueFree();
        _mercVisuals.Clear();

        for (var i = 0; i < mercs.Count; i++)
        {
            var m = mercs[i];
            var rig = GothicCharacterFactory.BuildMercenaryRig(m, i);
            var (mx, my) = BattleRules.GetMercenaryPosition(i, mercs.Count, m.WingSlot);
            // Generous orbit spacing around the stone Sanctum medallion parapet; elevated Z keeps defenders crisp above fodder swarms!
            const float visualOrbitBoost = 2.76f;
            var basePos = ArenaToWorld(mx * visualOrbitBoost, my * visualOrbitBoost) + new Vector3(0f, 0f, 0.24f);
            rig.Root.Position = basePos;
            var facingLeft = mx < -0.05f;
            rig.Sprite.FlipH = facingLeft;
            _mercsRoot.AddChild(rig.Root);
            _mercVisuals.Add(new MercVisual
            {
                Rig = rig,
                BasePosition = basePos,
                FacingLeft = facingLeft
            });
        }
    }

    private void SyncEnemies(List<BattleEnemyState> enemies, bool frozen, float dt)
    {
        if (_enemiesRoot is null || !GodotObject.IsInstanceValid(_enemiesRoot))
            return;

        var liveIds = new HashSet<int>();

        // 1. Pre-compute cosmetic crowd-separated world targets (ZERO gameplay change!) so:
        //    - Friendly Mercenaries & Stage Boss NEVER get visually swallowed by surrounding swarms
        //    - Chromatic Ward Elites NEVER tangle on top of one another
        //    - Enemies stay strictly clear of corner braziers and the dedicated Top-of-Plaza Boss Bar
        var hasBossAlive = false;
        BattleEnemyState? activeBoss = null;
        var targetPositions = new Vector3[enemies.Count];
        for (var i = 0; i < enemies.Count; i++)
        {
            targetPositions[i] = KeepClearOfCornerBraziers(ArenaToWorld(enemies[i].PosX, enemies[i].PosY));
            if (enemies[i].IsBoss && enemies[i].Hp > 0)
            {
                hasBossAlive = true;
                activeBoss ??= enemies[i];
            }
        }

        var bossWorldPos = activeBoss is not null
            ? KeepClearOfCornerBraziers(ArenaToWorld(activeBoss.PosX, activeBoss.PosY))
            : Vector3.Zero;

        // Six lightweight cosmetic crowd-separation passes (presentation-only!) so:
        //  - A13 Shielded Elites NEVER stack/interpenetrate into a tangled pile
        //  - Deployed Mercenaries & Stage Boss ALWAYS have crisp breathing room
        //  - Upper enemies & bats stay cleanly clear below the dedicated Top-of-Plaza Boss Bar
        var bossExtraHeadroom = hasBossAlive ? 0.66f : 0f;
        for (var pass = 0; pass < 6; pass++)
        {
            for (var i = 0; i < enemies.Count; i++)
            {
                var st = enemies[i];
                if (st.IsBoss)
                    continue;

                var p = targetPositions[i];

                // Keep non-boss undead visually clear of the Stage Boss silhouette so the Boss commands focal authority!
                if (hasBossAlive)
                {
                    var bx = p.X - bossWorldPos.X;
                    var by = p.Y - bossWorldPos.Y;
                    var bd = MathF.Sqrt(bx * bx + by * by);
                    var bossClear = st.IsElite ? 1.48f : 1.24f;
                    if (bd < bossClear)
                    {
                        var inv = bd > 0.001f ? 1f / bd : 1f;
                        var nx = bd > 0.001f ? bx * inv : MathF.Cos(st.Id * 1.7f);
                        var ny = bd > 0.001f ? by * inv : MathF.Sin(st.Id * 1.7f);
                        p = new Vector3(bossWorldPos.X + nx * bossClear, bossWorldPos.Y + ny * bossClear, p.Z);
                    }
                }

                // Give deployed Mercenaries generous breathing room so their painted figurines (especially Blue Crossbowman!) NEVER get crowded by gargoyles!
                if (st.Distance > 1.25f)
                {
                    var mercClear = st.IsElite ? 1.38f : 1.02f;
                    foreach (var mv in _mercVisuals)
                    {
                        var mx = p.X - mv.BasePosition.X;
                        var my = p.Y - mv.BasePosition.Y;
                        var md = MathF.Sqrt(mx * mx + my * my);
                        if (md < mercClear)
                        {
                            var inv = md > 0.001f ? 1f / md : 1f;
                            var nx = md > 0.001f ? mx * inv : MathF.Cos(st.Id * 2.1f);
                            var ny = md > 0.001f ? my * inv : MathF.Sin(st.Id * 2.1f);
                            p = new Vector3(mv.BasePosition.X + nx * mercClear, mv.BasePosition.Y + ny * mercClear, p.Z);
                        }
                    }
                }

                // Strong Elite-vs-Elite separation guarantees EVERY A13 Chromatic Ward Shield reads as a distinct, isolated silhouette!
                for (var j = i + 1; j < enemies.Count; j++)
                {
                    var other = enemies[j];
                    if (other.IsBoss)
                        continue;

                    var minSep = (st.IsElite && other.IsElite)
                        ? 1.54f
                        : (st.IsElite || other.IsElite ? 0.86f : 0.48f);
                    var dx = p.X - targetPositions[j].X;
                    var dy = p.Y - targetPositions[j].Y;
                    var distSq = dx * dx + dy * dy;
                    if (distSq < minSep * minSep)
                    {
                        var dist = MathF.Sqrt(distSq);
                        var nx = dist > 0.001f ? dx / dist : MathF.Cos((st.Id + other.Id) * 1.3f);
                        var ny = dist > 0.001f ? dy / dist : MathF.Sin((st.Id + other.Id) * 1.3f);
                        var push = (minSep - dist) * 0.56f;
                        p = new Vector3(p.X + nx * push, p.Y + ny * push, p.Z);
                        targetPositions[j] = KeepClearOfCornerBraziers(
                            new Vector3(targetPositions[j].X - nx * push, targetPositions[j].Y - ny * push, targetPositions[j].Z),
                            extraNorthHeadroom: bossExtraHeadroom);
                    }
                }

                targetPositions[i] = KeepClearOfCornerBraziers(p, extraNorthHeadroom: bossExtraHeadroom);
            }
        }

        // Update dedicated Top-of-Plaza Boss Health Bar cleanly
        UpdateArenaBossBar(activeBoss);

        var visibleHpBars = new List<(EnemyVisual Vis, bool IsElite)>(16);
        for (var idx = 0; idx < enemies.Count; idx++)
        {
            var state = enemies[idx];
            liveIds.Add(state.Id);
            var targetPos = targetPositions[idx];
            if (!_enemyVisuals.TryGetValue(state.Id, out var vis))
            {
                var rig = GothicCharacterFactory.BuildUndeadEnemy(state);
                _enemiesRoot.AddChild(rig.Root);
                vis = new EnemyVisual
                {
                    Rig = rig,
                    Kind = state.Kind,
                    MaxHp = state.MaxHp,
                    LastHp = state.Hp,
                    DisplayedHp = state.Hp,
                    IsBoss = state.IsBoss,
                    VisualX = targetPos.X,
                    VisualY = targetPos.Y,
                    VisualZ = targetPos.Z,
                    VisualVelX = 0f,
                    VisualVelY = 0f
                };
                _enemyVisuals[state.Id] = vis;
            }

            vis.LogicalPosX = state.PosX;
            vis.LogicalPosY = state.PosY;
            vis.LogicalDistance = state.Distance;
            if (state.Hp < vis.LastHp)
            {
                vis.LastHp = state.Hp;
                if (vis.PendingImpactCount == 0)
                {
                    vis.DisplayedHp = state.Hp;
                    vis.HitFlash = 1.0f;
                    var d = MathF.Max(0.01f, state.Distance);
                    var push = state.IsBoss ? 0.30f : (state.IsElite ? 0.85f : 1.55f);
                    vis.VisualVelX += (state.PosX / d) * push;
                    vis.VisualVelY += (state.PosY / d) * push;
                }
            }
            else if (vis.PendingImpactCount == 0)
            {
                vis.DisplayedHp = state.Hp;
            }

            vis.HitFlash = MathF.Max(0f, vis.HitFlash - dt * 5.8f);

            // Sub-stepped damped spring (unconditionally stable even across >80ms frame hitches or disk saves!)
            var remDt = dt;
            while (remDt > 0.0001f)
            {
                var stepDt = MathF.Min(remDt, 0.016f);
                var accX = (targetPos.X - vis.VisualX) * 115f - vis.VisualVelX * 16f;
                var accY = (targetPos.Y - vis.VisualY) * 115f - vis.VisualVelY * 16f;
                vis.VisualVelX = Mathf.Clamp(vis.VisualVelX + accX * stepDt, -18f, 18f);
                vis.VisualVelY = Mathf.Clamp(vis.VisualVelY + accY * stepDt, -18f, 18f);
                vis.VisualX += vis.VisualVelX * stepDt;
                vis.VisualY += vis.VisualVelY * stepDt;
                remDt -= stepDt;
            }
            vis.VisualZ = Mathf.Lerp(vis.VisualZ, targetPos.Z, Mathf.Min(1f, dt * 10f));

            // Strict inner Sanctum arena clamp (+ generous north headroom so NO enemy wingtip or HP bar EVER grazes the Boss Bar!)
            const float safeHalf = _plazaSize * 0.432f;
            var northReserve = hasBossAlive ? 1.22f : 0.56f;
            vis.VisualX = Mathf.Clamp(vis.VisualX, _plazaCenterX - safeHalf, _plazaCenterX + safeHalf);
            vis.VisualY = Mathf.Clamp(vis.VisualY, _plazaCenterY - safeHalf, _plazaCenterY + safeHalf - northReserve);

            // Smooth off-edge walk-in: enemies spawn outside the stone border and emerge naturally into the plaza!
            var edgeDist = BattleRules.ArenaHalfExtent - MathF.Max(MathF.Abs(state.PosX), MathF.Abs(state.PosY));
            if (edgeDist < -0.58f)
            {
                vis.Rig.Root.Visible = false;
                continue;
            }

            vis.Rig.Root.Visible = true;
            var enterAlpha = Mathf.Clamp((edgeDist + 0.58f) / 0.88f, 0f, 1f);
            var enterShade = Mathf.Lerp(0.28f, 1.0f, enterAlpha);
            vis.Rig.Sprite.Modulate = new Color(enterShade, enterShade, enterShade, enterAlpha);
            // Hide HP bars on undamaged fodder AND on Stage Bosses (Boss owns the dedicated ornate Top-of-Plaza Boss Bar!)
            var showHpBar = Match3EffectsController.MenuPoseAmount < 0.12f
                && !state.IsBoss
                && (state.IsElite || vis.DisplayedHp < vis.MaxHp);
            vis.Rig.HpGroup.Visible = showHpBar;
            vis.Rig.HpFill.Visible = showHpBar;
            if (showHpBar)
                visibleHpBars.Add((vis, state.IsElite));

            if (vis.Rig.BossSigilShader is not null && GodotObject.IsInstanceValid(vis.Rig.BossSigilShader))
                vis.Rig.BossSigilShader.SetShaderParameter("u_time", _elapsed);

            // Per-species animated walk/flap/float motion (paced to match the calmer battlefield tempo!)
            float bobY = 0f;
            float gaitTiltDeg = 0f;
            if (!frozen)
            {
                var phase = _elapsed + state.Id * 0.73f;
                switch (state.Kind)
                {
                    case BattleEnemyKind.Goblin:
                        // Deliberate Bat-Fiend wing-flap swoop & banking tilt
                        bobY = 0.08f + MathF.Sin(phase * 7.8f) * 0.050f;
                        gaitTiltDeg = MathF.Sin(phase * 3.9f) * 7.5f;
                        break;

                    case BattleEnemyKind.Orc:
                        // Measured two-beat Vampire Noble stride bounce + shoulder sway
                        var stride = MathF.Sin(phase * 4.8f);
                        bobY = MathF.Abs(stride) * 0.042f;
                        gaitTiltDeg = stride * 4.8f;
                        break;

                    case BattleEnemyKind.Golem:
                        // Heavy Blood Gargoyle lumbering stomp
                        var stomp = MathF.Sin(phase * 2.9f);
                        bobY = MathF.Pow(MathF.Abs(stomp), 0.65f) * 0.038f;
                        gaitTiltDeg = stomp * 2.8f;
                        break;

                    case BattleEnemyKind.Banshee:
                        // Eerie ghostly levitation + smooth spectral drift
                        bobY = 0.11f + MathF.Sin(phase * 2.8f) * 0.048f;
                        gaitTiltDeg = MathF.Sin(phase * 1.9f) * 4.0f;
                        break;

                    case BattleEnemyKind.Boss:
                        // Imposing dark levitation
                        bobY = 0.07f + MathF.Sin(phase * 2.0f) * 0.042f;
                        gaitTiltDeg = MathF.Sin(phase * 1.4f) * 2.2f;
                        break;
                }
            }

            var enemyZOffset = state.IsBoss ? 0.16f : (state.IsElite ? 0.05f : -0.02f);
            vis.Rig.Root.Position = new Vector3(vis.VisualX, vis.VisualY + bobY, vis.VisualZ + enemyZOffset);
            vis.Rig.Sprite.Scale = Vector3.One;
            // Enemy sprites are authored facing LEFT; flip when on the left side so all enemies face inward toward (0,0).
            if (MathF.Abs(state.PosX) > 0.15f)
                vis.Rig.Sprite.FlipH = state.PosX < 0f;

            // Stand upright like painted 3D tabletop miniature standees during oblique cloth-lift angles (04/05),
            // settling smoothly into crisp overhead readability (0 deg) in gameplay (06)!
            var standeePose = Match3EffectsController.MenuPoseAmount;
            var knockTilt = Mathf.Clamp(-vis.VisualVelX * 3.5f, -10f, 10f);
            vis.Rig.Sprite.RotationDegrees = new Vector3(58f * standeePose, 0f, gaitTiltDeg + knockTilt);
            vis.Rig.Sprite.Position = new Vector3(0f, 0.30f - 0.14f * standeePose, 0.06f + 0.30f * standeePose);

            var isSlowedOrFrozen = frozen || state.SlowTimer > 0.05f;
            vis.Rig.Sprite.SetInstanceShaderParameter("hit_flash", vis.HitFlash);
            vis.Rig.Sprite.SetInstanceShaderParameter("frost_amount", frozen ? 1.0f : (isSlowedOrFrozen ? 0.55f : 0.0f));
            vis.Rig.Sprite.SetInstanceShaderParameter("danger_rim", !frozen && (state.Distance < 2.2f || state.InFrenzy) ? 1.0f : 0.0f);
            vis.Rig.Sprite.SetInstanceShaderParameter("sway_strength", frozen ? 0.0f : vis.Rig.SwayStrength);

            // A6 Iron Poise armor shimmer when Elite gains post-knockback damage reduction
            if (state.PoiseArmorTimer > 0.05f)
            {
                var poisePulse = 0.88f + 0.12f * MathF.Sin(_elapsed * 16f);
                vis.Rig.Sprite.Modulate = new Color(enterShade * 1.18f * poisePulse, enterShade * 1.24f * poisePulse, enterShade * 1.38f * poisePulse, enterAlpha);
            }

            // A13 Chromatic Ward Elite: luminous translucent faceted crystalline rune shield (ZERO raw wireframe clutter!
            // Glacial-indigo Sapphire tone stays 100% distinct from the Crossbowman's azure guild ring!)
            if (state.WardColor is >= 0 and <= 3 && state.WardHp > 0)
            {
                if (vis.WardRing is null || !GodotObject.IsInstanceValid(vis.WardRing))
                {
                    var wardCol = state.WardColor switch
                    {
                        0 => new Color(1.00f, 0.12f, 0.18f), // Vivid Ruby Ward
                        1 => new Color(0.36f, 0.32f, 1.00f), // Glacial Indigo-Sapphire Ward (distinct from Crossbowman blue!)
                        2 => new Color(0.14f, 0.92f, 0.44f), // Vivid Emerald Ward
                        _ => new Color(1.00f, 0.72f, 0.04f)  // Vivid Topaz Amber Ward
                    };
                    var wardShader = GothicCharacterFactory.CreateChromaticWardShaderMaterial(wardCol);
                    var hexBarrier = new MeshInstance3D
                    {
                        Name = "ChromaticWardHexShield",
                        Mesh = new QuadMesh { Size = new Vector2(1.16f, 1.16f) },
                        MaterialOverride = wardShader,
                        Position = new Vector3(0f, 0.28f, 0.12f),
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                    };

                    vis.Rig.Root.AddChild(hexBarrier);
                    vis.WardRing = hexBarrier;
                    vis.WardShaderMat = wardShader;
                }

                vis.WardRing.Visible = true;
                var wardFrac = state.WardMaxHp > 0 ? Mathf.Clamp((float)state.WardHp / state.WardMaxHp, 0.35f, 1f) : 1f;
                vis.WardRing.Scale = Vector3.One * (0.88f + 0.14f * wardFrac);
                if (vis.WardShaderMat is not null && GodotObject.IsInstanceValid(vis.WardShaderMat))
                {
                    vis.WardShaderMat.SetShaderParameter("u_time", _elapsed + state.Id * 0.41f);
                    vis.WardShaderMat.SetShaderParameter("u_strength", 0.75f + 0.25f * wardFrac);
                }
            }
            else if (vis.WardRing is not null && GodotObject.IsInstanceValid(vis.WardRing))
            {
                vis.WardRing.Visible = false;
            }

            var ratio = vis.MaxHp > 0 ? Mathf.Clamp((float)vis.DisplayedHp / vis.MaxHp, 0.01f, 1f) : 0.01f;
            vis.Rig.HpFill.Scale = new Vector3(ratio, 1f, 1f);
            vis.Rig.HpFill.Position = new Vector3(-(1f - ratio) * vis.Rig.HpBarHalfWidth, 0f, 0.006f);
        }

        // Deterministic greedy HP-bar de-overlap pass: guarantees ZERO overlapping HP bars AND zero bars crossing Mercenary/Hero rings!
        ResolveHpBarOverlaps(visibleHpBars, hasBossAlive);

        // Remove slain undead ONLY once any in-flight projectile targeting them has impacted (Impact-Latched Death!).
        var removedIds = new List<int>();
        foreach (var (id, vis) in _enemyVisuals)
        {
            if (liveIds.Contains(id))
                continue;

            if (vis.PendingImpactCount > 0)
            {
                vis.PendingDeath = true;
                vis.LastHp = 0;
                continue;
            }

            removedIds.Add(id);
            if (GodotObject.IsInstanceValid(vis.Rig.Root))
            {
                SpawnDeathBurst(vis.Rig.Root.Position + new Vector3(0f, 0.24f, 0.08f), vis.Rig.BaseBurstColor);
                vis.Rig.Root.QueueFree();
            }
        }

        foreach (var id in removedIds)
            _enemyVisuals.Remove(id);
    }

    private void AnimateHero(List<BattleEnemyState> enemies, bool gameOver, float dt)
    {
        if (_heroRig is null || !GodotObject.IsInstanceValid(_heroRig.Root))
            return;

        _heroAttackGlow = MathF.Max(0f, _heroAttackGlow - dt * 5.8f);
        _heroFiringStanceTimer = MathF.Max(0f, _heroFiringStanceTimer - dt);
        _heroFacingLockTimer = MathF.Max(0f, _heroFacingLockTimer - dt);
        _heroTurnCooldown = MathF.Max(0f, _heroTurnCooldown - dt);

        if (_muzzleFlashLight is not null && GodotObject.IsInstanceValid(_muzzleFlashLight))
            _muzzleFlashLight.LightEnergy = _heroAttackGlow * 1.25f;

        if (gameOver)
        {
            _heroRig.Root.RotationDegrees = _heroRig.Root.RotationDegrees.Lerp(new Vector3(0f, 0f, 82f), Mathf.Min(1f, dt * 8f));
            return;
        }

        // Sustained FiringStance state machine: stays rock-steady in crossbow aiming pose during rapid combos!
        var wantAction = _heroFiringStanceTimer > 0f;
        if (wantAction != _heroShowingAction)
        {
            _heroShowingAction = wantAction;
            _heroRig.Sprite.MaterialOverride = wantAction ? _heroRig.ActionMaterial : _heroRig.IdleMaterial;
        }

        // 3-layer Facing Hysteresis: prevents left/right jitter when two enemies are equidistant!
        if (_heroFacingLockTimer <= 0f && _heroTurnCooldown <= 0f && enemies.Count > 0)
        {
            var closestSame = float.MaxValue;
            var closestOpp = float.MaxValue;
            foreach (var e in enemies)
            {
                if (MathF.Abs(e.PosX) < 0.40f)
                    continue; // Vertical deadzone directly above/below Sanctum
                var isLeft = e.PosX < 0f;
                if (isLeft == _heroFacingLeft)
                    closestSame = MathF.Min(closestSame, e.Distance);
                else
                    closestOpp = MathF.Min(closestOpp, e.Distance);
            }

            if (closestOpp + 0.35f < closestSame)
            {
                _heroFacingLeft = !_heroFacingLeft;
                _heroTurnCooldown = 0.30f;
            }
        }

        // Sub-stepped 2D micro-recoil spring (unconditionally stable across frame hitches — Hero NEVER explodes off the Sanctum!)
        var recoilRem = dt;
        while (recoilRem > 0.0001f)
        {
            var stepDt = MathF.Min(recoilRem, 0.016f);
            var accX = -_heroRecoilX * 210f - _heroRecoilVelX * 24f;
            var accY = -_heroRecoilY * 210f - _heroRecoilVelY * 24f;
            _heroRecoilVelX = Mathf.Clamp(_heroRecoilVelX + accX * stepDt, -6f, 6f);
            _heroRecoilVelY = Mathf.Clamp(_heroRecoilVelY + accY * stepDt, -6f, 6f);
            _heroRecoilX = Mathf.Clamp(_heroRecoilX + _heroRecoilVelX * stepDt, -0.28f, 0.28f);
            _heroRecoilY = Mathf.Clamp(_heroRecoilY + _heroRecoilVelY * stepDt, -0.28f, 0.28f);
            recoilRem -= stepDt;
        }
        if (MathF.Abs(_heroRecoilX) < 0.001f && MathF.Abs(_heroRecoilVelX) < 0.01f)
        {
            _heroRecoilX = 0f;
            _heroRecoilVelX = 0f;
        }
        if (MathF.Abs(_heroRecoilY) < 0.001f && MathF.Abs(_heroRecoilVelY) < 0.01f)
        {
            _heroRecoilY = 0f;
            _heroRecoilVelY = 0f;
        }

        var standeePose = Match3EffectsController.MenuPoseAmount;
        _heroRig.Root.Position = new Vector3(_plazaCenterX + _heroRecoilX, _plazaCenterY + _heroRecoilY, _plazaWorldZ + 0.36f);
        _heroRig.Root.RotationDegrees = new Vector3(0f, 0f, Mathf.Clamp(-_heroRecoilX * 18f, -6f, 6f));
        _heroRig.Sprite.RotationDegrees = new Vector3(58f * standeePose, 0f, 0f);
        _heroRig.Sprite.Position = new Vector3(0f, 0.33f - 0.15f * standeePose, 0.06f + 0.34f * standeePose);
        _heroRig.Sprite.FlipH = _heroFacingLeft;
        _heroRig.Sprite.Scale = Vector3.One;
        _heroRig.Sprite.SetInstanceShaderParameter("attack_glow", _heroAttackGlow);
    }

    private void AnimateMercenaries(float dt)
    {
        var standeePose = Match3EffectsController.MenuPoseAmount;
        foreach (var mv in _mercVisuals)
        {
            if (!GodotObject.IsInstanceValid(mv.Rig.Root))
                continue;

            mv.AttackGlow = MathF.Max(0f, mv.AttackGlow - dt * 5.2f);
            mv.FiringStanceTimer = MathF.Max(0f, mv.FiringStanceTimer - dt);

            var wantAction = mv.FiringStanceTimer > 0f;
            if (wantAction != mv.ShowingAction)
            {
                mv.ShowingAction = wantAction;
                mv.Rig.Sprite.MaterialOverride = wantAction ? mv.Rig.ActionMaterial : mv.Rig.IdleMaterial;
            }

            mv.RecoilX = Mathf.Lerp(mv.RecoilX, 0f, Mathf.Min(1f, dt * 14f));
            mv.RecoilY = Mathf.Lerp(mv.RecoilY, 0f, Mathf.Min(1f, dt * 14f));
            mv.Rig.Root.Position = mv.BasePosition + new Vector3(mv.RecoilX, mv.RecoilY, 0f);
            mv.Rig.Sprite.RotationDegrees = new Vector3(58f * standeePose, 0f, 0f);
            mv.Rig.Sprite.Position = new Vector3(0f, 0.25f - 0.12f * standeePose, 0.06f + 0.28f * standeePose);
            mv.Rig.Sprite.FlipH = mv.FacingLeft;
            mv.Rig.Sprite.SetInstanceShaderParameter("attack_glow", mv.AttackGlow);
        }
    }

    private void AnimatePlazaAtmosphere(int sanctumHp, int sanctumMaxHp, int combo)
    {
        if (_stageHandles is null)
            return;

        var eclipse = Match3EffectsController.EclipseIntensity;
        var torchColor = new Color(1.0f, 0.54f, 0.16f).Lerp(new Color(1.0f, 0.20f, 0.14f), eclipse * 0.65f);
        for (var i = 0; i < _stageHandles.TorchLights.Count; i++)
        {
            var light = _stageHandles.TorchLights[i];
            if (GodotObject.IsInstanceValid(light))
            {
                var flicker = 2.35f + 0.38f * MathF.Sin(_elapsed * 10.5f + i * 2.1f)
                            + 0.18f * MathF.Sin(_elapsed * 23.0f + i * 4.7f);
                light.LightColor = torchColor;
                light.LightEnergy = flicker * (1f - Match3EffectsController.GameBoxOpenAmount);
            }
        }

        foreach (var fireMat in _stageHandles.BrazierFireMaterials)
        {
            if (GodotObject.IsInstanceValid(fireMat))
                fireMat.SetShaderParameter("u_eclipse", eclipse);
        }

        if (_stageHandles.BrazierFloorPoolMaterial is not null && GodotObject.IsInstanceValid(_stageHandles.BrazierFloorPoolMaterial))
        {
            var poolPulse = 0.36f + 0.07f * MathF.Sin(_elapsed * 8.4f);
            var poolCol = new Color(1.0f, 0.42f, 0.10f).Lerp(new Color(0.98f, 0.14f, 0.14f), eclipse * 0.60f);
            _stageHandles.BrazierFloorPoolMaterial.AlbedoColor = new Color(poolCol.R, poolCol.G, poolCol.B, poolPulse);
        }

        if (_stageHandles.SanctumWardMaterial is not null)
        {
            // Restrained antique-gold arcane ward ring (NEVER white-on-white glow soup drowning out the defenders!)
            var ratio = Mathf.Clamp((float)sanctumHp / sanctumMaxHp, 0f, 1f);
            var col = sanctumHp <= 2
                ? new Color(0.95f, 0.26f, 0.30f, 0.52f)
                : new Color(0.84f, 0.72f, 0.42f, 0.24f + 0.14f * ratio);
            var pulse = sanctumHp <= 2 ? 0.42f + 0.24f * MathF.Sin(_elapsed * 8f) : 0.18f + 0.10f * ratio;
            _stageHandles.SanctumWardMaterial.AlbedoColor = col;
            _stageHandles.SanctumWardMaterial.Emission = new Color(col.R, col.G, col.B);
            _stageHandles.SanctumWardMaterial.EmissionEnergyMultiplier = pulse;
        }

        if (_stageHandles.SanctumRuneShader is not null && GodotObject.IsInstanceValid(_stageHandles.SanctumRuneShader))
        {
            _stageHandles.SanctumRuneShader.SetShaderParameter("u_time", _elapsed);
            _stageHandles.SanctumRuneShader.SetShaderParameter("u_critical", sanctumHp <= 2 ? 1.0f : 0.0f);
            _stageHandles.SanctumRuneShader.SetShaderParameter("u_eclipse", eclipse);
            _stageHandles.SanctumRuneShader.SetShaderParameter("u_combo_boost", Mathf.Clamp((combo - 1) * 0.25f, 0f, 1f));
        }

        if (_stageHandles.DividerGemMaterial is not null)
        {
            var boost = combo >= 2 ? 0.9f + MathF.Min(combo, 6) * 0.22f : 0.55f + 0.12f * MathF.Sin(_elapsed * 3.2f);
            _stageHandles.DividerGemMaterial.EmissionEnergyMultiplier = boost;
        }
    }

    private Vector3 GetHeroMuzzleWorldPos()
    {
        if (_heroRig is null)
            return new Vector3(_plazaCenterX, _plazaCenterY + 0.30f, _plazaWorldZ + 0.24f);
        var mx = _heroFacingLeft ? -_heroRig.MuzzleOffset.X : _heroRig.MuzzleOffset.X;
        return new Vector3(_plazaCenterX + mx, _plazaCenterY + _heroRig.MuzzleOffset.Y, _plazaWorldZ + 0.24f);
    }

    private Vector3 GetMercMuzzleWorldPos(int mercIndex, Vector3 targetWorldPos)
    {
        if (mercIndex >= 0 && mercIndex < _mercVisuals.Count)
        {
            var mv = _mercVisuals[mercIndex];
            var dx = targetWorldPos.X - mv.BasePosition.X;
            if (MathF.Abs(dx) > 0.20f)
                mv.FacingLeft = dx < 0f;
            mv.FiringStanceTimer = 0.65f;
            mv.AttackGlow = 1.0f;
            var dirLen = MathF.Max(0.01f, MathF.Sqrt(dx * dx + (targetWorldPos.Y - mv.BasePosition.Y) * (targetWorldPos.Y - mv.BasePosition.Y)));
            mv.RecoilX = -(dx / dirLen) * 0.08f;
            mv.RecoilY = -((targetWorldPos.Y - mv.BasePosition.Y) / dirLen) * 0.08f;

            var ox = mv.FacingLeft ? -mv.Rig.MuzzleOffset.X : mv.Rig.MuzzleOffset.X;
            return mv.BasePosition + new Vector3(ox, mv.Rig.MuzzleOffset.Y, mv.Rig.MuzzleOffset.Z);
        }

        return GetHeroMuzzleWorldPos();
    }

    private void SpawnCurseHexBolt(List<BattleEnemyState> enemies)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var caster = enemies.Find(static e => e.Kind == BattleEnemyKind.Banshee || e.IsBoss);
        var start = caster is not null
            ? ArenaToWorld(caster.PosX, caster.PosY) + new Vector3(0f, 0.25f, 0.12f)
            : new Vector3(_plazaCenterX + 2.6f, _plazaCenterY + 1.5f, _plazaWorldZ + 0.25f);
        var end = new Vector3(3.4f, 0.1f, 0.35f);

        var root = new Node3D { Position = start };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.14f, Height = 0.28f, RadialSegments = 14, Rings = 8 },
            MaterialOverride = BattleVfxLibrary.CreateCurseOrbMaterial()
        });
        root.AddChild(BattleVfxLibrary.CreateProjectileTrailParticles(
            new Color(0.86f, 0.36f, 1.0f), new Color(0.32f, 0.06f, 0.56f), isCurse: true));
        _fxRoot.AddChild(root);

        _projectiles.Add(new ActiveProjectile
        {
            Node = root,
            Start = start,
            End = end,
            ArcHeight = 0.85f,
            ImpactColor = new Color(0.76f, 0.28f, 1.0f),
            ImpactRing = true,
            Age = 0f,
            Lifetime = 0.48f
        });
    }

    private void SpawnSilverBolt(Vector3 startPos, Vector3 targetWorldPos, int damage, bool hitRealEnemy, int targetEnemyId = 0)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        if (targetEnemyId > 0 && _enemyVisuals.TryGetValue(targetEnemyId, out var latchedVis))
            latchedVis.PendingImpactCount++;

        var isHeavy = damage >= 120;
        var coreColor = isHeavy ? new Color(1.0f, 0.90f, 0.55f) : new Color(0.85f, 0.96f, 1.0f);
        var edgeColor = isHeavy ? new Color(1.0f, 0.56f, 0.16f) : new Color(0.45f, 0.78f, 1.0f);

        var diff = targetWorldPos - startPos;
        var travelDist = startPos.DistanceTo(targetWorldPos);
        var travelTime = Mathf.Clamp(travelDist / 18f, 0.10f, 0.32f);

        SpawnTimedParticleBurst(startPos, coreColor, edgeColor, amount: isHeavy ? 8 : 5, speed: isHeavy ? 1.9f : 1.3f);
        if (_muzzleFlashLight is not null && GodotObject.IsInstanceValid(_muzzleFlashLight))
            _muzzleFlashLight.LightColor = edgeColor;

        var root = new Node3D
        {
            Position = startPos,
            Rotation = new Vector3(0f, 0f, MathF.Atan2(diff.Y, diff.X))
        };

        var boltTex = GothicCharacterFactory.LoadSpriteTexture("vfx_silver_bolt.png");
        if (boltTex is not null)
        {
            root.AddChild(new Sprite3D
            {
                Texture = boltTex,
                PixelSize = isHeavy ? 0.0040f : 0.0033f,
                Shaded = false,
                DoubleSided = true,
                Modulate = isHeavy ? new Color(1.0f, 0.92f, 0.72f) : Colors.White
            });
            // Subtle dark backing contrast ribbon + punchy glowing energy tail + radiant warhead bloom!
            root.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(isHeavy ? 1.24f : 0.98f, isHeavy ? 0.26f : 0.21f) },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.03f, 0.03f, 0.07f, 0.62f),
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
                },
                Position = new Vector3(isHeavy ? -0.34f : -0.26f, 0f, -0.018f)
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(isHeavy ? 1.46f : 1.12f, isHeavy ? 0.26f : 0.20f) },
                MaterialOverride = BattleVfxLibrary.CreateEnergyBoltMaterial(coreColor, edgeColor),
                Position = new Vector3(isHeavy ? -0.42f : -0.32f, 0f, -0.01f)
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(isHeavy ? 0.62f : 0.46f, isHeavy ? 0.62f : 0.46f) },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoTexture = BattleVfxLibrary.GetSoftParticleTexture(),
                    AlbedoColor = new Color(edgeColor.R, edgeColor.G, edgeColor.B, 0.88f),
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
                },
                Position = new Vector3(0.08f, 0f, 0.01f)
            });
        }
        else
        {
            root.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(isHeavy ? 0.78f : 0.62f, 0.11f) },
                MaterialOverride = BattleVfxLibrary.CreateEnergyBoltMaterial(coreColor, edgeColor)
            });
        }

        root.AddChild(BattleVfxLibrary.CreateProjectileTrailParticles(coreColor, edgeColor, isCurse: false));
        _fxRoot.AddChild(root);

        _projectiles.Add(new ActiveProjectile
        {
            Node = root,
            Start = startPos,
            End = targetWorldPos,
            ArcHeight = 0.01f,
            ImpactColor = edgeColor,
            ImpactRing = hitRealEnemy,
            TargetEnemyId = targetEnemyId,
            Age = 0f,
            Lifetime = travelTime
        });
    }

    private void SpawnHolyWaterVial(Vector3 fromPos, Vector3 toPos, bool evolved)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        // Luminous celestial sapphire-azure holy water comet arc (NO raw white dot!)
        var waterColor = evolved ? new Color(0.42f, 0.88f, 1.0f) : new Color(0.28f, 0.72f, 1.0f);
        var diff = toPos - fromPos;
        var root = new Node3D
        {
            Position = fromPos,
            Rotation = new Vector3(0f, 0f, MathF.Atan2(diff.Y, diff.X))
        };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(evolved ? 1.02f : 0.82f, evolved ? 0.28f : 0.22f) },
            MaterialOverride = BattleVfxLibrary.CreateEnergyBoltMaterial(new Color(0.84f, 0.98f, 1.0f), waterColor)
        });
        root.AddChild(BattleVfxLibrary.CreateProjectileTrailParticles(new Color(0.82f, 0.96f, 1.0f), waterColor, isCurse: false));
        _fxRoot.AddChild(root);

        _projectiles.Add(new ActiveProjectile
        {
            Node = root,
            Start = fromPos,
            End = toPos,
            ArcHeight = 0.78f,
            SpinSpeed = 0f,
            ImpactColor = waterColor,
            ImpactRing = true,
            ImpactRingScale = evolved ? 3.4f : 2.3f,
            ImpactRingLifetime = 0.78f,
            Age = 0f,
            Lifetime = 0.36f
        });
    }

    private void SpawnGemSynergyStream(int gemColor, Vector3 targetMercWorldPos)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var color = gemColor switch
        {
            0 => new Color(1.0f, 0.30f, 0.36f), // Ruby
            1 => new Color(0.32f, 0.76f, 1.0f), // Sapphire
            2 => new Color(0.26f, 0.95f, 0.56f), // Emerald
            3 => new Color(1.0f, 0.82f, 0.26f), // Topaz
            _ => new Color(0.84f, 0.42f, 1.0f)  // Amethyst Full-Squad Burst
        };

        var start = new Vector3(_dividerX - 0.55f, _plazaCenterY + ((float)_rng.NextDouble() - 0.5f) * 3.0f, _plazaWorldZ + 0.32f);
        var end = targetMercWorldPos + new Vector3(0f, 0.25f, 0.12f);
        var diff = end - start;
        var coreTint = color.Lerp(Colors.White, 0.42f);
        // Tapered glowing colored arcane comet ribbon oriented along flight tangent (ELIMINATES raw flat #FFFFFF circle dots!)
        var root = new Node3D
        {
            Position = start,
            Rotation = new Vector3(0f, 0f, MathF.Atan2(diff.Y, diff.X))
        };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(0.84f, 0.16f) },
            MaterialOverride = BattleVfxLibrary.CreateEnergyBoltMaterial(coreTint, color)
        });
        root.AddChild(BattleVfxLibrary.CreateProjectileTrailParticles(coreTint, color, isCurse: false));
        _fxRoot.AddChild(root);

        _projectiles.Add(new ActiveProjectile
        {
            Node = root,
            Start = start,
            End = end,
            ArcHeight = 0.45f,
            ImpactColor = color,
            ImpactRing = true,
            ImpactRingScale = 1.15f,
            ImpactRingLifetime = 0.24f,
            Age = 0f,
            Lifetime = 0.22f
        });
    }

    private void SpawnWeaponOrMercVfx(BattleVfxCue cue)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var to = ArenaToWorld(cue.ToX, cue.ToY) + new Vector3(0f, 0.22f, 0.12f);
        Vector3 from;
        if (cue.MercIndex >= 0)
        {
            from = GetMercMuzzleWorldPos(cue.MercIndex, to);
            if (cue.GemColor >= 0 && cue.MercIndex < _mercVisuals.Count)
                SpawnGemSynergyStream(cue.GemColor, _mercVisuals[cue.MercIndex].BasePosition);
        }
        else
        {
            from = cue.FromX == 0f && cue.FromY == 0f
                ? GetHeroMuzzleWorldPos()
                : ArenaToWorld(cue.FromX, cue.FromY) + new Vector3(0f, 0.22f, 0.12f);
        }

        switch (cue.Kind)
        {
            case "holy_water":
            case "merc_nun":
                SpawnHolyWaterVial(from, to, cue.Evolved);
                break;

            case "whirl_blade":
                SpawnOrbitingCrescentBlades(cue.Evolved);
                break;

            case "merc_whip":
                var whipColor = cue.Evolved ? new Color(1.0f, 0.28f, 0.38f) : new Color(0.96f, 0.78f, 0.42f);
                SpawnCurvedWhipArc(from, to, whipColor, cue.Evolved ? 0.13f : 0.085f);
                SpawnTimedParticleBurst(to, Colors.White, whipColor, amount: 9, speed: 2.4f);
                break;

            case "storm_staff":
                var boltColor = cue.Evolved ? new Color(0.65f, 0.96f, 1.0f) : new Color(1.0f, 0.92f, 0.45f);
                SpawnJaggedLightning(from, to, boltColor, cue.Evolved ? 0.12f : 0.085f);
                SpawnShockRing(to, boltColor, maxScale: 1.25f, lifetime: 0.22f);
                SpawnTimedParticleBurst(to, Colors.White, boltColor, amount: 8, speed: 2.6f);
                break;

            case "blood_scythe":
                var bloodColor = cue.Evolved ? new Color(1.0f, 0.16f, 0.32f) : new Color(0.86f, 0.16f, 0.52f);
                SpawnCurvedWhipArc(from, to, bloodColor, 0.14f);
                SpawnShockRing(to, bloodColor, maxScale: cue.Evolved ? 2.4f : 1.6f, lifetime: 0.26f);
                SpawnTimedParticleBurst(to, new Color(1f, 0.75f, 0.82f), bloodColor, amount: 12, speed: 2.8f);
                break;

            case "sanctum_hammer":
            case "merc_paladin":
                var center = new Vector3(_plazaCenterX, _plazaCenterY, _plazaWorldZ + 0.18f);
                var hammerColor = cue.Evolved ? new Color(1.0f, 0.82f, 0.26f) : new Color(0.76f, 0.88f, 1.0f);
                SpawnShockRing(center, hammerColor, maxScale: cue.Evolved ? 4.4f : 3.1f, lifetime: 0.32f);
                SpawnTimedParticleBurst(to, Colors.White, hammerColor, amount: 12, speed: 2.8f);
                break;

            case "longinus":
                SpawnEnergyBeam(from, to, new Color(1.0f, 0.88f, 0.42f), 0.26f);
                SpawnShockRing(to, new Color(1.0f, 0.85f, 0.35f), maxScale: 3.0f, lifetime: 0.30f);
                SpawnTimedParticleBurst(to, Colors.White, new Color(1.0f, 0.68f, 0.18f), amount: 18, speed: 3.6f);
                break;

            case "eclipse_pulse":
                var plazaCenter = new Vector3(_plazaCenterX, _plazaCenterY, _plazaWorldZ + 0.20f);
                SpawnShockRing(plazaCenter, new Color(0.64f, 0.42f, 1.0f), maxScale: 6.4f, lifetime: 0.42f);
                SpawnTimedParticleBurst(plazaCenter, new Color(0.95f, 0.88f, 1.0f), new Color(0.55f, 0.28f, 0.96f), amount: 18, speed: 3.2f);
                break;

            case "boss_phase2":
                SpawnShockRing(to, new Color(1.0f, 0.14f, 0.20f), maxScale: 4.8f, lifetime: 0.46f);
                SpawnShockRing(to, new Color(0.65f, 0.08f, 0.92f), maxScale: 3.4f, lifetime: 0.38f);
                SpawnTimedParticleBurst(to, new Color(1.0f, 0.78f, 0.72f), new Color(1.0f, 0.12f, 0.18f), amount: 26, speed: 4.2f);
                Match3AudioManager.Play(Match3Sfx.BombBlast, 0.78f);
                break;

            default:
                SpawnSilverBolt(from, to, cue.Evolved ? 150 : 60, hitRealEnemy: true);
                break;
        }
    }

    private void SpawnOrbitingCrescentBlades(bool evolved)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var bladeColor = evolved ? new Color(1.0f, 0.26f, 0.36f) : new Color(0.84f, 0.92f, 1.0f);
        var radius = (evolved ? 2.45f : 1.70f) * _plazaScale;
        var count = evolved ? 3 : 2;
        for (var i = 0; i < count; i++)
        {
            var angle = i * (MathF.Tau / count);
            var blade = new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(0.42f, 0.18f, 0.05f) },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = bladeColor,
                    EmissionEnabled = true,
                    Emission = bladeColor,
                    EmissionEnergyMultiplier = 1.35f,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
                }
            };
            _fxRoot.AddChild(blade);
            _orbitBlades.Add(new ActiveOrbitBlade
            {
                Node = blade,
                Angle = angle,
                Radius = radius,
                AngularSpeed = evolved ? 8.8f : 7.0f,
                Age = 0f,
                Lifetime = 0.56f
            });
        }
    }

    private void SpawnCurvedWhipArc(Vector3 from, Vector3 to, Color color, float thickness)
    {
        var diff = to - from;
        var len = MathF.Max(0.2f, diff.Length());
        var perp = new Vector3(-diff.Y / len, diff.X / len, 0f);
        var arcSign = (_rng.Next(2) == 0 ? 1f : -1f) * MathF.Min(0.65f, len * 0.22f);
        var prev = from;
        const int segs = 4;
        for (var i = 1; i <= segs; i++)
        {
            var t = (float)i / segs;
            var pt = from.Lerp(to, t) + perp * (MathF.Sin(t * MathF.PI) * arcSign);
            SpawnEnergyBeam(prev, pt, color, thickness * (1.1f - t * 0.45f), lifetime: 0.18f);
            prev = pt;
        }
    }

    private void SpawnJaggedLightning(Vector3 from, Vector3 to, Color color, float thickness)
    {
        var diff = to - from;
        var len = MathF.Max(0.2f, diff.Length());
        var perp = new Vector3(-diff.Y / len, diff.X / len, 0f);
        var prev = from;
        const int segs = 4;
        for (var i = 1; i <= segs; i++)
        {
            var t = (float)i / segs;
            var jitter = i < segs ? ((float)_rng.NextDouble() - 0.5f) * 0.42f : 0f;
            var pt = from.Lerp(to, t) + perp * jitter;
            SpawnEnergyBeam(prev, pt, color, thickness, lifetime: 0.20f);
            prev = pt;
        }
    }

    private void SpawnEnergyBeam(Vector3 from, Vector3 to, Color color, float thickness, float lifetime = 0.22f)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var mat = BattleVfxLibrary.CreateEnergyBoltMaterial(Colors.White, color);
        var mid = (from + to) * 0.5f;
        var len = MathF.Max(0.20f, from.DistanceTo(to));
        var beam = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(len, thickness) },
            MaterialOverride = mat,
            Position = mid
        };
        var diff = to - from;
        beam.Rotation = new Vector3(0f, 0f, MathF.Atan2(diff.Y, diff.X));
        _fxRoot.AddChild(beam);
        _timedFx.Add(new TimedFxNode { Node = beam, Age = 0f, Lifetime = lifetime });
    }

    private void SpawnHolySmitePillar(List<BattleEnemyState> enemies)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        Vector3 origin;
        if (enemies.Count > 0)
        {
            var (cx, cy) = BattleRules.FindDensestCluster(enemies, 2.2f);
            origin = ArenaToWorld(cx, cy);
        }
        else
        {
            origin = new Vector3(_plazaCenterX, _plazaCenterY, _plazaWorldZ + 0.18f);
        }

        var pillar = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.50f, BottomRadius = 0.85f, Height = 5.0f, RadialSegments = 20, CapTop = false, CapBottom = false },
            MaterialOverride = BattleVfxLibrary.CreateHolyPillarMaterial(),
            Position = new Vector3(origin.X, origin.Y + 2.2f, origin.Z + 0.10f)
        };
        pillar.SetInstanceShaderParameter("alpha_fade", 1.0f);
        _fxRoot.AddChild(pillar);
        _smites.Add(new ActiveSmitePillar { Node = pillar, Age = 0f, Lifetime = 0.52f });

        SpawnShockRing(origin + new Vector3(0f, 0f, 0.08f), new Color(1.0f, 0.82f, 0.34f), maxScale: 3.6f, lifetime: 0.34f);
        SpawnTimedParticleBurst(origin + new Vector3(0f, 0.20f, 0.12f), new Color(1.0f, 0.94f, 0.64f), new Color(1.0f, 0.56f, 0.12f), amount: 18, speed: 3.1f);
    }

    private void SpawnDeathBurst(Vector3 origin, Color color)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 0.85f
        };

        for (var i = 0; i < 7; i++)
        {
            var angle = (float)(_rng.NextDouble() * Math.Tau);
            var speed = 1.4f + (float)_rng.NextDouble() * 2.2f;
            var node = new MeshInstance3D
            {
                Mesh = GemMeshLibrary.GetShardMesh(),
                MaterialOverride = mat,
                Position = origin,
                Scale = Vector3.One * 0.62f
            };
            _fxRoot.AddChild(node);

            _bursts.Add(new ActiveDeathBurst
            {
                Node = node,
                Velocity = new Vector3(MathF.Cos(angle) * speed, 1.8f + (float)_rng.NextDouble() * 1.8f, MathF.Sin(angle) * speed * 0.4f),
                Age = 0f,
                Lifetime = 0.38f
            });
        }
    }

    private void UpdateProjectiles(float dt)
    {
        for (var i = _projectiles.Count - 1; i >= 0; i--)
        {
            var proj = _projectiles[i];
            proj.Age += dt;
            if (!GodotObject.IsInstanceValid(proj.Node) || proj.Age >= proj.Lifetime)
            {
                if (proj.TargetEnemyId > 0 && _enemyVisuals.TryGetValue(proj.TargetEnemyId, out var hitVis))
                {
                    hitVis.PendingImpactCount = Math.Max(0, hitVis.PendingImpactCount - 1);
                    hitVis.HitFlash = 1.0f;
                    hitVis.DisplayedHp = hitVis.LastHp;
                    var d = MathF.Max(0.01f, hitVis.LogicalDistance);
                    var push = hitVis.IsBoss ? 0.75f : 1.85f;
                    hitVis.VisualVelX += (hitVis.LogicalPosX / d) * push;
                    hitVis.VisualVelY += (hitVis.LogicalPosY / d) * push;

                    if (hitVis.PendingDeath && hitVis.PendingImpactCount == 0)
                    {
                        if (GodotObject.IsInstanceValid(hitVis.Rig.Root))
                        {
                            SpawnDeathBurst(hitVis.Rig.Root.Position + new Vector3(0f, 0.24f, 0.08f), hitVis.Rig.BaseBurstColor);
                            hitVis.Rig.Root.QueueFree();
                        }

                        Match3AudioManager.Play(Match3Sfx.EnemyKill);
                        _enemyVisuals.Remove(proj.TargetEnemyId);
                    }
                    else
                    {
                        Match3AudioManager.Play(Match3Sfx.EnemyHit);
                    }
                }

                if (proj.ImpactRing)
                {
                    SpawnShockRing(proj.End, proj.ImpactColor, maxScale: proj.ImpactRingScale, lifetime: proj.ImpactRingLifetime);
                    SpawnTimedParticleBurst(proj.End, Colors.White, proj.ImpactColor, amount: 9, speed: 2.5f);
                }

                if (GodotObject.IsInstanceValid(proj.Node))
                    proj.Node.QueueFree();
                _projectiles.RemoveAt(i);
                continue;
            }

            var t = Mathf.Clamp(proj.Age / proj.Lifetime, 0f, 1f);
            var prevPos = proj.Node.Position;
            var pos = proj.Start.Lerp(proj.End, t);
            pos.Y += MathF.Sin(t * MathF.PI) * proj.ArcHeight;
            proj.Node.Position = pos;
            if (proj.SpinSpeed > 0f)
            {
                proj.Node.RotateZ(dt * proj.SpinSpeed);
            }
            else
            {
                var vel = pos - prevPos;
                if (vel.LengthSquared() > 0.00001f)
                    proj.Node.Rotation = new Vector3(0f, 0f, MathF.Atan2(vel.Y, vel.X));
            }
        }
    }

    private void SpawnShockRing(Vector3 origin, Color color, float maxScale, float lifetime = 0.26f)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var mat = BattleVfxLibrary.CreateShockRingMaterial(color);
        var ring = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(0.72f, 0.72f) },
            MaterialOverride = mat,
            Position = new Vector3(origin.X, origin.Y, _plazaWorldZ + 0.08f),
            Scale = new Vector3(0.32f, 0.32f, 0.32f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _fxRoot.AddChild(ring);
        _rings.Add(new ActiveShockRing
        {
            Node = ring,
            Material = mat,
            MaxScale = maxScale,
            Age = 0f,
            Lifetime = lifetime
        });
    }

    private void SpawnTimedParticleBurst(Vector3 origin, Color coreColor, Color fadeColor, int amount, float speed)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var emitter = BattleVfxLibrary.CreateOneShotBurstParticles(coreColor, fadeColor, amount, speed);
        emitter.Position = origin;
        _fxRoot.AddChild(emitter);
        _timedFx.Add(new TimedFxNode { Node = emitter, Age = 0f, Lifetime = 0.50f });
    }

    private void UpdateDeathBursts(float dt)
    {
        for (var i = _bursts.Count - 1; i >= 0; i--)
        {
            var burst = _bursts[i];
            burst.Age += dt;
            if (!GodotObject.IsInstanceValid(burst.Node) || burst.Age >= burst.Lifetime)
            {
                if (GodotObject.IsInstanceValid(burst.Node))
                    burst.Node.QueueFree();
                _bursts.RemoveAt(i);
                continue;
            }

            burst.Velocity += new Vector3(0f, -10f * dt, 0f);
            burst.Node.Position += burst.Velocity * dt;
            burst.Node.RotateY(dt * 8f);
            var s = MathF.Max(0.02f, (1f - burst.Age / burst.Lifetime) * 0.65f);
            burst.Node.Scale = new Vector3(s, s, s);
        }
    }

    private void UpdateSmitePillars(float dt)
    {
        for (var i = _smites.Count - 1; i >= 0; i--)
        {
            var smite = _smites[i];
            smite.Age += dt;
            if (!GodotObject.IsInstanceValid(smite.Node) || smite.Age >= smite.Lifetime)
            {
                if (GodotObject.IsInstanceValid(smite.Node))
                    smite.Node.QueueFree();
                _smites.RemoveAt(i);
                continue;
            }

            var t = Mathf.Clamp(smite.Age / smite.Lifetime, 0f, 1f);
            var width = Mathf.Lerp(1.05f, 0.22f, t * t);
            smite.Node.Scale = new Vector3(width, 1f, width);
            smite.Node.SetInstanceShaderParameter("alpha_fade", 1f - t);
        }
    }

    private void UpdateShockRings(float dt)
    {
        for (var i = _rings.Count - 1; i >= 0; i--)
        {
            var ring = _rings[i];
            ring.Age += dt;
            if (!GodotObject.IsInstanceValid(ring.Node) || ring.Age >= ring.Lifetime)
            {
                if (GodotObject.IsInstanceValid(ring.Node))
                    ring.Node.QueueFree();
                _rings.RemoveAt(i);
                continue;
            }

            var t = Mathf.Clamp(ring.Age / ring.Lifetime, 0f, 1f);
            var eased = 1f - MathF.Pow(1f - t, 3f);
            var s = Mathf.Lerp(0.32f, ring.MaxScale, eased);
            ring.Node.Scale = new Vector3(s, s, s);
            ring.Material.SetShaderParameter("ring_alpha", (1f - t) * 0.88f);
        }
    }

    private void UpdateOrbitBlades(float dt)
    {
        for (var i = _orbitBlades.Count - 1; i >= 0; i--)
        {
            var blade = _orbitBlades[i];
            blade.Age += dt;
            if (!GodotObject.IsInstanceValid(blade.Node) || blade.Age >= blade.Lifetime)
            {
                if (GodotObject.IsInstanceValid(blade.Node))
                    blade.Node.QueueFree();
                _orbitBlades.RemoveAt(i);
                continue;
            }

            blade.Angle += blade.AngularSpeed * dt;
            var x = _plazaCenterX + MathF.Cos(blade.Angle) * blade.Radius;
            var y = _plazaCenterY + MathF.Sin(blade.Angle) * blade.Radius;
            blade.Node.Position = new Vector3(x, y, _plazaWorldZ + 0.24f);
            blade.Node.Rotation = new Vector3(0f, 0f, blade.Angle + MathF.PI * 0.5f);
        }
    }

    private void UpdateTimedFx(float dt)
    {
        for (var i = _timedFx.Count - 1; i >= 0; i--)
        {
            var fx = _timedFx[i];
            fx.Age += dt;
            if (!GodotObject.IsInstanceValid(fx.Node) || fx.Age >= fx.Lifetime)
            {
                if (GodotObject.IsInstanceValid(fx.Node))
                    fx.Node.QueueFree();
                _timedFx.RemoveAt(i);
            }
        }
    }

    private void ResetVisuals()
    {
        _enemyVisuals.Clear();
        _mercVisuals.Clear();
        _projectiles.Clear();
        _bursts.Clear();
        _smites.Clear();
        _rings.Clear();
        _orbitBlades.Clear();
        _timedFx.Clear();
        _bossBarRoot = null;
        _bossBarFill = null;
        _bossBarLabel = null;
        _renderedMercsKey = string.Empty;
        HasActiveCombatProjectiles = false;
    }

    private void UpdateArenaBossBar(BattleEnemyState? boss)
    {
        if (_bossBarRoot is null || !GodotObject.IsInstanceValid(_bossBarRoot))
            return;

        var show = boss is not null
            && Match3EffectsController.MenuPoseAmount < 0.12f
            && Match3EffectsController.GameBoxOpenAmount < 0.12f;
        _bossBarRoot.Visible = show;
        if (!show || boss is null)
            return;

        if (_bossBarFill is not null && GodotObject.IsInstanceValid(_bossBarFill))
        {
            var ratio = boss.MaxHp > 0 ? Mathf.Clamp((float)boss.Hp / boss.MaxHp, 0.01f, 1f) : 0.01f;
            _bossBarFill.Scale = new Vector3(ratio, 1f, 1f);
            _bossBarFill.Position = new Vector3(-(1f - ratio) * _bossBarHalfWidth, -0.08f, 0.008f);
        }

        if (_bossBarLabel is not null && GodotObject.IsInstanceValid(_bossBarLabel))
        {
            var sysBb = _entry.Context.State.Blackboard.SystemBlackboard;
            var (foundLang, savedLang) = sysBb.TryGet<string>(Match3Keys.SystemLangKey);
            var isEn = foundLang && string.Equals(savedLang, Match3Loc.LangEn, StringComparison.OrdinalIgnoreCase);
            _bossBarLabel.Text = boss.BossVariant switch
            {
                1 => isEn ? "✦ OBSIDIAN GARGOYLE OVERLORD ✦" : "✦ 黑曜石像鬼领主 ✦",
                2 => isEn ? "✦ CRIMSON ARCHBISHOP ✦" : "✦ 猩红大主教 ✦",
                _ => isEn ? "✦ BLOOD MOON LORD DRACULA ✦" : "✦ 血月领主 · 德古拉 ✦"
            };
        }
    }

    private void ResolveHpBarOverlaps(List<(EnemyVisual Vis, bool IsElite)> bars, bool hasBossAlive)
    {
        if (bars.Count == 0)
            return;

        // Place Elite bars first so high-priority threats hold exact positions; smaller fodder bars yield cleanly!
        bars.Sort(static (a, b) => b.IsElite.CompareTo(a.IsElite));

        const float minGapY = 0.25f;
        const float safeHalfX = _plazaSize * 0.415f;
        var maxY = _plazaCenterY + _plazaSize * 0.432f - (hasBossAlive ? 0.72f : 0.14f);
        var minY = _plazaCenterY - _plazaSize * 0.420f;
        var placed = new List<(float X, float Y, float HalfW, float HalfH)>(bars.Count + _mercVisuals.Count + 1);

        // Pre-reserve Hero & Mercenary figurine zones so NO enemy HP bar can EVER cut across an ally's base ring!
        placed.Add((_plazaCenterX, _plazaCenterY + 0.18f, 0.58f, 0.52f));
        foreach (var mv in _mercVisuals)
            placed.Add((mv.BasePosition.X, mv.BasePosition.Y + 0.14f, 0.54f, 0.48f));

        foreach (var (vis, _) in bars)
        {
            var rootPos = vis.Rig.Root.Position;
            var wx = rootPos.X;
            var wy = rootPos.Y + vis.Rig.HpBarY;
            var hw = vis.Rig.HpBarWidth * 0.5f + 0.08f;
            const float hh = minGapY * 0.5f;

            // Check up to 5 vertical nudges to guarantee ZERO overlap with other HP bars OR ally figurines
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var collided = false;
                foreach (var other in placed)
                {
                    if (MathF.Abs(wx - other.X) < (hw + other.HalfW) && MathF.Abs(wy - other.Y) < (hh + other.HalfH))
                    {
                        wy = wy >= other.Y ? other.Y + hh + other.HalfH + 0.02f : other.Y - hh - other.HalfH - 0.02f;
                        collided = true;
                        break;
                    }
                }

                if (!collided)
                    break;
            }

            wx = Mathf.Clamp(wx, _plazaCenterX - safeHalfX + hw, _plazaCenterX + safeHalfX - hw);
            wy = Mathf.Clamp(wy, minY, maxY);

            // If still colliding after vertical clamp (extreme cluster or right across an ally), hide secondary bar cleanly!
            var stillOverlaps = false;
            foreach (var other in placed)
            {
                if (MathF.Abs(wx - other.X) < (hw + other.HalfW - 0.03f) && MathF.Abs(wy - other.Y) < (hh + other.HalfH - 0.02f))
                {
                    stillOverlaps = true;
                    break;
                }
            }

            if (stillOverlaps)
            {
                vis.Rig.HpGroup.Visible = false;
                vis.Rig.HpFill.Visible = false;
                continue;
            }

            vis.Rig.HpGroup.Position = new Vector3(wx - rootPos.X, wy - rootPos.Y, 0.560f);
            placed.Add((wx, wy, hw, hh));
        }
    }

    private static Vector3 ArenaToWorld(float posX, float posY)
    {
        var wx = _plazaCenterX + posX * _plazaScale;
        var wy = _plazaCenterY + posY * _plazaScale;
        // Subtle Y-sorting: units lower on screen (smaller Y) render slightly closer to the camera (+Z)
        var wz = _plazaWorldZ + 0.14f - posY * 0.012f;
        return new Vector3(wx, wy, wz);
    }

    private static BattleEnemyState GetClosestEnemy(List<BattleEnemyState> enemies)
    {
        var best = enemies[0];
        for (var i = 1; i < enemies.Count; i++)
        {
            if (enemies[i].Distance < best.Distance)
                best = enemies[i];
        }

        return best;
    }

    private static Vector3 KeepClearOfCornerBraziers(Vector3 worldPos, float extraNorthHeadroom = 0f)
    {
        // Generous exclusion zone around all 4 lit corner braziers so even large Elite Gargoyles & HP bars never touch the fire bowls!
        var cornerOffset = _plazaSize * 0.381f;
        const float safeRadius = 1.54f;
        float[] sx = [-1f, 1f];
        float[] sy = [-1f, 1f];
        foreach (var xSign in sx)
        {
            foreach (var ySign in sy)
            {
                var bx = _plazaCenterX + xSign * cornerOffset;
                var by = _plazaCenterY + ySign * cornerOffset;
                var dx = worldPos.X - bx;
                var dy = worldPos.Y - by;
                var distSq = dx * dx + dy * dy;
                if (distSq < safeRadius * safeRadius)
                {
                    // Push cleanly inward toward the plaza center along the diagonal away from the brazier flame
                    var toCenterX = _plazaCenterX - bx;
                    var toCenterY = _plazaCenterY - by;
                    var len = MathF.Max(0.01f, MathF.Sqrt(toCenterX * toCenterX + toCenterY * toCenterY));
                    worldPos = new Vector3(bx + (toCenterX / len) * safeRadius, by + (toCenterY / len) * safeRadius, worldPos.Z);
                }
            }
        }

        // Keep rendered enemies strictly inside the inner gold Sanctum border (+ north headroom for HP bars & Boss Bar!)
        const float innerLimit = _plazaSize * 0.432f;
        var clampedX = Mathf.Clamp(worldPos.X, _plazaCenterX - innerLimit, _plazaCenterX + innerLimit);
        var clampedY = Mathf.Clamp(worldPos.Y, _plazaCenterY - innerLimit, _plazaCenterY + innerLimit - 0.56f - extraNorthHeadroom);
        return new Vector3(clampedX, clampedY, worldPos.Z);
    }

    private sealed class MercVisual
    {
        public required GothicCharacterFactory.MercRig Rig { get; init; }
        public Vector3 BasePosition { get; init; }
        public bool FacingLeft { get; set; }
        public bool ShowingAction { get; set; }
        public float FiringStanceTimer { get; set; }
        public float AttackGlow { get; set; }
        public float RecoilX { get; set; }
        public float RecoilY { get; set; }
    }

    private sealed class EnemyVisual
    {
        public required GothicCharacterFactory.EnemyRig Rig { get; init; }
        public BattleEnemyKind Kind { get; init; }
        public int MaxHp { get; init; }
        public int LastHp { get; set; }
        public int DisplayedHp { get; set; }
        public bool IsBoss { get; init; }
        public int PendingImpactCount { get; set; }
        public bool PendingDeath { get; set; }
        public float LogicalPosX { get; set; }
        public float LogicalPosY { get; set; }
        public float LogicalDistance { get; set; }
        public float HitFlash { get; set; }
        public float VisualX { get; set; }
        public float VisualY { get; set; }
        public float VisualZ { get; set; }
        public float VisualVelX { get; set; }
        public float VisualVelY { get; set; }
        public MeshInstance3D? WardRing { get; set; }
        public ShaderMaterial? WardShaderMat { get; set; }
    }

    private sealed class ActiveProjectile
    {
        public required Node3D Node { get; init; }
        public Vector3 Start { get; init; }
        public Vector3 End { get; init; }
        public float ArcHeight { get; init; }
        public float SpinSpeed { get; init; }
        public Color ImpactColor { get; init; }
        public bool ImpactRing { get; init; }
        public float ImpactRingScale { get; init; } = 1.15f;
        public float ImpactRingLifetime { get; init; } = 0.24f;
        public int TargetEnemyId { get; init; }
        public float Age { get; set; }
        public float Lifetime { get; init; }
    }

    private sealed class ActiveDeathBurst
    {
        public required MeshInstance3D Node { get; init; }
        public Vector3 Velocity { get; set; }
        public float Age { get; set; }
        public float Lifetime { get; init; }
    }

    private sealed class ActiveSmitePillar
    {
        public required MeshInstance3D Node { get; init; }
        public float Age { get; set; }
        public float Lifetime { get; init; }
    }

    private sealed class ActiveShockRing
    {
        public required MeshInstance3D Node { get; init; }
        public required ShaderMaterial Material { get; init; }
        public float MaxScale { get; init; }
        public float Age { get; set; }
        public float Lifetime { get; init; }
    }

    private sealed class ActiveOrbitBlade
    {
        public required MeshInstance3D Node { get; init; }
        public float Angle { get; set; }
        public float Radius { get; init; }
        public float AngularSpeed { get; init; }
        public float Age { get; set; }
        public float Lifetime { get; init; }
    }

    private sealed class TimedFxNode
    {
        public required Node3D Node { get; init; }
        public float Age { get; set; }
        public float Lifetime { get; init; }
    }
}
