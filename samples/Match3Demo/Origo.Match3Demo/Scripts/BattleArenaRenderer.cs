using System;
using System.Collections.Generic;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.GodotAdapter;
using Origo.Match3Demo.Logic;

namespace Origo.Match3Demo;

/// <summary>
///     3D presentation renderer for the Peglin-style side battle corridor next to
///     the Match-3 board. Syncs the hero, approaching enemies, overhead HP bars,
///     arcane projectiles, and death bursts directly from the SND <c>battle</c> entity.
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
    private readonly Random _rng = new(20261214);

    private ISessionRun? _trackedSession;
    private int _lastAttackSeq;
    private int _lastMeteorSeq;
    private float _elapsed;
    private float _heroRecoil;

    private Node3D? _arenaRoot;
    private Node3D? _heroNode;
    private Node3D? _enemiesRoot;
    private Node3D? _fxRoot;
    private MeshInstance3D? _portalCore;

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
            SpawnMeteorImpact();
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
            SpawnProjectile(targetX, attackDamage);
        }
        else if (attackSeq < _lastAttackSeq)
        {
            _lastAttackSeq = attackSeq;
        }

        AnimateHero(gameOver, dt);
        AnimatePortal();
        UpdateProjectiles(dt);
        UpdateDeathBursts(dt);
    }

    private void BuildArenaStage(Node3D root)
    {
        foreach (var child in root.GetChildren())
            child.QueueFree();

        var span = _portalWorldX - _heroWorldX + 1.4f;
        var midX = (_heroWorldX + _portalWorldX) * 0.5f;

        // Stone corridor walkway
        var floorMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.11f, 0.13f, 0.19f),
            Metallic = 0.28f,
            Roughness = 0.52f
        };
        root.AddChild(new MeshInstance3D
        {
            Name = "ArenaFloor",
            Mesh = new BoxMesh { Size = new Vector3(span, 0.28f, 2.3f) },
            MaterialOverride = floorMat,
            Position = new Vector3(midX, _floorWorldY - 0.14f, _arenaWorldZ)
        });

        // Dark backdrop wall behind the corridor so silhouettes pop clearly
        var wallMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.055f, 0.068f, 0.11f),
            Metallic = 0.32f,
            Roughness = 0.55f
        };
        root.AddChild(new MeshInstance3D
        {
            Name = "ArenaBackdrop",
            Mesh = new BoxMesh { Size = new Vector3(span + 0.2f, 3.6f, 0.24f) },
            MaterialOverride = wallMat,
            Position = new Vector3(midX, _floorWorldY + 1.65f, _arenaWorldZ - 1.15f)
        });

        // Subtle gold edge rails along top/bottom of corridor
        var railMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.46f, 0.40f, 0.28f),
            Metallic = 0.72f,
            Roughness = 0.30f
        };
        root.AddChild(new MeshInstance3D
        {
            Name = "ArenaFrontTrim",
            Mesh = new BoxMesh { Size = new Vector3(span, 0.08f, 0.12f) },
            MaterialOverride = railMat,
            Position = new Vector3(midX, _floorWorldY - 0.02f, _arenaWorldZ + 1.12f)
        });

        // Danger threshold line right in front of the hero
        var dangerX = DistanceToWorldX(Match3Keys.BattleHeroContactDistance);
        var dangerMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.85f, 0.22f, 0.24f),
            EmissionEnabled = true,
            Emission = new Color(0.85f, 0.18f, 0.20f),
            EmissionEnergyMultiplier = 0.65f
        };
        root.AddChild(new MeshInstance3D
        {
            Name = "DangerLine",
            Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.03f, 2.0f) },
            MaterialOverride = dangerMat,
            Position = new Vector3(dangerX, _floorWorldY + 0.015f, _arenaWorldZ)
        });

        // Right-end enemy spawn portal arch
        BuildPortalArch(root, _portalWorldX + 0.22f);

        // Hero node
        _heroNode = BuildHeroMesh();
        _heroNode.Position = new Vector3(_heroWorldX, _floorWorldY, _arenaWorldZ);
        root.AddChild(_heroNode);

        _enemiesRoot = new Node3D { Name = "Enemies" };
        root.AddChild(_enemiesRoot);

        _fxRoot = new Node3D { Name = "BattleFx" };
        root.AddChild(_fxRoot);
    }

    private void BuildPortalArch(Node3D root, float x)
    {
        var stoneMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.18f, 0.16f, 0.24f),
            Metallic = 0.35f,
            Roughness = 0.48f
        };

        var arch = new Node3D { Name = "SpawnPortal", Position = new Vector3(x, _floorWorldY, _arenaWorldZ) };
        arch.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.92f, OuterRadius = 1.12f, Rings = 24, RingSegments = 10 },
            MaterialOverride = stoneMat,
            Position = new Vector3(0f, 1.05f, 0f),
            RotationDegrees = new Vector3(0f, 90f, 0f)
        });

        var portalMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.45f, 0.18f, 0.72f, 0.72f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = new Color(0.55f, 0.22f, 0.88f),
            EmissionEnergyMultiplier = 0.75f
        };
        _portalCore = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.86f, BottomRadius = 0.86f, Height = 0.08f, RadialSegments = 20 },
            MaterialOverride = portalMat,
            Position = new Vector3(0f, 1.05f, 0f),
            RotationDegrees = new Vector3(0f, 0f, 90f)
        };
        arch.AddChild(_portalCore);
        root.AddChild(arch);
    }

    private static Node3D BuildHeroMesh()
    {
        var hero = new Node3D { Name = "Hero" };

        var cloakMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.18f, 0.46f, 0.88f),
            Metallic = 0.22f,
            Roughness = 0.36f
        };
        var armorMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.74f, 0.78f, 0.86f),
            Metallic = 0.78f,
            Roughness = 0.22f
        };
        var staffGemMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.42f, 0.92f, 1f),
            EmissionEnabled = true,
            Emission = new Color(0.38f, 0.88f, 1f),
            EmissionEnergyMultiplier = 1.1f
        };

        // Cloak / body
        hero.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.20f, BottomRadius = 0.34f, Height = 0.88f, RadialSegments = 12 },
            MaterialOverride = cloakMat,
            Position = new Vector3(0f, 0.44f, 0f)
        });
        // Helmet / head
        hero.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.24f, Height = 0.48f, RadialSegments = 14, Rings = 8 },
            MaterialOverride = armorMat,
            Position = new Vector3(0f, 1.02f, 0f)
        });
        // Visor crest
        hero.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.18f, 0.09f, 0.26f) },
            MaterialOverride = staffGemMat,
            Position = new Vector3(0.16f, 1.04f, 0f)
        });
        // Staff shaft
        hero.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.045f, Height = 1.35f, RadialSegments = 8 },
            MaterialOverride = armorMat,
            Position = new Vector3(0.32f, 0.72f, 0.22f),
            RotationDegrees = new Vector3(0f, 0f, -12f)
        });
        // Glowing arcane crystal tip
        hero.AddChild(new MeshInstance3D
        {
            Mesh = GemMeshLibrary.GetGemMesh(1),
            MaterialOverride = staffGemMat,
            Position = new Vector3(0.44f, 1.36f, 0.22f),
            Scale = Vector3.One * 0.36f
        });

        return hero;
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
                vis = CreateEnemyVisual(state);
                _enemiesRoot.AddChild(vis.Root);
                _enemyVisuals[state.Id] = vis;
            }

            if (state.Hp < vis.LastHp)
                vis.HitFlash = 1.0f;
            vis.LastHp = state.Hp;
            vis.HitFlash = MathF.Max(0f, vis.HitFlash - dt * 5.0f);

            var wx = DistanceToWorldX(state.Distance);
            var hopFreq = state.Kind switch
            {
                BattleEnemyKind.Golem => 3.5f,
                BattleEnemyKind.Orc => 5.5f,
                _ => 8.2f
            };
            var hopHeight = state.Kind == BattleEnemyKind.Goblin ? 0.14f : 0.06f;
            var bob = frozen ? 0f : MathF.Abs(MathF.Sin(_elapsed * hopFreq + state.Id * 1.7f)) * hopHeight;

            vis.Root.Position = new Vector3(wx, _floorWorldY + bob, _arenaWorldZ);
            if (vis.HitFlash > 0.01f)
            {
                vis.BodyMaterial.Emission = new Color(1f, 0.92f, 0.85f);
                vis.BodyMaterial.EmissionEnergyMultiplier = 0.95f * vis.HitFlash;
            }
            else if (frozen)
            {
                vis.BodyMaterial.Emission = new Color(0.32f, 0.78f, 1f);
                vis.BodyMaterial.EmissionEnergyMultiplier = 0.45f;
            }
            else if (state.Distance < 2.6f)
            {
                vis.BodyMaterial.Emission = new Color(0.95f, 0.18f, 0.18f);
                vis.BodyMaterial.EmissionEnergyMultiplier = 0.22f + 0.15f * MathF.Sin(_elapsed * 10f);
            }
            else
            {
                vis.BodyMaterial.Emission = vis.BaseColor;
                vis.BodyMaterial.EmissionEnergyMultiplier = 0.05f;
            }

            // Update overhead HP bar fill
            var ratio = state.MaxHp > 0 ? Mathf.Clamp((float)state.Hp / state.MaxHp, 0.01f, 1f) : 0.01f;
            vis.HpFill.Scale = new Vector3(ratio, 1f, 1f);
            vis.HpFill.Position = new Vector3(-(1f - ratio) * 0.42f, vis.HpBarY, 0.02f);
        }

        // Remove killed enemies and spawn death burst shards
        var removedIds = new List<int>();
        foreach (var (id, vis) in _enemyVisuals)
        {
            if (liveIds.Contains(id))
                continue;

            removedIds.Add(id);
            if (GodotObject.IsInstanceValid(vis.Root))
            {
                SpawnDeathBurst(vis.Root.Position + new Vector3(0f, 0.6f, 0f), vis.BaseColor);
                vis.Root.QueueFree();
            }
        }

        foreach (var id in removedIds)
            _enemyVisuals.Remove(id);
    }

    private static EnemyVisual CreateEnemyVisual(BattleEnemyState state)
    {
        var root = new Node3D { Name = $"Enemy_{state.Id}" };
        var (baseColor, scale, hpBarY) = state.Kind switch
        {
            BattleEnemyKind.Orc => (new Color(0.24f, 0.50f, 0.20f), 1.18f, 1.55f),
            BattleEnemyKind.Golem => (new Color(0.40f, 0.36f, 0.44f), 1.48f, 1.85f),
            _ => (new Color(0.34f, 0.72f, 0.26f), 0.88f, 1.25f)
        };

        var bodyMat = new StandardMaterial3D
        {
            AlbedoColor = baseColor,
            Metallic = state.Kind == BattleEnemyKind.Golem ? 0.38f : 0.14f,
            Roughness = 0.44f,
            EmissionEnabled = true,
            Emission = baseColor,
            EmissionEnergyMultiplier = 0.05f
        };
        var eyeMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 0.24f, 0.16f),
            EmissionEnabled = true,
            Emission = new Color(1f, 0.24f, 0.16f),
            EmissionEnergyMultiplier = 1.1f
        };

        var body = new Node3D { Scale = Vector3.One * scale };
        // Torso
        body.AddChild(new MeshInstance3D
        {
            Mesh = state.Kind == BattleEnemyKind.Golem
                ? new BoxMesh { Size = new Vector3(0.62f, 0.74f, 0.50f) }
                : new CapsuleMesh { Radius = 0.23f, Height = 0.64f, RadialSegments = 10 },
            MaterialOverride = bodyMat,
            Position = new Vector3(0f, 0.42f, 0f)
        });
        // Head
        body.AddChild(new MeshInstance3D
        {
            Mesh = state.Kind == BattleEnemyKind.Golem
                ? new BoxMesh { Size = new Vector3(0.38f, 0.34f, 0.36f) }
                : new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 12, Rings = 6 },
            MaterialOverride = bodyMat,
            Position = new Vector3(-0.04f, 0.88f, 0f)
        });
        // Glowing menacing eyes facing left toward the hero
        body.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.07f, 0.22f) },
            MaterialOverride = eyeMat,
            Position = new Vector3(-0.22f, 0.90f, 0f)
        });
        // Pointy goblin ears / orc horns
        if (state.Kind != BattleEnemyKind.Golem)
        {
            body.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(0.16f, 0.22f, 0.08f) },
                MaterialOverride = bodyMat,
                Position = new Vector3(0.06f, 1.04f, 0.18f),
                RotationDegrees = new Vector3(0f, 0f, -35f)
            });
            body.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(0.16f, 0.22f, 0.08f) },
                MaterialOverride = bodyMat,
                Position = new Vector3(0.06f, 1.04f, -0.18f),
                RotationDegrees = new Vector3(0f, 0f, -35f)
            });
        }

        root.AddChild(body);

        // Overhead 3D HP bar
        var hpBgMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.12f, 0.05f, 0.06f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var hpFillMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.24f, 0.86f, 0.38f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.88f, 0.11f, 0.03f) },
            MaterialOverride = hpBgMat,
            Position = new Vector3(0f, hpBarY, 0f)
        });
        var hpFill = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.84f, 0.08f, 0.03f) },
            MaterialOverride = hpFillMat,
            Position = new Vector3(0f, hpBarY, 0.02f)
        };
        root.AddChild(hpFill);

        return new EnemyVisual
        {
            Root = root,
            BodyMaterial = bodyMat,
            HpFill = hpFill,
            HpBarY = hpBarY,
            BaseColor = baseColor,
            LastHp = state.Hp
        };
    }

    private void AnimateHero(bool gameOver, float dt)
    {
        if (_heroNode is null || !GodotObject.IsInstanceValid(_heroNode))
            return;

        _heroRecoil = MathF.Max(0f, _heroRecoil - dt * 4.5f);
        if (gameOver)
        {
            _heroNode.RotationDegrees = _heroNode.RotationDegrees.Lerp(new Vector3(0f, 0f, 82f), Mathf.Min(1f, dt * 8f));
            return;
        }

        var breathe = 0.04f * MathF.Sin(_elapsed * 3.2f);
        var lungeX = _heroRecoil * 0.24f;
        _heroNode.Position = new Vector3(_heroWorldX + lungeX, _floorWorldY + breathe, _arenaWorldZ);
        _heroNode.RotationDegrees = new Vector3(0f, 0f, -_heroRecoil * 14f);
    }

    private void AnimatePortal()
    {
        if (_portalCore is null || !GodotObject.IsInstanceValid(_portalCore))
            return;
        if (_portalCore.MaterialOverride is StandardMaterial3D mat)
            mat.EmissionEnergyMultiplier = 0.60f + 0.22f * MathF.Sin(_elapsed * 3.0f);
    }

    private void SpawnProjectile(float targetWorldX, int damage)
    {
        if (_fxRoot is null || !GodotObject.IsInstanceValid(_fxRoot))
            return;

        var isHeavy = damage >= 120;
        var color = isHeavy ? new Color(1f, 0.72f, 0.22f) : new Color(0.38f, 0.90f, 1f);
        var mat = new StandardMaterial3D
        {
            AlbedoColor = color,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 1.4f
        };

        var start = new Vector3(_heroWorldX + 0.50f, _floorWorldY + 1.15f, _arenaWorldZ + 0.18f);
        var end = new Vector3(targetWorldX, _floorWorldY + 0.65f, _arenaWorldZ + 0.12f);

        var bolt = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = isHeavy ? 0.24f : 0.16f, Height = isHeavy ? 0.48f : 0.32f, RadialSegments = 10, Rings = 6 },
            MaterialOverride = mat,
            Position = start
        };
        _fxRoot.AddChild(bolt);

        _projectiles.Add(new ActiveProjectile
        {
            Node = bolt,
            Start = start,
            End = end,
            Age = 0f,
            Lifetime = 0.18f
        });
    }

    private void SpawnMeteorImpact()
    {
        var midX = (_heroWorldX + _portalWorldX) * 0.5f;
        SpawnDeathBurst(new Vector3(midX, _floorWorldY + 1.2f, _arenaWorldZ), new Color(1f, 0.52f, 0.14f));
        SpawnDeathBurst(new Vector3(midX + 1.2f, _floorWorldY + 0.9f, _arenaWorldZ), new Color(1f, 0.78f, 0.28f));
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

        for (var i = 0; i < 8; i++)
        {
            var angle = (float)(_rng.NextDouble() * Math.Tau);
            var speed = 1.8f + (float)_rng.NextDouble() * 2.8f;
            var node = new MeshInstance3D
            {
                Mesh = GemMeshLibrary.GetShardMesh(),
                MaterialOverride = mat,
                Position = origin,
                Scale = Vector3.One * 0.9f
            };
            _fxRoot.AddChild(node);

            _bursts.Add(new ActiveDeathBurst
            {
                Node = node,
                Velocity = new Vector3(MathF.Cos(angle) * speed, 2.2f + (float)_rng.NextDouble() * 2.2f, MathF.Sin(angle) * speed * 0.5f),
                Age = 0f,
                Lifetime = 0.42f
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
            var pos = proj.Start.Lerp(proj.End, t);
            pos.Y += MathF.Sin(t * MathF.PI) * 0.35f;
            proj.Node.Position = pos;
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

    private void ResetVisuals()
    {
        _enemyVisuals.Clear();
        _projectiles.Clear();
        _bursts.Clear();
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
        public required Node3D Root { get; init; }
        public required StandardMaterial3D BodyMaterial { get; init; }
        public required MeshInstance3D HpFill { get; init; }
        public float HpBarY { get; init; }
        public Color BaseColor { get; init; }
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
}
