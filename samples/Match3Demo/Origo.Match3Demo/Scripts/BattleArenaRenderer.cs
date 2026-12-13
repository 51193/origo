using System;
using System.Collections.Generic;
using Godot;
using Origo.Core.Abstractions.Lifecycle;
using Origo.GodotAdapter;
using Origo.Match3Demo.Logic;

namespace Origo.Match3Demo;

/// <summary>
///     3D presentation renderer for the Blood Moon Gothic Cathedral corridor next
///     to the Match-3 board. Drives the Vampire Hunter hero rig, flapping Bat-Fiends,
///     Vampire Nobles, Blood Gargoyle Lords, flickering wall torches, silver crossbow
///     bolts, and holy smite pillars directly from the SND <c>battle</c> entity.
/// </summary>
public partial class BattleArenaRenderer : Node
{
    private const float _heroWorldX = 6.65f;
    private const float _portalWorldX = 12.85f;
    private const float _floorWorldY = -2.25f;
    private const float _arenaWorldZ = -0.05f;

    private readonly Match3Entry _entry;
    private readonly Dictionary<int, EnemyVisual> _enemyVisuals = [];
    private readonly List<ActiveProjectile> _projectiles = [];
    private readonly List<ActiveDeathBurst> _bursts = [];
    private readonly List<ActiveSmitePillar> _smites = [];
    private readonly List<ActiveShockRing> _rings = [];
    private readonly List<TimedFxNode> _timedFx = [];
    private readonly Random _rng = new(20261214);

    private ISessionRun? _trackedSession;
    private int _lastAttackSeq;
    private int _lastMeteorSeq;
    private int _lastCurseSeq;
    private float _elapsed;
    private float _heroRecoilPos;
    private float _heroRecoilVel;
    private float _heroAttackGlow;
    private OmniLight3D? _muzzleFlashLight;

    private Node3D? _arenaRoot;
    private GothicCharacterFactory.ArenaStageHandles? _stageHandles;
    private GothicCharacterFactory.HeroRig? _heroRig;
    private Node3D? _enemiesRoot;
    private Node3D? _fxRoot;

