using System;
using Godot;
using Origo.Match3Demo.Logic;
using static Origo.Match3Demo.GodotResourceCache;

namespace Origo.Match3Demo;

/// <summary>
///     Procedural 3D gemstone mesh, special ornament mesh, PBR material, and
///     beveled board-deck factory for the Match-3 demo. All meshes are flat-faceted
///     with explicit outward normals so directional, rim, and burst point lights
///     create crisp crystalline highlights.
/// </summary>
public static class GemMeshLibrary
{
    private static readonly Color[] _palette =
    [
        new(0.96f, 0.16f, 0.28f), // 0: Ruby Crimson
        new(0.14f, 0.56f, 0.99f), // 1: Sapphire Azure
        new(0.12f, 0.86f, 0.46f), // 2: Emerald Jade
        new(1.00f, 0.76f, 0.12f), // 3: Topaz Amber Gold
        new(0.74f, 0.26f, 0.98f)  // 4: Amethyst Violet
    ];

    private static readonly Mesh?[] _gemMeshCache = new Mesh?[5];
    private static Mesh? _colorBombCoreMesh;
    private static Mesh? _lineHPrimaryMesh;
    private static Mesh? _lineHSecondaryMesh;
    private static Mesh? _lineVPrimaryMesh;
    private static Mesh? _lineVSecondaryMesh;
    private static Mesh? _bombPrimaryMesh;
    private static Mesh? _bombSecondaryMesh;
    private static Mesh? _colorRingPrimaryMesh;
    private static Mesh? _colorRingSecondaryMesh;
    private static Mesh? _selectionRingMesh;
    private static Mesh? _curseCageMesh;
    private static Mesh? _shardMesh;
    private static readonly System.Collections.Generic.Dictionary<string, Texture2D?> _gemTextureCache = new(StringComparer.Ordinal);

    /// <summary>Releases all statically cached gemstone meshes and textures.</summary>
    public static void ClearCache()
    {
        for (var i = 0; i < _gemMeshCache.Length; i++)
            Release(ref _gemMeshCache[i]);
        Release(ref _colorBombCoreMesh);
        Release(ref _lineHPrimaryMesh);
        Release(ref _lineHSecondaryMesh);
        Release(ref _lineVPrimaryMesh);
        Release(ref _lineVSecondaryMesh);
        Release(ref _bombPrimaryMesh);
        Release(ref _bombSecondaryMesh);
        Release(ref _colorRingPrimaryMesh);
        Release(ref _colorRingSecondaryMesh);
        Release(ref _selectionRingMesh);
        Release(ref _curseCageMesh);
        Release(ref _shardMesh);

        ClearDictionary(_gemTextureCache);
    }

    /// <summary>Loads and caches a Style B ornate relic medallion texture from <c>res://Assets/Gems/</c>.</summary>
    public static Texture2D? LoadGemTexture(string fileName)
    {
        if (_gemTextureCache.TryGetValue(fileName, out var cached)
            && (cached is null || GodotObject.IsInstanceValid(cached)))
            return cached;

        var resPath = $"res://Assets/Gems/{fileName}";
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

        _gemTextureCache[fileName] = tex;
        return tex;
    }

    /// <summary>Returns the base relic medallion texture for a 0-based color index (or Color Bomb).</summary>
    public static Texture2D? GetRelicGemTexture(int colorIndex, SpecialKind special)
    {
        if (special == SpecialKind.ColorBomb)
            return LoadGemTexture("special_color_bomb.png");

        var idx = ((colorIndex % _palette.Length) + _palette.Length) % _palette.Length;
        return idx switch
        {
            0 => LoadGemTexture("gem_ruby.png"),
            1 => LoadGemTexture("gem_sapphire.png"),
            2 => LoadGemTexture("gem_emerald.png"),
            3 => LoadGemTexture("gem_topaz.png"),
            _ => LoadGemTexture("gem_amethyst.png")
        };
    }

    /// <summary>Returns the hollow special overlay texture for LineH, LineV, or Bomb3x3, or null.</summary>
    public static Texture2D? GetSpecialOverlayTexture(SpecialKind special) => special switch
    {
        SpecialKind.LineH => LoadGemTexture("badge_line_h.png"),
        SpecialKind.LineV => LoadGemTexture("badge_line_v.png"),
        SpecialKind.Bomb3x3 => LoadGemTexture("badge_bomb.png"),
        _ => null
    };

    /// <summary>Returns the canonical gem color for a 0-based color index.</summary>
    public static Color GetGemColor(int colorIndex) =>
        colorIndex >= 0 && colorIndex < _palette.Length ? _palette[colorIndex] : Colors.White;

    /// <summary>Returns the cached procedural faceted gemstone mesh for <paramref name="colorIndex" />.</summary>
    public static Mesh GetGemMesh(int colorIndex)
    {
        var idx = ((colorIndex % _palette.Length) + _palette.Length) % _palette.Length;
        return GetOrCreate(ref _gemMeshCache[idx], () => idx switch
        {
            0 => BuildRubyOctagonCut(),
            1 => BuildSapphireBrilliantCut(),
            2 => BuildEmeraldHexCrystal(),
            3 => BuildTopazRadiantDiamond(),
            _ => BuildAmethystFacetedTear()
        });
    }

