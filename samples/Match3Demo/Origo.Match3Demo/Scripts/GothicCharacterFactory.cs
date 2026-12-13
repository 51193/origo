using System;
using System.Collections.Generic;
using Godot;
using Origo.Match3Demo.Logic;

namespace Origo.Match3Demo;

/// <summary>
///     Procedural 3D Gothic Cathedral arena, Vampire Hunter hero, and Blood Moon
///     undead army (Bat-Fiend, Vampire Noble, Blood Gargoyle Lord) model builder.
/// </summary>
public static class GothicCharacterFactory
{
    /// <summary>Animated handles exposed by the constructed Gothic corridor.</summary>
    public sealed class ArenaStageHandles
    {
        public MeshInstance3D? CryptVeil { get; init; }
        public List<MeshInstance3D> TorchFlames { get; } = [];
        public List<OmniLight3D> TorchLights { get; } = [];
    }

    /// <summary>Animated handles exposed by the Vampire Hunter hero rig.</summary>
    public sealed class HeroRig
    {
        public required Node3D Root { get; init; }
        public Node3D? Cloak { get; init; }
        public Node3D? CrossbowArm { get; init; }
    }

    /// <summary>Animated handles exposed by each undead enemy rig.</summary>
    public sealed class EnemyRig
    {
        public required Node3D Root { get; init; }
        public required StandardMaterial3D AccentMaterial { get; init; }
        public required MeshInstance3D HpFill { get; init; }
        public Node3D? LeftWing { get; init; }
        public Node3D? RightWing { get; init; }
        public Node3D? Weapon { get; init; }
        public float HpBarY { get; init; }
        public Color BaseAccentColor { get; init; }
    }

