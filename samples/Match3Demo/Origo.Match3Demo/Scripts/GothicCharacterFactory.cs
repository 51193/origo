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
    /// <summary>Animated handles exposed by the constructed Gothic plaza.</summary>
    public sealed class ArenaStageHandles
    {
        public List<OmniLight3D> TorchLights { get; } = [];
        public StandardMaterial3D? SanctumWardMaterial { get; set; }
        public StandardMaterial3D? DividerGemMaterial { get; set; }
    }

    /// <summary>Animated handles exposed by the HD-2D Vampire Hunter hero rig.</summary>
    public sealed class HeroRig
    {
        public required Node3D Root { get; init; }
        public required Sprite3D Sprite { get; init; }
        public required ShaderMaterial IdleMaterial { get; init; }
        public required ShaderMaterial ActionMaterial { get; init; }
        public Vector3 MuzzleOffset { get; init; }
    }

    /// <summary>Animated handles exposed by each deployed HD-2D Gothic mercenary rig.</summary>
    public sealed class MercRig
    {
        public required Node3D Root { get; init; }
        public required Sprite3D Sprite { get; init; }
        public required ShaderMaterial IdleMaterial { get; init; }
        public required ShaderMaterial ActionMaterial { get; init; }
        public required string MercId { get; init; }
        public int Star { get; init; }
        public Vector3 MuzzleOffset { get; init; }
    }

    /// <summary>Animated handles exposed by each HD-2D undead enemy rig.</summary>
    public sealed class EnemyRig
    {
        public required Node3D Root { get; init; }
        public required Sprite3D Sprite { get; init; }
        public required MeshInstance3D HpFill { get; init; }
        public float HpBarY { get; init; }
        public float HpBarHalfWidth { get; init; }
        public float SwayStrength { get; init; }
        public Color BaseBurstColor { get; init; }
    }

    private static readonly Dictionary<string, Texture2D?> _spriteCache = new(StringComparer.Ordinal);

    /// <summary>Loads and caches a texture from <c>res://Assets/Sprites/</c>.</summary>
    public static Texture2D? LoadSpriteTexture(string fileName)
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

    /// <summary>
    ///     Builds the top-down 2D Gothic Sanctum Plaza arena, ornate Gothic divider pillar,
    ///     physical circular Sanctum Bastion rampart, dynamic shield ring, and 4 corner braziers.
    /// </summary>
    public static ArenaStageHandles BuildGothicPlaza(
        Node3D root,
        float centerX,
        float centerY,
        float plazaZ,
        float plazaSize,
        float wardRadiusWorld,
        float dividerX)
    {
        ArgumentNullException.ThrowIfNull(root);
        var handles = new ArenaStageHandles();

        var frameMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.11f, 0.09f, 0.14f),
            Metallic = 0.45f,
            Roughness = 0.42f
        };
        var bronzeMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.56f, 0.44f, 0.24f),
            Metallic = 0.78f,
            Roughness = 0.28f
        };

        // Ornate Gothic vertical divider column harmonizing the left Match-3 board and right 2D plaza
        var dividerRoot = new Node3D { Name = "GothicDivider", Position = new Vector3(dividerX, centerY, plazaZ + 0.05f) };
        dividerRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.24f, plazaSize + 0.35f, 0.16f) },
            MaterialOverride = frameMat
        });
        dividerRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.055f, plazaSize + 0.45f, 0.20f) },
            MaterialOverride = bronzeMat,
            Position = new Vector3(-0.12f, 0f, 0.02f)
        });
        dividerRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.055f, plazaSize + 0.45f, 0.20f) },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0.12f, 0f, 0.02f)
        });
        var dividerGemMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.86f, 0.16f, 0.28f),
            EmissionEnabled = true,
            Emission = new Color(0.86f, 0.14f, 0.24f),
            EmissionEnergyMultiplier = 0.75f
        };
        handles.DividerGemMaterial = dividerGemMat;
        dividerRoot.AddChild(new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(0.32f, 0.52f, 0.24f) },
            MaterialOverride = dividerGemMat,
            Position = new Vector3(0f, 0f, 0.10f)
        });
        root.AddChild(dividerRoot);

        // Dark Gothic stone backing slab matching the Match-3 board frame
        root.AddChild(new MeshInstance3D
        {
            Name = "PlazaFrameSlab",
            Mesh = new BoxMesh { Size = new Vector3(plazaSize + 0.48f, plazaSize + 0.48f, 0.28f) },
            MaterialOverride = frameMat,
            Position = new Vector3(centerX, centerY, plazaZ - 0.16f)
        });

        // Antique-bronze outer perimeter trim bars (top, bottom, left, right)
        var halfFrame = (plazaSize + 0.30f) * 0.5f;
        var trimLen = plazaSize + 0.42f;
        root.AddChild(new MeshInstance3D
        {
            Name = "PlazaTrimTop",
            Mesh = new BoxMesh { Size = new Vector3(trimLen, 0.10f, 0.12f) },
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX, centerY + halfFrame, plazaZ)
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "PlazaTrimBottom",
            Mesh = new BoxMesh { Size = new Vector3(trimLen, 0.10f, 0.12f) },
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX, centerY - halfFrame, plazaZ)
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "PlazaTrimLeft",
            Mesh = new BoxMesh { Size = new Vector3(0.10f, trimLen, 0.12f) },
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX - halfFrame, centerY, plazaZ)
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "PlazaTrimRight",
            Mesh = new BoxMesh { Size = new Vector3(0.10f, trimLen, 0.12f) },
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX + halfFrame, centerY, plazaZ)
        });

        // Flat top-down 2D Gothic Sanctum Plaza stone floor with atmospheric moonlight shader
        var plazaTex = LoadSpriteTexture("cathedral_plaza_topdown.png");
        root.AddChild(new MeshInstance3D
        {
            Name = "SanctumPlazaFloor",
            Mesh = new QuadMesh { Size = new Vector2(plazaSize, plazaSize) },
            MaterialOverride = BattleVfxLibrary.CreateBackdropShaderMaterial(plazaTex),
            Position = new Vector3(centerX, centerY, plazaZ + 0.01f)
        });

        // Physical circular Gothic stone Sanctum Bastion rampart centered on the plaza
        var bastionTex = LoadSpriteTexture("sanctum_bastion.png");
        if (bastionTex is not null)
        {
            var bastionDiam = wardRadiusWorld * 2.22f;
            var bastionSprite = new Sprite3D
            {
                Name = "SanctumBastion",
                Texture = bastionTex,
                PixelSize = bastionDiam / MathF.Max(1f, bastionTex.GetWidth()),
                Position = new Vector3(centerX, centerY, plazaZ + 0.035f),
                Shaded = false,
                DoubleSided = true,
                AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
                Transparency = 0f
            };
            root.AddChild(bastionSprite);
        }

        // Dynamic glowing silver Sanctum Ward perimeter ring matching the outer bastion wall
        var wardMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.74f, 0.88f, 1f, 0.65f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = new Color(0.55f, 0.78f, 1f),
            EmissionEnergyMultiplier = 0.65f
        };
        handles.SanctumWardMaterial = wardMat;
        root.AddChild(new MeshInstance3D
        {
            Name = "SanctumWardRing",
            Mesh = new TorusMesh
            {
                InnerRadius = MathF.Max(0.25f, wardRadiusWorld - 0.035f),
                OuterRadius = wardRadiusWorld + 0.025f,
                Rings = 36,
                RingSegments = 10
            },
            MaterialOverride = wardMat,
            Position = new Vector3(centerX, centerY, plazaZ + 0.045f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });

        // 4 corner Gothic iron braziers with flickering fire particles & warm lights
        var cornerOffset = plazaSize * 0.435f;
        Vector2[] corners =
        [
            new(-cornerOffset, cornerOffset),
            new(cornerOffset, cornerOffset),
            new(-cornerOffset, -cornerOffset),
            new(cornerOffset, -cornerOffset)
        ];
        foreach (var c in corners)
            AddCornerBrazier(root, new Vector3(centerX + c.X, centerY + c.Y, plazaZ + 0.08f), handles);

        // Drifting cathedral ash & crimson moonlight dust motes across the plaza
        var dust = BattleVfxLibrary.CreateCathedralDustParticles(plazaSize);
        dust.Position = new Vector3(centerX, centerY, plazaZ + 0.35f);
        root.AddChild(dust);

        return handles;
    }

    /// <summary>Builds the HD-2D pixel-art Vampire Hunter hero Sprite3D rig centered on the Sanctum Bastion.</summary>
    public static HeroRig BuildVampireHunter()
    {
        var root = new Node3D { Name = "VampireHunter" };
        var sprite = CreateHd2DSprite("hero_hunter.png", pixelSize: 0.0056f, yOffset: 0.28f, seed: 0.17f, swayStrength: 0.45f, out var idleMat);
        var actionTex = LoadSpriteTexture("hero_hunter_action.png");
        var actionMat = actionTex is not null
            ? BattleVfxLibrary.GetCharacterShaderMaterial("hero_hunter_action.png", actionTex)
            : idleMat;
        root.AddChild(sprite);

        return new HeroRig
        {
            Root = root,
            Sprite = sprite,
            IdleMaterial = idleMat,
            ActionMaterial = actionMat,
            MuzzleOffset = new Vector3(0.32f, 0.34f, 0.08f)
        };
    }

    /// <summary>Builds one HD-2D deployed Gothic mercenary rig standing on the Sanctum Bastion parapet.</summary>
    public static MercRig BuildMercenaryRig(OwnedMercenaryState state, int index)
    {
        ArgumentNullException.ThrowIfNull(state);
        var (idleFile, actionFile, pixelSize, yOffset, sway, muzzle) = state.Id switch
        {
            "merc_paladin" => ("merc_paladin.png", "merc_paladin_action.png", 0.0040f, 0.22f, 0.28f, new Vector3(0.24f, 0.26f, 0.08f)),
            "merc_crossbow" => ("merc_crossbow.png", "merc_crossbow_action.png", 0.0039f, 0.22f, 0.38f, new Vector3(0.28f, 0.26f, 0.08f)),
            "merc_nun" => ("merc_nun.png", "merc_nun_action.png", 0.0039f, 0.22f, 0.55f, new Vector3(0.26f, 0.28f, 0.08f)),
            _ => ("merc_whip.png", "merc_whip_action.png", 0.0045f, 0.22f, 0.45f, new Vector3(0.30f, 0.24f, 0.08f))
        };

        var root = new Node3D { Name = $"Merc_{state.Id}_{index}" };
        var sprite = CreateHd2DSprite(idleFile, pixelSize, yOffset, seed: 0.23f * (index + 1), swayStrength: sway, out var idleMat);
        var actionTex = LoadSpriteTexture(actionFile);
        var actionMat = actionTex is not null
            ? BattleVfxLibrary.GetCharacterShaderMaterial(actionFile, actionTex)
            : idleMat;
        root.AddChild(sprite);

        // Subtle star-tier gem-color indicator dot under the mercenary's feet on the bastion parapet
        var ringColor = state.Id switch
        {
            "merc_whip" => new Color(0.95f, 0.26f, 0.32f),
            "merc_crossbow" => new Color(0.32f, 0.72f, 1.0f),
            "merc_nun" => new Color(0.26f, 0.90f, 0.54f),
            _ => new Color(0.98f, 0.78f, 0.26f)
        };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.14f, OuterRadius = 0.19f, Rings = 16, RingSegments = 8 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = ringColor,
                EmissionEnabled = true,
                Emission = ringColor,
                EmissionEnergyMultiplier = state.Star >= 2 ? 0.85f : 0.52f
            },
            Position = new Vector3(0f, -0.02f, -0.02f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });

        return new MercRig
        {
            Root = root,
            Sprite = sprite,
            IdleMaterial = idleMat,
            ActionMaterial = actionMat,
            MercId = state.Id,
            Star = state.Star,
            MuzzleOffset = muzzle
        };
    }

    /// <summary>Builds one HD-2D pixel-art Blood Moon undead enemy Sprite3D rig scaled for spacious 2D horde combat.</summary>
    public static EnemyRig BuildUndeadEnemy(BattleEnemyState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var (fileName, pixelSize, yOffset, hpBarY, barWidth, sway, burstColor) = state.Kind switch
        {
            BattleEnemyKind.Orc => ("enemy_noble.png", 0.0044f, 0.24f, 0.62f, 0.44f, 0.48f, new Color(0.78f, 0.10f, 0.18f)),
            BattleEnemyKind.Banshee => ("enemy_banshee.png", 0.0050f, 0.28f, 0.70f, 0.52f, 1.05f, new Color(0.72f, 0.28f, 0.96f)),
            BattleEnemyKind.Golem => ("enemy_gargoyle.png", 0.0056f, 0.32f, 0.80f, 0.58f, 0.22f, new Color(0.92f, 0.18f, 0.24f)),
            BattleEnemyKind.Boss => state.BossVariant switch
            {
                1 => ("enemy_gargoyle.png", 0.0078f, 0.48f, 1.12f, 0.86f, 0.35f, new Color(0.96f, 0.26f, 0.20f)),
                2 => ("boss_archbishop.png", 0.0062f, 0.48f, 1.12f, 0.88f, 0.85f, new Color(0.98f, 0.16f, 0.34f)),
                _ => ("boss_dracula.png", 0.0074f, 0.52f, 1.20f, 0.92f, 0.85f, new Color(1f, 0.22f, 0.28f))
            },
            _ => ("enemy_bat.png", 0.0039f, 0.20f, 0.54f, 0.38f, 1.05f, new Color(0.66f, 0.14f, 0.26f))
        };

        var root = new Node3D { Name = $"Enemy_{state.Kind}_{state.Id}" };
        var seed = (float)((state.Id * 19) % 31) / 31f;
        var sprite = CreateHd2DSprite(fileName, pixelSize, yOffset, seed, sway, out _);
        root.AddChild(sprite);

        if (state.IsBoss)
        {
            root.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.34f, OuterRadius = 0.42f, Rings = 24, RingSegments = 10 },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.95f, 0.14f, 0.20f),
                    EmissionEnabled = true,
                    Emission = new Color(0.95f, 0.12f, 0.18f),
                    EmissionEnergyMultiplier = 0.90f
                },
                Position = new Vector3(0f, -0.02f, -0.02f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
        }
        else if (state.IsElite)
        {
            var eliteCol = state.Kind == BattleEnemyKind.Banshee
                ? new Color(0.78f, 0.32f, 1.0f)
                : new Color(1.0f, 0.68f, 0.22f);
            root.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.20f, OuterRadius = 0.25f, Rings = 18, RingSegments = 8 },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = eliteCol,
                    EmissionEnabled = true,
                    Emission = eliteCol,
                    EmissionEnergyMultiplier = 0.78f
                },
                Position = new Vector3(0f, -0.02f, -0.02f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
        }

        var hpFill = AddHpBar(root, hpBarY, barWidth, state.IsBoss || state.IsElite);
        return new EnemyRig
        {
            Root = root,
            Sprite = sprite,
            HpFill = hpFill,
            HpBarY = hpBarY,
            HpBarHalfWidth = (barWidth - 0.03f) * 0.5f,
            SwayStrength = sway,
            BaseBurstColor = burstColor
        };
    }

    private static Sprite3D CreateHd2DSprite(
        string fileName,
        float pixelSize,
        float yOffset,
        float seed,
        float swayStrength,
        out ShaderMaterial material)
    {
        var tex = LoadSpriteTexture(fileName);
        material = BattleVfxLibrary.GetCharacterShaderMaterial(fileName, tex);
        var sprite = new Sprite3D
        {
            Texture = tex,
            PixelSize = pixelSize,
            Position = new Vector3(0f, yOffset, 0.06f),
            Shaded = true,
            DoubleSided = true,
            AlphaCut = SpriteBase3D.AlphaCutMode.Discard,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On,
            MaterialOverride = material
        };
        sprite.SetInstanceShaderParameter("char_seed", seed);
        sprite.SetInstanceShaderParameter("sway_strength", swayStrength);
        return sprite;
    }

    private static void AddCornerBrazier(Node3D root, Vector3 pos, ArenaStageHandles handles)
    {
        var fire = BattleVfxLibrary.CreateTorchFireParticles();
        fire.Position = pos + new Vector3(0f, 0.05f, 0.04f);
        root.AddChild(fire);

        var light = new OmniLight3D
        {
            Position = pos + new Vector3(0f, 0f, 0.65f),
            LightColor = new Color(1f, 0.62f, 0.28f),
            LightEnergy = 0.45f,
            OmniRange = 4.2f,
            OmniAttenuation = 1.6f
        };
        root.AddChild(light);
        handles.TorchLights.Add(light);
    }

    private static MeshInstance3D AddHpBar(Node3D root, float y, float width, bool isBoss)
    {
        var height = isBoss ? 0.11f : 0.075f;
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
            Mesh = new BoxMesh { Size = new Vector3(width, height, 0.025f) },
            MaterialOverride = hpBgMat,
            Position = new Vector3(0f, y, 0f)
        });
        var hpFill = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(width - 0.03f, height - 0.02f, 0.025f) },
            MaterialOverride = hpFillMat,
            Position = new Vector3(0f, y, 0.02f)
        };
        root.AddChild(hpFill);
        return hpFill;
    }
}
