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
    ///     Builds a triplanar PBR <see cref="StandardMaterial3D" /> backed by generated Albedo +
    ///     Normal textures so wood grain, damask velvet, and bronze filigree never stretch on any box size.
    /// </summary>
    public static StandardMaterial3D CreatePbrMaterial(
        string prefix,
        Color tint,
        float metallic,
        float roughness,
        float normalScale,
        float uvScale = 0.28f)
    {
        var albedo = LoadSpriteTexture($"{prefix}_albedo.png");
        var normal = LoadSpriteTexture($"{prefix}_normal.png");
        var mat = new StandardMaterial3D
        {
            AlbedoColor = tint,
            AlbedoTexture = albedo,
            Metallic = metallic,
            Roughness = roughness,
            Uv1Triplanar = true,
            Uv1WorldTriplanar = true,
            Uv1Scale = new Vector3(uvScale, uvScale, uvScale)
        };
        if (normal is not null)
        {
            mat.NormalEnabled = true;
            mat.NormalTexture = normal;
            mat.NormalScale = normalScale;
        }

        return mat;
    }

    /// <summary>
    ///     Procedurally builds a chamfered 3D beveled box <see cref="ArrayMesh" /> (6 inset main faces,
    ///     12 45-degree beveled edge strips, 8 triangular corner facets) so wooden walls, shelves,
    ///     brass brackets, and 3D shop plaques catch realistic specular edge highlights.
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

        void AddQuad(Vector3 a, Vector3 bPt, Vector3 c, Vector3 d, Vector3 n)
        {
            st.SetNormal(n);
            st.SetUV(new Vector2(0f, 0f)); st.AddVertex(a);
            st.SetUV(new Vector2(1f, 0f)); st.AddVertex(bPt);
            st.SetUV(new Vector2(1f, 1f)); st.AddVertex(c);
            st.SetUV(new Vector2(0f, 0f)); st.AddVertex(a);
            st.SetUV(new Vector2(1f, 1f)); st.AddVertex(c);
            st.SetUV(new Vector2(0f, 1f)); st.AddVertex(d);
        }

        void AddTri(Vector3 a, Vector3 bPt, Vector3 c, Vector3 n)
        {
            st.SetNormal(n);
            st.SetUV(new Vector2(0f, 0f)); st.AddVertex(a);
            st.SetUV(new Vector2(1f, 0f)); st.AddVertex(bPt);
            st.SetUV(new Vector2(0.5f, 1f)); st.AddVertex(c);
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

        var deskMat = CreatePbrMaterial("pbr_walnut", new Color(0.58f, 0.46f, 0.40f), metallic: 0.10f, roughness: 0.62f, normalScale: 0.75f, uvScale: 0.14f);
        var walnutMat = CreatePbrMaterial("pbr_walnut", new Color(0.95f, 0.84f, 0.76f), metallic: 0.16f, roughness: 0.46f, normalScale: 1.05f, uvScale: 0.24f);
        var plinthMat = CreatePbrMaterial("pbr_walnut", new Color(0.70f, 0.58f, 0.50f), metallic: 0.20f, roughness: 0.50f, normalScale: 0.90f, uvScale: 0.22f);
        var bronzeMat = CreatePbrMaterial("pbr_bronze", new Color(1.0f, 0.92f, 0.78f), metallic: 0.84f, roughness: 0.28f, normalScale: 1.25f, uvScale: 0.42f);

        // 1. Wide moonlit Gothic dark-mahogany tabletop desk supporting the collector's game box
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "GothicTabletopDesk",
            Mesh = new BoxMesh { Size = new Vector3(68f, 44f, 0.40f) },
            MaterialOverride = deskMat,
            Position = new Vector3(centerX, centerY, floorZ - 0.38f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "DeskTrimTop",
            Mesh = CreateBeveledBoxMesh(new Vector3(38f, 0.24f, 0.12f), 0.04f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX, centerY + 7.65f, floorZ - 0.14f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "DeskTrimBottom",
            Mesh = CreateBeveledBoxMesh(new Vector3(38f, 0.24f, 0.12f), 0.04f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX, centerY - 7.65f, floorZ - 0.14f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "DeskTrimLeft",
            Mesh = CreateBeveledBoxMesh(new Vector3(0.24f, 15.54f, 0.12f), 0.04f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX - 18.88f, centerY, floorZ - 0.14f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "DeskTrimRight",
            Mesh = CreateBeveledBoxMesh(new Vector3(0.24f, 15.54f, 0.12f), 0.04f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX + 18.88f, centerY, floorZ - 0.14f)
        });

        // 2. Two-tier stepped beveled collector's box plinth base
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxPlinthBase",
            Mesh = CreateBeveledBoxMesh(new Vector3(boxW + 1.80f, boxH + 1.80f, 0.62f), 0.14f),
            MaterialOverride = plinthMat,
            Position = new Vector3(centerX, centerY, floorZ + 0.08f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxPlinthGoldRim",
            Mesh = CreateBeveledBoxMesh(new Vector3(boxW + 1.15f, boxH + 1.15f, 0.24f), 0.06f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX, centerY, floorZ + 0.42f)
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
            var velvetMat = CreatePbrMaterial("pbr_velvet", trayTints[row], metallic: 0.06f, roughness: 0.78f, normalScale: 0.85f, uvScale: 0.30f);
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

        return new MoonlightAtmosphereRig(windowRig, leftCurtains, rightCurtains, motes);
    }

    /// <summary>Live handles for animating the moonlit curtains and dust motes.</summary>
    public sealed record MoonlightAtmosphereRig(
        Node3D WindowCaster,
        List<MeshInstance3D> LeftCurtains,
        List<MeshInstance3D> RightCurtains,
        List<MoonMote> Motes);

    /// <summary>Single drifting moonlit dust mote.</summary>
    public sealed record MoonMote(MeshInstance3D Node, Vector3 BasePos, float Phase, float Speed);
}
