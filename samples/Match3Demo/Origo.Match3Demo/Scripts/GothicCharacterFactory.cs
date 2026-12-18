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
    private static readonly Dictionary<string, ImageTexture?> _roughnessCache = new(StringComparer.Ordinal);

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
                {
                    img.GenerateMipmaps();
                    tex = ImageTexture.CreateFromImage(img);
                }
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

        // Solid beveled dark-walnut Right Lid Deck Panel completely sealing the right half of the closed box (zero seam gap!)
        var seamBronzeMat = CreatePbrMaterial("pbr_bronze", new Color(1.0f, 0.88f, 0.58f), metallic: 0.68f, roughness: 0.36f, normalScale: 0.48f, uvScale: 0.45f, specular: 0.50f);
        var seamWalnutMat = CreatePbrMaterial("pbr_walnut", new Color(0.86f, 0.74f, 0.64f), metallic: 0.0f, roughness: 0.80f, normalScale: 0.82f, uvScale: 0.34f, specular: 0.24f);
        root.AddChild(new MeshInstance3D
        {
            Name = "RightLidWalnutDeck",
            Mesh = CreateBeveledBoxMesh(new Vector3(10.94f, 10.68f, 0.24f), 0.05f),
            MaterialOverride = seamWalnutMat,
            Position = new Vector3(11.43f, centerY, plazaZ - 0.36f)
        });
        // Right-lid half of the sculpted Gothic brass-inlaid center seam (swings cleanly open with right lid!)
        var dividerRoot = new Node3D { Name = "GothicDividerRightLip", Position = new Vector3(dividerX + 0.13f, centerY, plazaZ + 0.04f) };
        dividerRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.22f, plazaSize + 0.52f, 0.24f), 0.03f),
            MaterialOverride = seamWalnutMat
        });
        dividerRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.055f, plazaSize + 0.58f, 0.28f), 0.015f),
            MaterialOverride = seamBronzeMat,
            Position = new Vector3(-0.095f, 0f, 0.02f)
        });
        var rivetMesh = new SphereMesh { Radius = 0.045f, Height = 0.09f, RadialSegments = 8, Rings = 5 };
        float[] rivetYs = [-4.30f, -2.35f, 2.35f, 4.30f];
        foreach (var ry in rivetYs)
        {
            dividerRoot.AddChild(new MeshInstance3D
            {
                Mesh = rivetMesh,
                MaterialOverride = seamBronzeMat,
                Position = new Vector3(0.02f, ry, 0.13f)
            });
        }
        var dividerGemMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.86f, 0.16f, 0.28f),
            EmissionEnabled = true,
            Emission = new Color(0.86f, 0.14f, 0.24f),
            EmissionEnergyMultiplier = 0.75f
        };
        handles.DividerGemMaterial = dividerGemMat;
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
        var sprite = CreateHd2DSprite("hero_hunter.png", pixelSize: 0.0046f, yOffset: 0.23f, seed: 0.17f, swayStrength: 0.42f, out var idleMat);
        // Radiant sacred gold-ivory silhouette outline so the Hunter stands out unmistakably on the Sanctum!
        sprite.SetInstanceShaderParameter("outline_color", new Vector3(1.0f, 0.90f, 0.50f));
        sprite.SetInstanceShaderParameter("outline_strength", 1.18f);
        var actionTex = LoadSpriteTexture("hero_hunter_action.png");
        var actionMat = actionTex is not null
            ? BattleVfxLibrary.GetCharacterShaderMaterial("hero_hunter_action.png", actionTex)
            : idleMat;
        root.AddChild(sprite);

        // Distinct gilded hero pedestal halo directly beneath the Hunter's boots
        root.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.16f, OuterRadius = 0.22f, Rings = 22, RingSegments = 8 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(1.0f, 0.88f, 0.48f, 0.90f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                EmissionEnabled = true,
                Emission = new Color(1.0f, 0.84f, 0.38f),
                EmissionEnergyMultiplier = 0.95f
            },
            Position = new Vector3(0f, -0.02f, -0.01f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });

        return new HeroRig
        {
            Root = root,
            Sprite = sprite,
            IdleMaterial = idleMat,
            ActionMaterial = actionMat,
            MuzzleOffset = new Vector3(0.26f, 0.27f, 0.08f)
        };
    }

    /// <summary>Builds one HD-2D deployed Gothic mercenary rig standing on the Sanctum Bastion parapet.</summary>
    public static MercRig BuildMercenaryRig(OwnedMercenaryState state, int index)
    {
        ArgumentNullException.ThrowIfNull(state);
        var (idleFile, actionFile, pixelSize, yOffset, sway, muzzle, ringColor) = state.Id switch
        {
            "merc_paladin" => ("merc_paladin.png", "merc_paladin_action.png", 0.0033f, 0.18f, 0.26f, new Vector3(0.20f, 0.21f, 0.08f), new Color(0.98f, 0.78f, 0.26f)),
            "merc_crossbow" => ("merc_crossbow.png", "merc_crossbow_action.png", 0.0032f, 0.18f, 0.36f, new Vector3(0.23f, 0.21f, 0.08f), new Color(0.32f, 0.74f, 1.0f)),
            "merc_nun" => ("merc_nun.png", "merc_nun_action.png", 0.0032f, 0.18f, 0.50f, new Vector3(0.21f, 0.22f, 0.08f), new Color(0.26f, 0.92f, 0.54f)),
            _ => ("merc_whip.png", "merc_whip_action.png", 0.0037f, 0.18f, 0.42f, new Vector3(0.25f, 0.20f, 0.08f), new Color(0.96f, 0.28f, 0.36f))
        };

        var root = new Node3D { Name = $"Merc_{state.Id}_{index}" };
        var sprite = CreateHd2DSprite(idleFile, pixelSize, yOffset, seed: 0.23f * (index + 1), swayStrength: sway, out var idleMat);
        // Subtle gem-color silhouette outline to distinguish each mercenary from the gold-rimmed Hunter & dark foes
        sprite.SetInstanceShaderParameter("outline_color", new Vector3(ringColor.R, ringColor.G, ringColor.B));
        sprite.SetInstanceShaderParameter("outline_strength", 0.82f);
        var actionTex = LoadSpriteTexture(actionFile);
        var actionMat = actionTex is not null
            ? BattleVfxLibrary.GetCharacterShaderMaterial(actionFile, actionTex)
            : idleMat;
        root.AddChild(sprite);

        root.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.11f, OuterRadius = 0.15f, Rings = 16, RingSegments = 8 },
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
            BattleEnemyKind.Orc => ("enemy_noble.png", 0.0037f, 0.20f, 0.52f, 0.38f, 0.45f, new Color(0.78f, 0.10f, 0.18f)),
            BattleEnemyKind.Banshee => ("enemy_banshee.png", 0.0042f, 0.23f, 0.60f, 0.44f, 1.00f, new Color(0.72f, 0.28f, 0.96f)),
            BattleEnemyKind.Golem => ("enemy_gargoyle.png", 0.0047f, 0.27f, 0.68f, 0.50f, 0.22f, new Color(0.92f, 0.18f, 0.24f)),
            BattleEnemyKind.Boss => state.BossVariant switch
            {
                1 => ("enemy_gargoyle.png", 0.0066f, 0.40f, 0.96f, 0.76f, 0.35f, new Color(0.96f, 0.26f, 0.20f)),
                2 => ("boss_archbishop.png", 0.0054f, 0.40f, 0.96f, 0.78f, 0.80f, new Color(0.98f, 0.16f, 0.34f)),
                _ => ("boss_dracula.png", 0.0064f, 0.44f, 1.04f, 0.82f, 0.80f, new Color(1f, 0.22f, 0.28f))
            },
            _ => ("enemy_bat.png", 0.0033f, 0.17f, 0.46f, 0.34f, 1.00f, new Color(0.66f, 0.14f, 0.26f))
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

    /// <summary>
    ///     Builds a triplanar PBR <see cref="StandardMaterial3D" /> backed by generated Albedo,
    ///     Normal, and grain-derived Roughness textures so carved wood reads as dry hand-oiled
    ///     walnut (zero plastic/clay glaze) while engraved bronze catches crisp metallic highlights.
    /// </summary>
    public static StandardMaterial3D CreatePbrMaterial(
        string prefix,
        Color tint,
        float metallic,
        float roughness,
        float normalScale,
        float uvScale = 0.28f,
        float specular = 0.26f)
    {
        var albedo = LoadSpriteTexture($"{prefix}_albedo.png");
        var normal = LoadSpriteTexture($"{prefix}_normal.png");
        // Velvet is plush & uniformly matte (no specular roughness noise); wood & bronze use mipmapped grain roughness!
        var useRoughMap = !string.Equals(prefix, "pbr_velvet", StringComparison.Ordinal);
        var roughTex = useRoughMap
            ? GetOrBuildRoughnessTexture(prefix, Math.Clamp(roughness - 0.10f, 0.30f, 0.94f), Math.Clamp(roughness + 0.14f, 0.44f, 0.98f))
            : null;

        var mat = new StandardMaterial3D
        {
            AlbedoColor = tint,
            AlbedoTexture = albedo,
            Metallic = metallic,
            MetallicSpecular = specular,
            Roughness = roughTex is not null ? 1.0f : roughness,
            RoughnessTexture = roughTex,
            RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Grayscale,
            Uv1Triplanar = true,
            Uv1WorldTriplanar = true,
            Uv1Scale = new Vector3(uvScale, uvScale, uvScale),
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        if (normal is not null && normalScale > 0.01f)
        {
            mat.NormalEnabled = true;
            mat.NormalTexture = normal;
            mat.NormalScale = normalScale;
        }

        return mat;
    }

    private static ImageTexture? GetOrBuildRoughnessTexture(string prefix, float minRough, float maxRough)
    {
        var key = $"{prefix}_{minRough:F2}_{maxRough:F2}";
        if (_roughnessCache.TryGetValue(key, out var cached))
            return cached;

        var albedo = LoadSpriteTexture($"{prefix}_albedo.png");
        var src = albedo?.GetImage();
        if (src is null)
        {
            _roughnessCache[key] = null;
            return null;
        }

        var w = src.GetWidth();
        var h = src.GetHeight();
        var dst = Image.CreateEmpty(w, h, useMipmaps: true, Image.Format.L8);
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var c = src.GetPixel(x, y);
                var lum = c.R * 0.299f + c.G * 0.587f + c.B * 0.114f;
                var r = Mathf.Lerp(maxRough, minRough, Mathf.Clamp(lum * 1.45f, 0f, 1f));
                dst.SetPixel(x, y, new Color(r, r, r, 1f));
            }
        }

        dst.GenerateMipmaps();
        var tex = ImageTexture.CreateFromImage(dst);
        _roughnessCache[key] = tex;
        return tex;
    }

    /// <summary>
    ///     Procedurally builds an outward-wound (Godot CW front-face) chamfered 3D beveled box
    ///     <see cref="ArrayMesh" /> with generated tangents so normal maps and beveled edge
    ///     highlights render cleanly on every face.
    /// </summary>
    public static ArrayMesh CreateBeveledBoxMesh(Vector3 size, float bevel)
    {
        var hx = size.X * 0.5f;
        var hy = size.Y * 0.5f;
        var hz = size.Z * 0.5f;
        var b = MathF.Min(bevel, MathF.Min(hx, MathF.Min(hy, hz)) * 0.42f);
        var ix = hx - b;
        var iy = hy - b;
        var iz = hz - b;

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        // Godot 4 front faces use clockwise winding when viewed from outside (+normal).
        void AddQuad(Vector3 a, Vector3 bPt, Vector3 c, Vector3 d, Vector3 n)
        {
            st.SetNormal(n);
            st.SetUV(new Vector2(0f, 0f)); st.AddVertex(a);
            st.SetUV(new Vector2(0f, 1f)); st.AddVertex(d);
            st.SetUV(new Vector2(1f, 1f)); st.AddVertex(c);
            st.SetUV(new Vector2(0f, 0f)); st.AddVertex(a);
            st.SetUV(new Vector2(1f, 1f)); st.AddVertex(c);
            st.SetUV(new Vector2(1f, 0f)); st.AddVertex(bPt);
        }

        void AddTri(Vector3 a, Vector3 bPt, Vector3 c, Vector3 n)
        {
            st.SetNormal(n);
            st.SetUV(new Vector2(0f, 0f)); st.AddVertex(a);
            st.SetUV(new Vector2(0.5f, 1f)); st.AddVertex(c);
            st.SetUV(new Vector2(1f, 0f)); st.AddVertex(bPt);
        }

        // 6 main inset faces
        AddQuad(new(-ix, iy, hz), new(-ix, -iy, hz), new(ix, -iy, hz), new(ix, iy, hz), Vector3.Back);
        AddQuad(new(ix, iy, -hz), new(ix, -iy, -hz), new(-ix, -iy, -hz), new(-ix, iy, -hz), Vector3.Forward);
        AddQuad(new(-ix, hy, -iz), new(-ix, hy, iz), new(ix, hy, iz), new(ix, hy, -iz), Vector3.Up);
        AddQuad(new(-ix, -hy, iz), new(-ix, -hy, -iz), new(ix, -hy, -iz), new(ix, -hy, iz), Vector3.Down);
        AddQuad(new(hx, iy, iz), new(hx, -iy, iz), new(hx, -iy, -iz), new(hx, iy, -iz), Vector3.Right);
        AddQuad(new(-hx, iy, -iz), new(-hx, -iy, -iz), new(-hx, -iy, iz), new(-hx, iy, iz), Vector3.Left);

        // 12 45-degree beveled edges
        var s = 0.70710678f;
        AddQuad(new(-ix, hy, iz), new(-ix, iy, hz), new(ix, iy, hz), new(ix, hy, iz), new(0f, s, s));
        AddQuad(new(ix, -hy, iz), new(ix, -iy, hz), new(-ix, -iy, hz), new(-ix, -hy, iz), new(0f, -s, s));
        AddQuad(new(ix, hy, -iz), new(ix, iy, -hz), new(-ix, iy, -hz), new(-ix, hy, -iz), new(0f, s, -s));
        AddQuad(new(-ix, -hy, -iz), new(-ix, -iy, -hz), new(ix, -iy, -hz), new(ix, -hy, -iz), new(0f, -s, -s));

        AddQuad(new(ix, iy, hz), new(ix, -iy, hz), new(hx, -iy, iz), new(hx, iy, iz), new(s, 0f, s));
        AddQuad(new(-hx, iy, iz), new(-hx, -iy, iz), new(-ix, -iy, hz), new(-ix, iy, hz), new(-s, 0f, s));
        AddQuad(new(hx, iy, -iz), new(hx, -iy, -iz), new(ix, -iy, -hz), new(ix, iy, -hz), new(s, 0f, -s));
        AddQuad(new(-ix, iy, -hz), new(-ix, -iy, -hz), new(-hx, -iy, -iz), new(-hx, iy, -iz), new(-s, 0f, -s));

        AddQuad(new(ix, hy, iz), new(hx, iy, iz), new(hx, iy, -iz), new(ix, hy, -iz), new(s, s, 0f));
        AddQuad(new(-ix, hy, -iz), new(-hx, iy, -iz), new(-hx, iy, iz), new(-ix, hy, iz), new(-s, s, 0f));
        AddQuad(new(hx, -iy, iz), new(ix, -hy, iz), new(ix, -hy, -iz), new(hx, -iy, -iz), new(s, -s, 0f));
        AddQuad(new(-hx, -iy, -iz), new(-ix, -hy, -iz), new(-ix, -hy, iz), new(-hx, -iy, iz), new(-s, -s, 0f));

        // 8 corner bevel triangles
        var c = 0.57735027f;
        AddTri(new(ix, hy, iz), new(ix, iy, hz), new(hx, iy, iz), new(c, c, c));
        AddTri(new(-ix, hy, iz), new(-hx, iy, iz), new(-ix, iy, hz), new(-c, c, c));
        AddTri(new(ix, -hy, iz), new(hx, -iy, iz), new(ix, -iy, hz), new(c, -c, c));
        AddTri(new(-ix, -hy, iz), new(-ix, -iy, hz), new(-hx, -iy, iz), new(-c, -c, c));
        AddTri(new(ix, hy, -iz), new(hx, iy, -iz), new(ix, iy, -hz), new(c, c, -c));
        AddTri(new(-ix, hy, -iz), new(-ix, iy, -hz), new(-hx, iy, -iz), new(-c, c, -c));
        AddTri(new(ix, -hy, -iz), new(ix, -iy, -hz), new(hx, -iy, -iz), new(c, -c, -c));
        AddTri(new(-ix, -hy, -iz), new(-hx, -iy, -iz), new(-ix, -iy, -hz), new(-c, -c, -c));

        st.GenerateTangents();
        return st.Commit();
    }

    /// <summary>
    ///     Builds the candlelit Gothic wooden desk, the chamfered PBR collector's 3D tabletop
    ///     game box with engraved antique-bronze brackets &amp; rivets, and the 4-row 3D damask-velvet
    ///     organizer compartments inside the cavity for the diegetic 3D Black Market Shop.
    /// </summary>
    public static OmniLight3D BuildTabletopGameBox(Node3D stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        var boxRoot = new Node3D { Name = "GameBoxInterior" };
        stage.AddChild(boxRoot);

        const float centerX = 5.55f;
        const float centerY = 0.0f;
        const float boxW = 22.8f;
        const float boxH = 10.9f;
        const float depth = 4.2f;
        const float topZ = -0.68f;
        const float floorZ = topZ - depth;
        const float wallThick = 0.48f;

        // Distinct cool-charcoal weathered Gothic slate-stone study table contrasting sharply against the warm carved walnut box!
        var deskSlateMat = CreatePbrMaterial("pbr_slate", new Color(0.44f, 0.43f, 0.46f), metallic: 0.0f, roughness: 0.88f, normalScale: 0.90f, uvScale: 0.16f, specular: 0.18f);
        var darkFloorMat = new StandardMaterial3D { AlbedoColor = new Color(0.015f, 0.018f, 0.030f), Roughness = 0.96f, Metallic = 0.0f };
        var walnutMat = CreatePbrMaterial("pbr_walnut", new Color(0.96f, 0.84f, 0.74f), metallic: 0.0f, roughness: 0.78f, normalScale: 0.85f, uvScale: 0.34f, specular: 0.24f);
        var plinthMat = CreatePbrMaterial("pbr_walnut", new Color(0.76f, 0.64f, 0.56f), metallic: 0.0f, roughness: 0.82f, normalScale: 0.78f, uvScale: 0.30f, specular: 0.22f);
        var bronzeMat = CreatePbrMaterial("pbr_bronze", new Color(0.98f, 0.86f, 0.58f), metallic: 0.65f, roughness: 0.42f, normalScale: 0.48f, uvScale: 0.40f, specular: 0.46f);

        // 1. Standalone Gothic honed slate-stone study table with carved antique-oak perimeter molding & corner brackets
        var deskTopZ = floorZ - 0.18f;
        var tableFrameMat = CreatePbrMaterial("pbr_walnut", new Color(0.42f, 0.34f, 0.30f), metallic: 0.0f, roughness: 0.86f, normalScale: 0.80f, uvScale: 0.28f, specular: 0.20f);
        const float tableCenterY = -0.45f;
        const float tw = 37.2f;
        const float th = 20.8f;
        const float rimW = 0.72f;

        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "ChamberDarkFloor",
            Mesh = new BoxMesh { Size = new Vector3(96f, 70f, 0.20f) },
            MaterialOverride = darkFloorMat,
            Position = new Vector3(centerX, tableCenterY, floorZ - 2.60f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "GothicSlateStudyTable",
            Mesh = CreateBeveledBoxMesh(new Vector3(tw, th, 1.40f), 0.18f),
            MaterialOverride = deskSlateMat,
            Position = new Vector3(centerX, tableCenterY, deskTopZ - 0.70f)
        });
        // Carved antique-oak perimeter table frame + 4 corner antique-bronze table brackets
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "TableBorderTop",
            Mesh = CreateBeveledBoxMesh(new Vector3(tw + rimW * 2f, rimW, 1.56f), 0.10f),
            MaterialOverride = tableFrameMat,
            Position = new Vector3(centerX, tableCenterY + th * 0.5f + rimW * 0.5f, deskTopZ - 0.68f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "TableBorderBottom",
            Mesh = CreateBeveledBoxMesh(new Vector3(tw + rimW * 2f, rimW, 1.56f), 0.10f),
            MaterialOverride = tableFrameMat,
            Position = new Vector3(centerX, tableCenterY - th * 0.5f - rimW * 0.5f, deskTopZ - 0.68f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "TableBorderLeft",
            Mesh = CreateBeveledBoxMesh(new Vector3(rimW, th, 1.56f), 0.10f),
            MaterialOverride = tableFrameMat,
            Position = new Vector3(centerX - tw * 0.5f - rimW * 0.5f, tableCenterY, deskTopZ - 0.68f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "TableBorderRight",
            Mesh = CreateBeveledBoxMesh(new Vector3(rimW, th, 1.56f), 0.10f),
            MaterialOverride = tableFrameMat,
            Position = new Vector3(centerX + tw * 0.5f + rimW * 0.5f, tableCenterY, deskTopZ - 0.68f)
        });
        float[] tblSignX = [-1f, 1f];
        float[] tblSignY = [-1f, 1f];
        foreach (var sx in tblSignX)
        {
            foreach (var sy in tblSignY)
            {
                boxRoot.AddChild(new MeshInstance3D
                {
                    Mesh = CreateBeveledBoxMesh(new Vector3(1.18f, 1.18f, 1.66f), 0.10f),
                    MaterialOverride = bronzeMat,
                    Position = new Vector3(
                        centerX + sx * (tw * 0.5f + rimW * 0.35f),
                        tableCenterY + sy * (th * 0.5f + rimW * 0.35f),
                        deskTopZ - 0.68f)
                });
            }
        }

        // 1a. Sculpted AAA Gothic study props resting directly on the slate table outside the wooden box
        BuildStudyTableProps(boxRoot, deskTopZ, bronzeMat);

        // 1b. Procedural soft Contact Ambient Occlusion (AO) shadow skirt grounding the collector's box onto the desk
        var aoMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateSoftBoxAoTexture(),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxContactAoShadow",
            Mesh = new QuadMesh { Size = new Vector2(boxW + 5.2f, boxH + 5.0f) },
            MaterialOverride = aoMat,
            Position = new Vector3(centerX + 0.35f, centerY - 0.35f, floorZ - 0.165f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // 2. Two-tier stepped beveled collector's box plinth base (sits cleanly beneath the velvet floor so velvet cavities shine!)
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxPlinthBase",
            Mesh = CreateBeveledBoxMesh(new Vector3(boxW + 1.80f, boxH + 1.80f, 0.48f), 0.12f),
            MaterialOverride = plinthMat,
            Position = new Vector3(centerX, centerY, floorZ + 0.04f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxPlinthGoldRim",
            Mesh = CreateBeveledBoxMesh(new Vector3(boxW + 1.15f, boxH + 1.15f, 0.18f), 0.05f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX, centerY, floorZ + 0.08f)
        });

        // 3. 4-row 3D damask-velvet lined storage compartments (Weapons, Relic, Mercenary, Supply)
        Color[] trayTints =
        [
            new(1.05f, 0.78f, 0.56f), // Weapons Rack (warm amber-crimson velvet)
            new(0.68f, 0.78f, 1.05f), // Relic Tray (sapphire-crimson velvet)
            new(1.00f, 0.62f, 0.70f), // Mercenary Compartment (royal blood-crimson velvet)
            new(0.86f, 0.70f, 1.04f)  // Supply & Scroll Compartment (amethyst-crimson velvet)
        ];
        var trayH = (boxH - 0.95f) / 4f;
        for (var row = 0; row < 4; row++)
        {
            var trayY = (1.5f - row) * (trayH + 0.18f);
            var velvetMat = CreatePbrMaterial("pbr_velvet", trayTints[row], metallic: 0.0f, roughness: 0.96f, normalScale: 0.32f, uvScale: 0.30f, specular: 0.04f);
            boxRoot.AddChild(new MeshInstance3D
            {
                Name = $"ShopCompartment_{row}",
                Mesh = CreateBeveledBoxMesh(new Vector3(boxW - 0.32f, trayH, 0.30f), 0.06f),
                MaterialOverride = velvetMat,
                Position = new Vector3(centerX, centerY + trayY, floorZ + 0.16f)
            });
        }

        // 3 chamfered walnut & engraved-bronze 3D divider shelves separating the 4 compartments
        float[] dividerYs = [2.62f, 0.0f, -2.62f];
        foreach (var dy in dividerYs)
        {
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(boxW - 0.16f, 0.28f, depth * 0.68f), 0.06f),
                MaterialOverride = walnutMat,
                Position = new Vector3(centerX, centerY + dy, floorZ + depth * 0.36f)
            });
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(boxW - 0.16f, 0.10f, 0.16f), 0.03f),
                MaterialOverride = bronzeMat,
                Position = new Vector3(centerX, centerY + dy, floorZ + depth * 0.72f)
            });
        }

        // 4. 4 chamfered thick dark-walnut 3D interior walls with bronze top molding
        var wallMidZ = topZ - depth * 0.5f;
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxWallTop",
            Mesh = CreateBeveledBoxMesh(new Vector3(boxW + wallThick * 2f, wallThick, depth), 0.09f),
            MaterialOverride = walnutMat,
            Position = new Vector3(centerX, centerY + boxH * 0.5f + wallThick * 0.5f, wallMidZ)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxWallBottom",
            Mesh = CreateBeveledBoxMesh(new Vector3(boxW + wallThick * 2f, wallThick, depth), 0.09f),
            MaterialOverride = walnutMat,
            Position = new Vector3(centerX, centerY - boxH * 0.5f - wallThick * 0.5f, wallMidZ)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxWallLeft",
            Mesh = CreateBeveledBoxMesh(new Vector3(wallThick, boxH, depth), 0.09f),
            MaterialOverride = walnutMat,
            Position = new Vector3(centerX - boxW * 0.5f - wallThick * 0.5f, centerY, wallMidZ)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxWallRight",
            Mesh = CreateBeveledBoxMesh(new Vector3(wallThick, boxH, depth), 0.09f),
            MaterialOverride = walnutMat,
            Position = new Vector3(centerX + boxW * 0.5f + wallThick * 0.5f, centerY, wallMidZ)
        });

        // 5. Ornate engraved antique-bronze corner brackets + 3D dome rivets + front/back clasps + hinges
        var rivetMesh = new SphereMesh { Radius = 0.09f, Height = 0.18f, RadialSegments = 10, Rings = 6 };
        float[] cxSigns = [-1f, 1f];
        float[] cySigns = [-1f, 1f];
        foreach (var sx in cxSigns)
        {
            foreach (var sy in cySigns)
            {
                var bx = centerX + sx * (boxW * 0.5f + wallThick * 0.5f);
                var by = centerY + sy * (boxH * 0.5f + wallThick * 0.5f);
                boxRoot.AddChild(new MeshInstance3D
                {
                    Mesh = CreateBeveledBoxMesh(new Vector3(0.92f, 0.92f, depth + 0.18f), 0.10f),
                    MaterialOverride = bronzeMat,
                    Position = new Vector3(bx, by, wallMidZ)
                });
                boxRoot.AddChild(new MeshInstance3D
                {
                    Mesh = rivetMesh,
                    MaterialOverride = bronzeMat,
                    Position = new Vector3(bx - sx * 0.24f, by - sy * 0.24f, topZ + 0.06f)
                });
            }
        }

        // Front & back engraved brass clasp latches aligned with the center seam (X = 5.95)
        var frontWallY = centerY - boxH * 0.5f - wallThick;
        boxRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(1.25f, 0.42f, 0.72f), 0.08f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(5.95f, centerY - boxH * 0.5f - wallThick * 0.72f, topZ - 0.35f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(1.25f, 0.42f, 0.72f), 0.08f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(5.95f, centerY + boxH * 0.5f + wallThick * 0.72f, topZ - 0.35f)
        });

        // AAA Front Collector's Chest Relief Molding, Gilded Keyhole Escutcheon & Ring-Pull (prominent during seated POV & cloth-lift!)
        var frontPanelCenters = new[] { 0.05f, 11.45f };
        foreach (var px in frontPanelCenters)
        {
            // Raised carved walnut relief frame on the front chest face
            boxRoot.AddChild(new MeshInstance3D
            {
                Name = $"FrontReliefPanel_{px:F1}",
                Mesh = CreateBeveledBoxMesh(new Vector3(8.4f, 0.16f, 2.35f), 0.05f),
                MaterialOverride = plinthMat,
                Position = new Vector3(px, frontWallY - 0.06f, wallMidZ)
            });
            // Fine inlaid antique-bronze trim frame around each carved relief panel
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(8.65f, 0.10f, 0.12f), 0.02f),
                MaterialOverride = bronzeMat,
                Position = new Vector3(px, frontWallY - 0.10f, wallMidZ + 1.18f)
            });
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(8.65f, 0.10f, 0.12f), 0.02f),
                MaterialOverride = bronzeMat,
                Position = new Vector3(px, frontWallY - 0.10f, wallMidZ - 1.18f)
            });
            // Decorative centered bronze diamond stud inside each panel
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(0.54f, 0.16f, 0.54f), 0.04f),
                MaterialOverride = bronzeMat,
                Position = new Vector3(px, frontWallY - 0.12f, wallMidZ),
                RotationDegrees = new Vector3(0f, 45f, 0f)
            });
        }

        // Sculpted Gothic bronze front keyhole escutcheon plate + obsidian keyhole recess + brass ring-pull
        var keyholeMat = new StandardMaterial3D { AlbedoColor = new Color(0.02f, 0.02f, 0.03f), Roughness = 0.95f };
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "FrontLockEscutcheon",
            Mesh = CreateBeveledBoxMesh(new Vector3(1.48f, 0.18f, 1.95f), 0.06f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(5.95f, frontWallY - 0.09f, wallMidZ + 0.18f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 0.14f, RadialSegments = 12 },
            MaterialOverride = keyholeMat,
            Position = new Vector3(5.95f, frontWallY - 0.16f, wallMidZ + 0.45f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.11f, 0.14f, 0.42f) },
            MaterialOverride = keyholeMat,
            Position = new Vector3(5.95f, frontWallY - 0.16f, wallMidZ + 0.18f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "FrontLockRingPull",
            Mesh = new TorusMesh { InnerRadius = 0.28f, OuterRadius = 0.38f, Rings = 22, RingSegments = 10 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(5.95f, frontWallY - 0.24f, wallMidZ - 0.46f),
            RotationDegrees = new Vector3(8f, 0f, 0f)
        });

        // Four sculpted brass bun feet grounding the collector's plinth corners onto the slate desk
        foreach (var sx in cxSigns)
        {
            foreach (var sy in cySigns)
            {
                boxRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.56f, BottomRadius = 0.42f, Height = 0.24f, RadialSegments = 16 },
                    MaterialOverride = bronzeMat,
                    Position = new Vector3(
                        centerX + sx * (boxW * 0.5f + 0.45f),
                        centerY + sy * (boxH * 0.5f + 0.45f),
                        floorZ - 0.10f),
                    RotationDegrees = new Vector3(90f, 0f, 0f)
                });
            }
        }

        float[] hingeYs = [-3.2f, 3.2f];
        foreach (var hy in hingeYs)
        {
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 1.35f, RadialSegments = 14 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(-5.80f, hy, -0.42f)
            });
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 1.35f, RadialSegments = 14 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(16.85f, hy, -0.42f)
            });
        }

        // 6. Warm golden interior lantern (contrasting against cold silvery moonlight outside!)
        var interiorLight = new OmniLight3D
        {
            Name = "BoxInteriorLight",
            Position = new Vector3(centerX, centerY, -0.60f),
            LightColor = new Color(1.0f, 0.86f, 0.58f),
            LightEnergy = 0f,
            OmniRange = 26.0f,
            OmniAttenuation = 1.15f
        };
        boxRoot.AddChild(interiorLight);
        return interiorLight;
    }

    /// <summary>
    ///     Builds the invisible-to-camera <c>ShadowsOnly</c> Gothic arched window frame and
    ///     twin billowing curtain strips positioned in the path of the unified cold-moonlight
    ///     <c>KeyLight</c>, plus subtle drifting moonlit dust motes.
    /// </summary>
    public static MoonlightAtmosphereRig BuildMoonlightAtmosphere(Node3D stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        var rigRoot = new Node3D { Name = "MoonlightAtmosphereRig" };
        stage.AddChild(rigRoot);

        // Align the shadow-caster plane directly perpendicular to the live KeyLight direction
        var keyLight = stage.GetNodeOrNull<DirectionalLight3D>("KeyLight");
        var windowBasis = keyLight is not null ? keyLight.Basis : new Basis(
            new Vector3(0.9467f, 0f, 0.3220f),
            new Vector3(0.1159f, 0.9330f, -0.3408f),
            new Vector3(-0.3005f, 0.3599f, 0.8832f));
        var lightZ = windowBasis.Z.Normalized();
        var windowCenter = new Vector3(5.55f, 0.0f, -4.88f) + lightZ * 12.2f;

        var windowRig = new Node3D
        {
            Name = "GothicWindowShadowCaster",
            Transform = new Transform3D(windowBasis, windowCenter)
        };
        rigRoot.AddChild(windowRig);

        var shadowMat = new StandardMaterial3D { AlbedoColor = Colors.Black };
        void AddShadowBar(string name, Vector3 size, Vector3 pos, Vector3 rotDeg)
        {
            windowRig.AddChild(new MeshInstance3D
            {
                Name = name,
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = shadowMat,
                Position = pos,
                RotationDegrees = rotDeg,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
            });
        }

        // Wide Gothic bay-window surround so the entire box sits bathed in moonlight while desk edges fall into soft shadow
        AddShadowBar("WinWallLeft", new Vector3(14f, 40f, 0.35f), new Vector3(-22.2f, 0f, 0f), Vector3.Zero);
        AddShadowBar("WinWallRight", new Vector3(14f, 40f, 0.35f), new Vector3(22.2f, 0f, 0f), Vector3.Zero);
        AddShadowBar("WinWallTop", new Vector3(54f, 11f, 0.35f), new Vector3(0f, 15.8f, 0f), Vector3.Zero);
        AddShadowBar("WinWallBottom", new Vector3(54f, 11f, 0.35f), new Vector3(0f, -15.8f, 0f), Vector3.Zero);

        // Slender Gothic cathedral mullions + pointed-arch corner tracery framing the desk & box edges
        AddShadowBar("WinMullionLeft", new Vector3(0.28f, 22f, 0.22f), new Vector3(-10.2f, 0f, 0f), Vector3.Zero);
        AddShadowBar("WinMullionRight", new Vector3(0.28f, 22f, 0.22f), new Vector3(10.2f, 0f, 0f), Vector3.Zero);
        AddShadowBar("WinTransomTop", new Vector3(32f, 0.26f, 0.22f), new Vector3(0f, 6.8f, 0f), Vector3.Zero);
        AddShadowBar("WinTransomBottom", new Vector3(32f, 0.24f, 0.22f), new Vector3(0f, -7.2f, 0f), Vector3.Zero);
        AddShadowBar("WinArchL", new Vector3(0.42f, 10.5f, 0.22f), new Vector3(-13.4f, 8.8f, 0f), new Vector3(0f, 0f, -34f));
        AddShadowBar("WinArchR", new Vector3(0.42f, 10.5f, 0.22f), new Vector3(13.4f, 8.8f, 0f), new Vector3(0f, 0f, 34f));

        // Twin billowing curtain strips (left & right window edges) animated by occasional night gusts
        var leftCurtains = new List<MeshInstance3D>(4);
        var rightCurtains = new List<MeshInstance3D>(4);
        for (var i = 0; i < 4; i++)
        {
            var stripY = 6.8f - i * 4.5f;
            var lStrip = new MeshInstance3D
            {
                Name = $"LeftCurtainStrip_{i}",
                Mesh = new BoxMesh { Size = new Vector3(4.0f, 4.8f, 0.16f) },
                MaterialOverride = shadowMat,
                Position = new Vector3(-14.2f, stripY, -0.25f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
            };
            windowRig.AddChild(lStrip);
            leftCurtains.Add(lStrip);

            var rStrip = new MeshInstance3D
            {
                Name = $"RightCurtainStrip_{i}",
                Mesh = new BoxMesh { Size = new Vector3(3.8f, 4.8f, 0.16f) },
                MaterialOverride = shadowMat,
                Position = new Vector3(14.4f, stripY, -0.25f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
            };
            windowRig.AddChild(rStrip);
            rightCurtains.Add(rStrip);
        }

        // 16 tiny silver-blue moonlit dust motes drifting lazily around the desk margins
        var motes = new List<MoonMote>(16);
        var moteMesh = new SphereMesh { Radius = 0.042f, Height = 0.084f, RadialSegments = 6, Rings = 4 };
        var moteMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.76f, 0.88f, 1.0f, 0.42f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = new Color(0.68f, 0.84f, 1.0f),
            EmissionEnergyMultiplier = 1.05f
        };
        var rng = new Random(778899);
        for (var i = 0; i < 16; i++)
        {
            var edgeBand = i % 3;
            var mx = edgeBand switch
            {
                0 => -10.5f + (float)rng.NextDouble() * 4.2f,
                1 => 17.5f + (float)rng.NextDouble() * 4.2f,
                _ => -6.0f + (float)rng.NextDouble() * 23.0f
            };
            var my = edgeBand == 2
                ? (i % 2 == 0 ? 6.0f + (float)rng.NextDouble() * 2.6f : -8.6f + (float)rng.NextDouble() * 2.6f)
                : -7.5f + (float)rng.NextDouble() * 15.0f;
            var mz = -2.2f + (float)rng.NextDouble() * 3.2f;

            var node = new MeshInstance3D
            {
                Mesh = moteMesh,
                MaterialOverride = moteMat,
                Position = new Vector3(mx, my, mz),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            rigRoot.AddChild(node);
            motes.Add(new MoonMote(node, new Vector3(mx, my, mz), (float)(rng.NextDouble() * Math.Tau), 0.35f + (float)rng.NextDouble() * 0.45f));
        }

        // Warm indirect firelight GI bounce from the 4 Sanctum Plaza braziers onto the right walnut box wall & brass hinges
        var torchBounceLight = new OmniLight3D
        {
            Name = "SanctumTorchBounceLight",
            Position = new Vector3(11.35f, 0.0f, 1.85f),
            LightColor = new Color(1.0f, 0.62f, 0.26f),
            LightEnergy = 0.36f,
            OmniRange = 13.5f,
            OmniAttenuation = 1.45f
        };
        rigRoot.AddChild(torchBounceLight);

        // Two ultra-soft Gaussian-feathered moonlight dust beams along the outer desk margins (zero hard quad edges!)
        var beamTex = CreateFeatheredBeamTexture();
        var beamMats = new List<StandardMaterial3D>(2);
        (Vector3 Pos, Vector2 Size, float RotZ)[] beams =
        [
            (new Vector3(-9.2f, 4.6f, -3.2f), new Vector2(8.5f, 22.0f), -32f),
            (new Vector3(17.8f, 3.8f, -3.2f), new Vector2(7.5f, 20.0f), -32f)
        ];
        for (var i = 0; i < beams.Length; i++)
        {
            var (bPos, bSize, bRot) = beams[i];
            var mat = new StandardMaterial3D
            {
                AlbedoTexture = beamTex,
                AlbedoColor = new Color(0.64f, 0.80f, 1.0f, 0.075f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
            beamMats.Add(mat);
            rigRoot.AddChild(new MeshInstance3D
            {
                Name = $"MoonlightFeatherBeam_{i}",
                Mesh = new QuadMesh { Size = bSize },
                MaterialOverride = mat,
                Position = bPos,
                RotationDegrees = new Vector3(0f, 0f, bRot),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        return new MoonlightAtmosphereRig(windowRig, leftCurtains, rightCurtains, motes, torchBounceLight, beamMats);
    }

    private static void BuildStudyTableProps(Node3D boxRoot, float deskTopZ, StandardMaterial3D bronzeMat)
    {
        var propsRoot = new Node3D { Name = "StudyTableProps" };
        boxRoot.AddChild(propsRoot);

        var waxMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.76f, 0.68f, 0.54f),
            Roughness = 0.72f,
            Metallic = 0.0f
        };
        var wickMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.08f, 0.06f, 0.05f),
            Roughness = 0.95f
        };
        var flameCoreMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.96f, 0.72f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.88f, 0.45f),
            EmissionEnergyMultiplier = 3.6f
        };
        var flameOuterMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.56f, 0.14f, 0.72f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var flameHaloMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialGlowTexture(),
            AlbedoColor = new Color(1.0f, 0.60f, 0.18f, 0.42f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var silverMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.62f, 0.56f, 0.48f),
            Metallic = 0.52f,
            Roughness = 0.50f
        };
        var coinGoldMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.84f, 0.64f, 0.28f),
            Metallic = 0.62f,
            Roughness = 0.44f
        };
        var fletchMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.54f, 0.09f, 0.12f),
            Roughness = 0.86f
        };
        var glassMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.42f, 0.46f, 0.54f, 0.32f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Metallic = 0.10f,
            Roughness = 0.14f,
            ClearcoatEnabled = true,
            Clearcoat = 0.80f
        };
        var inkGlassMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.06f, 0.08f, 0.14f),
            Metallic = 0.15f,
            Roughness = 0.16f,
            ClearcoatEnabled = true,
            Clearcoat = 0.80f
        };
        var quillTex = LoadSpriteTexture("prop_quill_feather.png");
        var quillSpriteMat = new StandardMaterial3D
        {
            AlbedoTexture = quillTex,
            AlbedoColor = new Color(0.95f, 0.90f, 0.82f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.78f,
            Metallic = 0.0f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        var bloodLiquidMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.42f, 0.02f, 0.04f),
            Roughness = 0.22f,
            EmissionEnabled = true,
            Emission = new Color(0.65f, 0.04f, 0.07f),
            EmissionEnergyMultiplier = 0.52f
        };
        var corkMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.44f, 0.30f, 0.18f),
            Roughness = 0.94f
        };
        var agedPaperMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.46f, 0.39f, 0.30f),
            Roughness = 0.94f
        };
        var manuscriptTex = LoadSpriteTexture("prop_parchment_manuscript.png");
        var manuscriptMat = new StandardMaterial3D
        {
            AlbedoTexture = manuscriptTex,
            AlbedoColor = new Color(0.88f, 0.84f, 0.78f),
            Roughness = 0.92f,
            Metallic = 0.0f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        var manuscriptBackMat = new StandardMaterial3D
        {
            AlbedoTexture = manuscriptTex,
            AlbedoColor = new Color(0.64f, 0.60f, 0.54f),
            Roughness = 0.94f,
            Metallic = 0.0f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        var grimoireCoverTex = LoadSpriteTexture("prop_grimoire_cover.png");
        var grimoireNormalTex = LoadSpriteTexture("prop_grimoire_normal.png");
        var grimoireCoverMat = new StandardMaterial3D
        {
            AlbedoTexture = grimoireCoverTex,
            AlbedoColor = new Color(1.0f, 0.90f, 0.80f),
            Roughness = 0.72f,
            Metallic = 0.10f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        if (grimoireNormalTex is not null)
        {
            grimoireCoverMat.NormalEnabled = true;
            grimoireCoverMat.NormalTexture = grimoireNormalTex;
            grimoireCoverMat.NormalScale = 0.75f;
        }
        var leatherSpineMat = CreatePbrMaterial("pbr_velvet", new Color(0.32f, 0.14f, 0.16f), metallic: 0.0f, roughness: 0.86f, normalScale: 0.35f, uvScale: 0.42f, specular: 0.14f);
        var silkRibbonMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.48f, 0.06f, 0.10f),
            Roughness = 0.72f
        };
        var compassDialTex = LoadSpriteTexture("prop_compass_dial.png");
        var compassDialMat = new StandardMaterial3D
        {
            AlbedoTexture = compassDialTex,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.42f,
            Metallic = 0.25f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };

        // 1. LEFT-BOTTOM: Ornate Brass Chamberstick with Twin Dripping Wax Candles + 2 Silver Crossbow Bolts
        var candlePos = new Vector3(-10.70f, -2.75f, deskTopZ);
        var candleRoot = new Node3D { Name = "DeskCandlestick", Position = candlePos };
        propsRoot.AddChild(candleRoot);
        // Stepped brass dish saucer + rim + thumb-ring handle
        candleRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.86f, BottomRadius = 0.72f, Height = 0.12f, RadialSegments = 24 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.06f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        candleRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.76f, OuterRadius = 0.88f, Rings = 24, RingSegments = 10 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.13f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        candleRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.22f, OuterRadius = 0.30f, Rings = 18, RingSegments = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(-0.96f, -0.35f, 0.24f),
            RotationDegrees = new Vector3(0f, 20f, 0f)
        });
        // Wax pool + Tall primary candle + Shorter secondary candle + wax drips
        candleRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.56f, BottomRadius = 0.62f, Height = 0.08f, RadialSegments = 18 },
            MaterialOverride = waxMat,
            Position = new Vector3(0.05f, 0.02f, 0.14f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        void AddDrippingCandle(Vector2 offset, float radius, float height, bool lit)
        {
            candleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = radius * 0.92f, BottomRadius = radius, Height = height, RadialSegments = 16 },
                MaterialOverride = waxMat,
                Position = new Vector3(offset.X, offset.Y, 0.14f + height * 0.5f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            // Organic melted wax drips clinging to the candle cylinder
            candleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CapsuleMesh { Radius = radius * 0.24f, Height = height * 0.52f },
                MaterialOverride = waxMat,
                Position = new Vector3(offset.X + radius * 0.82f, offset.Y - radius * 0.25f, 0.14f + height * 0.68f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            candleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.025f, Height = 0.14f, RadialSegments = 6 },
                MaterialOverride = wickMat,
                Position = new Vector3(offset.X, offset.Y, 0.14f + height + 0.05f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            if (lit)
            {
                var flameRoot = new Node3D { Name = "CandleFlameNode", Position = new Vector3(offset.X, offset.Y, 0.14f + height + 0.19f) };
                candleRoot.AddChild(flameRoot);
                flameRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = 0.075f, Height = 0.22f, RadialSegments = 10, Rings = 6 },
                    MaterialOverride = flameCoreMat,
                    Scale = new Vector3(0.85f, 0.85f, 1.55f)
                });
                flameRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = 0.14f, Height = 0.36f, RadialSegments = 10, Rings = 6 },
                    MaterialOverride = flameOuterMat,
                    Position = new Vector3(0f, 0f, 0.05f),
                    Scale = new Vector3(0.90f, 0.90f, 1.65f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
                flameRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new QuadMesh { Size = new Vector2(1.45f, 1.45f) },
                    MaterialOverride = flameHaloMat,
                    Position = new Vector3(0f, 0f, 0.10f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }
        }
        AddDrippingCandle(new Vector2(-0.10f, 0.08f), 0.25f, 1.15f, lit: true);
        AddDrippingCandle(new Vector2(0.32f, -0.20f), 0.20f, 0.62f, lit: true);
        candleRoot.AddChild(new OmniLight3D
        {
            Name = "DeskCandleLight",
            Position = new Vector3(0.35f, 0.15f, 2.45f),
            LightColor = new Color(1.0f, 0.62f, 0.22f),
            LightEnergy = 1.25f,
            OmniRange = 8.6f,
            OmniAttenuation = 1.25f
        });

        // Two weathered silver Vampire-Hunter crossbow bolts resting cleanly clear of the wooden box wall
        (Vector3 Pos, float Angle)[] bolts =
        [
            (new Vector3(-10.15f, -4.55f, deskTopZ + 0.07f), -34f),
            (new Vector3(-10.45f, -5.15f, deskTopZ + 0.07f), -22f)
        ];
        foreach (var (bPos, bAng) in bolts)
        {
            var bolt = new Node3D { Position = bPos, RotationDegrees = new Vector3(0f, 0f, bAng) };
            propsRoot.AddChild(bolt);
            bolt.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.042f, BottomRadius = 0.042f, Height = 2.45f, RadialSegments = 8 },
                MaterialOverride = silverMat,
                RotationDegrees = new Vector3(0f, 0f, 90f)
            });
            bolt.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(0.18f, 0.34f, 0.05f) },
                MaterialOverride = silverMat,
                Position = new Vector3(1.32f, 0f, 0f),
                RotationDegrees = new Vector3(0f, 0f, -90f)
            });
            bolt.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.45f, 0.22f, 0.025f) },
                MaterialOverride = fletchMat,
                Position = new Vector3(-0.95f, 0f, 0.02f)
            });
        }

        // 2. LEFT-TOP: Dual Textured Illuminated Vampire-Hunter Manuscripts + Faceted Inkwell & Antique Quill Pen
        var notesRoot = new Node3D { Name = "DeskParchments", Position = new Vector3(-9.75f, 3.15f, deskTopZ) };
        propsRoot.AddChild(notesRoot);
        var backPage = new Node3D { Position = new Vector3(-0.28f, 0.20f, 0.03f), RotationDegrees = new Vector3(0f, 0f, 13f) };
        notesRoot.AddChild(backPage);
        backPage.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.76f, 3.62f, 0.035f) },
            MaterialOverride = agedPaperMat
        });
        backPage.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.74f, 3.60f) },
            MaterialOverride = manuscriptBackMat,
            Position = new Vector3(0f, 0f, 0.021f),
            RotationDegrees = new Vector3(0f, 0f, 180f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var heroPage = new Node3D { Position = new Vector3(0.18f, -0.14f, 0.075f), RotationDegrees = new Vector3(0f, 0f, -6f) };
        notesRoot.AddChild(heroPage);
        heroPage.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.78f, 3.66f, 0.035f) },
            MaterialOverride = agedPaperMat
        });
        heroPage.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.76f, 3.64f) },
            MaterialOverride = manuscriptMat,
            Position = new Vector3(0f, 0f, 0.022f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // Faceted obsidian-glass inkwell + antique-brass cap + hand-painted antique goose-feather quill pen
        var inkRoot = new Node3D { Position = new Vector3(-1.38f, -2.10f, 0.0f) };
        notesRoot.AddChild(inkRoot);
        inkRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.34f, BottomRadius = 0.42f, Height = 0.56f, RadialSegments = 8 },
            MaterialOverride = inkGlassMat,
            Position = new Vector3(0f, 0f, 0.28f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        inkRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.24f, Height = 0.16f, RadialSegments = 12 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.62f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        inkRoot.AddChild(new MeshInstance3D
        {
            Name = "DeskQuillPen",
            Mesh = new QuadMesh { Size = new Vector2(3.15f, 3.15f) },
            MaterialOverride = quillSpriteMat,
            Position = new Vector3(1.25f, 1.05f, 0.16f),
            RotationDegrees = new Vector3(0f, 0f, -8f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // 3. RIGHT-TOP: Embossed Leather Gothic Grimoire (cleanly clear of brass hinge!) + Silk Bookmark + Garnet Blood-Vial
        var bookRoot = new Node3D
        {
            Name = "DeskGrimoire",
            Position = new Vector3(21.18f, 2.55f, deskTopZ + 0.32f),
            RotationDegrees = new Vector3(0f, 0f, -12f)
        };
        propsRoot.AddChild(bookRoot);
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(3.38f, 4.42f, 0.62f), 0.06f),
            MaterialOverride = leatherSpineMat
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(3.16f, 4.18f) },
            MaterialOverride = grimoireCoverMat,
            Position = new Vector3(0.03f, 0f, 0.316f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(3.14f, 4.16f, 0.46f) },
            MaterialOverride = agedPaperMat,
            Position = new Vector3(0.11f, 0f, 0f)
        });
        // 5 raised Gothic leather spine ribs snugly wrapping the left spine edge
        for (var r = -2; r <= 2; r++)
        {
            bookRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(0.22f, 0.14f, 0.65f), 0.03f),
                MaterialOverride = bronzeMat,
                Position = new Vector3(-1.62f, r * 0.82f, 0.01f)
            });
        }
        // Subtle warm heirloom accent light illuminating the grimoire gold filigree & compass rose on the right table
        propsRoot.AddChild(new OmniLight3D
        {
            Name = "RightDeskAccentLight",
            Position = new Vector3(20.9f, 0.2f, deskTopZ + 3.8f),
            LightColor = new Color(0.95f, 0.82f, 0.60f),
            LightEnergy = 0.52f,
            OmniRange = 8.2f,
            OmniAttenuation = 1.45f
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.56f, 0.34f, 0.66f), 0.04f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(1.52f, 0.96f, 0.02f)
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.56f, 0.34f, 0.66f), 0.04f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(1.52f, -0.96f, 0.02f)
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.22f, 1.25f, 0.025f) },
            MaterialOverride = silkRibbonMat,
            Position = new Vector3(-0.35f, -2.62f, -0.27f),
            RotationDegrees = new Vector3(0f, 0f, 10f)
        });

        // Deep Garnet-Ruby Apothecary Blood-Elixir Phial cleanly separated from the bookmark!
        var vialRoot = new Node3D { Name = "DeskBloodVial", Position = new Vector3(21.72f, -0.78f, deskTopZ) };
        propsRoot.AddChild(vialRoot);
        vialRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.34f, BottomRadius = 0.38f, Height = 0.72f, RadialSegments = 12 },
            MaterialOverride = glassMat,
            Position = new Vector3(0f, 0f, 0.36f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        vialRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.27f, BottomRadius = 0.31f, Height = 0.48f, RadialSegments = 12 },
            MaterialOverride = bloodLiquidMat,
            Position = new Vector3(0f, 0f, 0.27f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        vialRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.19f, OuterRadius = 0.25f, Rings = 16, RingSegments = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.70f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        vialRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.18f, Height = 0.22f, RadialSegments = 10 },
            MaterialOverride = corkMat,
            Position = new Vector3(0f, 0f, 0.80f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        vialRoot.AddChild(new OmniLight3D
        {
            Name = "BloodVialCausticLight",
            Position = new Vector3(0f, 0f, 0.72f),
            LightColor = new Color(0.95f, 0.12f, 0.18f),
            LightEnergy = 0.30f,
            OmniRange = 2.6f,
            OmniAttenuation = 1.8f
        });

        // 4. RIGHT-BOTTOM: Open Antique Brass Astrolabe Pocket Compass + Sculpted Suspension Bow + Hammered Coins
        var compassRoot = new Node3D { Name = "DeskAstrolabeCompass", Position = new Vector3(20.65f, -3.30f, deskTopZ) };
        propsRoot.AddChild(compassRoot);
        compassRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.92f, BottomRadius = 0.96f, Height = 0.24f, RadialSegments = 28 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.12f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        compassRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.82f, OuterRadius = 0.96f, Rings = 28, RingSegments = 10 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.24f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        compassRoot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1.70f, 1.70f) },
            MaterialOverride = compassDialMat,
            Position = new Vector3(0f, 0f, 0.252f),
            RotationDegrees = new Vector3(0f, 0f, 18f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        // Crown winding post + sculpted brass suspension fob loop (zero floating detached parts!)
        compassRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.11f, BottomRadius = 0.13f, Height = 0.22f, RadialSegments = 12 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 1.00f, 0.16f)
        });
        compassRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.22f, OuterRadius = 0.29f, Rings = 18, RingSegments = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 1.24f, 0.16f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });

        // Stacked & scattered hammered antique gold & tarnished pewter-silver hunter coins (cleanly clear of box wall!)
        (Vector3 Pos, bool Silver)[] coins =
        [
            (new Vector3(-1.05f, 0.86f, 0.04f), false),
            (new Vector3(-1.03f, 0.88f, 0.11f), false),
            (new Vector3(-1.07f, 0.84f, 0.18f), true),
            (new Vector3(-0.78f, 1.32f, 0.04f), true),
            (new Vector3(-1.02f, -0.62f, 0.04f), false),
            (new Vector3(-0.46f, -1.30f, 0.04f), false),
            (new Vector3(0.56f, -1.32f, 0.04f), true)
        ];
        foreach (var (cPos, isSilver) in coins)
        {
            var cMat = isSilver ? silverMat : coinGoldMat;
            compassRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.24f, BottomRadius = 0.24f, Height = 0.065f, RadialSegments = 16 },
                MaterialOverride = cMat,
                Position = cPos,
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            compassRoot.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.17f, OuterRadius = 0.23f, Rings = 16, RingSegments = 6 },
                MaterialOverride = cMat,
                Position = cPos + new Vector3(0f, 0f, 0.032f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
        }
    }

    private static ImageTexture CreateRadialGlowTexture()
    {
        const int sz = 64;
        var img = Image.CreateEmpty(sz, sz, false, Image.Format.Rgba8);
        for (var y = 0; y < sz; y++)
        {
            var ny = (y / (float)(sz - 1)) * 2f - 1f;
            for (var x = 0; x < sz; x++)
            {
                var nx = (x / (float)(sz - 1)) * 2f - 1f;
                var r2 = nx * nx + ny * ny;
                var a = MathF.Exp(-4.6f * r2) * Math.Clamp(1f - MathF.Sqrt(r2), 0f, 1f);
                img.SetPixel(x, y, new Color(1f, 1f, 1f, Math.Clamp(a, 0f, 1f)));
            }
        }

        return ImageTexture.CreateFromImage(img);
    }

    private static ImageTexture CreateSoftBoxAoTexture()
    {
        const int w = 128;
        const int h = 128;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        for (var y = 0; y < h; y++)
        {
            var ny = (y / (float)(h - 1)) * 2f - 1f;
            for (var x = 0; x < w; x++)
            {
                var nx = (x / (float)(w - 1)) * 2f - 1f;
                // Rounded-box signed distance falloff for smooth raytraced contact AO under the box plinth
                var dx = MathF.Max(0f, MathF.Abs(nx) - 0.68f) / 0.32f;
                var dy = MathF.Max(0f, MathF.Abs(ny) - 0.68f) / 0.32f;
                var d = MathF.Sqrt(dx * dx + dy * dy);
                var alpha = Math.Clamp(1f - d * d, 0f, 1f);
                alpha = alpha * alpha * 0.72f;
                img.SetPixel(x, y, new Color(0.01f, 0.012f, 0.025f, alpha));
            }
        }

        return ImageTexture.CreateFromImage(img);
    }

    private static ImageTexture CreateFeatheredBeamTexture()
    {
        const int w = 64;
        const int h = 128;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        for (var y = 0; y < h; y++)
        {
            var ny = (y / (float)(h - 1)) * 2f - 1f;
            var fy = MathF.Exp(-2.8f * ny * ny) * Math.Clamp(1f - MathF.Pow(MathF.Abs(ny), 3f), 0f, 1f);
            for (var x = 0; x < w; x++)
            {
                var nx = (x / (float)(w - 1)) * 2f - 1f;
                var fx = MathF.Exp(-4.2f * nx * nx) * Math.Clamp(1f - MathF.Pow(MathF.Abs(nx), 3f), 0f, 1f);
                var a = Math.Clamp(fx * fy, 0f, 1f);
                img.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }

        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>
    ///     Builds the left-lid half of the sculpted Gothic center seam and an ornate, clearly-lit
    ///     clockwork burnished-gold medallion turn-key latch with a glowing crimson ruby centerpiece
    ///     at <c>X = 5.95</c>. Rotates 90° to unlock before swinging open cleanly with the left lid.
    /// </summary>
    public static CenterLockRig BuildCenterLockAssembly(Node3D stage)
    {
        ArgumentNullException.ThrowIfNull(stage);

        const float seamX = 5.95f;
        const float seamZ = -0.31f;
        const float seamLen = 9.87f;

        var goldMat = CreatePbrMaterial("pbr_bronze", new Color(0.96f, 0.80f, 0.44f), metallic: 0.68f, roughness: 0.38f, normalScale: 0.55f, uvScale: 0.55f, specular: 0.50f);
        goldMat.EmissionEnabled = true;
        goldMat.Emission = new Color(0.42f, 0.28f, 0.08f);
        goldMat.EmissionEnergyMultiplier = 0.08f;

        var brightTrimMat = CreatePbrMaterial("pbr_bronze", new Color(1.0f, 0.84f, 0.46f), metallic: 0.72f, roughness: 0.34f, normalScale: 0.50f, uvScale: 0.62f, specular: 0.54f);
        brightTrimMat.EmissionEnabled = true;
        brightTrimMat.Emission = new Color(0.55f, 0.38f, 0.12f);
        brightTrimMat.EmissionEnergyMultiplier = 0.09f;

        var obsidianDialMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.06f, 0.05f, 0.09f),
            Metallic = 0.35f,
            Roughness = 0.48f
        };
        var walnutMat = CreatePbrMaterial("pbr_walnut", new Color(0.84f, 0.72f, 0.64f), metallic: 0.0f, roughness: 0.78f, normalScale: 0.82f, uvScale: 0.34f, specular: 0.24f);
        var rubyMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.58f, 0.04f, 0.09f),
            Metallic = 0.12f,
            Roughness = 0.10f,
            ClearcoatEnabled = true,
            Clearcoat = 0.92f,
            EmissionEnabled = true,
            Emission = new Color(0.88f, 0.08f, 0.14f),
            EmissionEnergyMultiplier = 0.78f
        };

        var lidRoot = new Node3D { Name = "CenterLockAssembly" };
        stage.AddChild(lidRoot);

        // Solid beveled dark-walnut Left Lid Deck Panel completely sealing the left half of the closed box (zero seam gap!)
        lidRoot.AddChild(new MeshInstance3D
        {
            Name = "LeftLidWalnutDeck",
            Mesh = CreateBeveledBoxMesh(new Vector3(11.72f, 10.68f, 0.24f), 0.05f),
            MaterialOverride = walnutMat,
            Position = new Vector3(0.06f, 0f, seamZ - 0.40f)
        });

        // Left-lid mating beveled walnut + burnished-gold pinstripe seam lip
        lidRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.22f, seamLen, 0.24f), 0.03f),
            MaterialOverride = walnutMat,
            Position = new Vector3(seamX - 0.13f, 0f, seamZ)
        });
        lidRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.055f, seamLen + 0.06f, 0.28f), 0.015f),
            MaterialOverride = goldMat,
            Position = new Vector3(seamX - 0.035f, 0f, seamZ + 0.02f)
        });

        var rivetMesh = new SphereMesh { Radius = 0.045f, Height = 0.09f, RadialSegments = 8, Rings = 5 };
        float[] rivetYs = [-4.30f, -2.35f, 2.35f, 4.30f];
        foreach (var ry in rivetYs)
        {
            lidRoot.AddChild(new MeshInstance3D
            {
                Mesh = rivetMesh,
                MaterialOverride = brightTrimMat,
                Position = new Vector3(seamX - 0.15f, ry, seamZ + 0.13f)
            });
        }

        // Top & bottom sculpted stepped gold-brass latch brackets framing the seam ends
        float[] shoeYs = [-4.86f, 4.86f];
        foreach (var sy in shoeYs)
        {
            lidRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(0.54f, 0.28f, 0.26f), 0.04f),
                MaterialOverride = goldMat,
                Position = new Vector3(seamX, sy, seamZ + 0.05f)
            });
        }

        // Ornate Gothic Clockwork Compass-Rose Medallion Escutcheon at seam center (5.95, 0.0)
        var rosettePos = new Vector3(seamX, 0f, seamZ + 0.14f);
        // Outer gilded scalloped bezel ring (Torus + 12 clockwork gear ticks)
        lidRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.44f, OuterRadius = 0.58f, Rings = 28, RingSegments = 12 },
            MaterialOverride = brightTrimMat,
            Position = rosettePos + new Vector3(0f, 0f, 0.05f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        lidRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.47f, BottomRadius = 0.50f, Height = 0.09f, RadialSegments = 24 },
            MaterialOverride = obsidianDialMat,
            Position = rosettePos + new Vector3(0f, 0f, 0.02f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        for (var i = 0; i < 12; i++)
        {
            var angle = i * (MathF.PI / 6f);
            var isCardinal = i % 3 == 0;
            var r = isCardinal ? 0.56f : 0.54f;
            var tooth = new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(isCardinal ? new Vector3(0.08f, 0.14f, 0.08f) : new Vector3(0.05f, 0.09f, 0.06f), 0.01f),
                MaterialOverride = brightTrimMat,
                Position = rosettePos + new Vector3(MathF.Cos(angle) * r, MathF.Sin(angle) * r, 0.06f),
                RotationDegrees = new Vector3(0f, 0f, Mathf.RadToDeg(angle) - 90f)
            };
            lidRoot.AddChild(tooth);
        }

        // Rotating Sculpted Gothic Butterfly Turn-Key Knob (turns 90° clockwise to unlock!)
        var knobBasePos = rosettePos + new Vector3(0f, 0f, 0.14f);
        var knobPivot = new Node3D { Name = "CenterLockKnob", Position = knobBasePos };
        lidRoot.AddChild(knobPivot);

        // Inner gilded collar ring around the faceted ruby centerpiece
        knobPivot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.15f, OuterRadius = 0.23f, Rings = 20, RingSegments = 10 },
            MaterialOverride = brightTrimMat,
            Position = new Vector3(0f, 0f, 0.05f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });

        // Sculpted tapered diamond-wing turn handle (upper & lower Gothic spear-tip wings)
        var wingMesh = new PrismMesh { Size = new Vector3(0.24f, 0.44f, 0.12f) };
        knobPivot.AddChild(new MeshInstance3D
        {
            Mesh = wingMesh,
            MaterialOverride = brightTrimMat,
            Position = new Vector3(0f, 0.36f, 0.04f)
        });
        knobPivot.AddChild(new MeshInstance3D
        {
            Mesh = wingMesh,
            MaterialOverride = brightTrimMat,
            Position = new Vector3(0f, -0.36f, 0.04f),
            RotationDegrees = new Vector3(0f, 0f, 180f)
        });
        // Delicate tapered side fins for clockwork butterfly-key elegance
        var sideFinMesh = new PrismMesh { Size = new Vector3(0.11f, 0.22f, 0.08f) };
        knobPivot.AddChild(new MeshInstance3D
        {
            Mesh = sideFinMesh,
            MaterialOverride = goldMat,
            Position = new Vector3(0.25f, 0f, 0.02f),
            RotationDegrees = new Vector3(0f, 0f, -90f)
        });
        knobPivot.AddChild(new MeshInstance3D
        {
            Mesh = sideFinMesh,
            MaterialOverride = goldMat,
            Position = new Vector3(-0.25f, 0f, 0.02f),
            RotationDegrees = new Vector3(0f, 0f, 90f)
        });

        // Glowing faceted deep-garnet blood-ruby cabochon held by 4 tiny gilded claw prongs
        knobPivot.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.145f, Height = 0.24f, RadialSegments = 8, Rings = 5 },
            MaterialOverride = rubyMat,
            Position = new Vector3(0f, 0f, 0.09f),
            Scale = new Vector3(1f, 1f, 0.65f)
        });
        Vector2[] prongs = [new(0.11f, 0.11f), new(-0.11f, 0.11f), new(0.11f, -0.11f), new(-0.11f, -0.11f)];
        foreach (var pr in prongs)
        {
            knobPivot.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.032f, Height = 0.064f, RadialSegments = 6, Rings = 4 },
                MaterialOverride = brightTrimMat,
                Position = new Vector3(pr.X, pr.Y, 0.135f)
            });
        }

        // Micro-range warm-gold specular accent light attached to left lid so the medallion & knob are always crisp & legible!
        var accentLight = new OmniLight3D
        {
            Name = "CenterLockAccentLight",
            Position = knobBasePos + new Vector3(0f, 0.15f, 1.35f),
            LightColor = new Color(1.0f, 0.90f, 0.70f),
            LightEnergy = 0.65f,
            OmniRange = 3.2f,
            OmniAttenuation = 1.6f
        };
        lidRoot.AddChild(accentLight);

        return new CenterLockRig(lidRoot, knobPivot, knobBasePos, rubyMat, brightTrimMat, accentLight);
    }

    /// <summary>Live handles for the left-lid seam assembly and rotating center brass lock knob.</summary>
    public sealed record CenterLockRig(
        Node3D LidRoot,
        Node3D KnobPivot,
        Vector3 KnobBasePos,
        StandardMaterial3D RubyMaterial,
        StandardMaterial3D TrimMaterial,
        OmniLight3D AccentLight);

    /// <summary>Live handles for animating the moonlit curtains, bounce GI, beams, and dust motes.</summary>
    public sealed record MoonlightAtmosphereRig(
        Node3D WindowCaster,
        List<MeshInstance3D> LeftCurtains,
        List<MeshInstance3D> RightCurtains,
        List<MoonMote> Motes,
        OmniLight3D TorchBounceLight,
        List<StandardMaterial3D> BeamMaterials);

    /// <summary>Single drifting moonlit dust mote.</summary>
    public sealed record MoonMote(MeshInstance3D Node, Vector3 BasePos, float Phase, float Speed);
}
