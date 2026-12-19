using System;
using System.Collections.Generic;
using Godot;
using static Origo.Match3Demo.GodotResourceCache;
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
        public List<ShaderMaterial> BrazierFireMaterials { get; } = [];
        public StandardMaterial3D? BrazierFloorPoolMaterial { get; set; }
        public StandardMaterial3D? SanctumWardMaterial { get; set; }
        public ShaderMaterial? SanctumRuneShader { get; set; }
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
        public required Node3D HpGroup { get; init; }
        public required MeshInstance3D HpFill { get; init; }
        public ShaderMaterial? BossSigilShader { get; init; }
        public float HpBarY { get; init; }
        public float HpBarWidth { get; init; }
        public float HpBarHalfWidth { get; init; }
        public float SwayStrength { get; init; }
        public Color BaseBurstColor { get; init; }
    }

    private static readonly Dictionary<string, Texture2D?> _spriteCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, ImageTexture?> _roughnessCache = new(StringComparer.Ordinal);

    /// <summary>Releases all statically cached sprite and roughness textures.</summary>
    public static void ClearCache()
    {
        ClearDictionary(_spriteCache);
        ClearDictionary(_roughnessCache);
    }

    /// <summary>Loads and caches a texture from <c>res://Assets/Sprites/</c>.</summary>
    public static Texture2D? LoadSpriteTexture(string fileName)
    {
        if (_spriteCache.TryGetValue(fileName, out var cached)
            && (cached is null || GodotObject.IsInstanceValid(cached)))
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
        // Solid beveled dark-walnut Right Lid Deck Panel + warmly lit crimson damask interior door lining!
        var seamBronzeMat = CreatePbrMaterial("pbr_bronze", new Color(0.96f, 0.84f, 0.54f), metallic: 0.62f, roughness: 0.42f, normalScale: 0.48f, uvScale: 0.45f, specular: 0.32f);
        var seamWalnutMat = CreatePbrMaterial("pbr_walnut", new Color(0.90f, 0.76f, 0.66f), metallic: 0.0f, roughness: 0.80f, normalScale: 0.82f, uvScale: 0.34f, specular: 0.20f);
        var doorVelvetMat = CreatePbrMaterial("pbr_velvet", new Color(0.76f, 0.24f, 0.30f), metallic: 0.0f, roughness: 0.90f, normalScale: 0.42f, uvScale: 0.34f, specular: 0.14f);
        root.AddChild(new MeshInstance3D
        {
            Name = "RightLidWalnutDeck",
            Mesh = CreateBeveledBoxMesh(new Vector3(11.56f, 10.96f, 0.26f), 0.05f),
            MaterialOverride = seamWalnutMat,
            Position = new Vector3(11.34f, centerY, plazaZ - 0.36f)
        });
        // Plush crimson velvet panel + double inlaid antique-bronze cathedral border molding + brass filigree rosettes & escutcheon!
        root.AddChild(new MeshInstance3D
        {
            Name = "RightDoorVelvetLining",
            Mesh = CreateBeveledBoxMesh(new Vector3(9.8f, 9.4f, 0.06f), 0.02f),
            MaterialOverride = doorVelvetMat,
            Position = new Vector3(11.34f, centerY, plazaZ - 0.50f)
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "RightDoorBrassTrim",
            Mesh = CreateBeveledBoxMesh(new Vector3(10.1f, 9.7f, 0.04f), 0.015f),
            MaterialOverride = seamBronzeMat,
            Position = new Vector3(11.34f, centerY, plazaZ - 0.48f)
        });
        AddOrnamentalDoorInlay(root, new Vector3(11.34f, centerY, plazaZ - 0.54f), 8.2f, 8.2f, seamBronzeMat);
        // Sculpted antique-brass interior door hinge leaves mounted cleanly along the Right Door pivot edge (visible along seam x≈1355 in 08!)
        var doorLeafRivetMesh = new SphereMesh { Radius = 0.042f, Height = 0.084f, RadialSegments = 8, Rings = 5 };
        foreach (var dhy in new[] { -3.2f, 3.2f })
        {
            root.AddChild(new MeshInstance3D
            {
                Name = $"RightDoorInnerHingeLeaf_{dhy:F0}",
                Mesh = CreateBeveledBoxMesh(new Vector3(0.62f, 1.38f, 0.06f), 0.015f),
                MaterialOverride = seamBronzeMat,
                Position = new Vector3(16.68f, dhy, plazaZ - 0.49f)
            });
            foreach (var ry in new[] { -0.44f, 0.44f })
            {
                root.AddChild(new MeshInstance3D
                {
                    Mesh = doorLeafRivetMesh,
                    MaterialOverride = seamBronzeMat,
                    Position = new Vector3(16.52f, dhy + ry, plazaZ - 0.53f)
                });
            }
        }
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

        // Symmetrical engraved antique-bronze PBR perimeter trim bars matching the left Match-3 board bezel!
        var plazaBronzeMat = CreatePbrMaterial(
            "pbr_bronze",
            new Color(0.86f, 0.72f, 0.44f),
            metallic: 0.76f,
            roughness: 0.38f,
            normalScale: 0.58f,
            uvScale: 0.62f,
            specular: 0.42f);
        var halfFrame = (plazaSize + 0.32f) * 0.5f;
        var trimLen = plazaSize + 0.48f;
        root.AddChild(new MeshInstance3D
        {
            Name = "PlazaTrimTop",
            Mesh = new BoxMesh { Size = new Vector3(trimLen, 0.15f, 0.34f) },
            MaterialOverride = plazaBronzeMat,
            Position = new Vector3(centerX, centerY + halfFrame, plazaZ + 0.06f)
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "PlazaTrimBottom",
            Mesh = new BoxMesh { Size = new Vector3(trimLen, 0.15f, 0.34f) },
            MaterialOverride = plazaBronzeMat,
            Position = new Vector3(centerX, centerY - halfFrame, plazaZ + 0.06f)
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "PlazaTrimLeft",
            Mesh = new BoxMesh { Size = new Vector3(0.15f, trimLen, 0.34f) },
            MaterialOverride = plazaBronzeMat,
            Position = new Vector3(centerX - halfFrame, centerY, plazaZ + 0.06f)
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "PlazaTrimRight",
            Mesh = new BoxMesh { Size = new Vector3(0.15f, trimLen, 0.34f) },
            MaterialOverride = plazaBronzeMat,
            Position = new Vector3(centerX + halfFrame, centerY, plazaZ + 0.06f)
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

        // Physical circular Gothic stone Sanctum Bastion rampart centered on the plaza (carved slate-granite rosette visible beneath Hero — ZERO black void!)
        var bastionTex = LoadSpriteTexture("sanctum_bastion.png");
        if (bastionTex is not null)
        {
            var bastionDiam = wardRadiusWorld * 2.28f;
            var bastionSprite = new Sprite3D
            {
                Name = "SanctumBastion",
                Texture = bastionTex,
                PixelSize = bastionDiam / MathF.Max(1f, bastionTex.GetWidth()),
                Position = new Vector3(centerX, centerY, plazaZ + 0.035f),
                Modulate = new Color(0.46f, 0.44f, 0.50f),
                Shaded = false,
                DoubleSided = true,
                AlphaCut = SpriteBase3D.AlphaCutMode.Disabled,
                Transparency = 0f
            };
            root.AddChild(bastionSprite);
        }

        // Restrained antique-gold arcane ward perimeter + rotating inlaid Gothic astronomical rune circle
        // (ZERO bright white-on-white glow soup drowning out defender silhouettes!)
        var wardVisualR = wardRadiusWorld * 1.98f;
        var wardMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.76f, 0.64f, 0.38f, 0.14f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = new Color(0.72f, 0.58f, 0.32f),
            EmissionEnergyMultiplier = 0.12f
        };
        handles.SanctumWardMaterial = wardMat;
        root.AddChild(new MeshInstance3D
        {
            Name = "SanctumWardRing",
            Mesh = new TorusMesh
            {
                InnerRadius = MathF.Max(0.25f, wardVisualR - 0.020f),
                OuterRadius = wardVisualR + 0.016f,
                Rings = 44,
                RingSegments = 10
            },
            MaterialOverride = wardMat,
            Position = new Vector3(centerX, centerY, plazaZ + 0.045f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        var runeMat = CreateSanctumRuneShaderMaterial();
        handles.SanctumRuneShader = runeMat;
        root.AddChild(new MeshInstance3D
        {
            Name = "SanctumArcaneRuneCircle",
            Mesh = new QuadMesh { Size = new Vector2(wardVisualR * 2.50f, wardVisualR * 2.50f) },
            MaterialOverride = runeMat,
            Position = new Vector3(centerX, centerY, plazaZ + 0.041f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // 4 corner Gothic iron braziers aligned dead-center onto the 4 painted floor braziers (0.381 * plazaSize!)
        var cornerOffset = plazaSize * 0.381f;
        Vector2[] corners =
        [
            new(-cornerOffset, cornerOffset),
            new(cornerOffset, cornerOffset),
            new(-cornerOffset, -cornerOffset),
            new(cornerOffset, -cornerOffset)
        ];
        for (var ci = 0; ci < corners.Length; ci++)
            AddCornerBrazier(root, new Vector3(centerX + corners[ci].X, centerY + corners[ci].Y, plazaZ + 0.06f), handles, ci * 83f + 17f);

        // Drifting cathedral ash & crimson moonlight dust motes across the plaza
        var dust = BattleVfxLibrary.CreateCathedralDustParticles(plazaSize);
        dust.Position = new Vector3(centerX, centerY, plazaZ + 0.35f);
        root.AddChild(dust);

        return handles;
    }

    /// <summary>Builds the sculpted 2.5D tabletop Vampire Hunter figurine rig centered on the Sanctum Bastion.</summary>
    public static HeroRig BuildVampireHunter()
    {
        var root = new Node3D { Name = "VampireHunter" };
        // Rich molten antique-gold focal pedestal ring (NEVER blows out to white!) clearly elevating protagonist above mercenaries
        AddFigurinePedestal(root, radius: 0.44f, new Color(0.86f, 0.56f, 0.10f), isHero: true);
        var sprite = CreateHd2DSprite("hero_hunter.png", pixelSize: 0.0072f, yOffset: 0.35f, seed: 0.17f, swayStrength: 0.42f, out var idleMat);
        sprite.SetInstanceShaderParameter("heraldry_tint", new Vector3(1.06f, 0.97f, 0.88f));
        sprite.SetInstanceShaderParameter("outline_color", new Vector3(0.96f, 0.76f, 0.28f));
        sprite.SetInstanceShaderParameter("outline_strength", 0.24f);
        sprite.SetInstanceShaderParameter("ally_boost", 0.55f);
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
            MuzzleOffset = new Vector3(0.32f, 0.34f, 0.10f)
        };
    }

    /// <summary>Builds one sculpted 2.5D tabletop Gothic mercenary figurine standing on the Sanctum Bastion parapet.</summary>
    public static MercRig BuildMercenaryRig(OwnedMercenaryState state, int index)
    {
        ArgumentNullException.ThrowIfNull(state);
        var (idleFile, actionFile, pixelSize, yOffset, sway, muzzle, ringColor, heraldryTint) = state.Id switch
        {
            "merc_paladin" => ("merc_paladin.png", "merc_paladin_action.png", 0.0040f, 0.25f, 0.26f, new Vector3(0.24f, 0.26f, 0.09f), new Color(1.0f, 0.36f, 0.02f), new Vector3(1.13f, 0.93f, 0.72f)),
            "merc_crossbow" => ("merc_crossbow.png", "merc_crossbow_action.png", 0.0040f, 0.25f, 0.36f, new Vector3(0.26f, 0.26f, 0.09f), new Color(0.22f, 0.66f, 1.00f), new Vector3(0.98f, 1.12f, 1.32f)),
            "merc_nun" => ("merc_nun.png", "merc_nun_action.png", 0.0039f, 0.25f, 0.50f, new Vector3(0.24f, 0.27f, 0.09f), new Color(0.10f, 0.76f, 0.34f), new Vector3(0.82f, 1.10f, 0.90f)),
            _ => ("merc_whip.png", "merc_whip_action.png", 0.0044f, 0.25f, 0.42f, new Vector3(0.28f, 0.25f, 0.09f), new Color(0.88f, 0.18f, 0.26f), new Vector3(1.14f, 0.84f, 0.86f))
        };

        var root = new Node3D { Name = $"Merc_{state.Id}_{index}" };
        AddFigurinePedestal(root, radius: 0.37f, ringColor, isHero: false);
        var sprite = CreateHd2DSprite(idleFile, pixelSize * 1.18f, yOffset, seed: 0.23f * (index + 1), swayStrength: sway, out var idleMat);
        // Distinct heraldic miniature pigment + luminous rim so defenders ALWAYS pop crisply above dark undead hordes!
        sprite.SetInstanceShaderParameter("heraldry_tint", heraldryTint * 1.08f);
        sprite.SetInstanceShaderParameter("outline_color", new Vector3(
            Mathf.Lerp(ringColor.R, 1.0f, 0.28f),
            Mathf.Lerp(ringColor.G, 0.96f, 0.28f),
            Mathf.Lerp(ringColor.B, 0.88f, 0.28f)));
        sprite.SetInstanceShaderParameter("outline_strength", 0.34f);
        sprite.SetInstanceShaderParameter("ally_boost", 0.42f);
        var actionTex = LoadSpriteTexture(actionFile);
        var actionMat = actionTex is not null
            ? BattleVfxLibrary.GetCharacterShaderMaterial(actionFile, actionTex)
            : idleMat;
        root.AddChild(sprite);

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
            BattleEnemyKind.Orc => ("enemy_noble.png", 0.0060f, 0.31f, 0.78f, state.IsElite ? 0.56f : 0.40f, 0.45f, new Color(0.78f, 0.10f, 0.18f)),
            BattleEnemyKind.Banshee => ("enemy_banshee.png", 0.0066f, 0.35f, 0.84f, state.IsElite ? 0.58f : 0.44f, 1.00f, new Color(0.72f, 0.28f, 0.96f)),
            BattleEnemyKind.Golem => ("enemy_gargoyle.png", 0.0072f, 0.40f, 0.90f, state.IsElite ? 0.62f : 0.50f, 0.22f, new Color(0.92f, 0.18f, 0.24f)),
            BattleEnemyKind.Boss => state.BossVariant switch
            {
                1 => ("enemy_gargoyle.png", 0.0098f, 0.54f, 1.24f, 1.04f, 0.35f, new Color(0.96f, 0.26f, 0.20f)),
                2 => ("boss_archbishop.png", 0.0086f, 0.54f, 1.24f, 1.04f, 0.80f, new Color(0.98f, 0.16f, 0.34f)),
                _ => ("boss_dracula.png", 0.0098f, 0.58f, 1.30f, 1.08f, 0.80f, new Color(1f, 0.22f, 0.28f))
            },
            _ => ("enemy_bat.png", 0.0042f, 0.22f, 0.60f, 0.32f, 1.00f, new Color(0.66f, 0.14f, 0.26f))
        };

        var root = new Node3D { Name = $"Enemy_{state.Kind}_{state.Id}" };
        // Unmistakable focal hierarchy: Boss = imperial molten-gold/crimson pedestal + occult floor sigil; Elites = crisp crimson; Fodder bats = subdued dark rim!
        var isFodderBat = !state.IsBoss && !state.IsElite && state.Kind == BattleEnemyKind.Goblin;
        var enemyRim = state.IsBoss
            ? new Color(1.0f, 0.76f, 0.22f)
            : (isFodderBat ? new Color(0.62f, 0.10f, 0.16f) : new Color(0.94f, 0.16f, 0.24f));
        var pedestalRadius = state.IsBoss ? 0.58f : (isFodderBat ? 0.19f : 0.29f);
        AddFigurinePedestal(root, radius: pedestalRadius, enemyRim, isHero: false, isEnemy: true);
        var seed = (float)((state.Id * 19) % 31) / 31f;
        var sprite = CreateHd2DSprite(fileName, pixelSize, yOffset, seed, sway, out _);
        if (state.IsBoss)
        {
            sprite.SetInstanceShaderParameter("heraldry_tint", new Vector3(1.24f, 1.08f, 0.96f));
            sprite.SetInstanceShaderParameter("outline_color", new Vector3(1.0f, 0.80f, 0.26f));
            sprite.SetInstanceShaderParameter("outline_strength", 0.38f);
            sprite.SetInstanceShaderParameter("ally_boost", 0.32f);
        }
        else if (isFodderBat)
        {
            sprite.SetInstanceShaderParameter("heraldry_tint", new Vector3(0.74f, 0.68f, 0.82f));
            sprite.SetInstanceShaderParameter("outline_color", new Vector3(0.88f, 0.24f, 0.28f));
            sprite.SetInstanceShaderParameter("outline_strength", 0.09f);
        }
        else
        {
            sprite.SetInstanceShaderParameter("outline_color", new Vector3(0.92f, 0.26f, 0.30f));
            sprite.SetInstanceShaderParameter("outline_strength", 0.18f);
        }
        root.AddChild(sprite);

        ShaderMaterial? bossSigilShader = null;
        if (state.IsBoss)
        {
            // Commanding imperial blood-gold occult ground sigil isolating the Stage Boss effortlessly from surrounding swarms!
            bossSigilShader = CreateBossOccultSigilMaterial();
            root.AddChild(new MeshInstance3D
            {
                Name = "BossOccultSigil",
                Mesh = new QuadMesh { Size = new Vector2(2.15f, 2.15f) },
                MaterialOverride = bossSigilShader,
                Position = new Vector3(0f, 0.02f, -0.022f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        else if (state.IsElite)
        {
            var eliteCol = new Color(1.0f, 0.24f, 0.28f);
            root.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.24f, OuterRadius = 0.29f, Rings = 18, RingSegments = 8 },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = eliteCol,
                    EmissionEnabled = true,
                    Emission = eliteCol,
                    EmissionEnergyMultiplier = 0.72f
                },
                Position = new Vector3(0f, -0.02f, -0.02f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
        }

        // Compact HP bars (slimmer for fodder; Boss uses dedicated ornate top-of-plaza Boss Bar!)
        var (hpGroup, hpFill) = AddHpBar(root, hpBarY, barWidth, state.IsBoss, state.IsElite);
        return new EnemyRig
        {
            Root = root,
            Sprite = sprite,
            HpGroup = hpGroup,
            HpFill = hpFill,
            BossSigilShader = bossSigilShader,
            HpBarY = hpBarY,
            HpBarWidth = barWidth,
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

    private static StandardMaterial3D? _unitShadowMat;
    private static StandardMaterial3D? _pedestalStoneMat;

    private static ImageTexture CreateSoftUnitCastShadowTexture()
    {
        const int sz = 64;
        var img = Image.CreateEmpty(sz, sz, false, Image.Format.Rgba8);
        for (var y = 0; y < sz; y++)
        {
            var ny = (y / (float)(sz - 1)) * 2f - 1f;
            for (var x = 0; x < sz; x++)
            {
                var nx = (x / (float)(sz - 1)) * 2f - 1f;
                var r = MathF.Sqrt(nx * nx + ny * ny);
                var a = MathF.Exp(-1.65f * r * r) * Math.Clamp(1f - r, 0f, 1f);
                img.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }

        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>Mounts a sculpted 3D tabletop figurine base plinth + enameled class-color ring + soft directional cast shadow!</summary>
    private static void AddFigurinePedestal(Node3D root, float radius, Color rimColor, bool isHero, bool isEnemy = false)
    {
        _unitShadowMat ??= new StandardMaterial3D
        {
            AlbedoTexture = CreateSoftUnitCastShadowTexture(),
            AlbedoColor = new Color(0.002f, 0.001f, 0.004f, 0.96f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        _pedestalStoneMat ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.085f, 0.078f, 0.105f),
            Metallic = 0.05f,
            Roughness = 0.88f,
            MetallicSpecular = 0.12f
        };

        // Grounded directional cast shadow ellipse + tight base AO halo grounding every miniature onto the dark stone plaza in BOTH 05 & 06!
        root.AddChild(new MeshInstance3D
        {
            Name = "UnitContactShadow",
            Mesh = new QuadMesh { Size = new Vector2(radius * 5.2f, radius * 4.2f) },
            MaterialOverride = _unitShadowMat,
            Position = new Vector3(0.24f, -0.26f, -0.028f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        root.AddChild(new MeshInstance3D
        {
            Name = "UnitPlinthAo",
            Mesh = new QuadMesh { Size = new Vector2(radius * 3.1f, radius * 3.1f) },
            MaterialOverride = _unitShadowMat,
            Position = new Vector3(0f, -0.02f, -0.026f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // Sculpted beveled 3D matte carved basalt miniature plinth disc (ZERO white specular glare in 05/06!)
        root.AddChild(new MeshInstance3D
        {
            Name = "MiniaturePlinth",
            Mesh = new CylinderMesh { TopRadius = radius * 0.90f, BottomRadius = radius, Height = 0.08f, RadialSegments = 20 },
            MaterialOverride = _pedestalStoneMat,
            Position = new Vector3(0f, -0.02f, -0.01f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });

        // Saturated enameled jewel-color bezel ring (Hero = molten gold, Mercs = crisp unshaded sapphire/emerald/amber-gold matching HUD legend!)
        var isMerc = !isHero && !isEnemy;
        var ringMat = isMerc
            ? new StandardMaterial3D
            {
                AlbedoColor = rimColor,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            }
            : new StandardMaterial3D
            {
                AlbedoColor = rimColor,
                Metallic = isHero ? 0.62f : 0.28f,
                Roughness = isHero ? 0.36f : 0.48f,
                MetallicSpecular = 0.20f,
                EmissionEnabled = true,
                Emission = rimColor,
                EmissionEnergyMultiplier = isHero ? 0.48f : 0.46f
            };
        root.AddChild(new MeshInstance3D
        {
            Name = "MiniatureClassRing",
            Mesh = new TorusMesh { InnerRadius = radius * 0.80f, OuterRadius = radius * (isMerc ? 0.99f : 1.00f), Rings = 22, RingSegments = 8 },
            MaterialOverride = ringMat,
            Position = new Vector3(0f, -0.02f, 0.018f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        if (!isEnemy)
        {
            // Sacred ivory-gold inner fillet ring exclusively on Hero & Mercenaries for instant friend-vs-foe pedestal differentiation!
            root.AddChild(new MeshInstance3D
            {
                Name = "AllySacredInnerFillet",
                Mesh = new TorusMesh { InnerRadius = radius * 0.62f, OuterRadius = radius * 0.69f, Rings = 20, RingSegments = 6 },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.98f, 0.90f, 0.64f),
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
                },
                Position = new Vector3(0f, -0.02f, 0.022f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
        }
    }

    private static StandardMaterial3D? _brazierIronMat;
    private static StandardMaterial3D? _brazierEmberMat;
    private static StandardMaterial3D? _brazierGlowPoolMat;

    private static void AddCornerBrazier(Node3D root, Vector3 pos, ArenaStageHandles handles, float yawDeg = 0f)
    {
        _brazierIronMat ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.14f, 0.13f, 0.16f),
            Metallic = 0.72f,
            Roughness = 0.48f
        };
        _brazierEmberMat ??= new StandardMaterial3D
        {
            AlbedoColor = new Color(0.52f, 0.11f, 0.02f),
            Roughness = 0.86f,
            EmissionEnabled = true,
            Emission = new Color(0.92f, 0.24f, 0.03f),
            EmissionEnergyMultiplier = 0.95f
        };
        _brazierGlowPoolMat ??= new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialGlowTexture(),
            AlbedoColor = new Color(1.0f, 0.42f, 0.10f, 0.42f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        handles.BrazierFloorPoolMaterial ??= _brazierGlowPoolMat;

        // Sculpted 3D wrought-iron Gothic 4-prong brazier firebowl with unique per-corner flame yaw (eliminates cloned flame orientation in 06!)
        var bRoot = new Node3D { Name = "CornerBrazier3D", Position = pos, RotationDegrees = new Vector3(0f, 0f, yawDeg) };
        root.AddChild(bRoot);

        // Wide warm orange firelight pool cast softly onto the surrounding stone cobblestones!
        bRoot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(3.65f, 3.65f) },
            MaterialOverride = _brazierGlowPoolMat,
            Position = new Vector3(0f, 0f, -0.025f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        // Forged iron pedestal collar + bowl dish + wide chamfered upper rim + 4 Gothic iron corner claw-prongs
        bRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.30f, Height = 0.14f, RadialSegments = 12 },
            MaterialOverride = _brazierIronMat,
            Position = new Vector3(0f, 0f, 0.04f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        bRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.41f, BottomRadius = 0.24f, Height = 0.22f, RadialSegments = 14 },
            MaterialOverride = _brazierIronMat,
            Position = new Vector3(0f, 0f, 0.18f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        bRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.35f, OuterRadius = 0.44f, Rings = 16, RingSegments = 8 },
            MaterialOverride = _brazierIronMat,
            Position = new Vector3(0f, 0f, 0.29f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        for (var prong = 0; prong < 4; prong++)
        {
            var pAng = Mathf.DegToRad(prong * 90f + 45f);
            bRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(0.065f, 0.065f, 0.24f), 0.014f),
                MaterialOverride = _brazierIronMat,
                Position = new Vector3(Mathf.Cos(pAng) * 0.40f, Mathf.Sin(pAng) * 0.40f, 0.35f),
                RotationDegrees = new Vector3(Mathf.Sin(pAng) * -14f, Mathf.Cos(pAng) * 14f, 0f)
            });
        }
        // Irregular dark charred coal chunks nestled into glowing molten embers (breaks concentric bullseye flatness in overhead 06!)
        var coalChunkMat = new StandardMaterial3D { AlbedoColor = new Color(0.06f, 0.045f, 0.05f), Roughness = 0.94f };
        bRoot.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.30f, Height = 0.14f, RadialSegments = 12, Rings = 6 },
            MaterialOverride = _brazierEmberMat,
            Position = new Vector3(0f, 0f, 0.25f),
            Scale = new Vector3(1.0f, 1.0f, 0.42f)
        });
        Vector3[] coalOffsets = [new(-0.14f, 0.11f, 0.28f), new(0.16f, -0.09f, 0.28f), new(-0.08f, -0.16f, 0.27f), new(0.11f, 0.15f, 0.27f)];
        for (var c = 0; c < coalOffsets.Length; c++)
        {
            bRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(0.13f, 0.10f, 0.09f), 0.025f),
                MaterialOverride = coalChunkMat,
                Position = coalOffsets[c],
                RotationDegrees = new Vector3(c * 24f, c * 37f, c * 52f)
            });
        }
        // Procedural animated multi-layer GLSL Gothic fire canopy (swirling top-down core + crossed licking flame sheets!)
        var fireShaderMat = CreateBrazierFireShaderMaterial(yawDeg * 0.13f);
        handles.BrazierFireMaterials.Add(fireShaderMat);
        bRoot.AddChild(new MeshInstance3D
        {
            Name = "BrazierFireCanopyTop",
            Mesh = new QuadMesh { Size = new Vector2(0.88f, 0.88f) },
            MaterialOverride = fireShaderMat,
            Position = new Vector3(0f, 0f, 0.34f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        for (var sheet = 0; sheet < 2; sheet++)
        {
            bRoot.AddChild(new MeshInstance3D
            {
                Name = $"BrazierFireSheet_{sheet}",
                Mesh = new QuadMesh { Size = new Vector2(0.70f, 0.72f) },
                MaterialOverride = fireShaderMat,
                Position = new Vector3(0f, 0f, 0.44f),
                RotationDegrees = new Vector3(58f, 0f, sheet * 90f + 28f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        var fire = BattleVfxLibrary.CreateTorchFireParticles();
        fire.Position = new Vector3(0f, 0f, 0.33f);
        fire.RotationDegrees = new Vector3(90f, 0f, 0f);
        bRoot.AddChild(fire);

        var light = new OmniLight3D
        {
            Position = new Vector3(0f, 0f, 0.92f),
            LightColor = new Color(1f, 0.54f, 0.16f),
            LightEnergy = 2.45f,
            LightIndirectEnergy = 1.25f,
            OmniRange = 6.2f,
            OmniAttenuation = 1.85f
        };
        bRoot.AddChild(light);
        handles.TorchLights.Add(light);
    }

    private static (Node3D HpGroup, MeshInstance3D HpFill) AddHpBar(Node3D root, float y, float width, bool isBoss, bool isElite)
    {
        var height = isBoss ? 0.145f : (isElite ? 0.105f : 0.078f);
        // Elevated Z above every combat sprite (Z=0.06) while keeping hardware depth testing enabled so the velvet shroud & open box door still occlude cleanly!
        var hpShadowMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.01f, 0.005f, 0.012f, 0.72f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var hpRimMat = new StandardMaterial3D
        {
            AlbedoColor = isElite ? new Color(0.76f, 0.58f, 0.26f) : new Color(0.48f, 0.34f, 0.16f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var hpCapMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.84f, 0.66f, 0.30f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var hpBgMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.055f, 0.022f, 0.032f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var hpFillMat = new StandardMaterial3D
        {
            AlbedoColor = isBoss ? new Color(1.0f, 0.72f, 0.14f) : (isElite ? new Color(0.95f, 0.18f, 0.22f) : new Color(0.80f, 0.14f, 0.20f)),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };

        // Coplanar thin QuadMesh layers positioned relative to HpBarGroup so BattleArenaRenderer can cleanly de-overlap bars!
        var hpGroup = new Node3D { Name = "HpBarGroup", Position = new Vector3(0f, y, 0.560f) };
        root.AddChild(hpGroup);
        hpGroup.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(width + 0.12f, height + 0.08f) },
            MaterialOverride = hpShadowMat,
            Position = new Vector3(0f, -0.010f, -0.004f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        hpGroup.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(width + 0.045f, height + 0.038f) },
            MaterialOverride = hpRimMat,
            Position = new Vector3(0f, 0f, 0.000f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        if (isBoss || isElite)
        {
            foreach (var capSign in new[] { -1f, 1f })
            {
                hpGroup.AddChild(new MeshInstance3D
                {
                    Mesh = new QuadMesh { Size = new Vector2(0.048f, height + 0.055f) },
                    MaterialOverride = hpCapMat,
                    Position = new Vector3(capSign * (width * 0.5f + 0.020f), 0f, 0.002f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }
        }

        hpGroup.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(width, height) },
            MaterialOverride = hpBgMat,
            Position = new Vector3(0f, 0f, 0.004f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        var hpFill = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(width - 0.03f, height - 0.022f) },
            MaterialOverride = hpFillMat,
            Position = new Vector3(0f, 0f, 0.006f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        hpGroup.AddChild(hpFill);
        return (hpGroup, hpFill);
    }

    private static Shader? _bossSigilShader;
    private static Shader? _chromaticWardShader;

    /// <summary>Creates a rotating imperial blood-gold occult ground sigil shader isolating Stage Bosses cleanly from hordes.</summary>
    public static ShaderMaterial CreateBossOccultSigilMaterial()
    {
        _bossSigilShader ??= new Shader
        {
            Code = """
            shader_type spatial;
            render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

            uniform float u_time = 0.0;

            void fragment() {
                vec2 p = (UV - vec2(0.5)) * 2.0;
                float r = length(p);
                float ang = atan(p.y, p.x);

                // Dark obsidian shadow base disc giving Boss massive figure-ground separation from red bats
                float dark_disc = smoothstep(0.96, 0.34, r) * 0.72;

                // Outer golden cathedral eclipse ring + 6-point rotating imperial occult star
                float outer_ring = smoothstep(0.036, 0.008, abs(r - 0.76));
                float inner_ring = smoothstep(0.026, 0.006, abs(r - 0.52));
                float a1 = ang + u_time * 0.42;
                float a2 = -ang + u_time * 0.28;
                float hex_star = smoothstep(0.055, 0.012, abs(r - (0.62 + 0.12 * cos(a1 * 6.0))));
                float crown_ticks = smoothstep(0.55, 0.94, cos(a2 * 12.0)) * smoothstep(0.05, 0.01, abs(r - 0.84));
                float crimson_corona = smoothstep(0.98, 0.62, r) * smoothstep(0.40, 0.76, r) * 0.42;

                float gold_ink = clamp(outer_ring * 0.95 + inner_ring * 0.70 + hex_star * 0.68 + crown_ticks * 0.82, 0.0, 1.0);
                float pulse = 0.86 + 0.14 * sin(u_time * 3.8);

                vec3 col = vec3(0.02, 0.005, 0.012);
                col = mix(col, vec3(0.76, 0.08, 0.12), crimson_corona);
                col = mix(col, vec3(1.0, 0.80, 0.28) * (1.10 * pulse), gold_ink);

                float alpha = clamp(max(dark_disc, max(crimson_corona * 0.85, gold_ink * 0.95)), 0.0, 0.96)
                            * smoothstep(1.0, 0.88, r);
                ALBEDO = col;
                ALPHA = alpha;
            }
            """
        };
        return new ShaderMaterial { Shader = _bossSigilShader };
    }

    /// <summary>Creates a soft translucent faceted elemental rune ward dome for A13 Chromatic Ward Elites (zero wireframe tangle!).</summary>
    public static ShaderMaterial CreateChromaticWardShaderMaterial(Color wardColor)
    {
        _chromaticWardShader ??= new Shader
        {
            Code = """
            shader_type spatial;
            render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

            uniform vec3 u_color = vec3(1.0, 0.25, 0.25);
            uniform float u_time = 0.0;
            uniform float u_strength = 1.0;

            void fragment() {
                vec2 p = (UV - vec2(0.5)) * 2.0;
                float ang = atan(p.y, p.x) + u_time * 0.55;
                // Gentle softly-rounded hexagonal prism distance (distinct from circular ally rings, never sharp wireframe clutter!)
                float sector = mod(ang + 3.14159265, 1.04719755) - 0.52359877;
                float hex_r = length(p) * cos(sector) / 0.8660254;

                float rim_band = smoothstep(0.11, 0.015, abs(hex_r - 0.78));
                float inner_veil = smoothstep(0.82, 0.25, hex_r) * 0.14;
                float vertex_gems = smoothstep(0.78, 0.98, cos(ang * 6.0)) * smoothstep(0.12, 0.02, abs(hex_r - 0.80));

                float pulse = 0.88 + 0.12 * sin(u_time * 4.2);
                vec3 bright_edge = u_color * 1.48 + vec3(0.06);
                vec3 col = mix(u_color * 1.08, bright_edge, clamp(rim_band * 0.72 + vertex_gems * 0.95, 0.0, 1.0)) * pulse;
                float alpha = clamp((rim_band * 0.62 + inner_veil + vertex_gems * 0.68) * u_strength, 0.0, 0.84)
                            * smoothstep(0.96, 0.82, hex_r);
                ALBEDO = col;
                ALPHA = alpha;
            }
            """
        };
        var mat = new ShaderMaterial { Shader = _chromaticWardShader };
        mat.SetShaderParameter("u_color", new Vector3(wardColor.R, wardColor.G, wardColor.B));
        mat.SetShaderParameter("u_strength", 1.0f);
        return mat;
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
        if (_roughnessCache.TryGetValue(key, out var cached)
            && (cached is null || GodotObject.IsInstanceValid(cached)))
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

        // Weathered honed charcoal-slate study table catching grazing moonlight & warm desk candlelight naturally!
        var deskSlateMat = CreatePbrMaterial("pbr_slate", new Color(0.46f, 0.43f, 0.44f), metallic: 0.0f, roughness: 0.72f, normalScale: 1.15f, uvScale: 0.14f, specular: 0.28f);
        // Deep-shadowed ebony oak study floorboards beneath the table
        var darkFloorMat = CreatePbrMaterial("pbr_walnut", new Color(0.08f, 0.065f, 0.062f), metallic: 0.0f, roughness: 0.92f, normalScale: 0.65f, uvScale: 0.11f, specular: 0.06f);
        var walnutMat = CreatePbrMaterial("pbr_walnut", new Color(0.88f, 0.72f, 0.58f), metallic: 0.0f, roughness: 0.66f, normalScale: 0.88f, uvScale: 0.34f, specular: 0.30f);
        var plinthMat = CreatePbrMaterial("pbr_walnut", new Color(0.84f, 0.66f, 0.52f), metallic: 0.0f, roughness: 0.68f, normalScale: 0.85f, uvScale: 0.30f, specular: 0.30f);
        var bronzeMat = CreatePbrMaterial("pbr_bronze", new Color(0.92f, 0.78f, 0.48f), metallic: 0.78f, roughness: 0.36f, normalScale: 0.50f, uvScale: 0.40f, specular: 0.46f);

        // 1. Wide Gothic honed slate-stone study table framed cleanly inside the wider study chamber walls (clear desk silhouette in 01-04, full-bleed in 06!)
        var deskTopZ = floorZ - 0.18f;
        var tableFrameMat = CreatePbrMaterial("pbr_walnut", new Color(0.46f, 0.36f, 0.30f), metallic: 0.0f, roughness: 0.88f, normalScale: 0.80f, uvScale: 0.28f, specular: 0.14f);
        const float tableCenterY = 0.25f;
        const float tw = 40.2f;
        const float th = 27.6f;
        const float rimW = 0.72f;

        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "ChamberDarkFloor",
            Mesh = new BoxMesh { Size = new Vector3(96f, 70f, 0.20f) },
            MaterialOverride = darkFloorMat,
            Position = new Vector3(centerX, tableCenterY, floorZ - 3.40f),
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
                    MaterialOverride = tableFrameMat,
                    Position = new Vector3(
                        centerX + sx * (tw * 0.5f + rimW * 0.35f),
                        tableCenterY + sy * (th * 0.5f + rimW * 0.35f),
                        deskTopZ - 0.68f)
                });
            }
        }

        // 1a. Subtle recessed tarnished antique-brass scholar's desk-mat perimeter framing the collector's box (clean generous margin, ZERO stray corner pokes in 06!)
        var deskInlayMat = CreatePbrMaterial("pbr_bronze", new Color(0.46f, 0.36f, 0.20f), metallic: 0.38f, roughness: 0.78f, normalScale: 0.30f, uvScale: 0.45f, specular: 0.14f);
        const float inlayW = 28.6f;
        const float inlayH = 15.8f;
        const float inlayLine = 0.075f;
        var inlayZ = deskTopZ + 0.008f;
        boxRoot.AddChild(new MeshInstance3D { Name = "DeskBrassInlayTop", Mesh = new BoxMesh { Size = new Vector3(inlayW, inlayLine, 0.014f) }, MaterialOverride = deskInlayMat, Position = new Vector3(centerX, centerY + inlayH * 0.5f, inlayZ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        boxRoot.AddChild(new MeshInstance3D { Name = "DeskBrassInlayBot", Mesh = new BoxMesh { Size = new Vector3(inlayW, inlayLine, 0.014f) }, MaterialOverride = deskInlayMat, Position = new Vector3(centerX, centerY - inlayH * 0.5f, inlayZ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        boxRoot.AddChild(new MeshInstance3D { Name = "DeskBrassInlayLeft", Mesh = new BoxMesh { Size = new Vector3(inlayLine, inlayH, 0.014f) }, MaterialOverride = deskInlayMat, Position = new Vector3(centerX - inlayW * 0.5f, centerY, inlayZ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        boxRoot.AddChild(new MeshInstance3D { Name = "DeskBrassInlayRight", Mesh = new BoxMesh { Size = new Vector3(inlayLine, inlayH, 0.014f) }, MaterialOverride = deskInlayMat, Position = new Vector3(centerX + inlayW * 0.5f, centerY, inlayZ), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        // 1b. Sculpted AAA Gothic study props resting directly on the slate table outside the wooden box
        BuildStudyTableProps(boxRoot, deskTopZ, bronzeMat);

        // 1b. Subtle penumbra supplement beneath the collector's box (real KeyLight + DeskCandle shadows & Forward+ SSAO now carry primary grounding!)
        var aoMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateSoftBoxAoTexture(),
            AlbedoColor = new Color(0.01f, 0.008f, 0.016f, 0.38f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxContactAoShadow",
            Mesh = new QuadMesh { Size = new Vector2(boxW + 8.6f, boxH + 8.4f) },
            MaterialOverride = aoMat,
            Position = new Vector3(centerX + 0.48f, centerY - 0.52f, floorZ - 0.165f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // 2. Two-tier stepped beveled collector's box plinth base recessed cleanly BELOW the velvet interior floor (ZERO Z-fighting!)
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxPlinthBase",
            Mesh = CreateBeveledBoxMesh(new Vector3(boxW + 1.80f, boxH + 1.80f, 0.34f), 0.08f),
            MaterialOverride = plinthMat,
            Position = new Vector3(centerX, centerY, floorZ - 0.16f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxPlinthGoldRim",
            Mesh = CreateBeveledBoxMesh(new Vector3(boxW + 1.15f, boxH + 1.15f, 0.12f), 0.03f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX, centerY, floorZ - 0.04f)
        });
        // Solid watertight dark-walnut outer backbox housing + flush interior velvet sub-floor sealing EVERY seam (ZERO light-leak cracks!)
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxWatertightBackHousing",
            Mesh = new BoxMesh { Size = new Vector3(boxW + wallThick * 2.2f, boxH + wallThick * 2.2f, 0.52f) },
            MaterialOverride = plinthMat,
            Position = new Vector3(centerX, centerY, floorZ - 0.02f)
        });
        var baseLinerMat = CreatePbrMaterial("pbr_velvet", new Color(0.76f, 0.34f, 0.42f), metallic: 0.0f, roughness: 0.96f, normalScale: 0.30f, uvScale: 0.32f, specular: 0.03f);
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxInteriorFloorLiner",
            Mesh = new BoxMesh { Size = new Vector3(boxW + 0.36f, boxH + 0.36f, 0.24f) },
            MaterialOverride = baseLinerMat,
            Position = new Vector3(centerX, centerY, floorZ + 0.14f)
        });
        // Carved cabinet cornice & baseboard molding material with elongated horizontal wood grain (pure PBR — zero lightbox emission!)
        var cabinetTrimWoodMat = CreatePbrMaterial("pbr_walnut", new Color(0.74f, 0.54f, 0.40f), metallic: 0.0f, roughness: 0.72f, normalScale: 0.72f, uvScale: 0.18f, specular: 0.26f);
        cabinetTrimWoodMat.Uv1Scale = new Vector3(0.14f, 0.56f, 0.42f);

        // Solid sculpted lower cabinet plinth molding + recessed paneled inlays + antique-bronze bead trim (ZERO flat striped wood block!)
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxBottomInteriorTrim",
            Mesh = CreateBeveledBoxMesh(new Vector3(boxW + 0.24f, 0.84f, depth * 0.52f), 0.05f),
            MaterialOverride = cabinetTrimWoodMat,
            Position = new Vector3(centerX, centerY - 5.14f, floorZ + depth * 0.26f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxBottomCorniceRail",
            Mesh = CreateBeveledBoxMesh(new Vector3(boxW + 0.30f, 0.14f, 0.22f), 0.025f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX, centerY - 5.42f, topZ - 0.14f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxTopCorniceRail",
            Mesh = CreateBeveledBoxMesh(new Vector3(boxW + 0.30f, 0.14f, 0.22f), 0.025f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(centerX, centerY + 5.42f, topZ - 0.14f)
        });
        // Three sculpted antique-brass museum gallery picture lamps seated visibly beneath the upper cornice + soft warm golden light cones (NO white IKEA LED strips!)
        var lampBulbMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.78f, 0.36f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.68f, 0.26f),
            EmissionEnergyMultiplier = 1.15f
        };
        var lampConeMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateFeatheredBeamTexture(),
            AlbedoColor = new Color(1.0f, 0.76f, 0.36f, 0.045f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        var lampBrassMat = CreatePbrMaterial("pbr_bronze", new Color(0.92f, 0.76f, 0.42f), metallic: 0.78f, roughness: 0.34f, normalScale: 0.35f, uvScale: 0.55f, specular: 0.46f);
        float[] galleryLampXs = [1.69f, 7.59f, 13.49f];
        for (var li = 0; li < galleryLampXs.Length; li++)
        {
            var lx = galleryLampXs[li];
            var lampRoot = new Node3D
            {
                Name = $"ShopGalleryLamp_{li}",
                Position = new Vector3(lx, centerY + 5.02f, topZ - 0.64f)
            };
            boxRoot.AddChild(lampRoot);
            // Sculpted horizontal antique-brass cylindrical lamp shade hood + turned end-cap finials
            lampRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.16f, Height = 2.45f, RadialSegments = 16 },
                MaterialOverride = lampBrassMat,
                RotationDegrees = new Vector3(0f, 0f, 90f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            foreach (var capSign in new[] { -1f, 1f })
            {
                lampRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = 0.15f, Height = 0.30f, RadialSegments = 10, Rings = 6 },
                    MaterialOverride = lampBrassMat,
                    Position = new Vector3(capSign * 1.25f, 0f, 0f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
                // Twin curved mounting stems anchoring the hood cleanly into the top mahogany cornice wall
                lampRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.055f, Height = 0.44f, RadialSegments = 8 },
                    MaterialOverride = lampBrassMat,
                    Position = new Vector3(capSign * 0.72f, 0.22f, 0.14f),
                    RotationDegrees = new Vector3(32f, 0f, 0f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }
            // Warm glowing antique-amber diffuser bar nestled beneath the brass hood
            lampRoot.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(2.04f, 0.07f, 0.09f) },
                MaterialOverride = lampBulbMat,
                Position = new Vector3(0f, -0.11f, -0.05f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            // Subtle feathered dust haze right under the brass lamp hood
            lampRoot.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(4.0f, 3.0f) },
                MaterialOverride = lampConeMat,
                Position = new Vector3(0f, -1.55f, -0.80f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            // REAL shadow-casting museum gallery SpotLight3D mounted right at the front lip of the brass picture lamp hood,
            // raking warmly down across ALL 4 rosewood shelves & casting genuine physical shelf-overhang shadows!
            var spotOrigin = new Vector3(0f, -0.35f, 1.85f);
            var spotAim = new Vector3(0f, -5.2f, -3.4f);
            lampRoot.AddChild(new SpotLight3D
            {
                Name = $"ShopGallerySpot_{li}",
                Transform = new Transform3D(Basis.LookingAt((spotAim - spotOrigin).Normalized(), new Vector3(0f, 0f, 1f)), spotOrigin),
                LightColor = new Color(1.0f, 0.80f, 0.46f),
                LightEnergy = 0f,
                LightIndirectEnergy = 1.75f,
                LightVolumetricFogEnergy = 0.42f,
                LightSize = 0.34f,
                SpotRange = 20.5f,
                SpotAttenuation = 1.10f,
                SpotAngle = 72.0f,
                SpotAngleAttenuation = 1.02f,
                ShadowEnabled = true,
                ShadowBias = 0.03f,
                ShadowNormalBias = 1.0f,
                ShadowBlur = 1.8f
            });
        }
        // Three sculpted lower apothecary drawers with warm burnished-brass top bevel rails & gleaming pull knobs (pure PBR!)
        var drawerWoodMat = CreatePbrMaterial("pbr_walnut", new Color(0.76f, 0.56f, 0.42f), metallic: 0.0f, roughness: 0.72f, normalScale: 0.70f, uvScale: 0.45f, specular: 0.26f);
        var drawerBrassMat = CreatePbrMaterial("pbr_bronze", new Color(0.96f, 0.82f, 0.46f), metallic: 0.78f, roughness: 0.34f, normalScale: 0.35f, uvScale: 0.55f, specular: 0.48f);
        float[] plinthPanels = [-1.45f, 5.55f, 12.55f];
        foreach (var ppx in plinthPanels)
        {
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(6.2f, 0.38f, 0.14f), 0.03f),
                MaterialOverride = drawerWoodMat,
                Position = new Vector3(ppx, centerY - 5.10f, floorZ + depth * 0.52f + 0.02f)
            });
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(6.36f, 0.075f, 0.16f), 0.018f),
                MaterialOverride = drawerBrassMat,
                Position = new Vector3(ppx, centerY - 4.90f, floorZ + depth * 0.52f + 0.04f)
            });
            // Decorative brass rosette collar + sculpted apothecary pull knob on each lower cabinet drawer!
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.20f, Height = 0.04f, RadialSegments = 14 },
                MaterialOverride = drawerBrassMat,
                Position = new Vector3(ppx, centerY - 5.10f, floorZ + depth * 0.52f + 0.09f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.105f, Height = 0.21f, RadialSegments = 12, Rings = 8 },
                MaterialOverride = drawerBrassMat,
                Position = new Vector3(ppx, centerY - 5.10f, floorZ + depth * 0.52f + 0.14f)
            });
        }

        // 3. 4-row 3D damask-velvet lined storage compartments (Weapons, Relic, Mercenary, Supply) aligned to 4 physical walnut shelves!
        Color[] trayTints =
        [
            new(1.02f, 0.72f, 0.56f), // Weapons Rack (warm amber-crimson velvet)
            new(0.84f, 0.74f, 0.96f), // Relic Tray (royal garnet-violet velvet)
            new(1.04f, 0.62f, 0.70f), // Mercenary Compartment (blood-crimson velvet)
            new(0.92f, 0.68f, 0.92f)  // Supply & Scroll Compartment (amethyst-crimson velvet)
        ];
        float[] trayRowYs = [4.04f, 1.52f, -1.00f, -3.52f];
        const float trayH = 2.32f;
        for (var row = 0; row < 4; row++)
        {
            var velvetMat = CreatePbrMaterial("pbr_velvet", trayTints[row], metallic: 0.0f, roughness: 0.96f, normalScale: 0.32f, uvScale: 0.30f, specular: 0.04f);
            boxRoot.AddChild(new MeshInstance3D
            {
                Name = $"ShopCompartment_{row}",
                Mesh = CreateBeveledBoxMesh(new Vector3(boxW - 0.16f, trayH, 0.28f), 0.04f),
                MaterialOverride = velvetMat,
                Position = new Vector3(centerX, centerY + trayRowYs[row], floorZ + 0.20f)
            });
        }

        // 4 sturdy chamfered walnut & engraved-bronze 3D display shelves physically supporting each row's curio stands!
        float[] dividerYs = [2.80f, 0.28f, -2.24f, -4.76f];
        foreach (var dy in dividerYs)
        {
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(boxW + 0.04f, 0.24f, depth * 0.52f), 0.045f),
                MaterialOverride = cabinetTrimWoodMat,
                Position = new Vector3(centerX, centerY + dy, floorZ + depth * 0.26f)
            });
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(boxW + 0.04f, 0.08f, 0.14f), 0.025f),
                MaterialOverride = bronzeMat,
                Position = new Vector3(centerX, centerY + dy, floorZ + depth * 0.52f)
            });
        }

        // 4. 4 watertight chamfered dark-walnut 3D interior walls with object-local horizontal plank grain (pure PBR — zero constant emission!)
        var walnutHorizMat = CreatePbrMaterial("pbr_walnut", new Color(0.80f, 0.66f, 0.54f), metallic: 0.0f, roughness: 0.74f, normalScale: 0.88f, uvScale: 0.32f, specular: 0.24f);
        walnutHorizMat.Uv1WorldTriplanar = false;
        walnutHorizMat.Uv1Scale = new Vector3(0.46f, 0.18f, 0.32f);
        var wallMidZ = topZ - depth * 0.5f;
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxWallTop",
            Mesh = CreateBeveledBoxMesh(new Vector3(wallThick, boxW + wallThick * 2.1f, depth), 0.06f),
            MaterialOverride = walnutHorizMat,
            Position = new Vector3(centerX, centerY + boxH * 0.5f + wallThick * 0.5f, wallMidZ),
            RotationDegrees = new Vector3(0f, 0f, 90f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxWallBottom",
            Mesh = CreateBeveledBoxMesh(new Vector3(wallThick, boxW + wallThick * 2.1f, depth), 0.06f),
            MaterialOverride = walnutHorizMat,
            Position = new Vector3(centerX, centerY - boxH * 0.5f - wallThick * 0.5f, wallMidZ),
            RotationDegrees = new Vector3(0f, 0f, 90f)
        });
        // Flush top & bottom horizontal-grain walnut cabinet frame rails framing BOTH board & Sanctum symmetrically in 06!
        foreach (var railY in new[] { centerY + boxH * 0.5f - 0.14f, centerY - boxH * 0.5f + 0.14f })
        {
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(0.76f, boxW + 0.32f, 0.12f), 0.025f),
                MaterialOverride = walnutHorizMat,
                Position = new Vector3(centerX, railY, topZ + 0.34f),
                RotationDegrees = new Vector3(0f, 0f, 90f)
            });
        }
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxWallLeft",
            Mesh = CreateBeveledBoxMesh(new Vector3(wallThick, boxH + wallThick * 2.0f, depth), 0.06f),
            MaterialOverride = walnutMat,
            Position = new Vector3(centerX - boxW * 0.5f - wallThick * 0.5f, centerY, wallMidZ)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "BoxWallRight",
            Mesh = CreateBeveledBoxMesh(new Vector3(wallThick, boxH + wallThick * 2.0f, depth), 0.06f),
            MaterialOverride = walnutMat,
            Position = new Vector3(centerX + boxW * 0.5f + wallThick * 0.5f, centerY, wallMidZ)
        });

        // 5. Refined two-step chamfered patinated-bronze corner brackets + twin domed rivets (NO chunky oversized uniform cubes!)
        var rivetMesh = new SphereMesh { Radius = 0.08f, Height = 0.16f, RadialSegments = 10, Rings = 6 };
        var agedBracketMat = CreatePbrMaterial("pbr_bronze", new Color(0.76f, 0.62f, 0.34f), metallic: 0.62f, roughness: 0.44f, normalScale: 0.55f, uvScale: 0.50f, specular: 0.30f);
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
                    Mesh = CreateBeveledBoxMesh(new Vector3(0.70f, 0.70f, depth + 0.10f), 0.09f),
                    MaterialOverride = agedBracketMat,
                    Position = new Vector3(bx, by, wallMidZ)
                });
                boxRoot.AddChild(new MeshInstance3D
                {
                    Mesh = CreateBeveledBoxMesh(new Vector3(0.52f, 0.52f, depth + 0.18f), 0.06f),
                    MaterialOverride = bronzeMat,
                    Position = new Vector3(bx - sx * 0.06f, by - sy * 0.06f, wallMidZ)
                });
                boxRoot.AddChild(new MeshInstance3D
                {
                    Mesh = rivetMesh,
                    MaterialOverride = bronzeMat,
                    Position = new Vector3(bx - sx * 0.18f, by - sy * 0.18f, topZ + 0.08f)
                });
            }
        }

        // Unified smooth patinated antique-brass for BOTH upper clasp AND lower keyhole escutcheon & ring-pull (glare-free patina in 05!)
        var polishedBrassMat = CreatePbrMaterial("pbr_bronze", new Color(0.74f, 0.60f, 0.34f), metallic: 0.58f, roughness: 0.48f, normalScale: 0.10f, uvScale: 0.24f, specular: 0.22f);
        var darkBrassBezelMat = CreatePbrMaterial("pbr_bronze", new Color(0.46f, 0.36f, 0.20f), metallic: 0.62f, roughness: 0.50f, normalScale: 0.10f, uvScale: 0.24f, specular: 0.20f);
        // Sculpted front & back riveted antique-brass clasp latches aligned with the box geometric center seam (X = 5.55)
        var frontWallY = centerY - boxH * 0.5f - wallThick;
        var frontClaspPos = new Vector3(5.55f, centerY - boxH * 0.5f - wallThick * 0.72f, topZ - 0.35f);
        boxRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(1.25f, 0.42f, 0.72f), 0.09f),
            MaterialOverride = polishedBrassMat,
            Position = frontClaspPos
        });
        // Carved center groove + 4 domed brass rivets on front clasp plate (eliminates flat untextured rectangle!)
        var claspGrooveMat = new StandardMaterial3D { AlbedoColor = new Color(0.06f, 0.04f, 0.03f), Roughness = 0.85f };
        boxRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.16f, 0.46f, 0.44f) },
            MaterialOverride = claspGrooveMat,
            Position = frontClaspPos + new Vector3(0f, -0.04f, 0f)
        });
        float[] rvx = [-0.42f, 0.42f];
        float[] rvz = [-0.20f, 0.20f];
        foreach (var rx in rvx)
        {
            foreach (var rz in rvz)
            {
                boxRoot.AddChild(new MeshInstance3D
                {
                    Mesh = rivetMesh,
                    MaterialOverride = polishedBrassMat,
                    Position = frontClaspPos + new Vector3(rx, -0.22f, rz),
                    Scale = Vector3.One * 0.65f
                });
            }
        }
        boxRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(1.25f, 0.42f, 0.72f), 0.08f),
            MaterialOverride = polishedBrassMat,
            Position = new Vector3(5.55f, centerY + boxH * 0.5f + wallThick * 0.72f, topZ - 0.35f)
        });

        // AAA Front Collector's Chest Relief Molding, Gilded Keyhole Escutcheon & Ring-Pull (exact symmetry around centerX = 5.55!)
        var frontPanelCenters = new[] { -0.10f, 11.20f };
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
            // Fine inlaid antique-bronze 4-sided cathedral trim frame around each carved relief panel + corner studs & bail-ring pull!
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
            foreach (var sx in new[] { -1f, 1f })
            {
                boxRoot.AddChild(new MeshInstance3D
                {
                    Mesh = CreateBeveledBoxMesh(new Vector3(0.12f, 0.10f, 2.48f), 0.02f),
                    MaterialOverride = bronzeMat,
                    Position = new Vector3(px + sx * 4.26f, frontWallY - 0.10f, wallMidZ)
                });
                foreach (var sz in new[] { -1f, 1f })
                {
                    boxRoot.AddChild(new MeshInstance3D
                    {
                        Mesh = rivetMesh,
                        MaterialOverride = polishedBrassMat,
                        Position = new Vector3(px + sx * 3.85f, frontWallY - 0.15f, wallMidZ + sz * 0.90f),
                        Scale = Vector3.One * 0.55f
                    });
                }
            }
            // Decorative centered scalloped bronze diamond rosette + cast-brass pendant bail ring-pull!
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(0.58f, 0.16f, 0.58f), 0.04f),
                MaterialOverride = polishedBrassMat,
                Position = new Vector3(px, frontWallY - 0.12f, wallMidZ + 0.06f),
                RotationDegrees = new Vector3(0f, 45f, 0f)
            });
            boxRoot.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.11f, Height = 0.22f, RadialSegments = 10, Rings = 6 },
                MaterialOverride = darkBrassBezelMat,
                Position = new Vector3(px, frontWallY - 0.20f, wallMidZ + 0.06f)
            });
            boxRoot.AddChild(new MeshInstance3D
            {
                Name = $"FrontPanelBailPull_{px:F1}",
                Mesh = new TorusMesh { InnerRadius = 0.24f, OuterRadius = 0.32f, Rings = 20, RingSegments = 8 },
                MaterialOverride = polishedBrassMat,
                Position = new Vector3(px, frontWallY - 0.25f, wallMidZ - 0.20f),
                RotationDegrees = new Vector3(10f, 0f, 0f)
            });
        }

        // Sculpted Gothic burnished-brass front keyhole escutcheon plate + flush beveled diamond finials (ZERO pure-white overhead glare in 05!)
        var keyholeMat = new StandardMaterial3D { AlbedoColor = new Color(0.02f, 0.02f, 0.03f), Roughness = 0.95f };
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "FrontLockEscutcheonCrestTop",
            Mesh = CreateBeveledBoxMesh(new Vector3(0.44f, 0.14f, 0.44f), 0.03f),
            MaterialOverride = darkBrassBezelMat,
            Position = new Vector3(5.55f, frontWallY - 0.09f, wallMidZ + 1.18f),
            RotationDegrees = new Vector3(0f, 45f, 0f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "FrontLockEscutcheonCrestBottom",
            Mesh = CreateBeveledBoxMesh(new Vector3(0.36f, 0.14f, 0.36f), 0.03f),
            MaterialOverride = darkBrassBezelMat,
            Position = new Vector3(5.55f, frontWallY - 0.09f, wallMidZ - 0.84f),
            RotationDegrees = new Vector3(0f, 45f, 0f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "FrontLockEscutcheonOuter",
            Mesh = CreateBeveledBoxMesh(new Vector3(1.56f, 0.14f, 2.04f), 0.05f),
            MaterialOverride = darkBrassBezelMat,
            Position = new Vector3(5.55f, frontWallY - 0.07f, wallMidZ + 0.18f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "FrontLockEscutcheon",
            Mesh = CreateBeveledBoxMesh(new Vector3(1.36f, 0.18f, 1.84f), 0.05f),
            MaterialOverride = polishedBrassMat,
            Position = new Vector3(5.55f, frontWallY - 0.10f, wallMidZ + 0.18f)
        });
        // Stepped recessed inner filigree bezel & 4 corner rivets giving horological detail to the foreground lock plate in 05!
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "FrontLockEscutcheonInnerRecess",
            Mesh = CreateBeveledBoxMesh(new Vector3(1.04f, 0.12f, 1.50f), 0.025f),
            MaterialOverride = darkBrassBezelMat,
            Position = new Vector3(5.55f, frontWallY - 0.15f, wallMidZ + 0.18f)
        });
        foreach (var lrx in new[] { -0.56f, 0.56f })
        {
            foreach (var lrz in new[] { -0.78f, 0.78f })
            {
                boxRoot.AddChild(new MeshInstance3D
                {
                    Mesh = rivetMesh,
                    MaterialOverride = polishedBrassMat,
                    Position = new Vector3(5.55f + lrx, frontWallY - 0.19f, wallMidZ + 0.18f + lrz),
                    Scale = Vector3.One * 0.52f
                });
            }
        }
        boxRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 0.14f, RadialSegments = 12 },
            MaterialOverride = keyholeMat,
            Position = new Vector3(5.55f, frontWallY - 0.17f, wallMidZ + 0.45f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.11f, 0.14f, 0.42f) },
            MaterialOverride = keyholeMat,
            Position = new Vector3(5.55f, frontWallY - 0.17f, wallMidZ + 0.18f)
        });
        boxRoot.AddChild(new MeshInstance3D
        {
            Name = "FrontLockRingPull",
            Mesh = new TorusMesh { InnerRadius = 0.28f, OuterRadius = 0.38f, Rings = 22, RingSegments = 10 },
            MaterialOverride = polishedBrassMat,
            Position = new Vector3(5.55f, frontWallY - 0.25f, wallMidZ - 0.46f),
            RotationDegrees = new Vector3(8f, 0f, 0f)
        });

        // Four recessed antique-bronze bun feet tucked neatly beneath the plinth corners (NO flat bright discs sticking out!)
        foreach (var sx in cxSigns)
        {
            foreach (var sy in cySigns)
            {
                boxRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.44f, BottomRadius = 0.34f, Height = 0.22f, RadialSegments = 16 },
                    MaterialOverride = plinthMat,
                    Position = new Vector3(
                        centerX + sx * (boxW * 0.5f + 0.05f),
                        centerY + sy * (boxH * 0.5f + 0.05f),
                        floorZ - 0.16f),
                    RotationDegrees = new Vector3(90f, 0f, 0f)
                });
            }
        }

        // Ornate riveted antique-brass Gothic strap hinges (barrel knuckles + mortised wood-rim strap leaf plates + domed rivets)
        // AND matching interior open-door cabinet pivot barrels visible cleanly along BOTH open door seams (x≈245 & x≈1355) in 08!
        var agedHingeMat = CreatePbrMaterial("pbr_bronze", new Color(0.74f, 0.60f, 0.32f), metallic: 0.58f, roughness: 0.56f, normalScale: 0.36f, uvScale: 0.52f, specular: 0.16f);
        var hingeGrooveMat = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.10f, 0.06f), Metallic = 0.55f, Roughness = 0.62f };
        var hingeRivetMesh = new SphereMesh { Radius = 0.052f, Height = 0.104f, RadialSegments = 8, Rings = 5 };
        float[] hingeYs = [-3.2f, 3.2f];
        foreach (var hy in hingeYs)
        {
            foreach (var side in new[] { -1f, 1f })
            {
                var isLeft = side < 0f;
                var bx = isLeft ? -5.78f : 16.88f;
                var hRoot = new Node3D
                {
                    Name = $"{(isLeft ? "Left" : "Right")}BrassHinge_{hy:F0}",
                    Position = new Vector3(bx, hy, -0.22f)
                };
                boxRoot.AddChild(hRoot);
                // Main sculpted knuckle cylinder + twin decorative end-cap finials + 3 dark knuckle joint rings
                hRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.185f, BottomRadius = 0.185f, Height = 1.48f, RadialSegments = 14 },
                    MaterialOverride = agedHingeMat
                });
                foreach (var ky in new[] { -0.42f, 0f, 0.42f })
                {
                    hRoot.AddChild(new MeshInstance3D
                    {
                        Mesh = new TorusMesh { InnerRadius = 0.165f, OuterRadius = 0.205f, Rings = 16, RingSegments = 6 },
                        MaterialOverride = hingeGrooveMat,
                        Position = new Vector3(0f, ky, 0f)
                    });
                }
                foreach (var fy in new[] { -0.78f, 0.78f })
                {
                    hRoot.AddChild(new MeshInstance3D
                    {
                        Mesh = new SphereMesh { Radius = 0.155f, Height = 0.26f, RadialSegments = 10, Rings = 6 },
                        MaterialOverride = agedHingeMat,
                        Position = new Vector3(0f, fy, 0f)
                    });
                }
                // Riveted horizontal brass strap leaf plate anchoring the barrel onto the mahogany top deck rim (05 & 06!)
                var inward = isLeft ? 1f : -1f;
                hRoot.AddChild(new MeshInstance3D
                {
                    Mesh = CreateBeveledBoxMesh(new Vector3(0.58f, 1.32f, 0.08f), 0.018f),
                    MaterialOverride = agedHingeMat,
                    Position = new Vector3(inward * 0.34f, 0f, -0.10f)
                });
                foreach (var ry in new[] { -0.44f, 0.44f })
                {
                    hRoot.AddChild(new MeshInstance3D
                    {
                        Mesh = hingeRivetMesh,
                        MaterialOverride = agedHingeMat,
                        Position = new Vector3(inward * 0.46f, ry, -0.05f)
                    });
                }
                // Interior vertical brass cabinet hinge knuckle & jamb leaf mounted cleanly on the open box corner stile (visible in 08!)
                var jambX = isLeft ? -5.84f : 16.94f;
                boxRoot.AddChild(new MeshInstance3D
                {
                    Name = $"{(isLeft ? "Left" : "Right")}OpenCabinetHinge_{hy:F0}",
                    Mesh = new CylinderMesh { TopRadius = 0.17f, BottomRadius = 0.17f, Height = 1.44f, RadialSegments = 14 },
                    MaterialOverride = agedHingeMat,
                    Position = new Vector3(jambX, hy, topZ + 0.04f)
                });
                boxRoot.AddChild(new MeshInstance3D
                {
                    Name = $"{(isLeft ? "Left" : "Right")}OpenCabinetHingeLeaf_{hy:F0}",
                    Mesh = CreateBeveledBoxMesh(new Vector3(0.10f, 1.38f, 0.56f), 0.018f),
                    MaterialOverride = agedHingeMat,
                    Position = new Vector3(jambX + inward * 0.20f, hy, topZ - 0.30f)
                });
            }
        }

        // 6. Soft recessed interior cabinet bounce light + warm lower-shelf brass lip bounce (harmonizes Rows 3-4 velvet alcoves with stocked cards!)
        var interiorLight = new OmniLight3D
        {
            Name = "BoxInteriorLight",
            Position = new Vector3(centerX, centerY + 0.4f, 4.1f),
            LightColor = new Color(1.0f, 0.82f, 0.54f),
            LightEnergy = 0f,
            LightIndirectEnergy = 1.45f,
            OmniRange = 26.0f,
            OmniAttenuation = 1.25f
        };
        boxRoot.AddChild(interiorLight);
        float[] lowerBounceXs = [1.8f, 10.6f];
        for (var bi = 0; bi < lowerBounceXs.Length; bi++)
        {
            boxRoot.AddChild(new OmniLight3D
            {
                Name = $"ShopLowerBounce_{bi}",
                Position = new Vector3(lowerBounceXs[bi], centerY - 2.35f, floorZ + 2.25f),
                LightColor = new Color(1.0f, 0.78f, 0.44f),
                LightEnergy = 0f,
                LightIndirectEnergy = 1.25f,
                OmniRange = 14.5f,
                OmniAttenuation = 1.35f
            });
        }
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

        // Wide Gothic bay-window surround shifted generously outward so desk edges stay softly shaded with ZERO hard blue polygon cuts!
        AddShadowBar("WinWallLeft", new Vector3(14f, 44f, 0.35f), new Vector3(-28.5f, 0f, 0f), Vector3.Zero);
        AddShadowBar("WinWallRight", new Vector3(14f, 44f, 0.35f), new Vector3(28.5f, 0f, 0f), Vector3.Zero);
        AddShadowBar("WinWallTop", new Vector3(64f, 11f, 0.35f), new Vector3(0f, 18.5f, 0f), Vector3.Zero);
        AddShadowBar("WinWallBottom", new Vector3(64f, 11f, 0.35f), new Vector3(0f, -18.5f, 0f), Vector3.Zero);

        // Slender Gothic cathedral mullions + pointed-arch corner tracery framing the outer slate desk margins
        // (keeps the velvet tabletop in 01-03 AND all 64 Match-3 gems in 06 100% free of diagonal shadow seams!)
        AddShadowBar("WinMullionLeft", new Vector3(0.28f, 24f, 0.22f), new Vector3(-15.4f, 0f, 0f), Vector3.Zero);
        AddShadowBar("WinMullionRight", new Vector3(0.28f, 24f, 0.22f), new Vector3(14.8f, 0f, 0f), Vector3.Zero);
        AddShadowBar("WinTransomTop", new Vector3(36f, 0.26f, 0.22f), new Vector3(0f, 11.4f, 0f), Vector3.Zero);
        AddShadowBar("WinTransomBottom", new Vector3(36f, 0.24f, 0.22f), new Vector3(0f, -11.4f, 0f), Vector3.Zero);
        AddShadowBar("WinArchL", new Vector3(0.42f, 11.5f, 0.22f), new Vector3(-16.8f, 10.6f, 0f), new Vector3(0f, 0f, -34f));
        AddShadowBar("WinArchR", new Vector3(0.42f, 11.5f, 0.22f), new Vector3(16.8f, 10.6f, 0f), new Vector3(0f, 0f, 34f));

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

        // 14 ultra-soft feathered moonlit dust motes drifting lazily around the desk margins (ZERO harsh 1px white specks!)
        var motes = new List<MoonMote>(14);
        var moteMesh = new QuadMesh { Size = new Vector2(0.22f, 0.22f) };
        var moteMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialGlowTexture(),
            AlbedoColor = new Color(0.74f, 0.86f, 1.0f, 0.22f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var rng = new Random(778899);
        for (var i = 0; i < 14; i++)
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

        var deskPropShadowMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialGlowTexture(),
            AlbedoColor = new Color(0.006f, 0.004f, 0.010f, 0.26f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };

        void AddDeskPropShadow(Node3D parent, float width, float height, float localZ = 0.014f, float ox = 0.10f, float oy = -0.10f)
        {
            parent.AddChild(new MeshInstance3D
            {
                Name = "PropContactShadow",
                Mesh = new QuadMesh { Size = new Vector2(width, height) },
                MaterialOverride = deskPropShadowMat,
                Position = new Vector3(ox, oy, localZ),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        var waxMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.56f, 0.46f, 0.32f),
            Roughness = 0.90f,
            Metallic = 0.0f,
            MetallicSpecular = 0.06f
        };
        var wickMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.08f, 0.06f, 0.05f),
            Roughness = 0.95f
        };
        // Crisp luminous teardrop candle flame (oriented vertically along +Z matching wall sconces in 01-04 without overhead glare in 06!)
        var flameCoreMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.94f, 0.64f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.84f, 0.36f),
            EmissionEnergyMultiplier = 2.65f
        };
        var flameOuterMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.50f, 0.10f, 0.62f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var flameHaloMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialGlowTexture(),
            AlbedoColor = new Color(1.0f, 0.56f, 0.14f, 0.36f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var candleDeskPoolMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialGlowTexture(),
            AlbedoColor = new Color(1.0f, 0.46f, 0.12f, 0.18f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        // Burnished aged-patina bronze specifically for the chamberstick saucer (ZERO flat-white specular blowout under flame light!)
        var candleSaucerMat = CreatePbrMaterial("pbr_bronze", new Color(0.54f, 0.40f, 0.20f), metallic: 0.32f, roughness: 0.72f, normalScale: 0.50f, uvScale: 0.55f, specular: 0.14f);
        var silverMat = CreatePbrMaterial("pbr_bronze", new Color(0.68f, 0.66f, 0.64f), metallic: 0.62f, roughness: 0.44f, normalScale: 0.42f, uvScale: 1.4f, specular: 0.34f);
        var coinGoldMat = CreatePbrMaterial("pbr_bronze", new Color(0.92f, 0.72f, 0.34f), metallic: 0.68f, roughness: 0.40f, normalScale: 0.55f, uvScale: 1.4f, specular: 0.36f);
        var coinRecessMat = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.20f, 0.10f), Metallic = 0.45f, Roughness = 0.62f };
        var glassMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.42f, 0.46f, 0.54f, 0.32f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Metallic = 0.10f,
            Roughness = 0.14f,
            ClearcoatEnabled = true,
            Clearcoat = 0.80f
        };
        // Deep dark smoked-glass & oxblood-garnet elixir liquid (ZERO bubblegum-pink plastic glow in 06!)
        var bloodLiquidMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.24f, 0.012f, 0.022f),
            Roughness = 0.18f,
            ClearcoatEnabled = true,
            Clearcoat = 0.85f,
            EmissionEnabled = true,
            Emission = new Color(0.32f, 0.018f, 0.028f),
            EmissionEnergyMultiplier = 0.24f
        };
        var corkMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.28f, 0.19f, 0.11f),
            Roughness = 0.96f
        };
        var agedPaperMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.46f, 0.39f, 0.30f),
            Roughness = 0.94f
        };
        var manuscriptTex = LoadSpriteTexture("prop_parchment_manuscript.png");
        var manuscriptBackMat = new StandardMaterial3D
        {
            AlbedoTexture = manuscriptTex,
            AlbedoColor = new Color(0.64f, 0.60f, 0.54f),
            Roughness = 0.94f,
            Metallic = 0.0f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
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

        // 1. LEFT-BOTTOM: Ornate Brass Chamberstick with Twin Dripping Wax Candles + warm orange tabletop bounce pool!
        var candlePos = new Vector3(-9.55f, -4.95f, deskTopZ);
        var candleRoot = new Node3D { Name = "DeskCandlestick", Position = candlePos };
        propsRoot.AddChild(candleRoot);
        AddDeskPropShadow(candleRoot, 2.7f, 2.7f, 0.012f);
        // Warm glowing orange pool cast onto the dark slate desk & adjacent box rim around the candelabra!
        candleRoot.AddChild(new MeshInstance3D
        {
            Name = "CandleDeskWarmPool",
            Mesh = new QuadMesh { Size = new Vector2(5.6f, 5.6f) },
            MaterialOverride = candleDeskPoolMat,
            Position = new Vector3(0.45f, 0.18f, 0.018f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        // Stepped aged-patina brass dish saucer + rim + thumb-ring handle (glare-free rich antique bronze!)
        candleRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.86f, BottomRadius = 0.72f, Height = 0.12f, RadialSegments = 24 },
            MaterialOverride = candleSaucerMat,
            Position = new Vector3(0f, 0f, 0.06f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        candleRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.76f, OuterRadius = 0.88f, Rings = 24, RingSegments = 10 },
            MaterialOverride = candleSaucerMat,
            Position = new Vector3(0f, 0f, 0.13f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        candleRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.22f, OuterRadius = 0.30f, Rings = 18, RingSegments = 8 },
            MaterialOverride = candleSaucerMat,
            Position = new Vector3(-0.96f, -0.35f, 0.24f),
            RotationDegrees = new Vector3(0f, 20f, 0f)
        });
        // Warm subsurface beeswax glow + stepped melted wax pools & organic tear drips
        waxMat.EmissionEnabled = true;
        waxMat.Emission = new Color(0.52f, 0.30f, 0.10f);
        waxMat.EmissionEnergyMultiplier = 0.22f;
        candleRoot.AddChild(new MeshInstance3D
        {
            Name = "DeskWaxPool",
            Mesh = new CylinderMesh { TopRadius = 0.56f, BottomRadius = 0.62f, Height = 0.08f, RadialSegments = 18 },
            MaterialOverride = waxMat,
            Position = new Vector3(0.05f, 0.02f, 0.14f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        var flameIndex = 0;
        void AddDrippingCandle(Vector2 offset, float radius, float height, bool lit)
        {
            candleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = radius * 0.90f, BottomRadius = radius * 1.04f, Height = height, RadialSegments = 16 },
                MaterialOverride = waxMat,
                Position = new Vector3(offset.X, offset.Y, 0.14f + height * 0.5f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            // Melted concave rim lip & 3 organic cascading wax tear drips sculpting a genuine Gothic pillar silhouette
            candleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = radius * 0.58f, OuterRadius = radius * 0.96f, Rings = 16, RingSegments = 8 },
                MaterialOverride = waxMat,
                Position = new Vector3(offset.X, offset.Y, 0.14f + height),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            candleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CapsuleMesh { Radius = radius * 0.26f, Height = height * 0.56f },
                MaterialOverride = waxMat,
                Position = new Vector3(offset.X + radius * 0.80f, offset.Y - radius * 0.25f, 0.14f + height * 0.66f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            candleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CapsuleMesh { Radius = radius * 0.22f, Height = height * 0.38f },
                MaterialOverride = waxMat,
                Position = new Vector3(offset.X - radius * 0.72f, offset.Y - radius * 0.42f, 0.14f + height * 0.74f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            candleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = radius * 0.28f, Height = radius * 0.42f, RadialSegments = 10, Rings = 6 },
                MaterialOverride = waxMat,
                Position = new Vector3(offset.X + radius * 0.35f, offset.Y - radius * 0.84f, 0.14f + height * 0.88f)
            });
            candleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.025f, Height = 0.18f, RadialSegments = 6 },
                MaterialOverride = wickMat,
                Position = new Vector3(offset.X, offset.Y, 0.14f + height + 0.09f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            if (lit)
            {
                // Upright (+Z) sculpted teardrop flame core + tapered tip + warm orange outer envelope + camera-facing halo (reads clearly in 01-06!)
                var flameRoot = new Node3D { Name = $"CandleFlameNode_{flameIndex++}", Position = new Vector3(offset.X, offset.Y, 0.14f + height + 0.30f) };
                candleRoot.AddChild(flameRoot);
                flameRoot.AddChild(new MeshInstance3D
                {
                    Name = "FlameCore",
                    Mesh = new SphereMesh { Radius = 0.062f, Height = 0.24f, RadialSegments = 10, Rings = 6 },
                    MaterialOverride = flameCoreMat,
                    RotationDegrees = new Vector3(90f, 0f, 0f)
                });
                flameRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.004f, BottomRadius = 0.058f, Height = 0.20f, RadialSegments = 10 },
                    MaterialOverride = flameCoreMat,
                    Position = new Vector3(0f, 0f, 0.11f),
                    RotationDegrees = new Vector3(90f, 0f, 0f)
                });
                flameRoot.AddChild(new MeshInstance3D
                {
                    Name = "FlameOuter",
                    Mesh = new CylinderMesh { TopRadius = 0.006f, BottomRadius = 0.092f, Height = 0.34f, RadialSegments = 12 },
                    MaterialOverride = flameOuterMat,
                    Position = new Vector3(0f, 0f, 0.08f),
                    RotationDegrees = new Vector3(90f, 0f, 0f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
                flameRoot.AddChild(new MeshInstance3D
                {
                    Name = "FlameHalo",
                    Mesh = new QuadMesh { Size = new Vector2(0.76f, 0.90f) },
                    MaterialOverride = flameHaloMat,
                    Position = new Vector3(0f, 0f, 0.08f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }
        }
        AddDrippingCandle(new Vector2(-0.10f, 0.08f), 0.25f, 1.15f, lit: true);
        AddDrippingCandle(new Vector2(0.32f, -0.20f), 0.20f, 0.62f, lit: true);
        candleRoot.AddChild(new OmniLight3D
        {
            Name = "DeskCandleLight",
            Position = new Vector3(0.18f, 0.04f, 1.62f),
            LightColor = new Color(1.0f, 0.54f, 0.16f),
            LightEnergy = 5.2f,
            LightIndirectEnergy = 1.45f,
            LightVolumetricFogEnergy = 1.25f,
            LightSize = 0.18f,
            OmniRange = 16.5f,
            OmniAttenuation = 1.85f,
            ShadowEnabled = true,
            ShadowBias = 0.03f,
            ShadowNormalBias = 0.95f,
            ShadowBlur = 1.55f
        });

        // Two hand-carved walnut & forged-steel Vampire-Hunter crossbow bolts tucked cleanly OUTSIDE the box corner footprint (ZERO clipping in 06!)
        var boltWoodMat = CreatePbrMaterial("pbr_walnut", new Color(0.56f, 0.42f, 0.32f), metallic: 0.0f, roughness: 0.84f, normalScale: 0.55f, uvScale: 0.60f, specular: 0.16f);
        var boltSteelMat = new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.60f, 0.66f), Metallic = 0.80f, Roughness = 0.34f };
        var boltFletchMat = new StandardMaterial3D { AlbedoColor = new Color(0.38f, 0.06f, 0.09f), Roughness = 0.90f };
        (Vector3 Pos, float Angle)[] bolts =
        [
            (new Vector3(-10.12f, -6.32f, deskTopZ + 0.07f), -36f),
            (new Vector3(-10.35f, -6.86f, deskTopZ + 0.07f), -22f)
        ];
        foreach (var (bPos, bAng) in bolts)
        {
            var bolt = new Node3D { Position = bPos, RotationDegrees = new Vector3(0f, 0f, bAng) };
            propsRoot.AddChild(bolt);
            AddDeskPropShadow(bolt, 2.45f, 0.50f, -0.055f, 0.04f, -0.04f);
            bolt.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.036f, BottomRadius = 0.040f, Height = 1.98f, RadialSegments = 8 },
                MaterialOverride = boltWoodMat,
                RotationDegrees = new Vector3(0f, 0f, 90f)
            });
            bolt.AddChild(new MeshInstance3D
            {
                Mesh = new PrismMesh { Size = new Vector3(0.15f, 0.32f, 0.05f) },
                MaterialOverride = boltSteelMat,
                Position = new Vector3(1.06f, 0f, 0f),
                RotationDegrees = new Vector3(0f, 0f, -90f)
            });
            bolt.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.42f, 0.19f, 0.025f) },
                MaterialOverride = boltFletchMat,
                Position = new Vector3(-0.78f, 0f, 0.02f)
            });
        }

        // 2. LEFT FLANK: Aged Bestiary Map Chart + Forged Silver Vampire-Hunter Dagger + Antique Brass Loupe
        //    Permanently staged on the open left slate flank (-11.45, -1.55) so it is VISIBLY PRESENT & CONTINUOUS
        //    across ALL SIX tabletop views (01 -> 02 -> 03 -> 04 -> 05 -> 06) with ZERO pop-in & ZERO box/shroud clipping!
        var notesRoot = new Node3D { Name = "DeskParchments", Position = new Vector3(-11.45f, -1.20f, deskTopZ), Scale = Vector3.One * 0.86f };
        propsRoot.AddChild(notesRoot);
        AddDeskPropShadow(notesRoot, 3.8f, 4.4f, 0.010f);
        var chartMat = new StandardMaterial3D
        {
            AlbedoTexture = manuscriptTex,
            AlbedoColor = new Color(0.66f, 0.59f, 0.49f),
            Roughness = 0.94f,
            Metallic = 0.0f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        var backPage = new Node3D { Position = new Vector3(-0.18f, 0.16f, 0.03f), RotationDegrees = new Vector3(0f, 0f, 11f) };
        notesRoot.AddChild(backPage);
        backPage.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.26f, 3.00f, 0.035f) },
            MaterialOverride = agedPaperMat
        });
        backPage.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.24f, 2.98f) },
            MaterialOverride = manuscriptBackMat,
            Position = new Vector3(0f, 0f, 0.021f),
            RotationDegrees = new Vector3(0f, 0f, 180f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        var heroPage = new Node3D { Position = new Vector3(0.14f, -0.10f, 0.072f), RotationDegrees = new Vector3(0f, 0f, -5f) };
        notesRoot.AddChild(heroPage);
        heroPage.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.28f, 3.04f, 0.035f) },
            MaterialOverride = agedPaperMat
        });
        heroPage.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.26f, 3.02f) },
            MaterialOverride = chartMat,
            Position = new Vector3(0f, 0f, 0.022f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // Sculpted Forged-Silver Vampire-Hunter Dagger resting diagonally across the chart (pointing UP-LEFT away from box -> ZERO clipping!)
        var daggerRoot = new Node3D
        {
            Name = "DeskSilverDagger",
            Position = new Vector3(-0.08f, -0.45f, 0.14f),
            RotationDegrees = new Vector3(0f, 0f, 32f)
        };
        notesRoot.AddChild(daggerRoot);
        AddDeskPropShadow(daggerRoot, 0.72f, 2.85f, -0.04f);
        var daggerBladeMat = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.80f, 0.86f), Metallic = 0.88f, Roughness = 0.24f };
        var daggerGripMat = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.06f, 0.08f), Roughness = 0.86f };
        // Tapered silver blade pointing +Y (up-left after +32 deg Z rotation) with dark recessed blood-fuller groove!
        daggerRoot.AddChild(new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(0.24f, 1.56f, 0.045f) },
            MaterialOverride = daggerBladeMat,
            Position = new Vector3(0f, 0.62f, 0.04f)
        });
        daggerRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.038f, 0.86f, 0.02f) },
            MaterialOverride = coinRecessMat,
            Position = new Vector3(0f, 0.34f, 0.062f)
        });
        // Ornate Gothic cruciform brass crossguard + twin curved quillon finials
        daggerRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.78f, 0.14f, 0.11f), 0.025f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, -0.18f, 0.05f)
        });
        foreach (var qx in new[] { -0.42f, 0.42f })
        {
            daggerRoot.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.075f, Height = 0.15f, RadialSegments = 10, Rings = 6 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(qx, -0.18f, 0.05f)
            });
        }
        // Wrapped crimson-leather hilt with 4 raised antique-brass wire cord bands & faceted brass pommel
        daggerRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.075f, BottomRadius = 0.085f, Height = 0.64f, RadialSegments = 12 },
            MaterialOverride = daggerGripMat,
            Position = new Vector3(0f, -0.56f, 0.05f)
        });
        for (var gw = 0; gw < 4; gw++)
        {
            daggerRoot.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.072f, OuterRadius = 0.092f, Rings = 12, RingSegments = 6 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(0f, -0.34f - gw * 0.14f, 0.05f)
            });
        }
        daggerRoot.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.12f, Height = 0.22f, RadialSegments = 12, Rings = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, -0.92f, 0.05f)
        });

        // Antique brass magnifying loupe tucked cleanly at bottom-left corner of bestiary chart (visible from 01 onward, clear of candle & left edge!)
        var loupeRoot = new Node3D { Name = "DeskBrassLoupe", Position = new Vector3(-0.42f, -1.65f, 0.0f), RotationDegrees = new Vector3(0f, 0f, -22f) };
        notesRoot.AddChild(loupeRoot);
        AddDeskPropShadow(loupeRoot, 1.35f, 1.35f, 0.012f);
        loupeRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.44f, OuterRadius = 0.56f, Rings = 24, RingSegments = 10 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.10f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        loupeRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.44f, BottomRadius = 0.44f, Height = 0.04f, RadialSegments = 20 },
            MaterialOverride = glassMat,
            Position = new Vector3(0f, 0f, 0.10f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        // Brass neck ferrule collar & end-cap on the turned walnut loupe handle
        loupeRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.095f, BottomRadius = 0.088f, Height = 0.18f, RadialSegments = 12 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, -0.58f, 0.10f)
        });
        loupeRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.065f, BottomRadius = 0.08f, Height = 0.86f, RadialSegments = 10 },
            MaterialOverride = boltWoodMat,
            Position = new Vector3(0f, -0.92f, 0.10f)
        });
        loupeRoot.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.085f, Height = 0.16f, RadialSegments = 10, Rings = 6 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, -1.36f, 0.10f)
        });

        // 3. RIGHT FLANK: Distinct Moonlit Sapphire-Indigo Silver-Bound Hunter's Field Ledger
        //    Positioned at (+22.15, -0.95) so its silver cross emblem & indigo cover read clearly in 01-03 (NO unreadable dark stub!)
        //    AND stays 100% uncropped inside the right viewport edge in 06!
        var ledgerCoverMat = CreatePbrMaterial("pbr_velvet", new Color(0.24f, 0.30f, 0.46f), metallic: 0.06f, roughness: 0.74f, normalScale: 0.45f, uvScale: 0.42f, specular: 0.20f);
        ledgerCoverMat.EmissionEnabled = true;
        ledgerCoverMat.Emission = new Color(0.06f, 0.08f, 0.14f);
        ledgerCoverMat.EmissionEnergyMultiplier = 0.24f;
        var ledgerSilverMat = CreatePbrMaterial("pbr_bronze", new Color(0.82f, 0.86f, 0.92f), metallic: 0.78f, roughness: 0.30f, normalScale: 0.28f, uvScale: 0.70f, specular: 0.46f);
        ledgerSilverMat.EmissionEnabled = true;
        ledgerSilverMat.Emission = new Color(0.24f, 0.28f, 0.36f);
        ledgerSilverMat.EmissionEnergyMultiplier = 0.18f;
        var bookRoot = new Node3D
        {
            Name = "DeskGrimoire",
            Position = new Vector3(22.72f, -0.95f, deskTopZ + 0.22f),
            RotationDegrees = new Vector3(0f, 0f, -10f),
            Scale = Vector3.One * 0.75f
        };
        propsRoot.AddChild(bookRoot);
        AddDeskPropShadow(bookRoot, 4.4f, 5.2f, -0.245f);
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(3.04f, 3.96f, 0.50f), 0.05f),
            MaterialOverride = ledgerCoverMat
        });
        // Recessed silver-framed inner cover inlay & Hunter Guild silver cross medallion (clearly a silver-bound ledger, NOT a duplicate grimoire!)
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(2.44f, 3.36f, 0.03f), 0.01f),
            MaterialOverride = ledgerSilverMat,
            Position = new Vector3(0.06f, 0f, 0.252f)
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(2.26f, 3.18f, 0.036f), 0.01f),
            MaterialOverride = ledgerCoverMat,
            Position = new Vector3(0.06f, 0f, 0.255f)
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.52f, OuterRadius = 0.62f, Rings = 24, RingSegments = 8 },
            MaterialOverride = ledgerSilverMat,
            Position = new Vector3(0.06f, 0.12f, 0.275f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.14f, 1.38f, 0.05f), 0.015f),
            MaterialOverride = ledgerSilverMat,
            Position = new Vector3(0.06f, 0.12f, 0.28f)
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.96f, 0.14f, 0.05f), 0.015f),
            MaterialOverride = ledgerSilverMat,
            Position = new Vector3(0.06f, 0.34f, 0.28f)
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.84f, 3.74f, 0.36f) },
            MaterialOverride = agedPaperMat,
            Position = new Vector3(0.09f, 0f, 0f)
        });
        // 5 raised silver spine ribs + twin silver clasps (lit naturally by KeyLight, WindowMoonSpotLight & Indoor ReflectionProbe!)
        for (var r = -2; r <= 2; r++)
        {
            bookRoot.AddChild(new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(new Vector3(0.20f, 0.13f, 0.54f), 0.025f),
                MaterialOverride = ledgerSilverMat,
                Position = new Vector3(-1.46f, r * 0.74f, 0.01f)
            });
        }
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.48f, 0.30f, 0.54f), 0.035f),
            MaterialOverride = ledgerSilverMat,
            Position = new Vector3(1.38f, 0.86f, 0.02f)
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.48f, 0.30f, 0.54f), 0.035f),
            MaterialOverride = ledgerSilverMat,
            Position = new Vector3(1.38f, -0.86f, 0.02f)
        });
        // Snugly tucked midnight-blue ribbon bookmark with silver charm
        var navyRibbonMat = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.24f, 0.42f), Roughness = 0.86f };
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.15f, 0.38f, 0.025f) },
            MaterialOverride = navyRibbonMat,
            Position = new Vector3(0.18f, -1.94f, -0.22f),
            RotationDegrees = new Vector3(0f, 0f, 4f)
        });
        bookRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.18f, 0.18f, 0.045f), 0.02f),
            MaterialOverride = ledgerSilverMat,
            Position = new Vector3(0.16f, -2.16f, -0.21f),
            RotationDegrees = new Vector3(0f, 0f, 49f)
        });

        // Sculpted Antique Smoked-Garnet Gothic Elixir Phial resting cleanly with wide slate clearance between right ledger & compass across 01-06!
        var vialRoot = new Node3D { Name = "DeskBloodVial", Position = new Vector3(22.64f, -3.96f, deskTopZ), Scale = Vector3.One * 0.84f };
        propsRoot.AddChild(vialRoot);
        AddDeskPropShadow(vialRoot, 2.25f, 1.55f, 0.012f);
        var vialBody = new Node3D
        {
            Position = new Vector3(0f, 0f, 0.40f),
            RotationDegrees = new Vector3(78f, 0f, -34f)
        };
        vialRoot.AddChild(vialBody);
        vialBody.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.34f, BottomRadius = 0.40f, Height = 0.12f, RadialSegments = 16 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, -0.44f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        vialBody.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.33f, BottomRadius = 0.38f, Height = 0.76f, RadialSegments = 8 },
            MaterialOverride = glassMat,
            Position = new Vector3(0f, 0f, 0.0f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        vialBody.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.32f, Height = 0.56f, RadialSegments = 8 },
            MaterialOverride = bloodLiquidMat,
            Position = new Vector3(0f, 0f, -0.06f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        // Ornate antique-bronze filigree belly strap anchoring the glass phial into the dark-gothic aesthetic!
        vialBody.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.31f, OuterRadius = 0.38f, Rings = 16, RingSegments = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.08f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        vialBody.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.17f, BottomRadius = 0.23f, Height = 0.28f, RadialSegments = 12 },
            MaterialOverride = glassMat,
            Position = new Vector3(0f, 0f, 0.48f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        vialBody.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.17f, OuterRadius = 0.26f, Rings = 16, RingSegments = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.54f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        vialBody.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.15f, BottomRadius = 0.17f, Height = 0.24f, RadialSegments = 10 },
            MaterialOverride = corkMat,
            Position = new Vector3(0f, 0f, 0.72f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        vialRoot.AddChild(new OmniLight3D
        {
            Name = "BloodVialCausticLight",
            Position = new Vector3(0f, 0f, 0.72f),
            LightColor = new Color(0.82f, 0.10f, 0.14f),
            LightEnergy = 0.30f,
            OmniRange = 3.0f,
            OmniAttenuation = 1.6f
        });

        // 4. RIGHT-BOTTOM: Open Antique Brass Astrolabe Pocket Compass (cleanly separated from elixir phial across 01-06!)
        var compassRoot = new Node3D { Name = "DeskAstrolabeCompass", Position = new Vector3(21.75f, -5.50f, deskTopZ) };
        propsRoot.AddChild(compassRoot);
        AddDeskPropShadow(compassRoot, 3.0f, 3.0f, 0.012f);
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

        // Hammered & stamped antique gold & pewter-silver hunter coins with dark drop-shadows & engraved inner relief rings!
        (Vector3 Pos, bool Silver)[] coins =
        [
            (new Vector3(-1.05f, 0.86f, 0.04f), false),
            (new Vector3(-1.03f, 0.88f, 0.11f), false),
            (new Vector3(-1.07f, 0.84f, 0.18f), true),
            (new Vector3(-0.78f, 1.32f, 0.04f), true),
            (new Vector3(-1.02f, -0.62f, 0.04f), false),
            (new Vector3(-0.46f, -1.25f, 0.04f), false),
            (new Vector3(0.48f, -1.24f, 0.04f), true)
        ];
        foreach (var (cPos, isSilver) in coins)
        {
            var cMat = isSilver ? silverMat : coinGoldMat;
            if (cPos.Z < 0.08f)
                AddDeskPropShadow(compassRoot, 0.72f, 0.72f, 0.014f, cPos.X + 0.04f, cPos.Y - 0.04f);
            compassRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.24f, BottomRadius = 0.24f, Height = 0.065f, RadialSegments = 16 },
                MaterialOverride = cMat,
                Position = cPos,
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            compassRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.15f, BottomRadius = 0.15f, Height = 0.015f, RadialSegments = 14 },
                MaterialOverride = coinRecessMat,
                Position = cPos + new Vector3(0f, 0f, 0.030f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            compassRoot.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.16f, OuterRadius = 0.23f, Rings = 16, RingSegments = 6 },
                MaterialOverride = cMat,
                Position = cPos + new Vector3(0f, 0f, 0.036f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            compassRoot.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(0.11f, 0.11f, 0.018f) },
                MaterialOverride = cMat,
                Position = cPos + new Vector3(0f, 0f, 0.038f),
                RotationDegrees = new Vector3(0f, 0f, 45f)
            });
        }
    }

    private static Shader? _sanctumRuneShader;
    private static Shader? _brazierFireShader;

    private static ShaderMaterial CreateSanctumRuneShaderMaterial()
    {
        _sanctumRuneShader ??= new Shader
        {
            Code = """
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_disabled, unshaded;

uniform float u_time = 0.0;
uniform float u_critical : hint_range(0.0, 1.0) = 0.0;
uniform float u_eclipse : hint_range(0.0, 1.0) = 0.0;
uniform float u_combo_boost : hint_range(0.0, 1.0) = 0.0;

void fragment() {
    vec2 p = (UV - vec2(0.5)) * 2.0;
    float r = length(p);
    if (r > 0.99 || r < 0.56) {
        discard;
    }

    float ang = atan(p.y, p.x);

    // Double hairline antique-gold concentric engraved ward rings
    float outer_ring = exp(-pow((r - 0.875) / 0.011, 2.0));
    float mid_ring = exp(-pow((r - 0.775) / 0.010, 2.0));
    float inner_ring = exp(-pow((r - 0.675) / 0.009, 2.0));

    // Slowly clockwise-rotating 16 astronomical rune ticks & 8 diamond cardinal nodes between outer & mid rings
    float rot_cw = ang + u_time * 0.18;
    float band_outer = smoothstep(0.785, 0.800, r) * (1.0 - smoothstep(0.855, 0.870, r));
    float tick_wave = pow(max(0.0, cos(rot_cw * 16.0)), 18.0);
    float cardinal_wave = pow(max(0.0, cos(rot_cw * 8.0)), 28.0) * exp(-pow((r - 0.825) / 0.024, 2.0));

    // Slowly counter-rotating delicate 8-point Gothic astrolabe star notches along the inner ward band
    float rot_ccw = ang - u_time * 0.26;
    float band_inner = smoothstep(0.685, 0.700, r) * (1.0 - smoothstep(0.755, 0.770, r));
    float rune_seg = smoothstep(0.35, 0.75, sin(rot_ccw * 24.0)) * smoothstep(-0.2, 0.6, cos(rot_ccw * 8.0));
    float inner_runes = band_inner * rune_seg * 0.58;

    // Gentle travelling shimmer glint circling the ward
    float shimmer = 0.82 + 0.24 * sin(ang * 2.0 - u_time * 1.4);

    float pattern = outer_ring * 0.72
                  + mid_ring * 0.64
                  + inner_ring * 0.42
                  + band_outer * tick_wave * 0.55
                  + cardinal_wave * 0.92
                  + inner_runes;

    if (pattern < 0.02) {
        discard;
    }

    vec3 antique_gold = mix(vec3(0.86, 0.68, 0.32), vec3(0.94, 0.58, 0.28), u_eclipse * 0.35);
    vec3 critical_red = vec3(1.0, 0.16, 0.22);
    vec3 col = mix(antique_gold, critical_red, u_critical);
    float pulse = mix(1.0, 0.72 + 0.42 * sin(u_time * 7.5), u_critical);
    float alpha = clamp(pattern * shimmer * pulse * (0.42 + u_combo_boost * 0.18 + u_critical * 0.28), 0.0, 0.80);

    ALBEDO = col * (1.10 + u_combo_boost * 0.25);
    ALPHA = alpha;
}
"""
        };
        return new ShaderMaterial { Shader = _sanctumRuneShader };
    }

    private static ShaderMaterial CreateBrazierFireShaderMaterial(float seed)
    {
        _brazierFireShader ??= new Shader
        {
            Code = """
shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded;

uniform float u_seed = 0.0;
uniform float u_eclipse : hint_range(0.0, 1.0) = 0.0;

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

float vnoise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void fragment() {
    vec2 centered = (UV - vec2(0.5)) * 2.0;
    float r = length(centered);
    if (r > 0.98) {
        discard;
    }

    float t = TIME * 3.4 + u_seed * 6.2831;
    float ang = atan(centered.y, centered.x);
    // Multi-frequency swirling flame tongues breaking concentric symmetry completely!
    float n1 = vnoise(vec2(ang * 2.2 + u_seed, r * 3.6 - t * 1.15));
    float n2 = vnoise(vec2(centered.x * 4.5 + sin(t * 0.7), centered.y * 4.5 - t * 1.65));
    float turb = n1 * 0.62 + n2 * 0.38;

    float flame_r = r - (turb - 0.45) * 0.46;
    float core = exp(-pow(max(0.0, flame_r) * 3.10, 2.0));
    float body = smoothstep(0.84, 0.16, flame_r) * (0.62 + 0.58 * turb);
    float mask = clamp(body * (1.0 - smoothstep(0.66, 0.96, r)), 0.0, 1.0);
    if (mask < 0.02) {
        discard;
    }

    vec3 outer_fire = mix(vec3(0.84, 0.16, 0.02), vec3(0.82, 0.05, 0.08), u_eclipse * 0.68);
    vec3 mid_fire = mix(vec3(0.95, 0.40, 0.05), vec3(0.94, 0.18, 0.09), u_eclipse * 0.50);
    vec3 hot_core = mix(vec3(1.0, 0.72, 0.22), vec3(1.0, 0.48, 0.20), u_eclipse * 0.42);

    vec3 col = mix(outer_fire, mid_fire, smoothstep(0.18, 0.66, mask));
    col = mix(col, hot_core, clamp(core * 0.72, 0.0, 1.0));

    ALBEDO = col * (0.66 + 0.12 * sin(t * 2.7 + u_seed));
    ALPHA = clamp(mask * 0.68, 0.0, 0.74);
}
"""
        };
        var mat = new ShaderMaterial { Shader = _brazierFireShader };
        mat.SetShaderParameter("u_seed", seed);
        mat.SetShaderParameter("u_eclipse", 0.0f);
        return mat;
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
                alpha = alpha * alpha * 0.90f;
                img.SetPixel(x, y, new Color(0.008f, 0.006f, 0.012f, alpha));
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
    ///     at <c>X = 5.55</c>. Rotates 90° to unlock before swinging open cleanly with the left lid.
    /// </summary>
    public static CenterLockRig BuildCenterLockAssembly(Node3D stage)
    {
        ArgumentNullException.ThrowIfNull(stage);

        const float seamX = 5.55f;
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

        // Solid beveled dark-walnut Left Lid Deck Panel + warmly lit crimson damask interior door lining (matches Right Door 1:1!)
        var leftDoorVelvetMat = CreatePbrMaterial("pbr_velvet", new Color(0.96f, 0.44f, 0.52f), metallic: 0.0f, roughness: 0.94f, normalScale: 0.36f, uvScale: 0.34f, specular: 0.04f);
        leftDoorVelvetMat.EmissionEnabled = true;
        leftDoorVelvetMat.Emission = new Color(0.22f, 0.042f, 0.062f);
        leftDoorVelvetMat.EmissionEnergyMultiplier = 0.30f;
        lidRoot.AddChild(new MeshInstance3D
        {
            Name = "LeftLidWalnutDeck",
            Mesh = CreateBeveledBoxMesh(new Vector3(11.56f, 10.96f, 0.26f), 0.05f),
            MaterialOverride = walnutMat,
            Position = new Vector3(-0.24f, 0f, seamZ - 0.40f)
        });
        lidRoot.AddChild(new MeshInstance3D
        {
            Name = "LeftDoorVelvetLining",
            Mesh = CreateBeveledBoxMesh(new Vector3(9.8f, 9.4f, 0.06f), 0.02f),
            MaterialOverride = leftDoorVelvetMat,
            Position = new Vector3(-0.24f, 0f, seamZ - 0.54f)
        });
        lidRoot.AddChild(new MeshInstance3D
        {
            Name = "LeftDoorBrassTrim",
            Mesh = CreateBeveledBoxMesh(new Vector3(10.1f, 9.7f, 0.04f), 0.015f),
            MaterialOverride = goldMat,
            Position = new Vector3(-0.24f, 0f, seamZ - 0.52f)
        });
        // Exact 1:1 mirror symmetry with RightDoor gold astrolabe inlay!
        AddOrnamentalDoorInlay(lidRoot, new Vector3(-0.24f, 0f, seamZ - 0.58f), 8.2f, 8.2f, goldMat);
        // Sculpted antique-brass interior door hinge leaves mounted cleanly along the Left Door pivot edge (visible along seam x≈245 in 08!)
        var leftLeafRivetMesh = new SphereMesh { Radius = 0.042f, Height = 0.084f, RadialSegments = 8, Rings = 5 };
        foreach (var dhy in new[] { -3.2f, 3.2f })
        {
            lidRoot.AddChild(new MeshInstance3D
            {
                Name = $"LeftDoorInnerHingeLeaf_{dhy:F0}",
                Mesh = CreateBeveledBoxMesh(new Vector3(0.62f, 1.38f, 0.06f), 0.015f),
                MaterialOverride = goldMat,
                Position = new Vector3(-5.60f, dhy, seamZ - 0.53f)
            });
            foreach (var ry in new[] { -0.44f, 0.44f })
            {
                lidRoot.AddChild(new MeshInstance3D
                {
                    Mesh = leftLeafRivetMesh,
                    MaterialOverride = goldMat,
                    Position = new Vector3(-5.44f, dhy + ry, seamZ - 0.57f)
                });
            }
        }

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

        // Ornate Gothic Clockwork Compass-Rose Medallion Escutcheon centered at box midpoint (5.55, 0.0)
        var rosettePos = new Vector3(seamX, 0f, seamZ + 0.14f);
        // Outer gilded scalloped bezel ring (sized cleanly for symmetrical breathing room against both left & right gold bezels!)
        lidRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.37f, OuterRadius = 0.49f, Rings = 28, RingSegments = 12 },
            MaterialOverride = brightTrimMat,
            Position = rosettePos + new Vector3(0f, 0f, 0.05f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        lidRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.40f, BottomRadius = 0.42f, Height = 0.09f, RadialSegments = 24 },
            MaterialOverride = obsidianDialMat,
            Position = rosettePos + new Vector3(0f, 0f, 0.02f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        for (var i = 0; i < 12; i++)
        {
            var angle = i * (MathF.PI / 6f);
            var isCardinal = i % 3 == 0;
            var r = isCardinal ? 0.48f : 0.46f;
            var tooth = new MeshInstance3D
            {
                Mesh = CreateBeveledBoxMesh(isCardinal ? new Vector3(0.07f, 0.12f, 0.08f) : new Vector3(0.045f, 0.08f, 0.06f), 0.01f),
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

    /// <summary>
    ///     Mounts ornate inlaid antique-bronze Gothic cathedral border frames, four corner diamond
    ///     rosettes, and a centered filigree Hunter Guild escutcheon onto an open crimson shop door.
    /// </summary>
    private static void AddOrnamentalDoorInlay(Node3D parent, Vector3 center, float width, float height, Material brassMat)
    {
        var inlayRoot = new Node3D { Name = "DoorGothicBrassInlay", Position = center };
        parent.AddChild(inlayRoot);

        // Outer & inner inlaid antique-bronze cathedral border molding rails
        const float thick = 0.08f;
        const float depth = 0.045f;
        inlayRoot.AddChild(new MeshInstance3D { Mesh = CreateBeveledBoxMesh(new Vector3(width, thick, depth), 0.015f), MaterialOverride = brassMat, Position = new Vector3(0f, height * 0.5f, 0f) });
        inlayRoot.AddChild(new MeshInstance3D { Mesh = CreateBeveledBoxMesh(new Vector3(width, thick, depth), 0.015f), MaterialOverride = brassMat, Position = new Vector3(0f, -height * 0.5f, 0f) });
        inlayRoot.AddChild(new MeshInstance3D { Mesh = CreateBeveledBoxMesh(new Vector3(thick, height, depth), 0.015f), MaterialOverride = brassMat, Position = new Vector3(-width * 0.5f, 0f, 0f) });
        inlayRoot.AddChild(new MeshInstance3D { Mesh = CreateBeveledBoxMesh(new Vector3(thick, height, depth), 0.015f), MaterialOverride = brassMat, Position = new Vector3(width * 0.5f, 0f, 0f) });

        // 4 sculpted Gothic corner brass rosettes + studs
        float[] sxList = [-1f, 1f];
        float[] syList = [-1f, 1f];
        foreach (var sx in sxList)
        {
            foreach (var sy in syList)
            {
                inlayRoot.AddChild(new MeshInstance3D
                {
                    Mesh = CreateBeveledBoxMesh(new Vector3(0.56f, 0.56f, depth + 0.02f), 0.02f),
                    MaterialOverride = brassMat,
                    Position = new Vector3(sx * (width * 0.5f - 0.36f), sy * (height * 0.5f - 0.36f), -0.01f),
                    RotationDegrees = new Vector3(0f, 0f, 45f)
                });
            }
        }

        // Centered embossed antique-bronze Gothic cathedral compass-rose & diamond escutcheon ornamenting the crimson velvet door!
        inlayRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 1.48f, OuterRadius = 1.62f, Rings = 28, RingSegments = 10 },
            MaterialOverride = brassMat,
            Position = new Vector3(0f, 0f, -0.015f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        inlayRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.88f, OuterRadius = 0.98f, Rings = 24, RingSegments = 8 },
            MaterialOverride = brassMat,
            Position = new Vector3(0f, 0f, -0.015f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        inlayRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.95f, 0.95f, depth + 0.02f), 0.025f),
            MaterialOverride = brassMat,
            Position = new Vector3(0f, 0f, -0.015f),
            RotationDegrees = new Vector3(0f, 0f, 45f)
        });
        inlayRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(3.6f, 0.07f, depth), 0.015f),
            MaterialOverride = brassMat,
            Position = new Vector3(0f, 0f, -0.01f)
        });
        inlayRoot.AddChild(new MeshInstance3D
        {
            Mesh = CreateBeveledBoxMesh(new Vector3(0.07f, 4.4f, depth), 0.015f),
            MaterialOverride = brassMat,
            Position = new Vector3(0f, 0f, -0.01f)
        });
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