    /// <summary>Returns the faceted icosahedron core mesh used by <see cref="SpecialKind.ColorBomb" />.</summary>
    public static Mesh GetColorBombCoreMesh() =>
        GetOrCreate(ref _colorBombCoreMesh, static () => BuildIcosahedron(0.41f));

    /// <summary>Returns the cached shard mesh used for gem shatter bursts.</summary>
    public static Mesh GetShardMesh() =>
        GetOrCreate(ref _shardMesh, static () => BuildOctahedron(0.14f, 0.22f, 0.12f));

    /// <summary>Returns the glowing selection ring mesh.</summary>
    public static Mesh GetSelectionRingMesh() => GetOrCreate(ref _selectionRingMesh, static () => new TorusMesh
    {
        InnerRadius = 0.45f,
        OuterRadius = 0.52f,
        Rings = 28,
        RingSegments = 12
    });

    /// <summary>Returns the crossed dark-violet cursed iron cage mesh for locked gems.</summary>
    public static Mesh GetCurseCageMesh() => GetOrCreate(ref _curseCageMesh, BuildCurseCageMesh);

    /// <summary>Returns primary and secondary ornament meshes for a special tile.</summary>
    public static (Mesh? Primary, Mesh? Secondary) GetSpecialOrnamentMeshes(SpecialKind special) => special switch
    {
        SpecialKind.LineH => (
            GetOrCreate(ref _lineHPrimaryMesh, static () => BuildLineArrowsMesh(horizontal: true)),
            GetOrCreate(ref _lineHSecondaryMesh, static () => BuildLineRailsMesh(horizontal: true))),
        SpecialKind.LineV => (
            GetOrCreate(ref _lineVPrimaryMesh, static () => BuildLineArrowsMesh(horizontal: false)),
            GetOrCreate(ref _lineVSecondaryMesh, static () => BuildLineRailsMesh(horizontal: false))),
        SpecialKind.Bomb3x3 => (
            GetOrCreate(ref _bombPrimaryMesh, BuildBombCageMesh),
            GetOrCreate(ref _bombSecondaryMesh, BuildBombStudsMesh)),
        SpecialKind.ColorBomb => (
            GetOrCreate(ref _colorRingPrimaryMesh, static () => new TorusMesh { InnerRadius = 0.43f, OuterRadius = 0.50f, Rings = 28, RingSegments = 12 }),
            GetOrCreate(ref _colorRingSecondaryMesh, static () => new TorusMesh { InnerRadius = 0.48f, OuterRadius = 0.53f, Rings = 28, RingSegments = 10 })),
        _ => (null, null)
    };

    /// <summary>Creates a polished PBR gemstone material with clearcoat and rim highlights.</summary>
    public static StandardMaterial3D CreateGemMaterial(int colorIndex, SpecialKind special)
    {
        if (special == SpecialKind.ColorBomb)
        {
            return new StandardMaterial3D
            {
                AlbedoColor = new Color(0.58f, 0.46f, 0.24f),
                Metallic = 0.80f,
                Roughness = 0.26f,
                ClearcoatEnabled = true,
                Clearcoat = 0.65f,
                ClearcoatRoughness = 0.14f,
                RimEnabled = true,
                Rim = 0.30f,
                RimTint = 0.45f,
                EmissionEnabled = true,
                Emission = new Color(0.32f, 0.22f, 0.10f),
                EmissionEnergyMultiplier = 0.16f
            };
        }

        var baseColor = GetGemColor(colorIndex);
        var isSpecial = special != SpecialKind.None;
        return new StandardMaterial3D
        {
            AlbedoColor = baseColor,
            Metallic = isSpecial ? 0.30f : 0.20f,
            Roughness = isSpecial ? 0.15f : 0.18f,
            ClearcoatEnabled = true,
            Clearcoat = 0.72f,
            ClearcoatRoughness = 0.12f,
            RimEnabled = true,
            Rim = 0.38f,
            RimTint = 0.40f,
            EmissionEnabled = true,
            Emission = baseColor,
            EmissionEnergyMultiplier = isSpecial ? 0.34f : 0.06f
        };
    }

    /// <summary>Creates an emissive metallic material for special tile ornaments.</summary>
    public static StandardMaterial3D CreateOrnamentMaterial(Color color, float emissionEnergy = 0.85f) => new()
    {
        AlbedoColor = color,
        Metallic = 0.68f,
        Roughness = 0.22f,
        ClearcoatEnabled = true,
        Clearcoat = 0.65f,
        EmissionEnabled = true,
        Emission = color,
        EmissionEnergyMultiplier = emissionEnergy
    };

