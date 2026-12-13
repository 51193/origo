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

    /// <summary>Animated handles exposed by the HD-2D Vampire Hunter hero rig.</summary>
    public sealed class HeroRig
    {
        public required Node3D Root { get; init; }
        public required Sprite3D Sprite { get; init; }
    }

    /// <summary>Animated handles exposed by each HD-2D undead enemy rig.</summary>
    public sealed class EnemyRig
    {
        public required Node3D Root { get; init; }
        public required Sprite3D Sprite { get; init; }
        public required MeshInstance3D HpFill { get; init; }
        public float HpBarY { get; init; }
        public float HpBarHalfWidth { get; init; }
        public Color BaseBurstColor { get; init; }
    }

    private static readonly Dictionary<string, Texture2D?> _spriteCache = new(StringComparer.Ordinal);

    private static Texture2D? LoadSpriteTexture(string fileName)
    {
        if (_spriteCache.TryGetValue(fileName, out var cached))
            return cached;

        var resPath = $"res://Assets/Sprites/{fileName}";
        Texture2D? tex = null;
        if (ResourceLoader.Exists(resPath))
            tex = ResourceLoader.Load<Texture2D>(resPath);

        if (tex is null)
        {
            var absPath = ProjectSettings.GlobalizePath(resPath);
            if (System.IO.File.Exists(absPath))
            {
                var img = new Image();
                if (img.Load(absPath) == Error.Ok)
                    tex = ImageTexture.CreateFromImage(img);
            }
        }

        _spriteCache[fileName] = tex;
        return tex;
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

    /// <summary>Builds the HD-2D pixel-art Vampire Hunter hero Sprite3D rig.</summary>
    public static HeroRig BuildVampireHunter()
    {
        var root = new Node3D { Name = "VampireHunter" };
        var sprite = CreateHd2DSprite("hero_hunter.png", pixelSize: 0.0115f, yOffset: 0.88f);
        root.AddChild(sprite);

        // Subtle silver sanctum ring beneath the hunter's feet
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.44f, BottomRadius = 0.48f, Height = 0.02f, RadialSegments = 16 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.55f, 0.82f, 1f, 0.35f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                EmissionEnabled = true,
                Emission = new Color(0.45f, 0.78f, 1f),
                EmissionEnergyMultiplier = 0.42f
            },
            Position = new Vector3(0f, 0.015f, 0f)
        });

        return new HeroRig { Root = root, Sprite = sprite };
    }

    /// <summary>Builds one HD-2D pixel-art Blood Moon undead enemy Sprite3D rig.</summary>
    public static EnemyRig BuildUndeadEnemy(BattleEnemyState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var (fileName, pixelSize, yOffset, hpBarY, barWidth, burstColor) = state.Kind switch
        {
            BattleEnemyKind.Orc => ("enemy_noble.png", 0.0120f, 0.92f, 1.88f, 0.96f, new Color(0.78f, 0.10f, 0.18f)),
            BattleEnemyKind.Banshee => ("enemy_banshee.png", 0.0118f, 0.96f, 1.92f, 0.96f, new Color(0.72f, 0.28f, 0.96f)),
            BattleEnemyKind.Golem => ("enemy_gargoyle.png", 0.0135f, 1.12f, 2.28f, 1.16f, new Color(0.92f, 0.18f, 0.24f)),
            BattleEnemyKind.Boss => ("boss_dracula.png", 0.0145f, 1.50f, 3.05f, 1.65f, new Color(1f, 0.22f, 0.28f)),
            _ => ("enemy_bat.png", 0.0108f, 0.84f, 1.66f, 0.86f, new Color(0.66f, 0.14f, 0.26f))
        };

        var root = new Node3D { Name = $"Enemy_{state.Kind}_{state.Id}" };
        var sprite = CreateHd2DSprite(fileName, pixelSize, yOffset);
        root.AddChild(sprite);

        if (state.IsBoss)
        {
            // Boss crimson aura ring on the cathedral floor
            root.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.70f, OuterRadius = 0.86f, Rings = 24, RingSegments = 10 },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.95f, 0.14f, 0.20f),
                    EmissionEnabled = true,
                    Emission = new Color(0.95f, 0.12f, 0.18f),
                    EmissionEnergyMultiplier = 0.85f
                },
                Position = new Vector3(0f, 0.04f, 0f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
        }

        var hpFill = AddHpBar(root, hpBarY, barWidth, state.IsBoss);
        return new EnemyRig
        {
            Root = root,
            Sprite = sprite,
            HpFill = hpFill,
            HpBarY = hpBarY,
            HpBarHalfWidth = (barWidth - 0.04f) * 0.5f,
            BaseBurstColor = burstColor
        };
    }

    private static Sprite3D CreateHd2DSprite(string fileName, float pixelSize, float yOffset) => new()
    {
        Texture = LoadSpriteTexture(fileName),
        PixelSize = pixelSize,
        Position = new Vector3(0f, yOffset, 0.06f),
        Shaded = true,
        DoubleSided = true,
        AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
        TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
        CastShadow = GeometryInstance3D.ShadowCastingSetting.On
    };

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

    private static MeshInstance3D AddHpBar(Node3D root, float y, float width, bool isBoss)
    {
        var height = isBoss ? 0.16f : 0.11f;
        var hpBgMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.12f, 0.04f, 0.06f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var hpFillMat = new StandardMaterial3D
        {
            AlbedoColor = isBoss ? new Color(1f, 0.68f, 0.14f) : new Color(0.86f, 0.18f, 0.24f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };

        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(width, height, 0.03f) },
            MaterialOverride = hpBgMat,
            Position = new Vector3(0f, y, 0f)
        });
        var hpFill = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(width - 0.04f, height - 0.03f, 0.03f) },
            MaterialOverride = hpFillMat,
            Position = new Vector3(0f, y, 0.02f)
        };
        root.AddChild(hpFill);
        return hpFill;
    }
}
