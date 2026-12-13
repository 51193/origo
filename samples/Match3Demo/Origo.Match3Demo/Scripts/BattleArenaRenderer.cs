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
    private readonly Random _rng = new(20261214);

    private ISessionRun? _trackedSession;
    private int _lastAttackSeq;
    private int _lastMeteorSeq;
    private float _elapsed;
    private float _heroRecoil;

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
            _heroRecoil = 0f;
            ResetVisuals();
            BuildArenaStage(arenaHost);
        }

        var enemies = BattleRules.DeserializeEnemies(battle.TryGetData<string>(Match3Keys.BattleEnemiesJson).value);
        var gameOver = battle.TryGetData<bool>(Match3Keys.BattleGameOver).value;
        var frozen = battle.TryGetData<float>(Match3Keys.AugmentsFreezeTimer).value > 0.01f;
        var attackSeq = battle.TryGetData<int>(Match3Keys.BattleLastAttackSeq).value;
        var attackDamage = battle.TryGetData<int>(Match3Keys.BattleLastAttackDamage).value;
        var meteorSeq = battle.TryGetData<int>(Match3Keys.BattleMeteorSeq).value;

        SyncEnemies(enemies, frozen, dt);

        if (meteorSeq > _lastMeteorSeq)
        {
            _lastMeteorSeq = meteorSeq;
            SpawnHolySmitePillar();
        }
        else if (meteorSeq < _lastMeteorSeq)
        {
            _lastMeteorSeq = meteorSeq;
        }

        if (attackSeq > _lastAttackSeq)
        {
            _lastAttackSeq = attackSeq;
            _heroRecoil = 1.0f;
            var targetX = enemies.Count > 0
                ? DistanceToWorldX(GetClosestDistance(enemies))
                : _heroWorldX + 2.6f;
            SpawnSilverBolt(targetX, attackDamage);
        }
        else if (attackSeq < _lastAttackSeq)
        {
            _lastAttackSeq = attackSeq;
        }

        AnimateHero(gameOver, dt);
        AnimateCathedral();
        UpdateProjectiles(dt);
        UpdateDeathBursts(dt);
        UpdateSmitePillars(dt);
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
            if (!_enemyVisuals.TryGetValue(state.Id, out var vis))
            {
                var rig = GothicCharacterFactory.BuildUndeadEnemy(state);
                _enemiesRoot.AddChild(rig.Root);
                vis = new EnemyVisual { Rig = rig, Kind = state.Kind, LastHp = state.Hp };
                _enemyVisuals[state.Id] = vis;
            }

            if (state.Hp < vis.LastHp)
                vis.HitFlash = 1.0f;
            vis.LastHp = state.Hp;
            vis.HitFlash = MathF.Max(0f, vis.HitFlash - dt * 5.2f);

            var wx = DistanceToWorldX(state.Distance);
            var bob = frozen
                ? 0f
                : state.Kind switch
                {
                    BattleEnemyKind.Goblin => 0.14f + MathF.Sin(_elapsed * 9.5f + state.Id * 1.3f) * 0.12f,
                    BattleEnemyKind.Orc => 0.08f + MathF.Sin(_elapsed * 3.8f + state.Id) * 0.06f,
                    _ => MathF.Abs(MathF.Sin(_elapsed * 3.2f + state.Id)) * 0.05f
                };

            vis.Rig.Root.Position = new Vector3(wx, _floorWorldY + bob, _arenaWorldZ);

            // Animate wings and weapons when not frozen
            if (!frozen)
            {
                var flapSpeed = state.Kind == BattleEnemyKind.Goblin ? 12f : 4.2f;
                var flapAmp = state.Kind == BattleEnemyKind.Goblin ? 32f : 16f;
                var flapAngle = MathF.Sin(_elapsed * flapSpeed + state.Id * 2.1f) * flapAmp;
                if (vis.Rig.LeftWing is not null)
                    vis.Rig.LeftWing.RotationDegrees = new Vector3(0f, flapAngle, 0f);
                if (vis.Rig.RightWing is not null)
                    vis.Rig.RightWing.RotationDegrees = new Vector3(0f, -flapAngle, 0f);
                if (vis.Rig.Weapon is not null)
                    vis.Rig.Weapon.RotationDegrees = new Vector3(0f, 0f, MathF.Sin(_elapsed * 4.5f + state.Id) * 14f);
            }

            // Accent emission feedback: hit flash > frozen stasis > close danger > normal pulse
            if (vis.HitFlash > 0.01f)
            {
                vis.Rig.AccentMaterial.Emission = new Color(1f, 0.94f, 0.85f);
                vis.Rig.AccentMaterial.EmissionEnergyMultiplier = 1.15f * vis.HitFlash;
            }
            else if (frozen)
            {
                vis.Rig.AccentMaterial.Emission = new Color(0.35f, 0.80f, 1f);
                vis.Rig.AccentMaterial.EmissionEnergyMultiplier = 0.52f;
            }
            else if (state.Distance < 2.6f)
            {
                vis.Rig.AccentMaterial.Emission = new Color(1f, 0.16f, 0.20f);
                vis.Rig.AccentMaterial.EmissionEnergyMultiplier = 0.35f + 0.22f * MathF.Sin(_elapsed * 11f);
            }
            else
            {
                vis.Rig.AccentMaterial.Emission = vis.Rig.BaseAccentColor;
                vis.Rig.AccentMaterial.EmissionEnergyMultiplier = 0.18f;
            }

            // Update overhead HP bar
            var ratio = state.MaxHp > 0 ? Mathf.Clamp((float)state.Hp / state.MaxHp, 0.01f, 1f) : 0.01f;
            vis.Rig.HpFill.Scale = new Vector3(ratio, 1f, 1f);
            vis.Rig.HpFill.Position = new Vector3(-(1f - ratio) * 0.44f, vis.Rig.HpBarY, 0.02f);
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
                SpawnDeathBurst(vis.Rig.Root.Position + new Vector3(0f, 0.65f, 0f), vis.Rig.BaseAccentColor);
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

        _heroRecoil = MathF.Max(0f, _heroRecoil - dt * 5.0f);
        if (gameOver)
        {
            _heroRig.Root.RotationDegrees = _heroRig.Root.RotationDegrees.Lerp(new Vector3(0f, 0f, 82f), Mathf.Min(1f, dt * 8f));
            return;
        }

        var breathe = 0.035f * MathF.Sin(_elapsed * 3.0f);
        var kickX = -_heroRecoil * 0.12f;
        _heroRig.Root.Position = new Vector3(_heroWorldX + kickX, _floorWorldY + breathe, _arenaWorldZ);
        _heroRig.Root.RotationDegrees = new Vector3(0f, 0f, _heroRecoil * 6f);

        if (_heroRig.Cloak is not null && GodotObject.IsInstanceValid(_heroRig.Cloak))
        {
            var flutter = MathF.Sin(_elapsed * 4.2f) * 6f - _heroRecoil * 18f;
            _heroRig.Cloak.RotationDegrees = new Vector3(0f, 0f, flutter);
        }

        if (_heroRig.CrossbowArm is not null && GodotObject.IsInstanceValid(_heroRig.CrossbowArm))
            _heroRig.CrossbowArm.RotationDegrees = new Vector3(0f, 0f, _heroRecoil * 16f);
    }

    private void AnimateCathedral()
    {
        if (_stageHandles is null)
            return;

        if (_stageHandles.CryptVeil is not null && GodotObject.IsInstanceValid(_stageHandles.CryptVeil) &&
            _stageHandles.CryptVeil.MaterialOverride is StandardMaterial3D veilMat)
        {
            veilMat.EmissionEnergyMultiplier = 0.55f + 0.20f * MathF.Sin(_elapsed * 2.8f);
        }

        for (var i = 0; i < _stageHandles.TorchFlames.Count; i++)
        {
            var flame = _stageHandles.TorchFlames[i];
            if (GodotObject.IsInstanceValid(flame))
            {
                var flicker = 0.88f + 0.22f * MathF.Sin(_elapsed * 13.5f + i * 2.4f);
                flame.Scale = new Vector3(1f, flicker, 1f);
            }
        }

        for (var i = 0; i < _stageHandles.TorchLights.Count; i++)
        {
            var light = _stageHandles.TorchLights[i];
            if (GodotObject.IsInstanceValid(light))
                light.LightEnergy = 0.60f + 0.14f * MathF.Sin(_elapsed * 11.2f + i * 1.9f);
        }
    }

    private void SpawnSilverBolt(float targetWorldX, int damage)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var isHeavy = damage >= 120;
        var color = isHeavy ? new Color(1f, 0.78f, 0.24f) : new Color(0.68f, 0.92f, 1f);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 1.35f
        };

        var start = new Vector3(_heroWorldX + 0.65f, _floorWorldY + 0.86f, _arenaWorldZ + 0.22f);
        var end = new Vector3(targetWorldX, _floorWorldY + 0.72f, _arenaWorldZ + 0.10f);

        // Sleek silver crossbow bolt oriented horizontally along +X
        var bolt = new MeshInstance3D
        {
            Mesh = new CylinderMesh
            {
                TopRadius = isHeavy ? 0.08f : 0.045f,
                BottomRadius = isHeavy ? 0.04f : 0.025f,
                Height = isHeavy ? 0.85f : 0.62f,
                RadialSegments = 8
            },
            MaterialOverride = mat,
            Position = start,
            RotationDegrees = new Vector3(0f, 0f, -90f)
        };
        _fxRoot.AddChild(bolt);

        _projectiles.Add(new ActiveProjectile
        {
            Node = bolt,
            Start = start,
            End = end,
            Age = 0f,
            Lifetime = 0.15f
        });
    }

    private void SpawnHolySmitePillar()
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var midX = (_heroWorldX + _portalWorldX) * 0.5f + 0.4f;
        var mat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 0.84f, 0.36f, 0.75f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = new Color(1f, 0.74f, 0.24f),
            EmissionEnergyMultiplier = 1.45f
        };

        var pillar = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.65f, BottomRadius = 1.05f, Height = 5.5f, RadialSegments = 16 },
            MaterialOverride = mat,
            Position = new Vector3(midX, _floorWorldY + 2.75f, _arenaWorldZ)
        };
        _fxRoot.AddChild(pillar);
        _smites.Add(new ActiveSmitePillar { Node = pillar, Material = mat, Age = 0f, Lifetime = 0.48f });

        SpawnDeathBurst(new Vector3(midX, _floorWorldY + 0.8f, _arenaWorldZ), new Color(1f, 0.72f, 0.24f));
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
                if (GodotObject.IsInstanceValid(proj.Node))
                    proj.Node.QueueFree();
                _projectiles.RemoveAt(i);
                continue;
            }

            var t = Mathf.Clamp(proj.Age / proj.Lifetime, 0f, 1f);
            proj.Node.Position = proj.Start.Lerp(proj.End, t);
        }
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
            var width = Mathf.Lerp(1.2f, 0.1f, t);
            smite.Node.Scale = new Vector3(width, 1f, width);
            var c = smite.Material.AlbedoColor;
            c.A = (1f - t) * 0.78f;
            smite.Material.AlbedoColor = c;
        }
    }

    private void ResetVisuals()
    {
        _enemyVisuals.Clear();
        _projectiles.Clear();
        _bursts.Clear();
        _smites.Clear();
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
    }

    private sealed class ActiveProjectile
    {
        public required MeshInstance3D Node { get; init; }
        public Vector3 Start { get; init; }
        public Vector3 End { get; init; }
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
        public required StandardMaterial3D Material { get; init; }
        public float Age { get; set; }
        public float Lifetime { get; init; }
    }
}