    /// <summary>Populates the 8x8 recessed beveled grid cells and gold-trimmed frame on <paramref name="decorRoot" />.</summary>
    public static void BuildBoardDeck(Node3D decorRoot, int width, int height, float cellSize)
    {
        ArgumentNullException.ThrowIfNull(decorRoot);
        if (decorRoot.GetChildCount() > 0)
            return;

        var cellLightMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.062f, 0.056f, 0.074f),
            Metallic = 0.14f,
            Roughness = 0.76f,
            ClearcoatEnabled = false
        };

        var cellDarkMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.040f, 0.036f, 0.048f),
            Metallic = 0.16f,
            Roughness = 0.80f,
            ClearcoatEnabled = false
        };

        var cellMesh = new BoxMesh { Size = new Vector3(cellSize * 0.92f, cellSize * 0.92f, 0.08f) };

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (wx, wy) = Match3Keys.GridToWorldXY(x, y, width, height, cellSize);
                var tileSlot = new MeshInstance3D
                {
                    Name = $"Cell_{x}_{y}",
                    Mesh = cellMesh,
                    MaterialOverride = ((x + y) & 1) == 0 ? cellLightMat : cellDarkMat,
                    Position = new Vector3(wx, wy, -0.39f)
                };
                decorRoot.AddChild(tileSlot);
            }
        }

        // Engraved antique-bronze PBR perimeter trim with real metallic grain & patina (eliminates flat matte-yellow bars!)
        var spanX = width * cellSize + 0.44f;
        var spanY = height * cellSize + 0.44f;
        var trimMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_bronze",
            new Color(0.88f, 0.74f, 0.44f),
            metallic: 0.76f,
            roughness: 0.38f,
            normalScale: 0.58f,
            uvScale: 0.62f,
            specular: 0.42f);

        var hBarMesh = new BoxMesh { Size = new Vector3(spanX + 0.16f, 0.15f, 0.34f) };
        var vBarMesh = new BoxMesh { Size = new Vector3(0.15f, spanY + 0.16f, 0.34f) };

        decorRoot.AddChild(new MeshInstance3D
        {
            Name = "TrimBottom",
            Mesh = hBarMesh,
            MaterialOverride = trimMat,
            Position = new Vector3(0f, -spanY * 0.5f, -0.20f)
        });
        decorRoot.AddChild(new MeshInstance3D
        {
            Name = "TrimLeft",
            Mesh = vBarMesh,
            MaterialOverride = trimMat,
            Position = new Vector3(-spanX * 0.5f, 0f, -0.20f)
        });
        decorRoot.AddChild(new MeshInstance3D
        {
            Name = "TrimRight",
            Mesh = vBarMesh,
            MaterialOverride = trimMat,
            Position = new Vector3(spanX * 0.5f, 0f, -0.20f)
        });

        // Sculpted jeweler's tray bottom corner brass clasps & domed pins framing the 8x8 gemstone well
        var trayClaspMesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.46f, 0.46f, 0.38f), 0.04f);
        var trayPinMesh = new SphereMesh { Radius = 0.052f, Height = 0.104f, RadialSegments = 8, Rings = 5 };
        foreach (var signX in new[] { -1f, 1f })
        {
            decorRoot.AddChild(new MeshInstance3D
            {
                Name = signX < 0f ? "TrayCornerClaspBL" : "TrayCornerClaspBR",
                Mesh = trayClaspMesh,
                MaterialOverride = trimMat,
                Position = new Vector3(signX * (spanX * 0.5f - 0.02f), -spanY * 0.5f + 0.02f, -0.19f)
            });
            decorRoot.AddChild(new MeshInstance3D
            {
                Mesh = trayPinMesh,
                MaterialOverride = trimMat,
                Position = new Vector3(signX * (spanX * 0.5f - 0.02f), -spanY * 0.5f + 0.02f, 0.02f)
            });
        }

        BuildGemDispenserChute(decorRoot, width, cellSize, spanX, spanY, trimMat);
    }

    /// <summary>
    ///     Builds a sculpted 3D Gothic mechanical gem dispenser chute along the top edge of the
    ///     Match-3 tray (recessed dark aperture, angled dark-walnut feeder hood, overhanging
    ///     burnished-bronze visor lip, per-column guide fins, and subtle interior slit glow) so
    ///     newly refilled gemstones physically emerge from inside the wooden collector's box.
    /// </summary>
    private static void BuildGemDispenserChute(
        Node3D decorRoot,
        int width,
        float cellSize,
        float spanX,
        float spanY,
        StandardMaterial3D trimMat)
    {
        var chuteRoot = new Node3D { Name = "GemDispenserChute" };
        decorRoot.AddChild(chuteRoot);

        var topY = spanY * 0.5f;
        var slotSpanW = width * cellSize + 0.12f;

        var chuteVoidMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.010f, 0.008f, 0.014f),
            Metallic = 0.05f,
            Roughness = 0.96f
        };
        var chuteHoodWoodMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_walnut",
            new Color(0.76f, 0.60f, 0.48f),
            metallic: 0.0f,
            roughness: 0.72f,
            normalScale: 0.82f,
            uvScale: 0.36f,
            specular: 0.26f);
        chuteHoodWoodMat.Uv1WorldTriplanar = false;
        chuteHoodWoodMat.Uv1Scale = new Vector3(0.45f, 0.20f, 0.30f);

        var darkBronzeMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_bronze",
            new Color(0.56f, 0.44f, 0.24f),
            metallic: 0.64f,
            roughness: 0.44f,
            normalScale: 0.48f,
            uvScale: 0.55f,
            specular: 0.28f);

        // 1. Deep recessed obsidian feeder mouth spanning the full top row of columns
        chuteRoot.AddChild(new MeshInstance3D
        {
            Name = "DispenserSlotVoid",
            Mesh = new BoxMesh { Size = new Vector3(slotSpanW, 0.36f, 0.24f) },
            MaterialOverride = chuteVoidMat,
            Position = new Vector3(0f, topY - 0.02f, -0.35f)
        });

        // Per-column recessed slit glow & visor bevel indicator (each column owns its own material so ONLY actively
        // emerging columns illuminate during the brief chute-mouth emergence window, synchronized with eclipse red!)
        var colSlotMesh = new QuadMesh { Size = new Vector2(cellSize * 0.84f, 0.16f) };
        var colBeaconMesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(cellSize * 0.56f, 0.048f, 0.040f), 0.010f);
        for (var c = 0; c < width; c++)
        {
            var cx = (c - (width - 1) * 0.5f) * cellSize;
            var colGlowMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.92f, 0.74f, 0.36f, 0.04f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                EmissionEnabled = true,
                Emission = new Color(0.92f, 0.74f, 0.36f),
                EmissionEnergyMultiplier = 0.06f,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
            };
            chuteRoot.AddChild(new MeshInstance3D
            {
                Name = $"DispenserColGlow_{c}",
                Mesh = colSlotMesh,
                MaterialOverride = colGlowMat,
                Position = new Vector3(cx, topY - 0.01f, -0.20f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            chuteRoot.AddChild(new MeshInstance3D
            {
                Name = $"DispenserColBeacon_{c}",
                Mesh = colBeaconMesh,
                MaterialOverride = colGlowMat,
                Position = new Vector3(cx, topY + 0.08f, 0.115f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        // 2. Sculpted beveled walnut dispenser hood seated flush over the top box rail (Z <= +0.16f, well below velvet shroud!)
        //    CastShadow = Off keeps Row 1 Match-3 gems 100% uniformly lit under KeyLight while SSAO preserves rich physical depth!
        chuteRoot.AddChild(new MeshInstance3D
        {
            Name = "DispenserWalnutHood",
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(spanX + 0.14f, 0.52f, 0.32f), 0.055f),
            MaterialOverride = chuteHoodWoodMat,
            Position = new Vector3(0f, topY + 0.28f, -0.07f),
            RotationDegrees = new Vector3(-9f, 0f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // 3. Overhanging burnished-bronze feeder visor lip framing the open mouth cleanly in BOTH angled 05 & overhead 06
        chuteRoot.AddChild(new MeshInstance3D
        {
            Name = "DispenserBronzeVisorLip",
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(spanX + 0.22f, 0.14f, 0.12f), 0.028f),
            MaterialOverride = trimMat,
            Position = new Vector3(0f, topY + 0.04f, 0.06f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // Upper antique-bronze crest rail & back molding anchoring the feeder onto the cabinet lid
        chuteRoot.AddChild(new MeshInstance3D
        {
            Name = "DispenserCrestRail",
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(spanX + 0.18f, 0.11f, 0.10f), 0.022f),
            MaterialOverride = darkBronzeMat,
            Position = new Vector3(0f, topY + 0.49f, 0.07f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // 4. Twin cast-bronze side endcaps anchoring the chute seamlessly into TrimLeft & TrimRight
        var endCapMesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.24f, 0.62f, 0.36f), 0.04f);
        foreach (var sign in new[] { -1f, 1f })
        {
            chuteRoot.AddChild(new MeshInstance3D
            {
                Name = sign < 0 ? "DispenserEndcapL" : "DispenserEndcapR",
                Mesh = endCapMesh,
                MaterialOverride = darkBronzeMat,
                Position = new Vector3(sign * (spanX * 0.5f + 0.02f), topY + 0.24f, -0.07f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        // 5. Engraved brass per-column chute lane divider teeth matching the exact live board width (8, 9, or 10 lanes!)
        var finMesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.065f, 0.24f, 0.16f), 0.014f);
        for (var c = 0; c <= width; c++)
        {
            var fx = (c - width * 0.5f) * cellSize;
            chuteRoot.AddChild(new MeshInstance3D
            {
                Name = $"DispenserLaneDivider_{c}",
                Mesh = finMesh,
                MaterialOverride = trimMat,
                Position = new Vector3(fx, topY - 0.03f, -0.06f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        // 6. Central miniature cast-brass keystone crest, twin eclipse pilot jewels, clockwork escapement gears & rivets
        chuteRoot.AddChild(new MeshInstance3D
        {
            Name = "DispenserCenterKeystone",
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.96f, 0.28f, 0.10f), 0.03f),
            MaterialOverride = trimMat,
            Position = new Vector3(0f, topY + 0.28f, 0.09f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        chuteRoot.AddChild(new MeshInstance3D
        {
            Name = "DispenserKeystoneDiamond",
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.17f, 0.17f, 0.08f), 0.02f),
            MaterialOverride = darkBronzeMat,
            Position = new Vector3(0f, topY + 0.28f, 0.12f),
            RotationDegrees = new Vector3(0f, 0f, 45f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // Twin faceted eclipse-synced pilot cabochon jewels flanking the central keystone (Z <= +0.145f, clear of shroud!)
        var pilotGemMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.84f, 0.64f, 0.24f),
            Metallic = 0.15f,
            Roughness = 0.14f,
            ClearcoatEnabled = true,
            Clearcoat = 0.90f,
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.80f, 0.34f),
            EmissionEnergyMultiplier = 0.65f
        };
        var pilotBezelMesh = new TorusMesh { InnerRadius = 0.052f, OuterRadius = 0.082f, Rings = 14, RingSegments = 6 };
        var pilotGemMesh = new SphereMesh { Radius = 0.058f, Height = 0.116f, RadialSegments = 10, Rings = 6 };
        foreach (var sign in new[] { -1f, 1f })
        {
            var px = sign * 0.68f;
            chuteRoot.AddChild(new MeshInstance3D
            {
                Mesh = pilotBezelMesh,
                MaterialOverride = darkBronzeMat,
                Position = new Vector3(px, topY + 0.28f, 0.105f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            chuteRoot.AddChild(new MeshInstance3D
            {
                Name = sign < 0f ? "DispenserPilotGemL" : "DispenserPilotGemR",
                Mesh = pilotGemMesh,
                MaterialOverride = pilotGemMat,
                Position = new Vector3(px, topY + 0.28f, 0.112f),
                Scale = new Vector3(1f, 1f, 0.52f)
            });
        }

        // Twin recessed counter-rotating horological brass escapement gears seated onto the walnut hood wings (Z <= +0.125f!)
        var gearWellMesh = new CylinderMesh { TopRadius = 0.20f, BottomRadius = 0.20f, Height = 0.03f, RadialSegments = 18 };
        var gearRimMesh = new TorusMesh { InnerRadius = 0.105f, OuterRadius = 0.145f, Rings = 16, RingSegments = 6 };
        var gearHubMesh = new CylinderMesh { TopRadius = 0.048f, BottomRadius = 0.052f, Height = 0.048f, RadialSegments = 12 };
        var gearToothMesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.042f, 0.068f, 0.032f), 0.008f);
        var gearSpokeMesh = new BoxMesh { Size = new Vector3(0.24f, 0.026f, 0.024f) };
        foreach (var sign in new[] { -1f, 1f })
        {
            var gx = sign * (spanX * 0.27f);
            chuteRoot.AddChild(new MeshInstance3D
            {
                Mesh = gearWellMesh,
                MaterialOverride = chuteVoidMat,
                Position = new Vector3(gx, topY + 0.28f, 0.088f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            var gearRoot = new Node3D
            {
                Name = sign < 0f ? "DispenserGearL" : "DispenserGearR",
                Position = new Vector3(gx, topY + 0.28f, 0.106f)
            };
            chuteRoot.AddChild(gearRoot);
            gearRoot.AddChild(new MeshInstance3D
            {
                Mesh = gearRimMesh,
                MaterialOverride = trimMat,
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            gearRoot.AddChild(new MeshInstance3D
            {
                Mesh = gearHubMesh,
                MaterialOverride = darkBronzeMat,
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            for (var sp = 0; sp < 2; sp++)
            {
                gearRoot.AddChild(new MeshInstance3D
                {
                    Mesh = gearSpokeMesh,
                    MaterialOverride = trimMat,
                    RotationDegrees = new Vector3(0f, 0f, sp * 90f)
                });
            }
            for (var t = 0; t < 8; t++)
            {
                var rad = t * (MathF.PI / 4f);
                gearRoot.AddChild(new MeshInstance3D
                {
                    Mesh = gearToothMesh,
                    MaterialOverride = trimMat,
                    Position = new Vector3(MathF.Cos(rad) * 0.155f, MathF.Sin(rad) * 0.155f, 0f),
                    RotationDegrees = new Vector3(0f, 0f, t * 45f - 90f)
                });
            }
        }

        var rivetMesh = new SphereMesh { Radius = 0.048f, Height = 0.096f, RadialSegments = 8, Rings = 5 };
        float[] rivetXs = [-spanX * 0.41f, -spanX * 0.14f, spanX * 0.14f, spanX * 0.41f];
        foreach (var rx in rivetXs)
        {
            chuteRoot.AddChild(new MeshInstance3D
            {
                Mesh = rivetMesh,
                MaterialOverride = trimMat,
                Position = new Vector3(rx, topY + 0.28f, 0.11f)
            });
        }
    }

    // -------------------------------------------------------------------------
    // Procedural faceted gemstone builders
    // -------------------------------------------------------------------------

    /// <summary>Color 0: Ruby — octagonal emerald/cushion step-cut gem facing +Z.</summary>
    private static ArrayMesh BuildRubyOctagonCut()
    {
        var st = BeginMesh();
        var girdle = BuildPolygonRing(8, 0.43f, 0.43f, 0.02f, Mathf.Pi / 8f);
        var table = BuildPolygonRing(8, 0.27f, 0.27f, 0.28f, Mathf.Pi / 8f);
        var backGirdle = BuildPolygonRing(8, 0.38f, 0.38f, -0.10f, Mathf.Pi / 8f);

        AddCapFan(st, table, new Vector3(0f, 0f, 0.28f));
        AddStrip(st, table, girdle);
        AddStrip(st, girdle, backGirdle);
        AddCapFan(st, backGirdle, new Vector3(0f, 0f, -0.30f));

        return st.Commit();
    }

    /// <summary>Color 1: Sapphire — 10-sided brilliant-cut diamond gem facing +Z.</summary>
    private static ArrayMesh BuildSapphireBrilliantCut()
    {
        var st = BeginMesh();
        var girdle = BuildPolygonRing(10, 0.44f, 0.44f, 0.04f, 0f);
        var crown = BuildPolygonRing(10, 0.25f, 0.25f, 0.27f, Mathf.Pi / 10f);

        AddCapFan(st, crown, new Vector3(0f, 0f, 0.31f));
        AddStrip(st, crown, girdle);
        AddCapFan(st, girdle, new Vector3(0f, 0f, -0.34f));

        return st.Commit();
    }

    /// <summary>Color 2: Emerald — elongated hexagonal prism crystal with pointed pyramidal ends.</summary>
    private static ArrayMesh BuildEmeraldHexCrystal()
    {
        var st = BeginMesh();
        var upper = BuildPolygonRing(6, 0.38f, 0.44f, 0.14f, Mathf.Pi / 6f);
        var lower = BuildPolygonRing(6, 0.38f, 0.44f, -0.14f, Mathf.Pi / 6f);
        var frontTable = BuildPolygonRing(6, 0.21f, 0.26f, 0.30f, Mathf.Pi / 6f);

        AddCapFan(st, frontTable, new Vector3(0f, 0f, 0.30f));
        AddStrip(st, frontTable, upper);
        AddStrip(st, upper, lower);
        AddCapFan(st, lower, new Vector3(0f, 0f, -0.32f));

        return st.Commit();
    }

    /// <summary>Color 3: Topaz — radiant 4-point kite/star faceted gem.</summary>
    private static ArrayMesh BuildTopazRadiantDiamond()
    {
        var st = BeginMesh();
        var girdle = new Vector3[8];
        for (var i = 0; i < 8; i++)
        {
            var angle = i * Mathf.Pi / 4f;
            var radius = (i & 1) == 0 ? 0.47f : 0.34f;
            girdle[i] = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0.02f);
        }

        var crown = new Vector3[8];
        for (var i = 0; i < 8; i++)
        {
            var angle = i * Mathf.Pi / 4f;
            var radius = (i & 1) == 0 ? 0.27f : 0.20f;
            crown[i] = new Vector3(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius, 0.25f);
        }

        AddCapFan(st, crown, new Vector3(0f, 0f, 0.34f));
        AddStrip(st, crown, girdle);
        AddCapFan(st, girdle, new Vector3(0f, 0f, -0.30f));

        return st.Commit();
    }

    /// <summary>Color 4: Amethyst — sculpted hexagonal marquise/teardrop bipyramid.</summary>
    private static ArrayMesh BuildAmethystFacetedTear()
    {
        var st = BeginMesh();
        var mid = new Vector3[6];
        for (var i = 0; i < 6; i++)
        {
            var angle = i * Mathf.Pi / 3f + Mathf.Pi / 2f;
            var rx = 0.36f;
            var ry = i == 0 ? 0.49f : (i == 3 ? 0.44f : 0.41f);
            mid[i] = new Vector3(Mathf.Cos(angle) * rx, Mathf.Sin(angle) * ry, 0.02f);
        }

        var front = new Vector3[6];
        for (var i = 0; i < 6; i++)
            front[i] = new Vector3(mid[i].X * 0.52f, mid[i].Y * 0.52f, 0.26f);

        AddCapFan(st, front, new Vector3(0f, 0.04f, 0.33f));
        AddStrip(st, front, mid);
        AddCapFan(st, mid, new Vector3(0f, -0.02f, -0.32f));

        return st.Commit();
    }

    /// <summary>Faceted icosahedron core for the Color Bomb.</summary>
    private static ArrayMesh BuildIcosahedron(float radius)
    {
        var t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        Vector3[] verts =
        [
            new Vector3(-1, t, 0).Normalized() * radius,
            new Vector3(1, t, 0).Normalized() * radius,
            new Vector3(-1, -t, 0).Normalized() * radius,
            new Vector3(1, -t, 0).Normalized() * radius,
            new Vector3(0, -1, t).Normalized() * radius,
            new Vector3(0, 1, t).Normalized() * radius,
            new Vector3(0, -1, -t).Normalized() * radius,
            new Vector3(0, 1, -t).Normalized() * radius,
            new Vector3(t, 0, -1).Normalized() * radius,
            new Vector3(t, 0, 1).Normalized() * radius,
            new Vector3(-t, 0, -1).Normalized() * radius,
            new Vector3(-t, 0, 1).Normalized() * radius
        ];

        int[,] faces =
        {
            { 0, 11, 5 }, { 0, 5, 1 }, { 0, 1, 7 }, { 0, 7, 10 }, { 0, 10, 11 },
            { 1, 5, 9 }, { 5, 11, 4 }, { 11, 10, 2 }, { 10, 7, 6 }, { 7, 1, 8 },
            { 3, 9, 4 }, { 3, 4, 2 }, { 3, 2, 6 }, { 3, 6, 8 }, { 3, 8, 9 },
            { 4, 9, 5 }, { 2, 4, 11 }, { 6, 2, 10 }, { 8, 6, 7 }, { 9, 8, 1 }
        };

        var st = BeginMesh();
        for (var i = 0; i < faces.GetLength(0); i++)
            AddOutwardTriangle(st, verts[faces[i, 0]], verts[faces[i, 1]], verts[faces[i, 2]], Vector3.Zero);

        return st.Commit();
    }

    private static ArrayMesh BuildOctahedron(float rx, float ry, float rz)
    {
        var st = BeginMesh();
        var top = new Vector3(0f, ry, 0f);
        var bot = new Vector3(0f, -ry, 0f);
        var ring = new[]
        {
            new Vector3(rx, 0f, 0f),
            new Vector3(0f, 0f, rz),
            new Vector3(-rx, 0f, 0f),
            new Vector3(0f, 0f, -rz)
        };
        AddCapFan(st, ring, top);
        AddCapFan(st, ring, bot);
        return st.Commit();
    }

    // -------------------------------------------------------------------------
    // Special ornament meshes
    // -------------------------------------------------------------------------

    /// <summary>Dual pointed directional energy cones for Line-H / Line-V tiles.</summary>
    private static ArrayMesh BuildLineArrowsMesh(bool horizontal)
    {
        var st = BeginMesh();
        if (horizontal)
        {
            AddArrowCone(st, new Vector3(0.30f, 0f, 0.22f), new Vector3(0.56f, 0f, 0.22f), 0.13f);
            AddArrowCone(st, new Vector3(-0.30f, 0f, 0.22f), new Vector3(-0.56f, 0f, 0.22f), 0.13f);
        }
        else
        {
            AddArrowCone(st, new Vector3(0f, 0.30f, 0.22f), new Vector3(0f, 0.56f, 0.22f), 0.13f);
            AddArrowCone(st, new Vector3(0f, -0.30f, 0.22f), new Vector3(0f, -0.56f, 0.22f), 0.13f);
        }

        return st.Commit();
    }

    /// <summary>Sleek dual energy rail bands wrapping Line-H / Line-V tiles.</summary>
    private static ArrayMesh BuildLineRailsMesh(bool horizontal)
    {
        var st = BeginMesh();
        if (horizontal)
        {
            AddBox(st, new Vector3(0f, 0.17f, 0f), new Vector3(0.88f, 0.055f, 0.68f));
            AddBox(st, new Vector3(0f, -0.17f, 0f), new Vector3(0.88f, 0.055f, 0.68f));
        }
        else
        {
            AddBox(st, new Vector3(0.17f, 0f, 0f), new Vector3(0.055f, 0.88f, 0.68f));
            AddBox(st, new Vector3(-0.17f, 0f, 0f), new Vector3(0.055f, 0.88f, 0.68f));
        }

        return st.Commit();
    }

    /// <summary>Primary armored torus ring for 3x3 Bomb tiles.</summary>
    private static TorusMesh BuildBombCageMesh() => new()
    {
        InnerRadius = 0.37f,
        OuterRadius = 0.49f,
        Rings = 24,
        RingSegments = 12
    };

    /// <summary>Four corner glowing energy spikes around 3x3 Bomb tiles.</summary>
    private static ArrayMesh BuildBombStudsMesh()
    {
        var st = BeginMesh();
        for (var i = 0; i < 4; i++)
        {
            var angle = i * Mathf.Pi * 0.5f + Mathf.Pi * 0.25f;
            var dir = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0.15f).Normalized();
            AddArrowCone(st, dir * 0.34f, dir * 0.56f, 0.10f);
        }

        return st.Commit();
    }

    /// <summary>Crossed cursed chains framing a locked gem on the front face.</summary>
    private static ArrayMesh BuildCurseCageMesh()
    {
        var st = BeginMesh();
        // Outer square prison bars
        AddBox(st, new Vector3(0f, 0.42f, 0.34f), new Vector3(0.92f, 0.08f, 0.08f));
        AddBox(st, new Vector3(0f, -0.42f, 0.34f), new Vector3(0.92f, 0.08f, 0.08f));
        AddBox(st, new Vector3(0.42f, 0f, 0.34f), new Vector3(0.08f, 0.92f, 0.08f));
        AddBox(st, new Vector3(-0.42f, 0f, 0.34f), new Vector3(0.08f, 0.92f, 0.08f));
        // Central cross lock bars
        AddBox(st, new Vector3(0f, 0f, 0.37f), new Vector3(0.86f, 0.07f, 0.07f));
        AddBox(st, new Vector3(0f, 0f, 0.37f), new Vector3(0.07f, 0.86f, 0.07f));
        return st.Commit();
    }

    // -------------------------------------------------------------------------
    // Geometry helpers
    // -------------------------------------------------------------------------

    private static SurfaceTool BeginMesh()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        return st;
    }

    private static Vector3[] BuildPolygonRing(int sides, float rx, float ry, float z, float phaseRad)
    {
        var ring = new Vector3[sides];
        for (var i = 0; i < sides; i++)
        {
            var angle = phaseRad + i * Mathf.Tau / sides;
            ring[i] = new Vector3(Mathf.Cos(angle) * rx, Mathf.Sin(angle) * ry, z);
        }

        return ring;
    }

    private static void AddCapFan(SurfaceTool st, Vector3[] ring, Vector3 apex)
    {
        var n = ring.Length;
        for (var i = 0; i < n; i++)
            AddOutwardTriangle(st, apex, ring[i], ring[(i + 1) % n], Vector3.Zero);
    }

    private static void AddStrip(SurfaceTool st, Vector3[] a, Vector3[] b)
    {
        var n = a.Length;
        for (var i = 0; i < n; i++)
        {
            var next = (i + 1) % n;
            AddOutwardTriangle(st, a[i], b[i], b[next], Vector3.Zero);
            AddOutwardTriangle(st, a[i], b[next], a[next], Vector3.Zero);
        }
    }

    private static void AddArrowCone(SurfaceTool st, Vector3 baseCenter, Vector3 tip, float radius)
    {
        var axis = (tip - baseCenter).Normalized();
        var up = Mathf.Abs(axis.Dot(Vector3.Forward)) > 0.9f ? Vector3.Up : Vector3.Forward;
        var right = axis.Cross(up).Normalized();
        var orthoUp = right.Cross(axis).Normalized();

        var center = (baseCenter + tip) * 0.5f;
        const int sides = 6;
        var ring = new Vector3[sides];
        for (var i = 0; i < sides; i++)
        {
            var angle = i * Mathf.Tau / sides;
            ring[i] = baseCenter + (right * Mathf.Cos(angle) + orthoUp * Mathf.Sin(angle)) * radius;
        }

        for (var i = 0; i < sides; i++)
        {
            var next = (i + 1) % sides;
            AddOutwardTriangle(st, tip, ring[i], ring[next], center);
            AddOutwardTriangle(st, baseCenter, ring[next], ring[i], center);
        }
    }

    private static void AddBox(SurfaceTool st, Vector3 center, Vector3 size)
    {
        var h = size * 0.5f;
        var p000 = center + new Vector3(-h.X, -h.Y, -h.Z);
        var p100 = center + new Vector3(h.X, -h.Y, -h.Z);
        var p110 = center + new Vector3(h.X, h.Y, -h.Z);
        var p010 = center + new Vector3(-h.X, h.Y, -h.Z);
        var p001 = center + new Vector3(-h.X, -h.Y, h.Z);
        var p101 = center + new Vector3(h.X, -h.Y, h.Z);
        var p111 = center + new Vector3(h.X, h.Y, h.Z);
        var p011 = center + new Vector3(-h.X, h.Y, h.Z);

        // Front (+Z), Back (-Z), Right (+X), Left (-X), Top (+Y), Bottom (-Y)
        AddQuad(st, p001, p101, p111, p011, center);
        AddQuad(st, p100, p000, p010, p110, center);
        AddQuad(st, p101, p100, p110, p111, center);
        AddQuad(st, p000, p001, p011, p010, center);
        AddQuad(st, p011, p111, p110, p010, center);
        AddQuad(st, p000, p100, p101, p001, center);
    }

    private static void AddQuad(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 center)
    {
        AddOutwardTriangle(st, a, b, c, center);
        AddOutwardTriangle(st, a, c, d, center);
    }

    /// <summary>
    ///     Emits a single flat-shaded triangle in Godot's clockwise front-face order,
    ///     oriented so its face normal points strictly away from <paramref name="referenceCenter" />.
    /// </summary>
    private static void AddOutwardTriangle(SurfaceTool st, Vector3 a, Vector3 b, Vector3 c, Vector3 referenceCenter)
    {
        var triCenter = (a + b + c) / 3f;
        var outDir = triCenter - referenceCenter;
        // In Godot 4, clockwise (a, b, c) has outward normal = (c - a).Cross(b - a).
        var normal = (c - a).Cross(b - a);
        if (normal.LengthSquared() < 1e-10f)
            return;

        if (normal.Dot(outDir) < 0f)
        {
            (b, c) = (c, b);
            normal = -normal;
        }

        normal = normal.Normalized();
        st.SetNormal(normal);
        st.AddVertex(a);
        st.SetNormal(normal);
        st.AddVertex(b);
        st.SetNormal(normal);
        st.AddVertex(c);
    }
}