    /// <summary>Creates the battle arena renderer bound to <paramref name="entry" />.</summary>
    public BattleArenaRenderer(Match3Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entry = entry;
    }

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
            _heroRecoilPos = 0f;
            _heroRecoilVel = 0f;
            _heroAttackGlow = 0f;
            ResetVisuals();
            BuildArenaStage(arenaHost);
        }

        var enemies = BattleRules.DeserializeEnemies(battle.TryGetData<string>(Match3Keys.BattleEnemiesJson).value);
        var gameOver = battle.TryGetData<bool>(Match3Keys.BattleGameOver).value;
        var frozen = battle.TryGetData<float>(Match3Keys.AugmentsFreezeTimer).value > 0.01f;
        var attackSeq = battle.TryGetData<int>(Match3Keys.BattleLastAttackSeq).value;
        var attackDamage = battle.TryGetData<int>(Match3Keys.BattleLastAttackDamage).value;
        var attackTargetId = battle.TryGetData<int>(Match3Keys.BattleLastAttackTargetId).value;
        var meteorSeq = battle.TryGetData<int>(Match3Keys.BattleMeteorSeq).value;
        var curseSeq = battle.TryGetData<int>(Match3Keys.BattleCurseCastSeq).value;

        // Resolve bolt target BEFORE SyncEnemies removes enemies slain by this exact shot.
        if (attackSeq > _lastAttackSeq)
        {
            _lastAttackSeq = attackSeq;
            var isHeavy = attackDamage >= 120;
            _heroRecoilVel = isHeavy ? -3.4f : -2.3f;
            _heroAttackGlow = 1.0f;

            float targetX;
            bool hitRealEnemy;
            if (attackTargetId > 0 && _enemyVisuals.TryGetValue(attackTargetId, out var hitVis))
            {
                targetX = hitVis.VisualX;
                hitRealEnemy = true;
            }
            else if (enemies.Count > 0)
            {
                targetX = DistanceToWorldX(GetClosestDistance(enemies));
                hitRealEnemy = true;
            }
            else
            {
                // Empty corridor: fly all the way into the Crypt Portal instead of vanishing mid-air!
                targetX = _portalWorldX + 0.15f;
                hitRealEnemy = false;
            }

            SpawnSilverBolt(targetX, attackDamage, hitRealEnemy);
        }
        else if (attackSeq < _lastAttackSeq)
        {
            _lastAttackSeq = attackSeq;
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
            SpawnHolySmitePillar();
        }
        else if (meteorSeq < _lastMeteorSeq)
        {
            _lastMeteorSeq = meteorSeq;
        }

        AnimateHero(gameOver, dt);
        AnimateCathedral();
        UpdateProjectiles(dt);
        UpdateDeathBursts(dt);
        UpdateSmitePillars(dt);
        UpdateShockRings(dt);
        UpdateTimedFx(dt);
    }

    private void BuildArenaStage(Node3D root)
    {
        foreach (var child in root.GetChildren())
            child.QueueFree();

        var dangerX = DistanceToWorldX(Match3Keys.BattleHeroContactDistance);
        _stageHandles = GothicCharacterFactory.BuildGothicCorridor(
            root, _heroWorldX, _portalWorldX, _floorWorldY, _arenaWorldZ, dangerX);

        _heroRig = GothicCharacterFactory.BuildVampireHunter();
        _heroRig.Root.Position = new Vector3(_heroWorldX, _floorWorldY, _arenaWorldZ);
        root.AddChild(_heroRig.Root);

        _muzzleFlashLight = new OmniLight3D
        {
            Name = "HeroMuzzleFlashLight",
            Position = new Vector3(_heroWorldX + 0.65f, _floorWorldY + 0.92f, _arenaWorldZ + 0.45f),
            LightColor = new Color(0.75f, 0.92f, 1.0f),
            LightEnergy = 0f,
            OmniRange = 3.8f,
            OmniAttenuation = 1.5f
        };
        root.AddChild(_muzzleFlashLight);

        _enemiesRoot = new Node3D { Name = "Enemies" };
        root.AddChild(_enemiesRoot);

        _fxRoot = new Node3D { Name = "BattleFx" };
        root.AddChild(_fxRoot);
    }

    private void SyncEnemies(List<BattleEnemyState> enemies, bool frozen, float dt)
    {
        if (_enemiesRoot is null || !GodotObject.IsInstanceValid(_enemiesRoot))
            return;

        var liveIds = new HashSet<int>();
        foreach (var state in enemies)
        {
            liveIds.Add(state.Id);
            var targetX = DistanceToWorldX(state.Distance);
            if (!_enemyVisuals.TryGetValue(state.Id, out var vis))
            {
                var rig = GothicCharacterFactory.BuildUndeadEnemy(state);
                _enemiesRoot.AddChild(rig.Root);
                vis = new EnemyVisual
                {
                    Rig = rig,
                    Kind = state.Kind,
                    LastHp = state.Hp,
                    VisualX = targetX,
                    VisualVelX = 0f
                };
                _enemyVisuals[state.Id] = vis;
            }

            if (state.Hp < vis.LastHp)
            {
                vis.HitFlash = 1.0f;
                // Crisp physical knockback impulse away from the Vampire Hunter's bolt.
                vis.VisualVelX += state.IsBoss ? 1.15f : 2.35f;
            }

            vis.LastHp = state.Hp;
            vis.HitFlash = MathF.Max(0f, vis.HitFlash - dt * 5.8f);

            // Second-order damped spring tracking logical X so knockback recoils smoothly.
            var springAcc = (targetX - vis.VisualX) * 110f - vis.VisualVelX * 16f;
            vis.VisualVelX += springAcc * dt;
            vis.VisualX += vis.VisualVelX * dt;

            // Grounded gait or winged hover — ZERO cheap rubber sprite stretching!
            var bob = frozen
                ? 0f
                : state.Kind switch
                {
                    BattleEnemyKind.Goblin => 0.22f + MathF.Sin(_elapsed * 6.8f + state.Id * 1.3f) * 0.12f,
                    BattleEnemyKind.Banshee => 0.26f + MathF.Sin(_elapsed * 3.6f + state.Id) * 0.09f,
                    BattleEnemyKind.Orc => MathF.Abs(MathF.Sin(_elapsed * 4.2f + state.Id)) * 0.055f,
                    BattleEnemyKind.Boss => 0.12f + MathF.Sin(_elapsed * 2.4f + state.Id) * 0.07f,
                    _ => MathF.Abs(MathF.Sin(_elapsed * 3.2f + state.Id)) * 0.045f
                };

            vis.Rig.Root.Position = new Vector3(vis.VisualX, _floorWorldY + bob, _arenaWorldZ);
            vis.Rig.Sprite.Scale = Vector3.One;

            // Subtle physical lean from knockback velocity + gentle flying bank angle.
            var leanDeg = Mathf.Clamp(-vis.VisualVelX * 4.5f, -14f, 14f);
            if (!frozen && (state.Kind == BattleEnemyKind.Goblin || state.Kind == BattleEnemyKind.Banshee))
                leanDeg += MathF.Sin(_elapsed * 3.2f + state.Id) * 2.2f;
            vis.Rig.Sprite.RotationDegrees = new Vector3(0f, 0f, leanDeg);

            // Shader-driven status feedback: crisp hit flash, ice glaze, and crimson danger rim.
            vis.Rig.Sprite.SetInstanceShaderParameter("hit_flash", vis.HitFlash);
            vis.Rig.Sprite.SetInstanceShaderParameter("frost_amount", frozen ? 1.0f : 0.0f);
            vis.Rig.Sprite.SetInstanceShaderParameter("danger_rim", !frozen && state.Distance < 2.6f ? 1.0f : 0.0f);
            vis.Rig.Sprite.SetInstanceShaderParameter("sway_strength", frozen ? 0.0f : vis.Rig.SwayStrength);

            // Update overhead HP bar
            var ratio = state.MaxHp > 0 ? Mathf.Clamp((float)state.Hp / state.MaxHp, 0.01f, 1f) : 0.01f;
            vis.Rig.HpFill.Scale = new Vector3(ratio, 1f, 1f);
            vis.Rig.HpFill.Position = new Vector3(-(1f - ratio) * vis.Rig.HpBarHalfWidth, vis.Rig.HpBarY, 0.02f);
        }

        // Remove slain undead and burst them into crimson ash + silver sparks
        var removedIds = new List<int>();
        foreach (var (id, vis) in _enemyVisuals)
        {
            if (liveIds.Contains(id))
                continue;

            removedIds.Add(id);
            if (GodotObject.IsInstanceValid(vis.Rig.Root))
            {
                SpawnDeathBurst(vis.Rig.Root.Position + new Vector3(0f, 0.75f, 0f), vis.Rig.BaseBurstColor);
                vis.Rig.Root.QueueFree();
            }
        }

        foreach (var id in removedIds)
            _enemyVisuals.Remove(id);
    }

    private void AnimateHero(bool gameOver, float dt)
    {
        if (_heroRig is null || !GodotObject.IsInstanceValid(_heroRig.Root))
            return;

        _heroAttackGlow = MathF.Max(0f, _heroAttackGlow - dt * 5.5f);
        if (_muzzleFlashLight is not null && GodotObject.IsInstanceValid(_muzzleFlashLight))
            _muzzleFlashLight.LightEnergy = _heroAttackGlow * 1.45f;

        if (gameOver)
        {
            _heroRig.Root.RotationDegrees = _heroRig.Root.RotationDegrees.Lerp(new Vector3(0f, 0f, 82f), Mathf.Min(1f, dt * 8f));
            return;
        }

        // Second-order damped recoil spring in X (crisp kick-back on bolt fire, smooth recovery; ZERO sprite stretching).
        var recoilAcc = -_heroRecoilPos * 185f - _heroRecoilVel * 20f;
        _heroRecoilVel += recoilAcc * dt;
        _heroRecoilPos += _heroRecoilVel * dt;
        if (MathF.Abs(_heroRecoilPos) < 0.001f && MathF.Abs(_heroRecoilVel) < 0.01f)
        {
            _heroRecoilPos = 0f;
            _heroRecoilVel = 0f;
        }

        _heroRig.Root.Position = new Vector3(_heroWorldX + _heroRecoilPos, _floorWorldY, _arenaWorldZ);
        _heroRig.Root.RotationDegrees = new Vector3(0f, 0f, Mathf.Clamp(-_heroRecoilPos * 24f, -8f, 10f));
        _heroRig.Sprite.Scale = Vector3.One;
        _heroRig.Sprite.SetInstanceShaderParameter("attack_glow", _heroAttackGlow);
    }

    private void SpawnCurseHexBolt(List<BattleEnemyState> enemies)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var caster = enemies.Find(static e => e.Kind == BattleEnemyKind.Banshee || e.IsBoss);
        var startX = caster is not null ? DistanceToWorldX(caster.Distance) : _portalWorldX - 1.5f;
        var start = new Vector3(startX, _floorWorldY + 1.15f, _arenaWorldZ + 0.15f);
        var end = new Vector3(2.8f, 0.2f, 0.35f);

        var root = new Node3D { Position = start };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.20f, Height = 0.40f, RadialSegments = 14, Rings = 8 },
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
            ArcHeight = 0.95f,
            ImpactColor = new Color(0.76f, 0.28f, 1.0f),
            ImpactRing = true,
            Age = 0f,
            Lifetime = 0.36f
        });
    }

    private void AnimateCathedral()
    {
        if (_stageHandles is null)
            return;

        for (var i = 0; i < _stageHandles.TorchLights.Count; i++)
        {
            var light = _stageHandles.TorchLights[i];
            if (GodotObject.IsInstanceValid(light))
            {
                var flicker = 0.62f + 0.12f * MathF.Sin(_elapsed * 10.5f + i * 2.1f)
                            + 0.06f * MathF.Sin(_elapsed * 23.0f + i * 4.7f);
                light.LightEnergy = flicker;
            }
        }
    }

    private void SpawnSilverBolt(float targetWorldX, int damage, bool hitRealEnemy)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var isHeavy = damage >= 120;
        var coreColor = isHeavy ? new Color(1.0f, 0.94f, 0.68f) : new Color(0.88f, 0.98f, 1.0f);
        var edgeColor = isHeavy ? new Color(1.0f, 0.62f, 0.14f) : new Color(0.36f, 0.78f, 1.0f);
        var boltMat = BattleVfxLibrary.CreateEnergyBoltMaterial(coreColor, edgeColor);

        var start = new Vector3(_heroWorldX + 0.62f, _floorWorldY + 0.88f, _arenaWorldZ + 0.22f);
        var end = new Vector3(targetWorldX, _floorWorldY + 0.74f, _arenaWorldZ + 0.10f);
        var travelDist = Mathf.Abs(end.X - start.X);
        var travelTime = Mathf.Clamp(travelDist / 24f, 0.09f, 0.28f);

        // Muzzle flash spark burst at hunter's crossbow
        SpawnTimedParticleBurst(start, coreColor, edgeColor, amount: isHeavy ? 14 : 9, speed: isHeavy ? 2.8f : 2.1f);
        if (_muzzleFlashLight is not null && GodotObject.IsInstanceValid(_muzzleFlashLight))
            _muzzleFlashLight.LightColor = edgeColor;

        // Multi-part arcane silver/radiant lance (tapered shaft + cross-vaned energy fins + spark trail)
        var root = new Node3D { Position = start };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh
            {
                TopRadius = 0.005f,
                BottomRadius = isHeavy ? 0.075f : 0.048f,
                Height = isHeavy ? 1.05f : 0.76f,
                RadialSegments = 10
            },
            MaterialOverride = boltMat,
            RotationDegrees = new Vector3(0f, 0f, -90f)
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(isHeavy ? 1.15f : 0.82f, isHeavy ? 0.26f : 0.16f) },
            MaterialOverride = boltMat
        });
        root.AddChild(BattleVfxLibrary.CreateProjectileTrailParticles(coreColor, edgeColor, isCurse: false));
        _fxRoot.AddChild(root);

        _projectiles.Add(new ActiveProjectile
        {
            Node = root,
            Start = start,
            End = end,
            ArcHeight = 0.05f,
            ImpactColor = edgeColor,
            ImpactRing = hitRealEnemy,
            Age = 0f,
            Lifetime = travelTime
        });
    }

    private void SpawnHolySmitePillar()
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var midX = (_heroWorldX + _portalWorldX) * 0.5f + 0.4f;
        var pillar = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.72f, BottomRadius = 1.12f, Height = 5.6f, RadialSegments = 20, CapTop = false, CapBottom = false },
            MaterialOverride = BattleVfxLibrary.CreateHolyPillarMaterial(),
            Position = new Vector3(midX, _floorWorldY + 2.8f, _arenaWorldZ)
        };
        pillar.SetInstanceShaderParameter("alpha_fade", 1.0f);
        _fxRoot.AddChild(pillar);
        _smites.Add(new ActiveSmitePillar { Node = pillar, Age = 0f, Lifetime = 0.56f });

        // Expanding golden ground sanctification ring + ember shower
        SpawnShockRing(new Vector3(midX, _floorWorldY + 0.06f, _arenaWorldZ), new Color(1.0f, 0.82f, 0.34f), maxScale: 3.4f, horizontal: true);
        SpawnTimedParticleBurst(new Vector3(midX, _floorWorldY + 0.35f, _arenaWorldZ), new Color(1.0f, 0.94f, 0.64f), new Color(1.0f, 0.56f, 0.12f), amount: 22, speed: 3.6f);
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

        for (var i = 0; i < 9; i++)
        {
            var angle = (float)(_rng.NextDouble() * Math.Tau);
            var speed = 1.8f + (float)_rng.NextDouble() * 2.8f;
            var node = new MeshInstance3D
            {
                Mesh = GemMeshLibrary.GetShardMesh(),
                MaterialOverride = mat,
                Position = origin,
                Scale = Vector3.One * 0.85f
            };
            _fxRoot.AddChild(node);

            _bursts.Add(new ActiveDeathBurst
            {
                Node = node,
                Velocity = new Vector3(MathF.Cos(angle) * speed, 2.3f + (float)_rng.NextDouble() * 2.2f, MathF.Sin(angle) * speed * 0.5f),
                Age = 0f,
                Lifetime = 0.44f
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
                if (proj.ImpactRing)
                {
                    SpawnShockRing(proj.End, proj.ImpactColor, maxScale: 1.45f, horizontal: false);
                    SpawnTimedParticleBurst(proj.End, Colors.White, proj.ImpactColor, amount: 12, speed: 3.1f);
                }

                if (GodotObject.IsInstanceValid(proj.Node))
                    proj.Node.QueueFree();
                _projectiles.RemoveAt(i);
                continue;
            }

            var t = Mathf.Clamp(proj.Age / proj.Lifetime, 0f, 1f);
            var pos = proj.Start.Lerp(proj.End, t);
            pos.Y += MathF.Sin(t * MathF.PI) * proj.ArcHeight;
            proj.Node.Position = pos;
        }
    }

    private void SpawnShockRing(Vector3 origin, Color color, float maxScale, bool horizontal)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(color.R, color.G, color.B, 0.90f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.24f, OuterRadius = 0.34f, Rings = 20, RingSegments = 8 },
            MaterialOverride = mat,
            Position = origin,
            RotationDegrees = horizontal ? Vector3.Zero : new Vector3(90f, 0f, 0f),
            Scale = new Vector3(0.35f, 0.35f, 0.35f)
        };
        _fxRoot.AddChild(ring);
        _rings.Add(new ActiveShockRing
        {
            Node = ring,
            Material = mat,
            MaxScale = maxScale,
            Age = 0f,
            Lifetime = 0.28f
        });
    }

    private void SpawnTimedParticleBurst(Vector3 origin, Color coreColor, Color fadeColor, int amount, float speed)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var emitter = BattleVfxLibrary.CreateOneShotBurstParticles(coreColor, fadeColor, amount, speed);
        emitter.Position = origin;
        _fxRoot.AddChild(emitter);
        _timedFx.Add(new TimedFxNode { Node = emitter, Age = 0f, Lifetime = 0.55f });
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

            burst.Velocity += new Vector3(0f, -12f * dt, 0f);
            burst.Node.Position += burst.Velocity * dt;
            burst.Node.RotateY(dt * 8f);
            var s = MathF.Max(0.02f, 1f - burst.Age / burst.Lifetime);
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
            var width = Mathf.Lerp(1.15f, 0.25f, t * t);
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
            var s = Mathf.Lerp(0.35f, ring.MaxScale, eased);
            ring.Node.Scale = new Vector3(s, s, s);
            var c = ring.Material.AlbedoColor;
            c.A = (1f - t) * 0.85f;
            ring.Material.AlbedoColor = c;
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
        _projectiles.Clear();
        _bursts.Clear();
        _smites.Clear();
        _rings.Clear();
        _timedFx.Clear();
    }

    private static float DistanceToWorldX(float distance)
    {
        var t = Mathf.Clamp(distance / Match3Keys.BattleArenaLength, 0f, 1f);
        return Mathf.Lerp(_heroWorldX, _portalWorldX, t);
    }

    private static float GetClosestDistance(List<BattleEnemyState> enemies)
    {
        var min = Match3Keys.BattleArenaLength;
        foreach (var e in enemies)
        {
            if (e.Distance < min)
                min = e.Distance;
        }

        return min;
    }

    private sealed class EnemyVisual
    {
        public required GothicCharacterFactory.EnemyRig Rig { get; init; }
        public BattleEnemyKind Kind { get; init; }
        public int LastHp { get; set; }
        public float HitFlash { get; set; }
        public float VisualX { get; set; }
        public float VisualVelX { get; set; }
    }

    private sealed class ActiveProjectile
    {
        public required Node3D Node { get; init; }
        public Vector3 Start { get; init; }
        public Vector3 End { get; init; }
        public float ArcHeight { get; init; }
        public Color ImpactColor { get; init; }
        public bool ImpactRing { get; init; }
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
        public required StandardMaterial3D Material { get; init; }
        public float MaxScale { get; init; }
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