    /// <summary>Builds the Gothic cathedral walkway, blood moon backdrop, torches, and crypt gate.</summary>
    public static ArenaStageHandles BuildGothicCorridor(
        Node3D root,
        float heroWorldX,
        float portalWorldX,
        float floorWorldY,
        float arenaWorldZ,
        float dangerWorldX)
    {
        ArgumentNullException.ThrowIfNull(root);
        var handles = new ArenaStageHandles();
        var span = portalWorldX - heroWorldX + 1.5f;
        var midX = (heroWorldX + portalWorldX) * 0.5f;

        var stoneDarkMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.095f, 0.095f, 0.135f),
            Metallic = 0.22f,
            Roughness = 0.62f
        };
        var stoneTrimMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.16f, 0.15f, 0.20f),
            Metallic = 0.34f,
            Roughness = 0.48f
        };
        var carpetMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.36f, 0.06f, 0.10f),
            Metallic = 0.12f,
            Roughness = 0.72f
        };
        var goldMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.56f, 0.45f, 0.24f),
            Metallic = 0.78f,
            Roughness = 0.28f
        };

        // Stone base floor
        root.AddChild(new MeshInstance3D
        {
            Name = "CathedralFloor",
            Mesh = new BoxMesh { Size = new Vector3(span, 0.30f, 2.35f) },
            MaterialOverride = stoneDarkMat,
            Position = new Vector3(midX, floorWorldY - 0.15f, arenaWorldZ)
        });

        // Crimson cathedral runner carpet down the center
        root.AddChild(new MeshInstance3D
        {
            Name = "CrimsonCarpet",
            Mesh = new BoxMesh { Size = new Vector3(span - 0.4f, 0.025f, 1.05f) },
            MaterialOverride = carpetMat,
            Position = new Vector3(midX, floorWorldY + 0.01f, arenaWorldZ)
        });

        // Gold front balustrade trim
        root.AddChild(new MeshInstance3D
        {
            Name = "FrontTrim",
            Mesh = new BoxMesh { Size = new Vector3(span, 0.08f, 0.12f) },
            MaterialOverride = goldMat,
            Position = new Vector3(midX, floorWorldY - 0.01f, arenaWorldZ + 1.14f)
        });

        // Dark Gothic cathedral backdrop wall
        root.AddChild(new MeshInstance3D
        {
            Name = "CathedralWall",
            Mesh = new BoxMesh { Size = new Vector3(span + 0.3f, 4.1f, 0.26f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.052f, 0.052f, 0.082f),
                Metallic = 0.25f,
                Roughness = 0.65f
            },
            Position = new Vector3(midX, floorWorldY + 1.85f, arenaWorldZ - 1.18f)
        });

        // Blood Moon glowing subtly through the central cathedral rose window
        var moonMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.72f, 0.12f, 0.16f),
            EmissionEnabled = true,
            Emission = new Color(0.68f, 0.10f, 0.14f),
            EmissionEnergyMultiplier = 0.52f
        };
        root.AddChild(new MeshInstance3D
        {
            Name = "BloodMoon",
            Mesh = new CylinderMesh { TopRadius = 0.92f, BottomRadius = 0.92f, Height = 0.06f, RadialSegments = 24 },
            MaterialOverride = moonMat,
            Position = new Vector3(midX, floorWorldY + 2.55f, arenaWorldZ - 1.04f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        // Gothic window crossbars over the Blood Moon
        root.AddChild(new MeshInstance3D
        {
            Name = "WindowMullionV",
            Mesh = new BoxMesh { Size = new Vector3(0.09f, 1.9f, 0.08f) },
            MaterialOverride = stoneDarkMat,
            Position = new Vector3(midX, floorWorldY + 2.55f, arenaWorldZ - 0.99f)
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "WindowMullionH",
            Mesh = new BoxMesh { Size = new Vector3(1.9f, 0.09f, 0.08f) },
            MaterialOverride = stoneDarkMat,
            Position = new Vector3(midX, floorWorldY + 2.55f, arenaWorldZ - 0.99f)
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "WindowRing",
            Mesh = new TorusMesh { InnerRadius = 0.88f, OuterRadius = 1.02f, Rings = 24, RingSegments = 10 },
            MaterialOverride = stoneTrimMat,
            Position = new Vector3(midX, floorWorldY + 2.55f, arenaWorldZ - 0.98f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });

        // Four Gothic stone pillars along the back wall + two flickering wall torches
        float[] pillarXs =
        [
            heroWorldX - 0.15f,
            Mathf.Lerp(heroWorldX, portalWorldX, 0.34f),
            Mathf.Lerp(heroWorldX, portalWorldX, 0.68f),
            portalWorldX + 0.15f
        ];
        for (var i = 0; i < pillarXs.Length; i++)
        {
            var px = pillarXs[i];
            root.AddChild(new MeshInstance3D
            {
                Name = $"Pillar_{i}",
                Mesh = new BoxMesh { Size = new Vector3(0.32f, 3.85f, 0.34f) },
                MaterialOverride = stoneTrimMat,
                Position = new Vector3(px, floorWorldY + 1.92f, arenaWorldZ - 0.95f)
            });

            if (i is 1 or 2)
                AddWallTorch(root, new Vector3(px, floorWorldY + 1.85f, arenaWorldZ - 0.72f), handles);
        }

        // Sanctified silver ward line in front of the Vampire Hunter
        var wardMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.75f, 0.88f, 1f),
            EmissionEnabled = true,
            Emission = new Color(0.58f, 0.78f, 1f),
            EmissionEnergyMultiplier = 0.62f
        };
        root.AddChild(new MeshInstance3D
        {
            Name = "SilverWardLine",
            Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.035f, 2.05f) },
            MaterialOverride = wardMat,
            Position = new Vector3(dangerWorldX, floorWorldY + 0.02f, arenaWorldZ)
        });

        // Right-end Gothic Crypt Gate (enemy spawn portal)
        var crypt = new Node3D
        {
            Name = "CryptGate",
            Position = new Vector3(portalWorldX + 0.25f, floorWorldY, arenaWorldZ)
        };
        crypt.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.28f, 2.1f, 0.28f) },
            MaterialOverride = stoneTrimMat,
            Position = new Vector3(0f, 1.05f, 0.72f)
        });
        crypt.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.28f, 2.1f, 0.28f) },
            MaterialOverride = stoneTrimMat,
            Position = new Vector3(0f, 1.05f, -0.72f)
        });
        crypt.AddChild(new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(0.34f, 0.72f, 1.85f) },
            MaterialOverride = stoneTrimMat,
            Position = new Vector3(0f, 2.38f, 0f)
        });

        var veilMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.55f, 0.08f, 0.18f, 0.68f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = new Color(0.65f, 0.08f, 0.20f),
            EmissionEnergyMultiplier = 0.68f
        };
        var veil = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.10f, 2.0f, 1.24f) },
            MaterialOverride = veilMat,
            Position = new Vector3(0f, 1.0f, 0f)
        };
        crypt.AddChild(veil);
        root.AddChild(crypt);

        return new ArenaStageHandles
        {
            CryptVeil = veil,
            TorchFlames = { handles.TorchFlames[0], handles.TorchFlames[1] },
            TorchLights = { handles.TorchLights[0], handles.TorchLights[1] }
        };
    }

    /// <summary>Builds the detailed Vampire Hunter hero (wide-brim hat, crimson cloak, silver crossbow).</summary>
    public static HeroRig BuildVampireHunter()
    {
        var hero = new Node3D { Name = "VampireHunter" };

        var coatMat = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.11f, 0.16f), Metallic = 0.25f, Roughness = 0.46f };
        var crimsonMat = new StandardMaterial3D { AlbedoColor = new Color(0.58f, 0.09f, 0.14f), Metallic = 0.15f, Roughness = 0.52f };
        var silverMat = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.82f, 0.90f), Metallic = 0.85f, Roughness = 0.20f };
        var skinMat = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.76f, 0.70f), Roughness = 0.55f };
        var holyMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.65f, 0.92f, 1f),
            EmissionEnabled = true,
            Emission = new Color(0.55f, 0.88f, 1f),
            EmissionEnergyMultiplier = 0.95f
        };

        // Long dark hunter trench coat
        hero.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.20f, BottomRadius = 0.34f, Height = 0.92f, RadialSegments = 12 },
            MaterialOverride = coatMat,
            Position = new Vector3(0f, 0.46f, 0f)
        });
        // Silver belt buckle
        hero.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.09f, 0.42f) },
            MaterialOverride = silverMat,
            Position = new Vector3(0.02f, 0.56f, 0f)
        });
        // Crimson scarf / high collar
        hero.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.23f, BottomRadius = 0.26f, Height = 0.18f, RadialSegments = 12 },
            MaterialOverride = crimsonMat,
            Position = new Vector3(0f, 0.92f, 0f)
        });

        // Animated flowing crimson cloak behind the hunter
        var cloak = new Node3D { Name = "Cloak", Position = new Vector3(-0.14f, 0.86f, 0f) };
        cloak.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.09f, 0.82f, 0.48f) },
            MaterialOverride = crimsonMat,
            Position = new Vector3(-0.08f, -0.36f, 0f),
            RotationDegrees = new Vector3(0f, 0f, -14f)
        });
        hero.AddChild(cloak);

        // Head
        hero.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.20f, Height = 0.40f, RadialSegments = 14, Rings = 8 },
            MaterialOverride = skinMat,
            Position = new Vector3(0.02f, 1.12f, 0f)
        });
        // Wide-brim Van Helsing hunter hat (brim + crown + crimson band)
        hero.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.44f, BottomRadius = 0.46f, Height = 0.045f, RadialSegments = 16 },
            MaterialOverride = coatMat,
            Position = new Vector3(0.02f, 1.28f, 0f),
            RotationDegrees = new Vector3(0f, 0f, -6f)
        });
        hero.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.19f, BottomRadius = 0.24f, Height = 0.26f, RadialSegments = 14 },
            MaterialOverride = coatMat,
            Position = new Vector3(0.02f, 1.42f, 0f),
            RotationDegrees = new Vector3(0f, 0f, -6f)
        });
        hero.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.245f, BottomRadius = 0.248f, Height = 0.06f, RadialSegments = 14 },
            MaterialOverride = crimsonMat,
            Position = new Vector3(0.02f, 1.33f, 0f),
            RotationDegrees = new Vector3(0f, 0f, -6f)
        });

        // Silver holy cross emblem held on left side
        var cross = new Node3D { Position = new Vector3(0.16f, 0.78f, -0.30f) };
        cross.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.34f, 0.05f) }, MaterialOverride = holyMat });
        cross.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.05f, 0.22f) }, MaterialOverride = holyMat, Position = new Vector3(0f, 0.06f, 0f) });
        hero.AddChild(cross);

        // Right arm + Silver Crossbow aimed right toward the crypt
        var crossbowArm = new Node3D { Name = "CrossbowArm", Position = new Vector3(0.24f, 0.80f, 0.26f) };
        crossbowArm.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.56f, 0.09f, 0.10f) },
            MaterialOverride = silverMat,
            Position = new Vector3(0.22f, 0f, 0f)
        });
        crossbowArm.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.06f, 0.56f) },
            MaterialOverride = silverMat,
            Position = new Vector3(0.42f, 0.02f, 0f)
        });
        crossbowArm.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.045f, 0.045f) },
            MaterialOverride = holyMat,
            Position = new Vector3(0.38f, 0.06f, 0f)
        });
        hero.AddChild(crossbowArm);

        return new HeroRig
        {
            Root = hero,
            Cloak = cloak,
            CrossbowArm = crossbowArm
        };
    }

    /// <summary>Builds one Blood Moon undead enemy rig (Bat-Fiend, Vampire Noble, or Blood Gargoyle Lord).</summary>
    public static EnemyRig BuildUndeadEnemy(BattleEnemyState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Kind switch
        {
            BattleEnemyKind.Orc => BuildVampireNoble(state.Id),
            BattleEnemyKind.Golem => BuildBloodGargoyle(state.Id),
            _ => BuildBatFiend(state.Id)
        };
    }

    private static EnemyRig BuildBatFiend(int id)
    {
        var root = new Node3D { Name = $"BatFiend_{id}" };
        var accentColor = new Color(0.62f, 0.12f, 0.24f);
        var accentMat = CreateAccentMat(accentColor);
        var skinMat = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.16f, 0.28f), Roughness = 0.52f };
        var eyeMat = CreateRedEyeMat();

        // Agile hunched body
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CapsuleMesh { Radius = 0.20f, Height = 0.52f, RadialSegments = 10 },
            MaterialOverride = skinMat,
            Position = new Vector3(0f, 0.44f, 0f),
            RotationDegrees = new Vector3(0f, 0f, 18f)
        });
        // Fanged head
        root.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.19f, Height = 0.36f, RadialSegments = 12, Rings = 6 },
            MaterialOverride = skinMat,
            Position = new Vector3(-0.10f, 0.78f, 0f)
        });
        // Glowing crimson eyes
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.06f, 0.18f) },
            MaterialOverride = eyeMat,
            Position = new Vector3(-0.26f, 0.80f, 0f)
        });
        // Pointed bat ears
        root.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(0.12f, 0.22f, 0.06f) }, MaterialOverride = skinMat, Position = new Vector3(-0.04f, 0.98f, 0.14f) });
        root.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(0.12f, 0.22f, 0.06f) }, MaterialOverride = skinMat, Position = new Vector3(-0.04f, 0.98f, -0.14f) });

        // Flapping crimson bat wings
        var leftWing = new Node3D { Position = new Vector3(0.06f, 0.58f, 0.16f) };
        leftWing.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.36f, 0.42f, 0.04f) },
            MaterialOverride = accentMat,
            Position = new Vector3(0.12f, 0.08f, 0.22f),
            RotationDegrees = new Vector3(0f, -24f, -18f)
        });
        root.AddChild(leftWing);

        var rightWing = new Node3D { Position = new Vector3(0.06f, 0.58f, -0.16f) };
        rightWing.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.36f, 0.42f, 0.04f) },
            MaterialOverride = accentMat,
            Position = new Vector3(0.12f, 0.08f, -0.22f),
            RotationDegrees = new Vector3(0f, 24f, -18f)
        });
        root.AddChild(rightWing);

        const float hpY = 1.30f;
        var hpFill = AddHpBar(root, hpY);
        return new EnemyRig
        {
            Root = root,
            AccentMaterial = accentMat,
            HpFill = hpFill,
            LeftWing = leftWing,
            RightWing = rightWing,
            HpBarY = hpY,
            BaseAccentColor = accentColor
        };
    }

    private static EnemyRig BuildVampireNoble(int id)
    {
        var root = new Node3D { Name = $"VampireNoble_{id}" };
        var accentColor = new Color(0.76f, 0.08f, 0.16f);
        var accentMat = CreateAccentMat(accentColor);
        var tuxedoMat = new StandardMaterial3D { AlbedoColor = new Color(0.07f, 0.07f, 0.11f), Metallic = 0.28f, Roughness = 0.36f };
        var paleMat = new StandardMaterial3D { AlbedoColor = new Color(0.82f, 0.80f, 0.86f), Roughness = 0.45f };
        var eyeMat = CreateRedEyeMat();

        // Tall aristocratic cloak & body
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.20f, BottomRadius = 0.38f, Height = 1.08f, RadialSegments = 12 },
            MaterialOverride = tuxedoMat,
            Position = new Vector3(0f, 0.54f, 0f)
        });
        // Crimson inner cape lining & dramatic high collar
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.10f, 0.48f, 0.46f) },
            MaterialOverride = accentMat,
            Position = new Vector3(0.18f, 1.06f, 0f),
            RotationDegrees = new Vector3(0f, 0f, -16f)
        });
        // Pale vampire head + dark hair crown
        root.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.21f, Height = 0.44f, RadialSegments = 14, Rings = 8 },
            MaterialOverride = paleMat,
            Position = new Vector3(-0.02f, 1.24f, 0f)
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.06f, 0.20f) },
            MaterialOverride = eyeMat,
            Position = new Vector3(-0.21f, 1.26f, 0f)
        });

        // Floating crimson blood rapier aimed at the hunter
        var weapon = new Node3D { Position = new Vector3(-0.34f, 0.86f, 0.28f) };
        weapon.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.72f, 0.055f, 0.055f) },
            MaterialOverride = accentMat,
            Position = new Vector3(-0.24f, 0f, 0f)
        });
        weapon.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.22f, 0.08f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.65f, 0.52f, 0.22f), Metallic = 0.8f, Roughness = 0.25f },
            Position = new Vector3(0.06f, 0f, 0f)
        });
        root.AddChild(weapon);

        const float hpY = 1.66f;
        var hpFill = AddHpBar(root, hpY);
        return new EnemyRig
        {
            Root = root,
            AccentMaterial = accentMat,
            HpFill = hpFill,
            Weapon = weapon,
            HpBarY = hpY,
            BaseAccentColor = accentColor
        };
    }

    private static EnemyRig BuildBloodGargoyle(int id)
    {
        var root = new Node3D { Name = $"BloodGargoyle_{id}" };
        var accentColor = new Color(0.92f, 0.14f, 0.22f);
        var accentMat = CreateAccentMat(accentColor);
        var obsidianMat = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.15f, 0.21f), Metallic = 0.45f, Roughness = 0.42f };
        var eyeMat = CreateRedEyeMat();

        // Massive stone torso
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.76f, 0.96f, 0.64f) },
            MaterialOverride = obsidianMat,
            Position = new Vector3(0f, 0.62f, 0f)
        });
        // Glowing blood core embedded in chest
        root.AddChild(new MeshInstance3D
        {
            Mesh = GemMeshLibrary.GetGemMesh(0),
            MaterialOverride = accentMat,
            Position = new Vector3(-0.36f, 0.68f, 0f),
            RotationDegrees = new Vector3(0f, -90f, 0f),
            Scale = Vector3.One * 0.46f
        });
        // Horned dread head
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.44f, 0.42f, 0.44f) },
            MaterialOverride = obsidianMat,
            Position = new Vector3(-0.08f, 1.32f, 0f)
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.08f, 0.28f) },
            MaterialOverride = eyeMat,
            Position = new Vector3(-0.30f, 1.34f, 0f)
        });
        // Curved demon horns
        root.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(0.16f, 0.38f, 0.14f) }, MaterialOverride = accentMat, Position = new Vector3(0.02f, 1.62f, 0.22f), RotationDegrees = new Vector3(18f, 0f, -20f) });
        root.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(0.16f, 0.38f, 0.14f) }, MaterialOverride = accentMat, Position = new Vector3(0.02f, 1.62f, -0.22f), RotationDegrees = new Vector3(-18f, 0f, -20f) });

        // Heavy gargoyle wings
        var leftWing = new Node3D { Position = new Vector3(0.18f, 0.92f, 0.30f) };
        leftWing.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.56f, 0.78f, 0.09f) },
            MaterialOverride = obsidianMat,
            Position = new Vector3(0.24f, 0.16f, 0.24f),
            RotationDegrees = new Vector3(0f, -28f, -15f)
        });
        root.AddChild(leftWing);

        var rightWing = new Node3D { Position = new Vector3(0.18f, 0.92f, -0.30f) };
        rightWing.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.56f, 0.78f, 0.09f) },
            MaterialOverride = obsidianMat,
            Position = new Vector3(0.24f, 0.16f, -0.24f),
            RotationDegrees = new Vector3(0f, 28f, -15f)
        });
        root.AddChild(rightWing);

        const float hpY = 2.02f;
        var hpFill = AddHpBar(root, hpY);
        return new EnemyRig
        {
            Root = root,
            AccentMaterial = accentMat,
            HpFill = hpFill,
            LeftWing = leftWing,
            RightWing = rightWing,
            HpBarY = hpY,
            BaseAccentColor = accentColor
        };
    }

    private static void AddWallTorch(Node3D root, Vector3 pos, ArenaStageHandles handles)
    {
        var bracketMat = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.22f, 0.16f), Metallic = 0.75f, Roughness = 0.35f };
        var flameMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 0.62f, 0.18f),
            EmissionEnabled = true,
            Emission = new Color(1f, 0.54f, 0.14f),
            EmissionEnergyMultiplier = 1.25f
        };

        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.035f, Height = 0.34f, RadialSegments = 8 },
            MaterialOverride = bracketMat,
            Position = pos + new Vector3(0f, -0.14f, 0f)
        });

        var flame = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.08f, Height = 0.22f, RadialSegments = 8, Rings = 5 },
            MaterialOverride = flameMat,
            Position = pos + new Vector3(0f, 0.08f, 0f)
        };
        root.AddChild(flame);
        handles.TorchFlames.Add(flame);

        var light = new OmniLight3D
        {
            Position = pos + new Vector3(0f, 0.12f, 0.35f),
            LightColor = new Color(1f, 0.62f, 0.28f),
            LightEnergy = 0.68f,
            OmniRange = 5.2f,
            OmniAttenuation = 1.6f
        };
        root.AddChild(light);
        handles.TorchLights.Add(light);
    }

    private static StandardMaterial3D CreateAccentMat(Color color) => new()
    {
        AlbedoColor = color,
        Metallic = 0.25f,
        Roughness = 0.38f,
        EmissionEnabled = true,
        Emission = color,
        EmissionEnergyMultiplier = 0.18f
    };

    private static StandardMaterial3D CreateRedEyeMat() => new()
    {
        AlbedoColor = new Color(1f, 0.18f, 0.16f),
        EmissionEnabled = true,
        Emission = new Color(1f, 0.16f, 0.14f),
        EmissionEnergyMultiplier = 1.25f
    };

    private static MeshInstance3D AddHpBar(Node3D root, float y)
    {
        var hpBgMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.12f, 0.04f, 0.06f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var hpFillMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.86f, 0.18f, 0.24f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };

        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.92f, 0.11f, 0.03f) },
            MaterialOverride = hpBgMat,
            Position = new Vector3(0f, y, 0f)
        });
        var hpFill = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.88f, 0.08f, 0.03f) },
            MaterialOverride = hpFillMat,
            Position = new Vector3(0f, y, 0.02f)
        };
        root.AddChild(hpFill);
        return hpFill;
    }
}
