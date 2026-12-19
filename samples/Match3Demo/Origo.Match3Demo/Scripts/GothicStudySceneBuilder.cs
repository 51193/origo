using System;
using System.Collections.Generic;
using Godot;

namespace Origo.Match3Demo;

/// <summary>
///     Builds the AAA Gothic Cathedral Study chamber backdrop, volumetric moonlit window
///     shafts, GPU vertex-animated embroidered crimson velvet tablecloth (shroud), and the
///     foreground diegetic 3D interactive menu artifacts resting naturally on the slate desk.
/// </summary>
public static class GothicStudySceneBuilder
{
    /// <summary>One softly drifting volumetric dust/ember mote suspended inside the study moonbeams.</summary>
    public sealed record StudyDustMote(Node3D Node, Vector3 BasePos, float Phase, float Speed, float BaseScale);

    /// <summary>Live handles for the Gothic study chamber backdrop, dynamic moonlight tint, dust motes, and sconces.</summary>
    public sealed record StudyChamberRig(
        Node3D Root,
        ShaderMaterial WindowVistaShader,
        StandardMaterial3D WindowHaloMaterial,
        List<StandardMaterial3D> VolumetricBeamMaterials,
        List<MeshInstance3D> WindowCurtains,
        ShaderMaterial CurtainShader,
        List<OmniLight3D> SconceLights,
        List<Node3D> SconceFlames,
        StandardMaterial3D SconceFlameCoreMaterial,
        StandardMaterial3D SconceFlameHaloMaterial,
        StandardMaterial3D SconceWaxMaterial,
        OmniLight3D SeatedFillLight,
        OmniLight3D ChamberBounceLight,
        OmniLight3D LeftWallWarmFill,
        List<OmniLight3D> BookshelfLights,
        OmniLight3D BoxFrontShowcaseLight,
        OmniLight3D WindowEclipseRimLight,
        List<StudyDustMote> DustMotes,
        StandardMaterial3D DustMoteMaterial);

    /// <summary>Live handles for the GPU vertex-animated embroidered velvet shroud draping the collector's box.</summary>
    public sealed record VelvetShroudRig(
        Node3D Root,
        MeshInstance3D ClothMesh,
        ShaderMaterial ClothShader,
        List<Node3D> CornerTassels,
        OmniLight3D HoverLight,
        OmniLight3D HoverPeekLight,
        MeshInstance3D HoverCastShadow,
        StandardMaterial3D HoverCastShadowMat,
        MeshInstance3D LiftCastShadow,
        StandardMaterial3D LiftCastShadowMat);

    /// <summary>One physical interactive 3D artifact on the study desk for the diegetic Main Menu.</summary>
    public sealed class DeskMenuArtifact
    {
        public required string ActionId { get; init; }
        public required Node3D Root { get; init; }
        public Vector3 BasePos { get; init; }
        public Vector3 BaseRotDeg { get; init; }
        public Vector3 HitCenter { get; init; }
        public float HitRadius { get; init; }
        public required Label3D Nameplate { get; init; }
        public required StandardMaterial3D AccentMaterial { get; init; }
        public OmniLight3D? LocalLight { get; init; }
        public Node3D? AnimPartA { get; init; }
        public Node3D? AnimPartB { get; init; }
        public float HoverAmount { get; set; }
        public float BaseEmission { get; init; } = 0.16f;
        public bool Enabled { get; set; } = true;
    }

    /// <summary>Floating physical 3D wax-sealed save scroll unfurled on the desk when Load Save is toggled.</summary>
    public sealed class DeskSaveScroll
    {
        public required string SlotId { get; init; }
        public required Node3D Root { get; init; }
        public Vector3 RestPos { get; init; }
        public Vector3 OpenPos { get; init; }
        public required Label3D Label { get; init; }
        public required Label3D SubLabel { get; init; }
        public required StandardMaterial3D SealMaterial { get; init; }
        public float HoverAmount { get; set; }
        public bool HasSave { get; set; }
    }

    /// <summary>Collection of all interactive foreground desk artifacts and fan-out save scrolls.</summary>
    public sealed record DiegeticDeskMenuRig(
        Node3D Root,
        List<DeskMenuArtifact> Artifacts,
        List<DeskSaveScroll> SaveScrolls,
        Node3D SaveScrollRail,
        Node3D CenterSignetDecor,
        OmniLight3D BloodMoonRimLight,
        List<StandardMaterial3D> OrreryPipMaterials,
        MeshInstance3D OrreryEclipseCore,
        StandardMaterial3D OrreryCoronaRingMat,
        Node3D OrreryPointerNeedle,
        ShaderMaterial OrreryMoonShader);

    /// <summary>
    ///     Builds the Gothic cathedral study chamber rising along +Z behind the far edge of the
    ///     slate table (Y = +13.5), visible in rich depth from the first-person seated Main Menu POV
    ///     and cleanly framing the periphery as the camera arcs overhead for gameplay.
    /// </summary>
    public static StudyChamberRig BuildGothicStudyChamber(Node3D stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        var root = new Node3D { Name = "GothicStudyChamber" };
        stage.AddChild(root);

        const float centerX = 5.55f;
        const float wallY = 13.8f;
        const float floorZ = -7.5f;

        var wallMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_study_wall",
            new Color(0.92f, 0.90f, 0.96f),
            metallic: 0.0f,
            roughness: 0.88f,
            normalScale: 1.05f,
            uvScale: 0.14f,
            specular: 0.14f);
        var stoneTrimMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_slate",
            new Color(0.66f, 0.64f, 0.72f),
            metallic: 0.0f,
            roughness: 0.86f,
            normalScale: 0.85f,
            uvScale: 0.22f,
            specular: 0.16f);
        var oakPanelMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_walnut",
            new Color(1.0f, 0.88f, 0.76f),
            metallic: 0.0f,
            roughness: 0.78f,
            normalScale: 0.76f,
            uvScale: 0.26f,
            specular: 0.18f);
        oakPanelMat.EmissionEnabled = true;
        oakPanelMat.Emission = new Color(0.14f, 0.09f, 0.06f);
        oakPanelMat.EmissionEnergyMultiplier = 0.26f;
        var sideWallMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_study_wall",
            new Color(0.14f, 0.13f, 0.17f),
            metallic: 0.0f,
            roughness: 0.98f,
            normalScale: 0.70f,
            uvScale: 0.14f,
            specular: 0.0f);
        var bronzeMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_bronze",
            new Color(0.98f, 0.84f, 0.54f),
            metallic: 0.68f,
            roughness: 0.38f,
            normalScale: 0.45f,
            uvScale: 0.42f,
            specular: 0.50f);
        // Custom Gothic damask midnight-indigo curtain shader with vertical flute shading, cool moonlight / crimson
        // Blood-Moon window-edge Fresnel rim backlight, and antique-gold woven hem trim (ZERO #000000 black crush!).
        var curtainShader = CreateGothicCurtainMaterial();
        var ironMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.11f, 0.11f, 0.14f),
            Metallic = 0.78f,
            Roughness = 0.48f
        };

        // 1. Stone back-wall segments surrounding the recessed arched Gothic window opening (X in [-3.4, +14.5], Z in [-0.2, +17.5])
        void AddWallBlock(string name, Vector3 size, Vector3 pos, Material mat)
        {
            root.AddChild(new MeshInstance3D
            {
                Name = name,
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(size, 0.08f),
                MaterialOverride = mat,
                Position = pos,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        // Left & right full-height stone walls flanking the Gothic window (reaching cleanly past the widened side walls!)
        AddWallBlock("StudyWallLeft", new Vector3(26.0f, 1.4f, 34.0f), new Vector3(-16.4f, wallY, 9.5f), wallMat);
        AddWallBlock("StudyWallRight", new Vector3(26.0f, 1.4f, 34.0f), new Vector3(27.5f, wallY, 9.5f), wallMat);
        // Lower wall under windowsill + upper wall above window arch
        AddWallBlock("StudyWallLower", new Vector3(18.6f, 1.4f, 7.6f), new Vector3(centerX, wallY, floorZ + 3.6f), wallMat);
        AddWallBlock("StudyWallUpper", new Vector3(22.0f, 1.4f, 14.0f), new Vector3(centerX, wallY, 18.8f), wallMat);
        // Sculpted stone upper cornice beam along the back wall (remains behind the overhead camera!)
        AddWallBlock("StudyCorniceBeam", new Vector3(66.0f, 1.6f, 0.72f), new Vector3(centerX, wallY - 0.55f, 12.6f), stoneTrimMat);
        // Symmetrical dark-stone side walls set generously outside the carved oak desk edge (eliminates wall-to-wall floor-vs-desk scale paradox in 01-04!)
        var leftSideWall = new MeshInstance3D
        {
            Name = "StudyChamberSideL",
            Mesh = new BoxMesh { Size = new Vector3(1.2f, 38.0f, 34.0f) },
            MaterialOverride = sideWallMat,
            Position = new Vector3(-25.8f, -2.0f, 8.5f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(leftSideWall);
        var rightSideWall = new MeshInstance3D
        {
            Name = "StudyChamberSideR",
            Mesh = new BoxMesh { Size = new Vector3(1.2f, 38.0f, 34.0f) },
            MaterialOverride = sideWallMat,
            Position = new Vector3(36.9f, -2.0f, 8.5f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(rightSideWall);
        AddWallBlock("StudyCornerPilasterL", new Vector3(1.35f, 1.55f, 24.0f), new Vector3(-16.8f, wallY - 0.65f, 7.5f), oakPanelMat);
        AddWallBlock("StudyCornerPilasterR", new Vector3(1.35f, 1.55f, 24.0f), new Vector3(27.9f, wallY - 0.65f, 7.5f), oakPanelMat);

        // Dark carved oak wainscoting dado panel + cornice rail running seamlessly into both widened side walls
        AddWallBlock("OakWainscot", new Vector3(66.0f, 0.45f, 7.2f), new Vector3(centerX, wallY - 0.85f, floorZ + 2.7f), oakPanelMat);
        AddWallBlock("OakDadoRail", new Vector3(66.0f, 0.72f, 0.42f), new Vector3(centerX, wallY - 0.95f, -0.55f), oakPanelMat);
        // Deep sculpted stone windowsill & jambs framing the moonlit cathedral window (Z in [-0.2, +11.8])
        AddWallBlock("WindowSill", new Vector3(19.2f, 2.2f, 0.65f), new Vector3(centerX, wallY - 0.25f, -0.25f), stoneTrimMat);
        AddWallBlock("WindowJambL", new Vector3(1.05f, 2.1f, 12.6f), new Vector3(-3.65f, wallY - 0.10f, 5.95f), stoneTrimMat);
        AddWallBlock("WindowJambR", new Vector3(1.05f, 2.1f, 12.6f), new Vector3(14.75f, wallY - 0.10f, 5.95f), stoneTrimMat);
        AddWallBlock("WindowLintel", new Vector3(19.8f, 2.1f, 1.05f), new Vector3(centerX, wallY - 0.10f, 11.95f), stoneTrimMat);

        // 2. Evolving Gothic Cathedral Window Exterior View (env_moon_window.png + progressive A0..A15 eclipse vista shader!)
        var moonTex = LoadSpriteTexture("env_moon_window.png");
        var windowVistaShader = CreateGothicWindowVistaMaterial(moonTex);
        var windowBackdrop = new MeshInstance3D
        {
            Name = "MoonlitWindowBackdrop",
            Mesh = new QuadMesh { Size = new Vector2(18.2f, 12.6f) },
            MaterialOverride = windowVistaShader,
            Position = new Vector3(centerX, wallY + 0.95f, 4.15f),
            RotationDegrees = new Vector3(90f, 0f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(windowBackdrop);

        // Soft moon-halo glow quad centered over the full moon (lowered cleanly below the sleek Gothic title crest!)
        var haloMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialSoftTexture(),
            AlbedoColor = new Color(0.72f, 0.86f, 1.0f, 0.42f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        root.AddChild(new MeshInstance3D
        {
            Name = "WindowMoonHalo",
            Mesh = new QuadMesh { Size = new Vector2(8.8f, 8.8f) },
            MaterialOverride = haloMat,
            Position = new Vector3(centerX - 0.8f, wallY + 0.55f, 5.55f),
            RotationDegrees = new Vector3(90f, 0f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // 3. Sculpted 3D Gothic Stone Window Mullions, Transoms, Carved Boss Rosettes & Pointed-Arch Tracery
        float[] mullionXs = [centerX - 3.6f, centerX + 3.6f];
        foreach (var mx in mullionXs)
            AddWallBlock($"WinStoneMullion_{mx:F1}", new Vector3(0.42f, 0.55f, 12.2f), new Vector3(mx, wallY + 0.45f, 5.95f), stoneTrimMat);
        AddWallBlock("WinStoneTransomMid", new Vector3(18.0f, 0.48f, 0.42f), new Vector3(centerX, wallY + 0.45f, 4.1f), stoneTrimMat);
        AddWallBlock("WinStoneTransomTop", new Vector3(18.0f, 0.48f, 0.42f), new Vector3(centerX, wallY + 0.45f, 8.4f), stoneTrimMat);

        // Carved Gothic stone-and-bronze boss rosettes at mullion/transom intersections + lancet arch shoulder brackets
        float[] transomZs = [4.1f, 8.4f];
        foreach (var mx in mullionXs)
        {
            foreach (var tz in transomZs)
            {
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.34f, BottomRadius = 0.38f, Height = 0.24f, RadialSegments = 8 },
                    MaterialOverride = stoneTrimMat,
                    Position = new Vector3(mx, wallY + 0.20f, tz),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = 0.14f, Height = 0.28f, RadialSegments = 10, Rings = 6 },
                    MaterialOverride = bronzeMat,
                    Position = new Vector3(mx, wallY + 0.08f, tz),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }
        }

        // Sculpted stone upper corner corbels & Gothic lancet arch spandrels framing the window jambs cleanly clear of the centered title!
        AddWallBlock("WinCornerCorbelL", new Vector3(1.55f, 0.96f, 1.45f), new Vector3(-2.95f, wallY + 0.15f, 11.20f), stoneTrimMat);
        AddWallBlock("WinCornerCorbelR", new Vector3(1.55f, 0.96f, 1.45f), new Vector3(14.05f, wallY + 0.15f, 11.20f), stoneTrimMat);
        foreach (var side in new[] { -1f, 1f })
        {
            // Diagonal pointed-arch stone rib framing the left/right cathedral lancet bays
            root.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.34f, 0.56f, 3.85f), 0.05f),
                MaterialOverride = stoneTrimMat,
                Position = new Vector3(centerX + side * 6.55f, wallY + 0.25f, 9.75f),
                RotationDegrees = new Vector3(0f, side * -34f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            // Carved stone trefoil tracery ring tucked inside each outer upper lancet corner
            root.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.52f, OuterRadius = 0.66f, Rings = 20, RingSegments = 8 },
                MaterialOverride = stoneTrimMat,
                Position = new Vector3(centerX + side * 5.85f, wallY + 0.30f, 10.15f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        // 4. Forged Iron Curtain Rod + Fluted Velvet Study Drapes flanking the window
        root.AddChild(new MeshInstance3D
        {
            Name = "CurtainRod",
            Mesh = new CylinderMesh { TopRadius = 0.14f, BottomRadius = 0.14f, Height = 23.2f, RadialSegments = 12 },
            MaterialOverride = ironMat,
            Position = new Vector3(centerX, wallY - 1.15f, 11.75f),
            RotationDegrees = new Vector3(0f, 0f, 90f)
        });
        float[] finialXs = [centerX - 11.8f, centerX + 11.8f];
        foreach (var fx in finialXs)
        {
            root.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.34f, Height = 0.68f, RadialSegments = 12, Rings = 8 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(fx, wallY - 1.15f, 11.75f)
            });
        }

        var windowCurtains = new List<MeshInstance3D>(8);
        for (var side = -1; side <= 1; side += 2)
        {
            for (var fold = 0; fold < 4; fold++)
            {
                var cx = centerX + side * (7.78f + fold * 0.84f);
                var gatherShiftX = side * (9.04f - (7.78f + fold * 0.84f));
                var drape = new MeshInstance3D
                {
                    Name = $"StudyCurtain_{(side < 0 ? "L" : "R")}_{fold}",
                    Mesh = CreateGatheredCurtainMesh(
                        topRadius: 0.44f + (fold % 2) * 0.11f,
                        bottomRadius: 0.64f + (fold % 2) * 0.12f,
                        height: 15.6f,
                        gatherOffsetX: gatherShiftX,
                        tieFracFromTop: 0.554f),
                    MaterialOverride = curtainShader,
                    Position = new Vector3(cx, wallY - 1.12f + (fold % 2) * 0.28f, 4.00f),
                    RotationDegrees = new Vector3(90f, 0f, 0f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                drape.SetInstanceShaderParameter("curtain_side", (float)side);
                drape.SetInstanceShaderParameter("fold_index", (float)fold);
                root.AddChild(drape);
                windowCurtains.Add(drape);
            }

            // Sculpted antique-gold braided curtain tie-back sash cinching the hourglass-gathered waist tightly (ZERO protruding bar!)
            var sashX = centerX + side * 9.04f;
            root.AddChild(new MeshInstance3D
            {
                Name = $"CurtainTieBackSash_{(side < 0 ? "L" : "R")}",
                Mesh = new TorusMesh { InnerRadius = 0.84f, OuterRadius = 1.00f, Rings = 24, RingSegments = 10 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(sashX, wallY - 1.12f, 3.15f),
                Scale = new Vector3(1.12f, 0.52f, 0.55f),
                RotationDegrees = new Vector3(90f, 0f, side * -8f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.20f, Height = 0.40f, RadialSegments = 12, Rings = 8 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(centerX + side * 8.06f, wallY - 1.62f, 2.82f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.19f, Height = 0.76f, RadialSegments = 12 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(centerX + side * 8.06f, wallY - 1.62f, 2.24f),
                RotationDegrees = new Vector3(90f, 0f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        // 5. Built-in Dark-Oak Gothic Bookshelves flanking the window (Left & Right alcoves) + warm alcove bounce fills
        BuildBookshelfAlcove(root, new Vector3(-11.2f, wallY - 0.95f, -0.2f), oakPanelMat, bronzeMat, seed: 301);
        BuildBookshelfAlcove(root, new Vector3(22.3f, wallY - 0.95f, -0.2f), oakPanelMat, bronzeMat, seed: 509);
        var shelfLightL = new OmniLight3D
        {
            Name = "BookshelfWarmFillL",
            Position = new Vector3(-10.4f, wallY - 3.1f, 5.8f),
            LightColor = new Color(1.0f, 0.76f, 0.48f),
            LightEnergy = 3.85f,
            OmniRange = 24.0f,
            OmniAttenuation = 0.88f
        };
        root.AddChild(shelfLightL);
        var shelfLightR = new OmniLight3D
        {
            Name = "BookshelfWarmFillR",
            Position = new Vector3(21.5f, wallY - 3.1f, 5.8f),
            LightColor = new Color(1.0f, 0.76f, 0.48f),
            LightEnergy = 3.75f,
            OmniRange = 24.0f,
            OmniAttenuation = 0.88f
        };
        root.AddChild(shelfLightR);
        var bookshelfLights = new List<OmniLight3D> { shelfLightL, shelfLightR };
        // Soft architectural ceiling bounce lifting far stone walls, side alcoves & wainscoting cleanly out of black crush!
        var chamberBounceLight = new OmniLight3D
        {
            Name = "StudyChamberAmbientBounce",
            Position = new Vector3(centerX, 2.2f, 10.8f),
            LightColor = new Color(0.76f, 0.80f, 0.92f),
            LightEnergy = 2.85f,
            OmniRange = 54.0f,
            OmniAttenuation = 0.72f
        };
        root.AddChild(chamberBounceLight);
        // Dedicated far-left architectural stone fill matching the moonlit right stone wall (eliminates far-left #000000 void!)
        var leftWallWarmFill = new OmniLight3D
        {
            Name = "LeftWallArchitecturalFill",
            Position = new Vector3(-15.8f, 3.2f, 5.4f),
            LightColor = new Color(0.78f, 0.82f, 0.96f),
            LightEnergy = 3.15f,
            OmniRange = 28.0f,
            OmniAttenuation = 0.78f
        };
        root.AddChild(leftWallWarmFill);

        // 6. Twin Forged-Bronze Gothic Wall Sconces with Warm Flickering Candles (Rembrandt warm-vs-cool contrast!)
        var sconceLights = new List<OmniLight3D>(2);
        var sconceFlames = new List<Node3D>(2);
        var waxMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.82f, 0.74f, 0.60f),
            Roughness = 0.70f,
            EmissionEnabled = true,
            Emission = new Color(0.32f, 0.18f, 0.06f),
            EmissionEnergyMultiplier = 0.10f
        };
        var flameCoreMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.95f, 0.72f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.82f, 0.36f),
            EmissionEnergyMultiplier = 3.8f
        };
        var flameHaloMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialSoftTexture(),
            AlbedoColor = new Color(1.0f, 0.56f, 0.16f, 0.48f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };

        float[] sconceXs = [-5.45f, 16.55f];
        for (var i = 0; i < sconceXs.Length; i++)
        {
            var sRoot = new Node3D
            {
                Name = $"GothicWallSconce_{i}",
                Position = new Vector3(sconceXs[i], wallY - 1.15f, 4.4f)
            };
            root.AddChild(sRoot);

            // Sculpted Gothic cathedral wall sconce: diamond crest backplate + curved brass scroll bracket + flanged drip bobeche!
            sRoot.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.76f, 0.18f, 2.35f), 0.06f),
                MaterialOverride = bronzeMat
            });
            sRoot.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.86f, 0.22f, 0.86f), 0.04f),
                MaterialOverride = bronzeMat,
                Position = new Vector3(0f, -0.04f, 0.55f),
                RotationDegrees = new Vector3(0f, 45f, 0f)
            });
            sRoot.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.42f, OuterRadius = 0.52f, Rings = 18, RingSegments = 8 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(0f, -0.62f, -0.25f),
                RotationDegrees = new Vector3(0f, 0f, 90f)
            });
            sRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.14f, Height = 0.28f, RadialSegments = 16 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(0f, -1.12f, -0.05f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            sRoot.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.34f, OuterRadius = 0.45f, Rings = 18, RingSegments = 8 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(0f, -1.12f, 0.08f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            sRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.17f, BottomRadius = 0.19f, Height = 1.15f, RadialSegments = 12 },
                MaterialOverride = waxMat,
                Position = new Vector3(0f, -1.12f, 0.62f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            // Sculpted 3D melted wax tear drips cascading down each cathedral sconce candle
            for (var d = 0; d < 3; d++)
            {
                var dAng = d * 2.1f + i * 0.9f;
                var dLen = 0.28f + (d % 2) * 0.18f;
                sRoot.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.032f, BottomRadius = 0.044f, Height = dLen, RadialSegments = 8 },
                    MaterialOverride = waxMat,
                    Position = new Vector3(MathF.Cos(dAng) * 0.175f, -1.12f + MathF.Sin(dAng) * 0.175f, 1.14f - dLen * 0.5f),
                    RotationDegrees = new Vector3(90f, 0f, 0f)
                });
            }

            var flame = new Node3D { Position = new Vector3(0f, -1.12f, 1.38f) };
            sRoot.AddChild(flame);
            flame.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.11f, Height = 0.34f, RadialSegments = 10, Rings = 6 },
                MaterialOverride = flameCoreMat,
                Scale = new Vector3(0.85f, 0.85f, 1.75f)
            });
            flame.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(4.2f, 4.2f) },
                MaterialOverride = flameHaloMat,
                RotationDegrees = new Vector3(90f, 0f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            sconceFlames.Add(flame);

            var sLight = new OmniLight3D
            {
                Name = $"SconceLight_{i}",
                Position = new Vector3(0f, -1.85f, 1.85f),
                LightColor = new Color(1.0f, 0.68f, 0.34f),
                LightEnergy = 3.85f,
                OmniRange = 28.0f,
                OmniAttenuation = 0.95f
            };
            sRoot.AddChild(sLight);
            sconceLights.Add(sLight);
        }

        // 6b. Storytelling Cathedral Window Sill Vignettes (breaks up the bare stone sill in 01/03/05!):
        //     Left Sill: 3-tier dripping cathedral taper candle cluster on cast-bronze dish (shifts crimson at A15!)
        var sillCandleRoot = new Node3D
        {
            Name = "WindowSillCandleCluster",
            Position = new Vector3(centerX - 5.15f, wallY - 0.55f, 0.12f)
        };
        root.AddChild(sillCandleRoot);
        sillCandleRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.72f, BottomRadius = 0.58f, Height = 0.14f, RadialSegments = 20 },
            MaterialOverride = bronzeMat,
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        (float X, float Y, float H, float R)[] sillTapers =
        [
            (-0.18f, 0.08f, 1.25f, 0.14f),
            (0.22f, -0.06f, 0.88f, 0.12f),
            (0.02f, -0.22f, 0.56f, 0.11f)
        ];
        foreach (var (tx, ty, th, tr) in sillTapers)
        {
            sillCandleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = tr * 0.92f, BottomRadius = tr, Height = th, RadialSegments = 12 },
                MaterialOverride = waxMat,
                Position = new Vector3(tx, ty, 0.07f + th * 0.5f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            var sFlame = new Node3D { Position = new Vector3(tx, ty, 0.18f + th) };
            sillCandleRoot.AddChild(sFlame);
            sFlame.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.075f, Height = 0.22f, RadialSegments = 8, Rings = 6 },
                MaterialOverride = flameCoreMat,
                Scale = new Vector3(0.82f, 0.82f, 1.55f)
            });
            sFlame.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(1.9f, 1.9f) },
                MaterialOverride = flameHaloMat,
                RotationDegrees = new Vector3(90f, 0f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            sconceFlames.Add(sFlame);
        }
        var sillLight = new OmniLight3D
        {
            Name = "WindowSillCandleLight",
            Position = new Vector3(0f, -0.55f, 1.55f),
            LightColor = new Color(1.0f, 0.68f, 0.34f),
            LightEnergy = 1.65f,
            OmniRange = 10.5f,
            OmniAttenuation = 1.15f
        };
        sillCandleRoot.AddChild(sillLight);
        sconceLights.Add(sillLight);

        //     Right Sill: Cast-Brass Hunter's Lunar Spyglass on miniature tripod + Cut-Crystal Alchemical Decanter!
        var sillSpyglass = new Node3D
        {
            Name = "WindowSillSpyglass",
            Position = new Vector3(centerX + 5.10f, wallY - 0.55f, 0.10f)
        };
        root.AddChild(sillSpyglass);
        for (var leg = 0; leg < 3; leg++)
        {
            var la = leg * (MathF.Tau / 3f) + 0.4f;
            sillSpyglass.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.032f, BottomRadius = 0.042f, Height = 0.82f, RadialSegments = 8 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(MathF.Cos(la) * 0.24f, MathF.Sin(la) * 0.24f, 0.34f),
                RotationDegrees = new Vector3(90f + MathF.Sin(la) * 24f, 0f, -MathF.Cos(la) * 24f)
            });
        }
        var tubePivot = new Node3D
        {
            Position = new Vector3(0f, 0f, 0.72f),
            RotationDegrees = new Vector3(14f, 0f, -32f)
        };
        sillSpyglass.AddChild(tubePivot);
        tubePivot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.09f, Height = 1.65f, RadialSegments = 14 },
            MaterialOverride = bronzeMat
        });
        tubePivot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.14f, OuterRadius = 0.19f, Rings = 16, RingSegments = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0.78f, 0f)
        });
        var crystalBottleMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.58f, 0.07f, 0.12f, 0.88f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Metallic = 0.12f,
            Roughness = 0.08f,
            ClearcoatEnabled = true,
            Clearcoat = 1.0f,
            EmissionEnabled = true,
            Emission = new Color(0.42f, 0.04f, 0.08f),
            EmissionEnergyMultiplier = 0.45f
        };
        sillSpyglass.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.32f, Height = 0.64f, RadialSegments = 12, Rings = 8 },
            MaterialOverride = crystalBottleMat,
            Position = new Vector3(-1.05f, 0.08f, 0.30f)
        });
        sillSpyglass.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.11f, BottomRadius = 0.14f, Height = 0.34f, RadialSegments = 10 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(-1.05f, 0.08f, 0.68f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });

        // Warm Rembrandt front-fill hearth & cabinet showcase light positioned low-front so the draped velvet folds,
        // carved walnut drawer moldings, brass lock escutcheon, and foreground desk heirlooms all read richly!
        var seatedFillLight = new OmniLight3D
        {
            Name = "SeatedStudyWarmFillLight",
            Position = new Vector3(centerX, -11.4f, 0.6f),
            LightColor = new Color(1.0f, 0.80f, 0.56f),
            LightEnergy = 3.05f,
            OmniRange = 36.0f,
            OmniAttenuation = 0.95f
        };
        root.AddChild(seatedFillLight);
        // Dedicated low-angle showcase fill illuminating carved walnut front drawers & antique-brass keyhole warmly in 02/04/05 (ZERO crushed black front!)
        var boxFrontShowcaseLight = new OmniLight3D
        {
            Name = "BoxFrontShowcaseLight",
            Position = new Vector3(centerX, -10.8f, -2.0f),
            LightColor = new Color(1.0f, 0.80f, 0.52f),
            LightEnergy = 4.35f,
            OmniRange = 30.0f,
            OmniAttenuation = 0.85f
        };
        root.AddChild(boxFrontShowcaseLight);
        // Dedicated window-originating moonlight / blood-eclipse backlight grazing the velvet shroud top, embroidery & desk relics!
        var windowEclipseRimLight = new OmniLight3D
        {
            Name = "WindowEclipseRimLight",
            Position = new Vector3(centerX, wallY - 3.0f, 5.8f),
            LightColor = new Color(0.76f, 0.88f, 1.0f),
            LightEnergy = 2.15f,
            OmniRange = 42.0f,
            OmniAttenuation = 0.78f
        };
        root.AddChild(windowEclipseRimLight);

        // 7. Four Sculpted Volumetric Moonlight God-Rays streaming diagonally from the cathedral panes onto the shrouded desk!
        var beamTex = CreateSoftBeamTexture();
        var beamMats = new List<StandardMaterial3D>(4);
        (Vector3 Pos, Vector2 Size, Vector3 RotDeg)[] shafts =
        [
            (new Vector3(centerX - 3.8f, 5.2f, 4.7f), new Vector2(6.6f, 19.5f), new Vector3(35f, 0f, -11f)),
            (new Vector3(centerX - 0.5f, 4.6f, 4.3f), new Vector2(8.2f, 20.5f), new Vector3(36f, 0f, -7f)),
            (new Vector3(centerX + 3.2f, 5.0f, 4.4f), new Vector2(7.0f, 19.5f), new Vector3(36f, 0f, -9f)),
            (new Vector3(centerX + 6.4f, 5.6f, 4.6f), new Vector2(5.8f, 18.0f), new Vector3(35f, 0f, -13f))
        ];
        for (var i = 0; i < shafts.Length; i++)
        {
            var (pos, size, rot) = shafts[i];
            var mat = new StandardMaterial3D
            {
                AlbedoTexture = beamTex,
                AlbedoColor = new Color(0.72f, 0.88f, 1.0f, 0.135f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
            beamMats.Add(mat);
            root.AddChild(new MeshInstance3D
            {
                Name = $"StudyMoonShaft_{i}",
                Mesh = new QuadMesh { Size = size },
                MaterialOverride = mat,
                Position = pos,
                RotationDegrees = rot,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        // 8. 36 Soft-Bokeh Volumetric Cathedral Dust / Scarlet Ember Motes suspended softly inside the window moonbeams!
        var dustMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialSoftTexture(),
            AlbedoColor = new Color(0.84f, 0.92f, 1.0f, 0.28f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var dustMesh = new QuadMesh { Size = new Vector2(0.42f, 0.42f) };
        var dustMotes = new List<StudyDustMote>(36);
        var dustRng = new Random(20261219);
        for (var m = 0; m < 36; m++)
        {
            var mx = centerX + ((float)dustRng.NextDouble() * 2f - 1f) * 8.6f;
            var my = -2.0f + (float)dustRng.NextDouble() * 14.5f;
            var mz = 0.4f + (float)dustRng.NextDouble() * 8.8f;
            var baseScale = 0.65f + (float)dustRng.NextDouble() * 1.10f;
            var mNode = new MeshInstance3D
            {
                Name = $"StudyDustMote_{m}",
                Mesh = dustMesh,
                MaterialOverride = dustMat,
                Position = new Vector3(mx, my, mz),
                Scale = Vector3.One * baseScale,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            root.AddChild(mNode);
            dustMotes.Add(new StudyDustMote(
                mNode,
                new Vector3(mx, my, mz),
                Phase: (float)dustRng.NextDouble() * Mathf.Tau,
                Speed: 0.40f + (float)dustRng.NextDouble() * 0.55f,
                BaseScale: baseScale));
        }

        return new StudyChamberRig(
            root, windowVistaShader, haloMat, beamMats, windowCurtains, curtainShader, sconceLights, sconceFlames,
            flameCoreMat, flameHaloMat, waxMat, seatedFillLight, chamberBounceLight, leftWallWarmFill, bookshelfLights,
            boxFrontShowcaseLight, windowEclipseRimLight, dustMotes, dustMat);
    }

    private static ShaderMaterial CreateGothicWindowVistaMaterial(Texture2D? moonTex)
    {
        var shader = new Shader
        {
            Code = """
            shader_type spatial;
            render_mode unshaded;

            uniform sampler2D u_window_tex : source_color, filter_linear_mipmap_anisotropic;
            uniform float u_eclipse : hint_range(0.0, 1.0) = 0.0;
            uniform float u_time = 0.0;

            float hash12(vec2 p) {
                vec3 p3 = fract(vec3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return fract((p3.x + p3.y) * p3.z);
            }

            // Crisp flapping Gothic bat silhouette mask in window UV space
            float bat_silhouette(vec2 uv, vec2 center, float scale, float flap_phase) {
                vec2 d = (uv - center) / scale;
                d.x *= 1.44;
                float ax = abs(d.x);
                if (ax > 1.25 || abs(d.y) > 0.85) return 0.0;
                float flap = sin(flap_phase) * 0.34;
                float wing_y = flap * smoothstep(0.10, 0.95, ax) - 0.18 * ax * ax;
                float top_edge = wing_y + 0.24 * (1.0 - ax * 0.62);
                float scallop = 0.07 * abs(sin(ax * 9.5));
                float bot_edge = wing_y - 0.14 * (1.0 - ax * 0.45) + scallop;
                float body = step(length(d * vec2(2.6, 1.8)), 0.36);
                float wing = step(ax, 1.08) * step(bot_edge, d.y) * step(d.y, top_edge);
                return clamp(max(body, wing), 0.0, 1.0);
            }

            void fragment() {
                vec3 tex = texture(u_window_tex, UV).rgb;
                float luma = dot(tex, vec3(0.299, 0.587, 0.114));

                // Stage 1: Progressive sky palette shift (A0 cool silver-indigo -> A7 ember-crimson -> A15 apocalyptic blood sky)
                vec3 silver_grade = tex * vec3(0.96, 1.00, 1.08);
                vec3 copper_grade = vec3(
                    pow(tex.r, 0.82) * 1.38 + luma * 0.18,
                    tex.g * 0.44 + luma * 0.08,
                    tex.b * 0.36 + luma * 0.06
                );
                vec3 crimson_grade = vec3(
                    pow(luma, 0.72) * 1.42 + tex.r * 0.28,
                    tex.g * 0.15 + pow(luma, 1.7) * 0.10,
                    tex.b * 0.17 + pow(luma, 1.8) * 0.12
                );
                vec3 col = mix(silver_grade, copper_grade, smoothstep(0.0, 0.52, u_eclipse));
                col = mix(col, crimson_grade, smoothstep(0.45, 1.0, u_eclipse));

                // Moon coordinates aligned precisely to env_moon_window.png's glowing lunar disc
                vec2 moon_uv = vec2(0.456, 0.338);
                vec2 rel = UV - moon_uv;
                rel.x *= 1.444;
                float dist = length(rel);
                float moon_rad = 0.118;

                // Stage 2 (A4..A11): Encroaching lunar umbra shadow gliding across the moon face + copper crescent rim
                float eclipse_t = smoothstep(0.20, 0.86, u_eclipse);
                vec2 shadow_off = vec2(mix(0.28, 0.008, eclipse_t), mix(-0.06, 0.0, eclipse_t));
                float s_dist = length(rel - shadow_off);
                float umbra_mask = 1.0 - smoothstep(moon_rad * 0.82, moon_rad * 1.04, s_dist);
                float moon_disc = 1.0 - smoothstep(moon_rad * 0.90, moon_rad * 1.15, dist);

                // Darken the eclipsed lunar interior progressively into a pitch-black core by A12..A15
                float core_dark = umbra_mask * moon_disc * smoothstep(0.22, 0.88, u_eclipse);
                col = mix(col, vec3(0.025, 0.004, 0.009), core_dark * mix(0.68, 0.97, smoothstep(0.65, 1.0, u_eclipse)));

                // Fiery blood-eclipse corona & rotating wisps surging brightly at A12..A15!
                float corona_phase = smoothstep(0.60, 1.0, u_eclipse);
                float ang = atan(rel.y, rel.x);
                float wisp = 0.78 + 0.22 * sin(ang * 7.0 + u_time * 1.25) * cos(ang * 4.0 - u_time * 0.85);
                float ring_core = exp(-pow((dist - moon_rad * 0.96) / 0.024, 2.0));
                float ring_halo = exp(-pow((dist - moon_rad * 1.12) / 0.115, 2.0));
                vec3 corona_col = mix(vec3(1.0, 0.30, 0.14), vec3(1.0, 0.12, 0.18), corona_phase);
                col += corona_col * (ring_core * 1.55 + ring_halo * 0.42) * wisp * corona_phase;
                // Subtle crimson crescent glow during mid-eclipse A4..A10
                float crescent_glow = (1.0 - umbra_mask) * moon_disc * smoothstep(0.18, 0.55, u_eclipse) * (1.0 - 0.55 * corona_phase);
                col += vec3(0.95, 0.20, 0.16) * crescent_glow * 0.48;

                // Stage 2+ (A4..A15): Flapping bat silhouettes wheeling across the moonlit window sky
                float bat_vis = smoothstep(0.24, 0.42, u_eclipse);
                if (bat_vis > 0.01) {
                    float bats = 0.0;
                    for (int i = 0; i < 4; i++) {
                        float fi = float(i);
                        float speed = 0.048 + fi * 0.012;
                        float bx = fract(0.18 + fi * 0.23 + u_time * speed * (i % 2 == 0 ? 1.0 : -1.0));
                        float by = 0.22 + fi * 0.068 + 0.025 * sin(u_time * 1.4 + fi * 2.1);
                        float bscale = 0.016 + mod(fi, 2.0) * 0.007;
                        bats = max(bats, bat_silhouette(UV, vec2(bx, by), bscale, u_time * 9.5 + fi * 1.9));
                    }
                    col = mix(col, vec3(0.02, 0.005, 0.01), bats * bat_vis * 0.88);
                }

                // Stage 3+ (A8..A15): Flickering distant crimson cathedral spire watchfire beacons along lower horizon
                float spire_vis = smoothstep(0.48, 0.68, u_eclipse);
                if (spire_vis > 0.01) {
                    vec2 b1 = vec2(0.305, 0.725);
                    vec2 b2 = vec2(0.615, 0.675);
                    vec2 b3 = vec2(0.735, 0.735);
                    float f1 = 0.78 + 0.22 * sin(u_time * 6.4 + 0.5);
                    float f2 = 0.78 + 0.22 * sin(u_time * 7.8 + 2.1);
                    float f3 = 0.78 + 0.22 * sin(u_time * 5.6 + 4.0);
                    float beacons = exp(-length((UV - b1) * vec2(1.44, 1.0)) * 52.0) * f1
                                  + exp(-length((UV - b2) * vec2(1.44, 1.0)) * 46.0) * f2
                                  + exp(-length((UV - b3) * vec2(1.44, 1.0)) * 56.0) * f3;
                    col += vec3(1.0, 0.20, 0.14) * beacons * spire_vis * 1.35;

                    // Diagonal drifting scarlet ash & blood-rain streaks across the cold night glass
                    vec2 ash_uv = vec2(UV.x * 26.0 + UV.y * 5.0, UV.y * 18.0 - u_time * 2.2);
                    vec2 cell = floor(ash_uv);
                    vec2 loc = fract(ash_uv) - 0.5;
                    float rnd = hash12(cell);
                    float streak = smoothstep(0.11, 0.0, abs(loc.x - (rnd - 0.5) * 0.45))
                                 * smoothstep(0.32, 0.0, abs(loc.y))
                                 * step(0.84, rnd);
                    col += vec3(1.0, 0.24, 0.18) * streak * spire_vis * 0.42;
                }

                // Stage 4 (A12..A15): Periodic forked crimson cloud lightning & faint arcane border seal runes
                float storm_vis = smoothstep(0.74, 0.96, u_eclipse);
                if (storm_vis > 0.01) {
                    float cycle = fract(u_time * 0.23);
                    float bolt_flash = (smoothstep(0.0, 0.015, cycle) * (1.0 - smoothstep(0.015, 0.09, cycle)))
                                     + 0.65 * (smoothstep(0.11, 0.125, cycle) * (1.0 - smoothstep(0.125, 0.19, cycle)));
                    float bolt_x = 0.68 + 0.028 * sin(UV.y * 28.0 + floor(u_time * 0.23) * 7.0) + 0.014 * cos(UV.y * 62.0);
                    float bolt = exp(-abs(UV.x - bolt_x) * 165.0) * smoothstep(0.56, 0.14, UV.y);
                    float cloud_glow = exp(-length((UV - vec2(0.68, 0.26)) * vec2(1.44, 1.0)) * 4.2);
                    col += vec3(1.0, 0.42, 0.46) * (bolt * 2.1 + cloud_glow * 0.45) * (0.28 + 0.95 * bolt_flash) * storm_vis;

                    // Subtle glowing arcane seal rune filigree hugging the left/right stone jamb borders
                    float edge_band = smoothstep(0.12, 0.02, min(UV.x, 1.0 - UV.x)) * smoothstep(0.15, 0.35, UV.y) * smoothstep(0.88, 0.72, UV.y);
                    float rune_pat = smoothstep(0.76, 0.95, abs(sin(UV.y * 44.0) * cos(UV.x * 90.0)));
                    float rune_pulse = 0.65 + 0.35 * sin(u_time * 2.4 + UV.y * 8.0);
                    col += vec3(1.0, 0.16, 0.20) * edge_band * rune_pat * rune_pulse * storm_vis * 0.55;
                }

                ALBEDO = col;
                EMISSION = col * mix(0.86, 1.18, u_eclipse);
            }
            """
        };

        var mat = new ShaderMaterial { Shader = shader };
        if (moonTex is not null)
            mat.SetShaderParameter("u_window_tex", moonTex);
        mat.SetShaderParameter("u_eclipse", 0.0f);
        mat.SetShaderParameter("u_time", 0.0f);
        return mat;
    }

    private static ShaderMaterial CreateGothicCurtainMaterial()
    {
        var shader = new Shader
        {
            Code = """
            shader_type spatial;
            render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

            uniform sampler2D u_albedo : source_color, filter_linear_mipmap_anisotropic;
            uniform float u_blood_moon : hint_range(0.0, 1.0) = 0.0;

            instance uniform float curtain_side = -1.0;
            instance uniform float fold_index = 0.0;

            varying vec3 v_world_pos;
            varying vec3 v_world_nrm;

            void vertex() {
                v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                v_world_nrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
            }

            void fragment() {
                // Rich cathedral midnight-indigo damask velvet with sculpted micro-pleats & woven sheen (ZERO smooth bare tube!)
                vec2 tile_uv = vec2(UV.x * 3.0, UV.y * 6.0);
                vec3 tex = texture(u_albedo, tile_uv).rgb;
                float micro_pleat = 0.78 + 0.26 * sin(UV.x * 31.4159 + fold_index * 1.4) + 0.12 * cos(UV.y * 14.0 + UV.x * 12.0);
                float weave = (0.50 + 0.78 * dot(tex, vec3(0.38, 0.42, 0.20))) * micro_pleat;

                vec3 base_indigo = mix(vec3(0.060, 0.076, 0.148), vec3(0.11, 0.052, 0.095), u_blood_moon * 0.72);
                vec3 fold_hi = mix(vec3(0.125, 0.155, 0.265), vec3(0.24, 0.092, 0.145), u_blood_moon * 0.78);

                // Sculpted cylindrical fold chiaroscuro facing camera (-Y) + inner window edge (+X for left, -X for right)
                vec3 wn = normalize(v_world_nrm);
                float front_face = clamp(-wn.y * 0.65 + 0.42, 0.20, 1.0);
                float toward_window = clamp(-curtain_side * wn.x, 0.0, 1.0);
                float inner_fold_weight = exp(-fold_index * 0.55);

                // Luminous moonlight / Blood-Moon rim grazing the inner window-facing drapery pleats!
                float ndotv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
                float fresnel = pow(1.0 - ndotv, 2.2);
                vec3 moon_rim_col = mix(vec3(0.56, 0.78, 1.0), vec3(1.0, 0.22, 0.28), u_blood_moon);
                float rim_strength = (toward_window * 0.78 + fresnel * 0.45) * (0.45 + 0.85 * inner_fold_weight);

                // Antique-gold woven Gothic hem border along the lower curtain edge (eliminates raw black blocks in 05!)
                float hem_band = smoothstep(0.90, 0.935, UV.y) * (1.0 - smoothstep(0.965, 0.99, UV.y));
                float hem_accent = smoothstep(0.865, 0.88, UV.y) * (1.0 - smoothstep(0.885, 0.90, UV.y));
                float gold_trim = clamp(hem_band + hem_accent * 0.65, 0.0, 1.0);

                vec3 fabric = mix(base_indigo, fold_hi, front_face * 0.75) * weave;
                vec3 gold_col = vec3(0.66, 0.50, 0.22) * (0.72 + 0.48 * front_face);
                vec3 col = mix(fabric, gold_col, gold_trim);

                // Warm sconce catchlight on outer folds (shifts to crimson ritual candlelight in Blood Moon!) + cool/crimson moonlight backlight!
                vec3 sconce_col = mix(vec3(0.92, 0.58, 0.26), vec3(1.0, 0.12, 0.16), u_blood_moon);
                vec3 sconce_catch = sconce_col * clamp(curtain_side * wn.x, 0.0, 1.0) * (0.16 + 0.14 * (fold_index / 3.0));
                vec3 emit = fabric * (0.18 + 0.16 * front_face)
                          + moon_rim_col * (rim_strength * 0.44)
                          + sconce_catch * 0.42
                          + gold_col * (gold_trim * 0.32);

                ALBEDO = col;
                METALLIC = mix(0.0, 0.52, gold_trim);
                ROUGHNESS = mix(0.95, 0.44, gold_trim);
                SPECULAR = mix(0.04, 0.34, gold_trim);
                EMISSION = emit * 0.86;
            }
            """
        };
        var mat = new ShaderMaterial { Shader = shader };
        var tex = LoadSpriteTexture("pbr_velvet_albedo.png");
        if (tex is not null)
            mat.SetShaderParameter("u_albedo", tex);
        return mat;
    }

    /// <summary>
    ///     Builds the high-resolution subdivided 3D embroidered crimson velvet shroud draped naturally
    ///     over the walnut collector's box with GPU cloth-wave peel &amp; hover ripple animation.
    /// </summary>
    public static VelvetShroudRig BuildTableShroud(Node3D stage)
    {
        ArgumentNullException.ThrowIfNull(stage);
        var root = new Node3D { Name = "VelvetTableShroud" };
        stage.AddChild(root);

        var mesh = CreateDrapedClothMesh(cols: 120, rows: 84);
        var shader = new Shader
        {
            Code = """
            shader_type spatial;
            // OPAQUE hardware Z-buffered rendering guarantees accurate depth sorting across every drape fold, hem, and box wall.
            render_mode cull_disabled, depth_draw_opaque, diffuse_burley, specular_schlick_ggx;

            uniform sampler2D u_albedo : source_color, filter_linear_mipmap_anisotropic;
            uniform sampler2D u_normal : hint_normal, filter_linear_mipmap_anisotropic;
            uniform float u_lift : hint_range(0.0, 1.0) = 0.0;
            uniform float u_hover : hint_range(0.0, 1.0) = 0.0;
            uniform float u_time = 0.0;
            uniform float u_blood_moon : hint_range(0.0, 1.0) = 0.0;

            varying float v_crest_mask;
            varying float v_arch_mask;
            varying float v_pleat_shade;
            varying float v_hover_crease;
            varying float v_lift_fold;
            varying float v_skirt_depth;

            void vertex() {
                // UV.y = 0 at near/front hem (-Y), UV.y = 1 at far/back hem (+Y)
                float skirt_depth = clamp((0.64 - VERTEX.z) / 5.60, 0.0, 1.0);
                v_skirt_depth = skirt_depth;
                float edge_x = abs(UV.x * 2.0 - 1.0) / 0.684;
                float edge_y = abs(UV.y * 2.0 - 1.0) / 0.528;
                float skirt_mask = clamp(max(edge_x, edge_y) - 0.88, 0.0, 1.0);

                // Deep organic hanging velvet flute shading matching sculpted gravity waterfall pleats (NEVER flat wallpaper!)
                float front_flute = sin((UV.x * 2.0 - 1.0) * 21.991 + 0.35) * 0.56 + cos((UV.x * 2.0 - 1.0) * 37.699) * 0.28;
                float ang = atan(UV.y * 2.0 - 1.0, UV.x * 2.0 - 1.0);
                float radial_flute = sin(ang * 14.0) * 0.58 + cos(ang * 24.0 + 0.65) * 0.42;
                v_pleat_shade = skirt_depth * (0.5 + 0.5 * mix(radial_flute, front_flute, smoothstep(0.32, 0.0, UV.y)));
                v_hover_crease = 0.0;
                v_lift_fold = 0.0;

                // Gentle idle velvet breath strictly outward & upward on hanging hem (ZERO inward clipping!)
                float hem_flutter = skirt_mask * 0.025 * (0.5 + 0.5 * sin(u_time * 1.7 + UV.x * 8.0 + UV.y * 5.0));
                VERTEX.z += hem_flutter;

                // Tactile AAA Hover Affordance: STRICTLY MONOTONIC GRACEFUL C2 CENTER-GAP ARCH LIFT revealing antique-brass keyhole & ring pull!
                // Enforces dZ/d(UV.y) >= 0 and monotonic forward -Y clearance peaking at UV.y = 0 so the braided gold hem NEVER folds over or clips!
                float dx_h = (UV.x - 0.5);
                float arch_x = smoothstep(0.175, 0.0, abs(dx_h));
                float arch_y = smoothstep(0.28, 0.0, UV.y);
                float arch_peel = arch_x * arch_y;
                if (u_hover > 0.001) {
                    float curl = arch_peel * arch_peel * (3.0 - 2.0 * arch_peel);
                    float fan_ang = atan(UV.y + 0.065, dx_h * 1.48);
                    float fan_env = smoothstep(0.27, 0.0, abs(dx_h)) * smoothstep(0.50, 0.04, UV.y);
                    // Subtle radial tension flutes fanning cleanly upward above the smooth unbroken velvet arch apex!
                    float apex_calm = smoothstep(0.025, 0.115, abs(dx_h) + UV.y * 0.65);
                    float radial_waves = (sin(fan_ang * 10.0) * 0.62 + cos(fan_ang * 18.0 + UV.y * 5.0) * 0.38) * apex_calm;
                    float radial_ridge = radial_waves * fan_env * skirt_depth;
                    float ripple = 0.98 + 0.02 * sin(u_time * 2.6 + dx_h * 10.0);

                    VERTEX.z += u_hover * (curl * (3.22 * skirt_depth + 0.14) * ripple + radial_ridge * 0.22);
                    VERTEX.y -= u_hover * (curl * (0.72 * skirt_depth + 0.10) + max(0.0, radial_ridge) * 0.18);
                    // Gentle horizontal velvet tension drawing flanking pleats smoothly inward without pinching the arch shoulders!
                    VERTEX.x -= sign(dx_h) * fan_env * skirt_depth * u_hover * 0.32 * smoothstep(0.035, 0.14, abs(dx_h));
                    v_hover_crease = radial_waves * fan_env * u_hover * 1.40;
                }

                // AAA MATHEMATICALLY FOLD-PROOF C-INFINITY MONOTONIC VELVET UNVEIL (d(eff_x)/d(UV.x) > 0 everywhere -> ZERO backface curl or sharp fin!)
                if (u_lift > 0.001) {
                    float eff_x = 0.84 - log(1.0 + exp((0.84 - UV.x) * 14.0)) / 14.0;
                    float diag_delay = (0.84 - eff_x) * 0.86 + max(0.0, UV.y - 0.24) * 0.18;
                    float lift_drive = pow(u_lift, 0.72) * 1.94;
                    float local_t = smoothstep(0.0, 0.84, lift_drive - diag_delay * 0.68);
                    // Wait until skirt clears box top (local_t >= 0.38) before pulling backward (+Y) -> ZERO box-wall interpenetration in 04!
                    float sweep_t = smoothstep(0.38, 0.76, local_t);
                    float sweep_ease = sweep_t * sweep_t * (3.0 - 2.0 * sweep_t);

                    // Strong concave catenary curve so top gold edge sweeps organically like heavy draped velvet!
                    float catenary_t = pow(local_t, 1.62);

                    // Hand grabs smoothly on the top right shoulder so BOTH front & right hems hang naturally below!
                    float grab_focus = smoothstep(0.30, 0.80, UV.x) * smoothstep(1.0, 0.80, UV.x)
                                     * smoothstep(0.0, 0.28, UV.y) * smoothstep(0.95, 0.24, UV.y);
                    float arc_env = sin(local_t * 3.14159);

                    // Supple heavy-velvet gravity drape: sleeker sheet silhouette with natural trailing edge drape (ZERO inflated quilt cushion in 04!)
                    float skirt_relax = smoothstep(0.0, 0.60, local_t) * skirt_depth * 2.05;
                    float right_tail = smoothstep(0.62, 1.0, UV.x);
                    float tail_gravity_droop = right_tail * (1.52 + skirt_depth * 0.72) * smoothstep(0.08, 0.55, local_t);

                    // Sculpted converging diagonal pull-tension drapery folds fanning organically from the lifted grab corner (NO smooth inflated double-pillow!)
                    float pull_env = smoothstep(0.04, 0.22, local_t) * (1.0 - smoothstep(0.65, 0.96, local_t));
                    float pull_ray = atan(UV.y - 0.14, 0.88 - UV.x);
                    float raw_diag = sin((UV.x * 1.55 - UV.y * 0.96) * 18.0 - u_lift * 11.0 + pull_ray * 4.5) * 0.56
                                   + cos((UV.x * 0.92 - UV.y * 1.32) * 13.0 + u_lift * 6.5) * 0.30
                                   + sin((UV.x * 2.25 + UV.y * 0.70) * 23.0) * 0.14;
                    float sharp_ridge = sign(raw_diag) * pow(abs(raw_diag), 0.78);
                    float diag_wrinkles = sharp_ridge * 0.88 * pull_env;

                    // Graceful wide silk drapery billows + expressive secondary velvet hem wave along the sweeping edge!
                    float fold_phase = (UV.x * 0.72 + UV.y * 0.45) * 9.5 - u_lift * 7.5;
                    float cross_phase = (UV.x * 0.48 - UV.y * 0.55) * 7.5 + u_lift * 4.5;
                    float billow_fold = (sin(fold_phase) * 0.64 + cos(cross_phase) * 0.36) * arc_env * smoothstep(0.0, 0.16, UV.y);
                    float hem_wave = (sin(UV.x * 22.0 - u_lift * 12.0) * 0.62 + cos(UV.x * 35.0 + UV.y * 9.0) * 0.38) * 0.50 * skirt_depth * pull_env;
                    v_lift_fold = billow_fold + diag_wrinkles * 2.85 + hem_wave * 1.85;

                    // Supple gravity-weighted peel: trailing right edge arches gracefully clear of the mahogany chest corner with zero clipping!
                    float front_wall_clear = -sin(min(1.0, local_t / 0.42) * 3.14159) * skirt_depth * (1.0 - UV.y) * 0.46;
                    float lift_z = skirt_relax
                                 + catenary_t * 12.60
                                 + arc_env * (1.25 + 0.92 * grab_focus)
                                 - tail_gravity_droop
                                 + billow_fold * 0.54
                                 + diag_wrinkles * smoothstep(0.0, 0.18, UV.y)
                                 + hem_wave;

                    float pull_y = front_wall_clear + sweep_ease * (22.0 + 2.2 * grab_focus) + billow_fold * 0.24;
                    float pull_x = -sweep_ease * (16.0 + 2.4 * grab_focus) + billow_fold * 0.24;

                    VERTEX.z += lift_z;
                    VERTEX.y += pull_y;
                    VERTEX.x += pull_x;
                }

                float dx_c = (UV.x - 0.5) * 2.0;
                float dy_c = (UV.y - 0.5) * 1.35;
                v_crest_mask = 1.0 - smoothstep(0.24, 0.38, length(vec2(dx_c, dy_c)));
                v_arch_mask = arch_peel;
            }

            void fragment() {
                float ndotv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
                vec4 tex = texture(u_albedo, UV);
                vec3 nrm = texture(u_normal, UV).rgb;
                float lum = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
                float gold_mask = smoothstep(0.28, 0.46, lum);

                if (!FRONT_FACING) {
                    // TRUE DOUBLE-SIDED MATTE DARK BURGUNDY WOVEN SILK LINING (ZERO coral plastic, ZERO mirrored crest, ZERO pitch-black void!)
                    float twill = 0.86 + 0.14 * sin((UV.x * 260.0 + UV.y * 190.0)) * cos((UV.x * 110.0 - UV.y * 160.0));
                    float soft_damask = 0.86 + 0.22 * sin(UV.x * 36.0) * cos(UV.y * 26.0);
                    vec3 lining_base = mix(vec3(0.30, 0.056, 0.082), vec3(0.34, 0.058, 0.078), u_blood_moon * 0.35) * twill * soft_damask;

                    float edge_d = min(min(UV.x, 1.0 - UV.x), min(UV.y, 1.0 - UV.y));
                    float selvedge = smoothstep(0.015, 0.008, edge_d);
                    float inner_stitch = smoothstep(0.025, 0.021, edge_d) * smoothstep(0.017, 0.020, edge_d) * 0.62;
                    float back_gold = clamp(selvedge + inner_stitch, 0.0, 1.0);
                    vec3 back_gold_col = vec3(0.86, 0.68, 0.32) * (0.78 + 0.30 * ndotv);

                    float wave_chiaro = sin((UV.x * 0.68 + UV.y * 0.74) * 13.0 - u_lift * 7.5) * 0.55
                                      + cos((UV.x * 0.45 - UV.y * 0.85) * 9.5 + u_lift * 5.0) * 0.45;
                    float fold_s = clamp(0.74 + v_lift_fold * 0.44 + wave_chiaro * 0.28, 0.34, 1.34);
                    float velvet_rim = pow(1.0 - ndotv, 2.2) * 0.46;
                    vec3 warm_bounce = vec3(0.46, 0.16, 0.12) * (0.42 + 0.42 * fold_s) * clamp(u_lift * 2.5, 0.30, 1.0);
                    vec3 col_back = mix(lining_base * fold_s, back_gold_col, back_gold) + vec3(0.38, 0.09, 0.11) * velvet_rim;

                    ALBEDO = col_back;
                    NORMAL_MAP = nrm;
                    NORMAL_MAP_DEPTH = 0.75;
                    METALLIC = mix(0.0, 0.46, back_gold);
                    ROUGHNESS = mix(0.86, 0.40, back_gold);
                    SPECULAR = mix(0.08, 0.34, back_gold);
                    // Warm upward bounce light from illuminated gem board & lit braziers below keeps soaring silk folds lushly visible!
                    EMISSION = lining_base * (0.64 * fold_s) + warm_bounce * (0.36 * (1.0 - back_gold))
                             + vec3(0.36, 0.085, 0.105) * (velvet_rim * 0.48)
                             + back_gold_col * (back_gold * 0.36);
                } else {
                    vec3 velvet_tint = mix(vec3(0.98, 0.92, 0.94), vec3(1.06, 0.84, 0.84), u_blood_moon * 0.45);
                    vec3 tint_final = mix(velvet_tint, vec3(1.04, 0.98, 0.88), gold_mask);

                    // Sculpted gravity-pleat chiaroscuro + tactile hover tension creases + billowing lift folds (EXACT exposure parity across 01-04!)
                    float fold_ao = mix(0.54, 1.36, v_pleat_shade);
                    float hover_crease_shade = clamp(1.0 + v_hover_crease * 0.24, 0.68, 1.04);
                    float lift_fold_shade = clamp(1.0 + v_lift_fold * 0.52, 0.50, 1.22);
                    vec3 col = tex.rgb * tint_final * fold_ao * clamp(hover_crease_shade * lift_fold_shade, 0.52, 1.24);

                    // Lush sculpted velvet drapery sheen across FULL front vertical face from upper lip down to hem (eliminates upper-third dark crush in 01-03!)
                    float pleat_ridge = pow(clamp(v_pleat_shade, 0.0, 1.0), 1.25);
                    float arch_damp = 1.0 - v_arch_mask * u_hover * 0.72;
                    float skirt_fill_curve = pow(max(0.0, v_skirt_depth), 0.58);
                    float front_skirt_fill = skirt_fill_curve * (1.0 - UV.y) * (0.34 + 0.50 * pleat_ridge) * (1.0 - u_lift * 0.35) * arch_damp;
                    float right_moon_drape = skirt_fill_curve * (1.0 - UV.y) * smoothstep(0.36, 0.96, UV.x) * (0.50 + 0.52 * pleat_ridge) * arch_damp;
                    col += vec3(0.40, 0.068, 0.094) * front_skirt_fill;
                    col += (tex.rgb * vec3(0.76, 0.24, 0.30) + mix(vec3(0.28, 0.11, 0.16), vec3(0.34, 0.078, 0.105), u_blood_moon)) * right_moon_drape;

                    // Soft rolled velvet cuff shadow strictly ABOVE the braided gold hem (preserves gleaming gold trim across 02 arch apex!)
                    float rolled_hem_shadow = smoothstep(0.065, 0.022, UV.y) * smoothstep(0.015, 0.032, UV.y) * v_arch_mask * u_hover * (1.0 - gold_mask);
                    col *= (1.0 - rolled_hem_shadow * 0.52);

                    // Restrained plush crushed-velvet grazing rim sheen (damped on hover arch crest to keep deep burgundy velvet!)
                    float velvet_sheen = min(0.16, pow(1.0 - ndotv, 2.8) * (1.0 - gold_mask) * 0.22) * arch_damp;
                    col += vec3(0.32, 0.058, 0.082) * velvet_sheen;

                    // Deep burgundy-charcoal grazing velvet sheen (eliminates chalky magenta-pink Fresnel crest blowout during 04 sweep!)
                    float back_edge = smoothstep(0.54, 0.82, UV.y) * (1.0 - v_skirt_depth * 0.55);
                    float moon_rim = pow(1.0 - ndotv, 2.5) * back_edge * (1.0 - smoothstep(0.02, 0.14, u_lift));
                    vec3 moon_sheen = mix(vec3(0.22, 0.18, 0.26), vec3(0.42, 0.10, 0.13), u_blood_moon);
                    col = mix(col, moon_sheen, clamp(moon_rim * 0.42 * (1.0 - gold_mask), 0.0, 0.44));

                    // Warm golden-amber candelabra bounce illumination (turns blood-crimson under Blood Moon!) spilling onto the left velvet flank!
                    float candle_dist = length(vec2((UV.x - 0.06) * 2.3, (UV.y - 0.10) * 2.0));
                    float candle_bounce = exp(-candle_dist * candle_dist * 3.2) * (1.0 - smoothstep(0.10, 0.55, u_lift));
                    vec3 candle_col = mix(vec3(1.0, 0.56, 0.18), vec3(1.0, 0.10, 0.15), u_blood_moon);
                    vec3 candle_warm = candle_col * (candle_bounce * mix(0.34, 0.46, u_blood_moon));
                    col += candle_warm * 0.72;

                    // Restrained deep-burgundy silhouette rim strictly clear of the bottom gold hem (ZERO magenta rim line along lifted right hem in 04!)
                    float lifted_wing_rim = smoothstep(0.04, 0.16, u_lift) * smoothstep(0.68, 0.96, UV.x) * smoothstep(0.06, 0.20, UV.y) * pow(1.0 - ndotv, 4.4);
                    vec3 wing_rim_col = mix(vec3(0.24, 0.16, 0.22), vec3(0.44, 0.12, 0.15), u_blood_moon);
                    col += wing_rim_col * lifted_wing_rim * 0.18;

                    // Plush matte crimson-damask depth across lifted folds in 04 (ZERO wet-plastic red specular glare!)
                    float lift_bounce_env = smoothstep(0.04, 0.22, u_lift);
                    float lift_chiaro = clamp(0.68 + v_lift_fold * 0.46, 0.42, 1.16);
                    float trailing_flap_fill = smoothstep(0.56, 0.96, UV.x) * (1.0 - smoothstep(0.0, 0.62, UV.y)) * lift_bounce_env;
                    float right_velvet_sheen = smoothstep(0.64, 0.96, UV.x) * smoothstep(0.05, 0.18, UV.y) * pow(1.0 - ndotv, 2.6) * lift_bounce_env * (1.0 - gold_mask);
                    vec3 airborne_velvet_bounce = (tex.rgb * tint_final * 0.22 + vec3(0.08, 0.014, 0.020) * (1.0 - gold_mask)) * lift_chiaro * lift_bounce_env;
                    col += airborne_velvet_bounce * 0.36 + (tex.rgb * vec3(0.42, 0.12, 0.14) + vec3(0.16, 0.032, 0.042)) * trailing_flap_fill * (0.45 + 0.35 * lift_chiaro);
                    col += vec3(0.18, 0.036, 0.048) * right_velvet_sheen * 0.22;

                    // Crisp animated golden shimmer across Hunter Guild Medallion + restrained moody burgundy emission floor
                    float sweep = exp(-pow((UV.x * 1.4 + UV.y * 0.6 - fract(u_time * 0.45) * 2.6 + 0.3) * 4.5, 2.0));
                    vec3 emit = vec3(0.94, 0.76, 0.36) * gold_mask * (0.12 + u_hover * (0.30 * v_crest_mask + 0.26 * sweep * v_crest_mask + 0.10) + lift_bounce_env * 0.14);
                    emit += vec3(0.20, 0.034, 0.050) * (1.0 - gold_mask) * (0.14 + front_skirt_fill * 0.60 + right_moon_drape * 0.95);
                    emit += airborne_velvet_bounce * 0.22 + wing_rim_col * lifted_wing_rim * 0.08 + vec3(0.18, 0.036, 0.044) * trailing_flap_fill * 0.36 + vec3(0.16, 0.032, 0.044) * right_velvet_sheen * 0.14;
                    emit += vec3(0.46, 0.32, 0.12) * v_arch_mask * u_hover * 0.06;
                    emit += moon_sheen * (moon_rim * 0.24) + candle_warm * 0.38;

                    ALBEDO = col;
                    NORMAL_MAP = nrm;
                    NORMAL_MAP_DEPTH = mix(0.86, 1.15, gold_mask);
                    METALLIC = mix(0.0, 0.64, gold_mask);
                    ROUGHNESS = mix(0.96, 0.36, gold_mask);
                    SPECULAR = mix(0.010, 0.42, gold_mask);
                    EMISSION = emit;
                }
            }
            """
        };

        var clothMat = new ShaderMaterial { Shader = shader };
        var albedoTex = LoadSpriteTexture("pbr_shroud_albedo.png");
        var normalTex = LoadSpriteTexture("pbr_shroud_normal.png");
        if (albedoTex is not null)
            clothMat.SetShaderParameter("u_albedo", albedoTex);
        if (normalTex is not null)
            clothMat.SetShaderParameter("u_normal", normalTex);

        var clothMesh = new MeshInstance3D
        {
            Name = "VelvetShroudMesh",
            Mesh = mesh,
            MaterialOverride = clothMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(clothMesh);

        // Grounded dark velvet overhang cast-shadow crescent directly under the lifted hover arch apex onto the upper brass lock & wood!
        var hoverCastShadowMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialSoftTexture(),
            AlbedoColor = new Color(0.006f, 0.003f, 0.008f, 0.0f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var hoverCastShadow = new MeshInstance3D
        {
            Name = "HoverArchCastShadow",
            Mesh = new QuadMesh { Size = new Vector2(9.4f, 4.0f) },
            MaterialOverride = hoverCastShadowMat,
            Position = new Vector3(5.55f, -6.16f, -1.32f),
            RotationDegrees = new Vector3(90f, 0f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        root.AddChild(hoverCastShadow);

        // Delicate moonlit dust motes stirred softly into the air as the heavy crimson velvet sweeps upward in 04!
        var moteMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialSoftTexture(),
            AlbedoColor = new Color(0.86f, 0.92f, 1.0f, 0.55f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var liftDustMotes = new CpuParticles3D
        {
            Name = "ClothLiftDustMotes",
            Position = new Vector3(12.2f, -1.2f, 2.6f),
            Amount = 26,
            Lifetime = 2.4f,
            Preprocess = 1.6f,
            LocalCoords = true,
            Randomness = 0.55f,
            Mesh = new QuadMesh { Size = new Vector2(0.14f, 0.14f), Material = moteMat },
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(6.8f, 3.5f, 2.2f),
            Direction = new Vector3(-0.35f, 0.45f, 0.85f),
            Spread = 35f,
            Gravity = new Vector3(0f, 0f, 0.12f),
            InitialVelocityMin = 0.22f,
            InitialVelocityMax = 0.65f,
            Emitting = false,
            Visible = false
        };
        root.AddChild(liftDustMotes);

        // Dynamic soft velvet cast-shadow projected onto the newly exposed right walnut chest face during early cloth-lift (04)!
        var liftCastShadowMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialSoftTexture(),
            AlbedoColor = new Color(0.006f, 0.003f, 0.008f, 0.0f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var liftCastShadow = new MeshInstance3D
        {
            Name = "LiftClothCastShadow",
            Mesh = new QuadMesh { Size = new Vector2(16.4f, 5.8f) },
            MaterialOverride = liftCastShadowMat,
            Position = new Vector3(11.4f, -6.18f, -2.35f),
            RotationDegrees = new Vector3(90f, 0f, 22f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        root.AddChild(liftCastShadow);

        // Grounded directional shadow cast onto the right slate tabletop beneath the airborne flying velvet wing in 04!
        var airborneDeskShadow = new MeshInstance3D
        {
            Name = "AirborneClothDeskShadow",
            Mesh = new QuadMesh { Size = new Vector2(14.5f, 11.5f) },
            MaterialOverride = liftCastShadowMat,
            Position = new Vector3(20.6f, -1.6f, -5.042f),
            RotationDegrees = new Vector3(0f, 0f, -14f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        root.AddChild(airborneDeskShadow);

        // Four understated tarnished antique-bronze braided corner tassels tucked gently beneath the corner waterfall pleats (ZERO sharp corner poke!)
        var goldMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.62f, 0.48f, 0.24f), 0.45f, 0.62f, 0.40f, 0.50f, 0.18f);
        var tassels = new List<Node3D>(4);
        Vector3[] tasselPositions =
        [
            new(-6.44f, -6.24f, -4.90f),
            new(17.54f, -6.24f, -4.90f),
            new(-6.44f, 6.24f, -4.90f),
            new(17.54f, 6.24f, -4.90f)
        ];
        for (var i = 0; i < tasselPositions.Length; i++)
        {
            var tNode = new Node3D { Name = $"ShroudTassel_{i}", Position = tasselPositions[i] };
            tNode.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.16f, Height = 0.32f, RadialSegments = 10, Rings = 6 },
                MaterialOverride = goldMat,
                Position = new Vector3(0f, 0f, 0.15f)
            });
            tNode.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.21f, Height = 0.38f, RadialSegments = 10 },
                MaterialOverride = goldMat,
                Position = new Vector3(0f, -0.10f, 0.06f),
                RotationDegrees = new Vector3(20f, 0f, 0f)
            });
            root.AddChild(tNode);
            tassels.Add(tNode);
        }

        // Dedicated warm-gold hover spotlight illuminating the embroidered central Hunter Guild Crest
        var hoverLight = new OmniLight3D
        {
            Name = "ShroudHoverLight",
            Position = new Vector3(5.55f, -0.8f, 3.8f),
            LightColor = new Color(1.0f, 0.86f, 0.52f),
            LightEnergy = 0.42f,
            OmniRange = 14.5f,
            OmniAttenuation = 1.25f
        };
        root.AddChild(hoverLight);

        // Warm golden mystery-glint illuminating the centered antique-brass keyhole & pull-ring beneath the hover arch in 02!
        var hoverPeekLight = new OmniLight3D
        {
            Name = "ShroudHoverPeekLight",
            Position = new Vector3(5.55f, -7.45f, -2.85f),
            LightColor = new Color(1.0f, 0.80f, 0.36f),
            LightEnergy = 0f,
            OmniRange = 6.6f,
            OmniAttenuation = 1.08f
        };
        root.AddChild(hoverPeekLight);

        return new VelvetShroudRig(
            root, clothMesh, clothMat, tassels, hoverLight, hoverPeekLight,
            hoverCastShadow, hoverCastShadowMat, liftCastShadow, liftCastShadowMat);
    }

    /// <summary>
    ///     Builds the foreground interactive 3D Main Menu desk artifacts arranged naturally in front
    ///     of the seated hunter on the slate table, plus the 3 fan-out wax-sealed save scrolls.
    /// </summary>
    public static DiegeticDeskMenuRig BuildDiegeticMenuProps(Node3D stage, Font? cjkFont)
    {
        ArgumentNullException.ThrowIfNull(stage);
        var root = new Node3D { Name = "DiegeticMenuProps" };
        stage.AddChild(root);

        const float deskTopZ = -5.06f;
        var artifacts = new List<DeskMenuArtifact>(7);
        var bronzeMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.96f, 0.82f, 0.48f), 0.70f, 0.36f, 0.45f, 0.45f, 0.48f);
        // Burnished brushed Gothic pewter-silver PBR steel (reads as true forged silver under BOTH moonlight & Blood Moon — ZERO lavender cast!)
        var silverMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.64f, 0.68f, 0.73f), 0.34f, 0.44f, 0.40f, 1.25f, 0.24f);
        var bowStringMat = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.34f, 0.22f), Metallic = 0.35f, Roughness = 0.64f };
        var leatherMat = GothicCharacterFactory.CreatePbrMaterial("pbr_velvet", new Color(0.32f, 0.10f, 0.14f), 0.0f, 0.84f, 0.40f, 0.42f, 0.14f);
        var paperMat = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.77f, 0.64f), Roughness = 0.90f };
        var waxRedMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.66f, 0.08f, 0.12f),
            Roughness = 0.34f,
            ClearcoatEnabled = true,
            Clearcoat = 0.65f,
            EmissionEnabled = true,
            Emission = new Color(0.68f, 0.08f, 0.12f),
            EmissionEnergyMultiplier = 0.22f
        };

        var parchmentTex = LoadSpriteTexture("prop_parchment_manuscript.png");
        var scrollParchmentMat = new StandardMaterial3D
        {
            AlbedoTexture = parchmentTex,
            AlbedoColor = new Color(0.92f, 0.85f, 0.70f),
            Roughness = 0.90f,
            Metallic = 0.0f,
            EmissionEnabled = true,
            EmissionTexture = parchmentTex,
            Emission = new Color(0.54f, 0.48f, 0.36f),
            EmissionEnergyMultiplier = 0.16f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };

        var propShadowMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialSoftTexture(),
            AlbedoColor = new Color(0.006f, 0.004f, 0.010f, 0.90f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };

        void AddContactShadow(Node3D parent, float width, float height, float localZ)
        {
            parent.AddChild(new MeshInstance3D
            {
                Name = "ContactAoShadow",
                Mesh = new QuadMesh { Size = new Vector2(width, height) },
                MaterialOverride = propShadowMat,
                Position = new Vector3(0.08f, -0.08f, localZ),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }

        // Bespoke chamfered hammered-metal Gothic plaque textures for diegetic 3D nameplates (matches top title & bottom whisper banners!)
        var ghostPlaqueTex = LoadSpriteTexture("ui_btn_ghost.png");
        var crimsonPlaqueTex = LoadSpriteTexture("ui_btn_crimson.png");
        var nameplateGhostMat = new StandardMaterial3D
        {
            AlbedoTexture = ghostPlaqueTex,
            AlbedoColor = new Color(0.96f, 0.92f, 0.84f, 0.94f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            NoDepthTest = true,
            RenderPriority = 5,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        var nameplateCtaMat = new StandardMaterial3D
        {
            AlbedoTexture = crimsonPlaqueTex,
            AlbedoColor = new Color(1.0f, 0.95f, 0.88f, 0.96f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            NoDepthTest = true,
            RenderPriority = 5,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };

        Label3D CreateDiegeticLabel(
            Node3D parent,
            Vector3 offset,
            float parentRotZDeg = 0f,
            float pixelSize = 0.0062f,
            float plaqueWidth = 3.15f,
            float plaqueHeight = 0.56f,
            bool isPrimaryCta = false)
        {
            // Counter-rotate parent Z angle so every 3D sculpted beveled Gothic nameplate stays level & museum-crisp!
            var holder = new Node3D
            {
                Position = offset,
                RotationDegrees = new Vector3(0f, 0f, -parentRotZDeg)
            };
            parent.AddChild(holder);

            var plaquePivot = new Node3D { RotationDegrees = new Vector3(71f, 0f, 0f) };
            holder.AddChild(plaquePivot);
            plaquePivot.AddChild(new MeshInstance3D
            {
                Name = "NameplateBg",
                Mesh = new QuadMesh { Size = new Vector2(plaqueWidth, plaqueHeight) },
                MaterialOverride = isPrimaryCta ? nameplateCtaMat : nameplateGhostMat,
                Position = new Vector3(0f, 0f, -0.02f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });

            var lbl = new Label3D
            {
                Font = isPrimaryCta ? Match3Loc.GetDisplaySerifFont() : cjkFont,
                FontSize = 52,
                PixelSize = pixelSize,
                Modulate = new Color(0.99f, 0.94f, 0.82f),
                OutlineModulate = new Color(0.03f, 0.02f, 0.04f, 0.98f),
                OutlineSize = 12,
                Billboard = BaseMaterial3D.BillboardModeEnum.Disabled,
                Shaded = false,
                NoDepthTest = true,
                RenderPriority = 7
            };
            plaquePivot.AddChild(lbl);
            return lbl;
        }

        StandardMaterial3D CreateAccentMat(Color col, float baseEmit = 0.18f) => new()
        {
            AlbedoColor = col,
            Metallic = 0.75f,
            Roughness = 0.28f,
            EmissionEnabled = true,
            Emission = col,
            EmissionEnergyMultiplier = baseEmit
        };

        // 1. START NEW RUN -> Ornate Hammered-Crimson & Gold Gothic Plaque centered in the exact crimson sweet spot
        //    strictly CLEAR below the circular golden medallion AND strictly CLEAR above the horizontal front gold border!
        var startPos = new Vector3(5.55f, -0.35f, 0.58f);
        var startNode = new Node3D { Name = "MenuArtifact_Start", Position = startPos };
        root.AddChild(startNode);
        var startAccent = CreateAccentMat(new Color(1.0f, 0.84f, 0.42f), 0.28f);
        // Commanding hammered-crimson & antique-gold primary CTA plaque seated cleanly on the lush front crimson velvet drape
        // (100% clear of BOTH the celestial embroidered medallion on top AND the horizontal gold braid edge!)
        var startLbl = CreateDiegeticLabel(startNode, new Vector3(0f, -6.58f, -1.78f), 0f, 0.0064f, plaqueWidth: 5.40f, plaqueHeight: 0.74f, isPrimaryCta: true);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "start",
            Root = startNode,
            BasePos = startPos,
            BaseRotDeg = Vector3.Zero,
            HitCenter = new Vector3(5.55f, -0.90f, 0.55f),
            HitRadius = 5.6f,
            Nameplate = startLbl,
            AccentMaterial = startAccent,
            BaseEmission = 0.28f
        });

        // 2. RESUME CURRENT RUN -> TRUE 3D Recessed Carved Walnut & Velvet Collector's Hand-Crossbow Presentation Case!
        //    Seated cleanly forward at Y = -9.18 so the rear walnut frame & brass corners stay generously clear of the scalloped velvet hem in 03!
        var resumePos = new Vector3(5.55f, -9.18f, deskTopZ + 0.16f);
        var resumeNode = new Node3D { Name = "MenuArtifact_Resume", Position = resumePos, Visible = false };
        root.AddChild(resumeNode);
        AddContactShadow(resumeNode, 4.3f, 2.8f, -0.145f);
        var resumeAccent = CreateAccentMat(new Color(0.95f, 0.80f, 0.44f), 0.18f);
        var darkWalnutMat = GothicCharacterFactory.CreatePbrMaterial("pbr_walnut", new Color(0.76f, 0.58f, 0.44f), 0.0f, 0.76f, 0.72f, 0.45f, 0.20f);
        var caseVelvetBedMat = GothicCharacterFactory.CreatePbrMaterial("pbr_velvet", new Color(0.46f, 0.09f, 0.14f), 0.0f, 0.94f, 0.42f, 0.45f, 0.06f);
        var stockWoodMat = GothicCharacterFactory.CreatePbrMaterial("pbr_walnut", new Color(0.84f, 0.56f, 0.36f), 0.0f, 0.58f, 0.65f, 0.60f, 0.26f);
        var caseTilt = new Node3D { RotationDegrees = new Vector3(13f, 0f, 0f), Position = new Vector3(0f, 0f, 0.16f) };
        resumeNode.AddChild(caseTilt);
        // Recessed velvet cavity floor + 4 raised beveled walnut rim walls (GENUINE 3D volumetric box, NOT a flat 2D card!)
        caseTilt.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(3.32f, 2.04f, 0.12f), 0.03f),
            MaterialOverride = caseVelvetBedMat,
            Position = new Vector3(0f, 0f, -0.06f)
        });
        // Inner dark bevel shadow frame rim inside the recessed velvet well
        caseTilt.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(3.52f, 0.20f, 0.34f), 0.04f),
            MaterialOverride = darkWalnutMat,
            Position = new Vector3(0f, 1.02f, 0.04f)
        });
        caseTilt.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(3.52f, 0.20f, 0.34f), 0.04f),
            MaterialOverride = darkWalnutMat,
            Position = new Vector3(0f, -1.02f, 0.04f)
        });
        caseTilt.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.20f, 2.04f, 0.34f), 0.04f),
            MaterialOverride = darkWalnutMat,
            Position = new Vector3(-1.66f, 0f, 0.04f)
        });
        caseTilt.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.20f, 2.04f, 0.34f), 0.04f),
            MaterialOverride = darkWalnutMat,
            Position = new Vector3(1.66f, 0f, 0.04f)
        });
        // Four antique-brass corner guards + front center clasp on the 3D presentation box
        float[] cxs = [-1.66f, 1.66f];
        float[] cys = [-1.02f, 1.02f];
        foreach (var cx in cxs)
        {
            foreach (var cy in cys)
            {
                caseTilt.AddChild(new MeshInstance3D
                {
                    Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.28f, 0.28f, 0.38f), 0.03f),
                    MaterialOverride = bronzeMat,
                    Position = new Vector3(cx, cy, 0.04f)
                });
            }
        }
        caseTilt.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.46f, 0.14f, 0.22f), 0.02f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, -1.14f, 0.06f)
        });
        // Soft drop shadow cast directly onto the sunken velvet pillow bed under the 3D crossbow!
        caseTilt.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.85f, 1.45f) },
            MaterialOverride = propShadowMat,
            Position = new Vector3(0.05f, -0.06f, 0.015f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        // True 3D sculpted Hunter's Hammered Sterling-Silver Gothic Recurve Hand Crossbow (dark-contrast PBR metallic silver — ZERO chalky white plastic!)
        var forgedSilverMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_bronze",
            new Color(0.56f, 0.62f, 0.70f),
            metallic: 0.84f,
            roughness: 0.24f,
            normalScale: 0.36f,
            uvScale: 0.58f,
            specular: 0.52f);
        var darkGunmetalMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.24f, 0.26f, 0.31f),
            Metallic = 0.78f,
            Roughness = 0.34f
        };
        var fletchCrimsonMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.58f, 0.06f, 0.08f),
            Roughness = 0.72f
        };
        var cb3d = new Node3D { Name = "Sculpted3DCrossbow", Position = new Vector3(0.02f, 0.0f, 0.14f), RotationDegrees = new Vector3(0f, 0f, -6f) };
        caseTilt.AddChild(cb3d);
        // Sculpted dark-walnut main tiller stock, cheek swell, swept pistol grip & antique-brass buttcap
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(2.38f, 0.22f, 0.18f), 0.045f),
            MaterialOverride = stockWoodMat,
            Position = new Vector3(-0.08f, 0f, 0f)
        });
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.52f, 0.32f, 0.20f), 0.055f),
            MaterialOverride = stockWoodMat,
            Position = new Vector3(-1.12f, -0.07f, -0.02f),
            RotationDegrees = new Vector3(0f, 0f, 14f)
        });
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.10f, 0.34f, 0.22f), 0.025f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(-1.38f, -0.10f, -0.02f),
            RotationDegrees = new Vector3(0f, 0f, 14f)
        });
        // Carved forged-silver side lockplates, trigger guard loop & rear ghost-ring sight
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.72f, 0.26f, 0.10f), 0.02f),
            MaterialOverride = forgedSilverMat,
            Position = new Vector3(-0.34f, 0f, 0.04f)
        });
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.10f, OuterRadius = 0.135f, Rings = 14, RingSegments = 8 },
            MaterialOverride = forgedSilverMat,
            Position = new Vector3(-0.56f, -0.19f, 0.0f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        // Gleaming forged-silver bolt flight track + dark central channel groove + sculpted front foot stirrup
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(1.74f, 0.13f, 0.07f), 0.015f),
            MaterialOverride = forgedSilverMat,
            Position = new Vector3(0.28f, 0f, 0.11f)
        });
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(1.66f, 0.045f, 0.03f) },
            MaterialOverride = darkGunmetalMat,
            Position = new Vector3(0.28f, 0f, 0.145f)
        });
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.16f, OuterRadius = 0.21f, Rings = 18, RingSegments = 8 },
            MaterialOverride = forgedSilverMat,
            Position = new Vector3(1.18f, 0f, 0.05f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        // Ornate brass & forged-silver riser collar + 2-stage recurve swept forged-silver prod limbs!
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.28f, 0.40f, 0.25f), 0.045f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(0.76f, 0f, 0.04f)
        });
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.14f, 0.44f, 0.27f), 0.025f),
            MaterialOverride = forgedSilverMat,
            Position = new Vector3(0.76f, 0f, 0.05f)
        });
        for (var limb = -1; limb <= 1; limb += 2)
        {
            // Inner stout swept silver prod arm
            cb3d.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.14f, 0.56f, 0.11f), 0.025f),
                MaterialOverride = forgedSilverMat,
                Position = new Vector3(0.67f, limb * 0.36f, 0.06f),
                RotationDegrees = new Vector3(0f, 0f, limb * 18f)
            });
            // Outer recurved tapered silver limb tip + antique-brass tip cap
            cb3d.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.10f, 0.42f, 0.09f), 0.02f),
                MaterialOverride = forgedSilverMat,
                Position = new Vector3(0.49f, limb * 0.72f, 0.06f),
                RotationDegrees = new Vector3(0f, 0f, limb * 34f)
            });
            cb3d.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.075f, Height = 0.15f, RadialSegments = 10, Rings = 6 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(0.37f, limb * 0.90f, 0.06f)
            });
            // Taut braided steel bowstring pulled to the silver nut catch
            cb3d.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.016f, BottomRadius = 0.016f, Height = 1.10f, RadialSegments = 6 },
                MaterialOverride = bowStringMat,
                Position = new Vector3(0.05f, limb * 0.45f, 0.12f),
                RotationDegrees = new Vector3(0f, 0f, limb * -36f)
            });
        }
        // Gleaming sterling-silver vampire-hunter bolt nocked on the rail with crimson fletching & faceted silver broadhead!
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.028f, BottomRadius = 0.028f, Height = 1.48f, RadialSegments = 8 },
            MaterialOverride = forgedSilverMat,
            Position = new Vector3(0.48f, 0f, 0.165f),
            RotationDegrees = new Vector3(0f, 0f, 90f)
        });
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.30f, 0.15f, 0.02f) },
            MaterialOverride = fletchCrimsonMat,
            Position = new Vector3(-0.08f, 0f, 0.175f)
        });
        cb3d.AddChild(new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(0.20f, 0.36f, 0.065f) },
            MaterialOverride = forgedSilverMat,
            Position = new Vector3(1.26f, 0f, 0.165f),
            RotationDegrees = new Vector3(0f, 0f, -90f)
        });
        // Restrained cool silver catchlight giving crisp metallic bevel glints without chalky white blowout!
        var resumeLight = new OmniLight3D
        {
            Position = new Vector3(0.35f, -0.65f, 1.85f),
            LightColor = new Color(0.82f, 0.89f, 1.0f),
            LightEnergy = 0.82f,
            OmniRange = 5.0f
        };
        resumeNode.AddChild(resumeLight);
        // Primary crimson-gold CTA plaque elevated cleanly ABOVE the bottom gold velvet hem (zero hem straddle in 03!)
        var resumeLbl = CreateDiegeticLabel(resumeNode, new Vector3(0f, 1.54f, 1.72f), 0f, 0.0056f, plaqueWidth: 3.65f, plaqueHeight: 0.58f, isPrimaryCta: true);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "resume",
            Root = resumeNode,
            BasePos = resumePos,
            BaseRotDeg = Vector3.Zero,
            HitCenter = resumePos + new Vector3(0f, 0f, 0.25f),
            HitRadius = 1.95f,
            Nameplate = resumeLbl,
            AccentMaterial = resumeAccent,
            LocalLight = resumeLight,
            BaseEmission = 0.18f
        });

        // 3. CONTINUE LAST RUN -> Embossed Leather Chronicle Grimoire on RIGHT side (unified Y = -8.74, > 0.90 units clear of cloth hem!)
        var contPos = new Vector3(14.55f, -8.74f, deskTopZ + 0.24f);
        var contNode = new Node3D { Name = "MenuArtifact_Continue", Position = contPos, RotationDegrees = new Vector3(0f, 0f, -9f) };
        root.AddChild(contNode);
        AddContactShadow(contNode, 3.6f, 3.9f, -0.225f);
        var contAccent = CreateAccentMat(new Color(0.86f, 0.68f, 0.34f), 0.16f);
        var grimoireTex = LoadSpriteTexture("prop_grimoire_cover.png");
        var grimoireMat = new StandardMaterial3D
        {
            AlbedoTexture = grimoireTex,
            AlbedoColor = new Color(1.0f, 0.94f, 0.86f),
            Roughness = 0.66f,
            Metallic = 0.14f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        contNode.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(2.26f, 2.76f, 0.38f), 0.05f),
            MaterialOverride = leatherMat
        });
        contNode.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.12f, 2.60f, 0.30f) },
            MaterialOverride = paperMat,
            Position = new Vector3(0.07f, 0f, 0.02f)
        });
        var coverPivot = new Node3D { Name = "GrimoireCoverPivot", Position = new Vector3(-1.08f, 0f, 0.21f) };
        contNode.AddChild(coverPivot);
        coverPivot.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(2.24f, 2.74f, 0.07f), 0.02f),
            MaterialOverride = leatherMat,
            Position = new Vector3(1.08f, 0f, 0f)
        });
        coverPivot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.08f, 2.58f) },
            MaterialOverride = grimoireMat,
            Position = new Vector3(1.10f, 0f, 0.044f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        coverPivot.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.30f, 0.34f, 0.09f), 0.02f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(2.10f, 0f, 0.02f)
        });
        coverPivot.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.062f, Height = 0.124f, RadialSegments = 10, Rings = 6 },
            MaterialOverride = waxRedMat,
            Position = new Vector3(2.08f, 0f, 0.07f)
        });
        // Sculpted antique-brass corner protectors + raised spine bands + draped crimson silk bookmark ribbon!
        foreach (var cy in new[] { -1.24f, 1.24f })
        {
            foreach (var cx in new[] { 0.10f, 2.06f })
            {
                coverPivot.AddChild(new MeshInstance3D
                {
                    Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.28f, 0.28f, 0.09f), 0.02f),
                    MaterialOverride = bronzeMat,
                    Position = new Vector3(cx, cy, 0.025f)
                });
            }
        }
        for (var rib = -2; rib <= 2; rib++)
        {
            contNode.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.055f, BottomRadius = 0.055f, Height = 0.40f, RadialSegments = 10 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(-1.12f, rib * 0.48f, 0f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
        }
        // Sleek dark-oxblood silk bookmark tab resting flat on the slate desk with miniature antique-gold tassel cap (zero jagged bend!)
        var ribbonSilkMat = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.032f, 0.052f), Roughness = 0.88f, Metallic = 0.0f };
        contNode.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.13f, 0.58f, 0.016f), 0.004f),
            MaterialOverride = ribbonSilkMat,
            Position = new Vector3(0.32f, -1.58f, -0.205f),
            RotationDegrees = new Vector3(0f, 0f, -12f)
        });
        contNode.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.14f, 0.14f, 0.024f), 0.005f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(0.38f, -1.87f, -0.202f),
            RotationDegrees = new Vector3(0f, 0f, 33f)
        });
        var contLight = new OmniLight3D
        {
            Position = new Vector3(0f, -0.3f, 1.55f),
            LightColor = new Color(1.0f, 0.82f, 0.44f),
            LightEnergy = 0.78f,
            OmniRange = 5.0f
        };
        contNode.AddChild(contLight);
        var contLbl = CreateDiegeticLabel(contNode, new Vector3(0.34f, 1.08f, 1.30f), parentRotZDeg: -9f, pixelSize: 0.0054f, plaqueWidth: 3.25f, plaqueHeight: 0.60f);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "continue",
            Root = contNode,
            BasePos = contPos,
            BaseRotDeg = new Vector3(0f, 0f, -9f),
            HitCenter = contPos + new Vector3(0f, 0f, 0.25f),
            HitRadius = 1.90f,
            Nameplate = contLbl,
            AccentMaterial = contAccent,
            LocalLight = contLight,
            AnimPartA = coverPivot,
            BaseEmission = 0.20f
        });

        // 4. LOAD SAVES -> Foreground Carved Walnut Scroll Cradle with 3 Wax-Sealed Scrolls (unified Y = -8.74, > 0.90 units clear of cloth hem!)
        var loadPos = new Vector3(-4.15f, -8.74f, deskTopZ + 0.18f);
        var loadNode = new Node3D { Name = "MenuArtifact_Load", Position = loadPos, RotationDegrees = new Vector3(0f, 0f, 11f) };
        root.AddChild(loadNode);
        AddContactShadow(loadNode, 3.6f, 2.4f, -0.165f);
        var loadAccent = CreateAccentMat(new Color(0.88f, 0.72f, 0.38f), 0.18f);
        var matteBronzeMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.60f, 0.48f, 0.28f), 0.20f, 0.90f, 0.35f, 0.45f, 0.05f);
        var matteWalnutTrayMat = GothicCharacterFactory.CreatePbrMaterial("pbr_walnut", new Color(0.62f, 0.46f, 0.34f), 0.0f, 0.92f, 0.55f, 0.45f, 0.05f);
        loadNode.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(2.40f, 1.32f, 0.22f), 0.04f),
            MaterialOverride = matteWalnutTrayMat
        });
        // Recessed crimson velvet lining & twin sculpted wooden scroll-cradle divider ribs inside the tray (gives depth even when empty!)
        loadNode.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(2.12f, 1.04f, 0.06f), 0.015f),
            MaterialOverride = caseVelvetBedMat,
            Position = new Vector3(0f, 0f, 0.11f)
        });
        for (var rib = -1; rib <= 1; rib += 2)
        {
            loadNode.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.14f, 1.08f, 0.18f), 0.03f),
                MaterialOverride = matteWalnutTrayMat,
                Position = new Vector3(rib * 0.72f, 0f, 0.12f)
            });
        }
        // Sculpted horizontal brass-inlaid wooden scroll-bed dividers inside the tray so the emptied cradle reveals 3 distinct slots in 03!
        float[] slotGrooveYs = [-0.175f, 0.175f];
        foreach (var gy in slotGrooveYs)
        {
            loadNode.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(2.06f, 0.055f, 0.07f), 0.015f),
                MaterialOverride = matteBronzeMat,
                Position = new Vector3(0f, gy, 0.145f)
            });
        }
        for (var railSign = -1; railSign <= 1; railSign += 2)
        {
            loadNode.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(2.44f, 0.14f, 0.24f), 0.045f),
                MaterialOverride = matteBronzeMat,
                Position = new Vector3(0f, railSign * 0.64f, 0.03f)
            });
        }
        // Group the 3 rolled scrolls neatly side-by-side so ALL 3 red-ribbon scrolls are unmistakably visible in 01/02 (matching 3 unfurled scrolls in 03!)
        var rolledScrollsGroup = new Node3D { Name = "RolledScrollsInCradle" };
        loadNode.AddChild(rolledScrollsGroup);
        for (var s = -1; s <= 1; s++)
        {
            var sz = 0.25f + (s == 0 ? 0.06f : 0f);
            rolledScrollsGroup.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.155f, BottomRadius = 0.155f, Height = 2.02f, RadialSegments = 16 },
                MaterialOverride = scrollParchmentMat,
                Position = new Vector3(0f, s * 0.35f, sz),
                RotationDegrees = new Vector3(0f, 0f, 90f)
            });
            for (var endSign = -1; endSign <= 1; endSign += 2)
            {
                rolledScrollsGroup.AddChild(new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = 0.095f, Height = 0.19f, RadialSegments = 10, Rings = 6 },
                    MaterialOverride = bronzeMat,
                    Position = new Vector3(endSign * 1.05f, s * 0.35f, sz)
                });
            }
            rolledScrollsGroup.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.14f, OuterRadius = 0.19f, Rings = 14, RingSegments = 6 },
                MaterialOverride = waxRedMat,
                Position = new Vector3(0f, s * 0.35f, sz),
                RotationDegrees = new Vector3(0f, 90f, 0f)
            });
        }
        // Warm tray catchlight so the emptied carved walnut & crimson-velvet scroll cradle stays richly legible even in Blood Moon mode!
        var loadLight = new OmniLight3D
        {
            Position = new Vector3(0f, -0.35f, 1.45f),
            LightColor = new Color(1.0f, 0.80f, 0.48f),
            LightEnergy = 1.45f,
            OmniRange = 4.6f
        };
        loadNode.AddChild(loadLight);
        var loadLbl = CreateDiegeticLabel(loadNode, new Vector3(0.08f, 1.04f, 1.64f), parentRotZDeg: 11f, pixelSize: 0.0054f, plaqueWidth: 2.95f, plaqueHeight: 0.60f);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "load_toggle",
            Root = loadNode,
            BasePos = loadPos,
            BaseRotDeg = new Vector3(0f, 0f, 11f),
            HitCenter = loadPos + new Vector3(0f, 0f, 0.35f),
            HitRadius = 1.85f,
            Nameplate = loadLbl,
            AccentMaterial = loadAccent,
            AnimPartA = rolledScrollsGroup,
            BaseEmission = 0.18f
        });

        // 5. BLOOD-MOON ASCENSION ORRERY DIAL (A0..A15) -> Cast-Brass Armillary Astrolabe with 15 Perimeter Jewel Notch Pips!
        var diffPos = new Vector3(10.35f, -8.74f, deskTopZ + 0.18f);
        var diffNode = new Node3D { Name = "MenuArtifact_Difficulty", Position = diffPos };
        root.AddChild(diffNode);
        AddContactShadow(diffNode, 3.6f, 3.6f, -0.165f);
        var diffAccent = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.56f, 0.74f, 0.94f, 0.86f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Metallic = 0.28f,
            Roughness = 0.08f,
            ClearcoatEnabled = true,
            Clearcoat = 1.0f,
            ClearcoatRoughness = 0.04f,
            RimEnabled = true,
            Rim = 0.88f,
            RimTint = 0.55f,
            EmissionEnabled = true,
            Emission = new Color(0.42f, 0.68f, 0.96f),
            EmissionEnergyMultiplier = 0.36f
        };
        var dialTex = LoadSpriteTexture("prop_compass_dial.png");
        var dialMat = new StandardMaterial3D
        {
            AlbedoTexture = dialTex,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.34f,
            Metallic = 0.42f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        var astrolabePlinthMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.42f, 0.31f, 0.16f),
            Metallic = 0.62f,
            Roughness = 0.42f,
            MetallicSpecular = 0.34f
        };
        diffNode.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 1.18f, BottomRadius = 1.32f, Height = 0.24f, RadialSegments = 32 },
            MaterialOverride = astrolabePlinthMat,
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        diffNode.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 1.08f, OuterRadius = 1.20f, Rings = 32, RingSegments = 10 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.11f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        diffNode.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.04f, 2.04f) },
            MaterialOverride = dialMat,
            Position = new Vector3(0f, 0f, 0.13f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // 15 sculpted perimeter jewel notch pips arranged clockwise around the brass bezel (A1..A15 ignite sequentially!)
        var orreryPipMaterials = new List<StandardMaterial3D>(15);
        var pipBezelMesh = new CylinderMesh { TopRadius = 0.068f, BottomRadius = 0.082f, Height = 0.06f, RadialSegments = 8 };
        var pipGemMesh = new SphereMesh { Radius = 0.052f, Height = 0.104f, RadialSegments = 8, Rings = 6 };
        for (var p = 0; p < 15; p++)
        {
            var angle = Mathf.DegToRad(90f - p * (360f / 15f));
            var px = MathF.Cos(angle) * 1.13f;
            var py = MathF.Sin(angle) * 1.13f;
            diffNode.AddChild(new MeshInstance3D
            {
                Name = $"OrreryPipBezel_{p + 1}",
                Mesh = pipBezelMesh,
                MaterialOverride = astrolabePlinthMat,
                Position = new Vector3(px, py, 0.145f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });

            var pipMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.16f, 0.16f, 0.22f),
                Metallic = 0.25f,
                Roughness = 0.16f,
                ClearcoatEnabled = true,
                Clearcoat = 0.90f,
                EmissionEnabled = true,
                Emission = new Color(0.18f, 0.20f, 0.26f),
                EmissionEnergyMultiplier = 0.05f
            };
            orreryPipMaterials.Add(pipMat);
            diffNode.AddChild(new MeshInstance3D
            {
                Name = $"OrreryPipGem_{p + 1}",
                Mesh = pipGemMesh,
                MaterialOverride = pipMat,
                Position = new Vector3(px, py, 0.19f)
            });
        }

        // 4 sculpted antique-brass cardinal pointer finials (N/E/S/W) around the Orrery plinth rim
        for (var c = 0; c < 4; c++)
        {
            var ca = c * (MathF.PI * 0.5f);
            diffNode.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.16f, 0.16f, 0.08f), 0.02f),
                MaterialOverride = bronzeMat,
                Position = new Vector3(MathF.Cos(ca) * 1.24f, MathF.Sin(ca) * 1.24f, 0.13f),
                RotationDegrees = new Vector3(0f, 0f, Mathf.RadToDeg(ca) + 45f)
            });
        }

        // Rotating cast-brass Celestial Ecliptic Pointer Needle sweeping smoothly to point straight at active Ascension pip A1..A15!
        var orreryPointerNeedle = new Node3D { Name = "OrreryPointerNeedle", Position = new Vector3(0f, 0f, 0.20f) };
        diffNode.AddChild(orreryPointerNeedle);
        orreryPointerNeedle.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.06f, 0.98f, 0.032f), 0.008f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0.44f, 0f)
        });
        orreryPointerNeedle.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.01f, BottomRadius = 0.085f, Height = 0.22f, RadialSegments = 4 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0.96f, 0f)
        });
        orreryPointerNeedle.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.095f, Height = 0.19f, RadialSegments = 10, Rings = 6 },
            MaterialOverride = bronzeMat
        });

        var outerRingPivot = new Node3D { Name = "AstrolabeOuterRing", Position = new Vector3(0f, 0f, 0.52f) };
        diffNode.AddChild(outerRingPivot);
        outerRingPivot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.82f, OuterRadius = 0.91f, Rings = 32, RingSegments = 10 },
            MaterialOverride = bronzeMat,
            RotationDegrees = new Vector3(58f, 0f, 0f)
        });
        var innerOrbPivot = new Node3D { Name = "AstrolabeMoonOrb", Position = new Vector3(0f, 0f, 0.52f) };
        diffNode.AddChild(innerOrbPivot);
        // Sculpted thin bronze meridian gimbal ring (NO chunky grey-blue ring slicing the orb!)
        innerOrbPivot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.54f, OuterRadius = 0.60f, Rings = 28, RingSegments = 10 },
            MaterialOverride = bronzeMat,
            RotationDegrees = new Vector3(26f, 35f, 0f)
        });
        // Luminous eclipse corona halo ring around the orb (ignites at A10..A15)
        var orreryCoronaRingMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.16f, 0.18f, 0.0f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.14f, 0.18f),
            EmissionEnergyMultiplier = 0.0f
        };
        innerOrbPivot.AddChild(new MeshInstance3D
        {
            Name = "OrreryCoronaRing",
            Mesh = new TorusMesh { InnerRadius = 0.27f, OuterRadius = 0.34f, Rings = 28, RingSegments = 8 },
            MaterialOverride = orreryCoronaRingMat,
            RotationDegrees = new Vector3(72f, 0f, 0f)
        });
        // Sculpted celestial lunar-crater + live blood-eclipse moonstone sphere (NO untextured white/red ping-pong ball!)
        var orreryMoonShader = CreateOrreryMoonShaderMaterial();
        innerOrbPivot.AddChild(new MeshInstance3D
        {
            Name = "OrreryCelestialMoonOrb",
            Mesh = new SphereMesh { Radius = 0.27f, Height = 0.54f, RadialSegments = 24, Rings = 16 },
            MaterialOverride = orreryMoonShader
        });
        var orreryEclipseCore = new MeshInstance3D
        {
            Name = "OrreryEclipseCore",
            Mesh = new SphereMesh { Radius = 0.18f, Height = 0.36f, RadialSegments = 14, Rings = 8 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.02f, 0.006f, 0.012f),
                Metallic = 0.15f,
                Roughness = 0.22f
            },
            Scale = Vector3.One * 0.01f,
            Visible = false
        };
        innerOrbPivot.AddChild(orreryEclipseCore);
        var diffLight = new OmniLight3D
        {
            Position = new Vector3(0f, 0f, 1.85f),
            LightColor = new Color(0.66f, 0.84f, 1.0f),
            LightEnergy = 0.86f,
            OmniRange = 5.8f
        };
        diffNode.AddChild(diffLight);
        var diffLbl = CreateDiegeticLabel(diffNode, new Vector3(0.05f, 1.08f, 1.36f), parentRotZDeg: 0f, pixelSize: 0.0054f, plaqueWidth: 3.15f, plaqueHeight: 0.60f);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "difficulty",
            Root = diffNode,
            BasePos = diffPos,
            BaseRotDeg = Vector3.Zero,
            HitCenter = diffPos + new Vector3(0f, 0f, 0.52f),
            HitRadius = 1.90f,
            Nameplate = diffLbl,
            AccentMaterial = diffAccent,
            LocalLight = diffLight,
            AnimPartA = outerRingPivot,
            AnimPartB = innerOrbPivot,
            BaseEmission = 0.52f
        });

        // 6. LANGUAGE TOGGLE (ZH / EN) -> Illuminated Manuscript Folio + Inkwell & Quill (unified Y = -8.74, ZERO cloth hem clipping!)
        var langPos = new Vector3(0.65f, -8.74f, deskTopZ + 0.10f);
        var langNode = new Node3D { Name = "MenuArtifact_Language", Position = langPos, RotationDegrees = new Vector3(0f, 0f, 6f) };
        root.AddChild(langNode);
        AddContactShadow(langNode, 3.6f, 3.6f, -0.085f);
        var langAccent = CreateAccentMat(new Color(0.95f, 0.84f, 0.52f), 0.20f);
        var manuscriptTex = LoadSpriteTexture("prop_parchment_manuscript.png");
        // Grounded moonlit parchment albedo (absorbs dim moonlight in 01/02 AND warm crimson Blood Moon wash in 03 — ZERO self-lit glow!)
        var folioMat = new StandardMaterial3D
        {
            AlbedoTexture = manuscriptTex,
            AlbedoColor = new Color(0.68f, 0.61f, 0.50f),
            Roughness = 0.92f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        // Dual-sheet manuscript folio + crisp ivory quill matching DeskParchments 1:1 (ZERO asset morph between 04 and 05!)
        langNode.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.02f, 2.48f, 0.04f) },
            MaterialOverride = scrollParchmentMat,
            Position = new Vector3(-0.18f, 0.14f, -0.025f),
            RotationDegrees = new Vector3(0f, 0f, 11f)
        });
        langNode.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.04f, 2.52f, 0.06f) },
            MaterialOverride = scrollParchmentMat
        });
        langNode.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1.98f, 2.44f) },
            MaterialOverride = folioMat,
            Position = new Vector3(0f, 0f, 0.038f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        var inkGlassMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.14f, 0.11f, 0.10f),
            Metallic = 0.22f,
            Roughness = 0.14f,
            ClearcoatEnabled = true,
            Clearcoat = 0.90f
        };
        var inkwellRoot = new Node3D { Name = "SculptedMenuInkwell", Position = new Vector3(-1.18f, -0.35f, 0.0f) };
        langNode.AddChild(inkwellRoot);
        AddContactShadow(inkwellRoot, 1.20f, 1.20f, -0.08f);
        inkwellRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.38f, BottomRadius = 0.44f, Height = 0.12f, RadialSegments = 16 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.06f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        inkwellRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.35f, Height = 0.40f, RadialSegments = 8 },
            MaterialOverride = inkGlassMat,
            Position = new Vector3(0f, 0f, 0.28f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        inkwellRoot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.22f, OuterRadius = 0.31f, Rings = 16, RingSegments = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.49f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        inkwellRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.20f, Height = 0.13f, RadialSegments = 12 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.55f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        inkwellRoot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 0.05f, RadialSegments = 12 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(-0.22f, 0f, 0.68f),
            RotationDegrees = new Vector3(90f, 0f, 68f)
        });
        var quillPivot = new Node3D { Name = "MenuQuillPivot", Position = new Vector3(-1.18f, -0.35f, 0.58f) };
        langNode.AddChild(quillPivot);
        var quillTex = LoadSpriteTexture("prop_quill_feather.png");
        var quillMat = new StandardMaterial3D
        {
            AlbedoTexture = quillTex,
            AlbedoColor = new Color(0.96f, 0.93f, 0.86f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.72f,
            EmissionEnabled = false,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        quillPivot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1.56f, 1.56f) },
            MaterialOverride = quillMat,
            Position = new Vector3(0.32f, -0.18f, 0.44f),
            RotationDegrees = new Vector3(64f, 12f, -32f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        var langLbl = CreateDiegeticLabel(langNode, new Vector3(-0.08f, 1.08f, 1.44f), parentRotZDeg: 6f, pixelSize: 0.0054f, plaqueWidth: 3.15f, plaqueHeight: 0.60f);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "language",
            Root = langNode,
            BasePos = langPos,
            BaseRotDeg = new Vector3(0f, 0f, 6f),
            HitCenter = langPos + new Vector3(-0.10f, 0f, 0.40f),
            HitRadius = 1.90f,
            Nameplate = langLbl,
            AccentMaterial = langAccent,
            AnimPartA = quillPivot,
            BaseEmission = 0.20f
        });

        // 7. QUIT GAME -> Brass Candle Snuffer resting flat on foreground left slate (Y=-8.55: clear of candle saucer in 01-04 AND cleanly below 05 bottom edge -> ZERO stray rod!)
        var quitPos = new Vector3(-7.85f, -8.55f, deskTopZ + 0.12f);
        var quitNode = new Node3D { Name = "MenuArtifact_Quit", Position = quitPos, RotationDegrees = new Vector3(0f, 0f, -24f) };
        root.AddChild(quitNode);
        // Tight grounded contact shadows directly beneath BOTH the long brass handle and the snuffer bell!
        AddContactShadow(quitNode, 2.85f, 0.62f, -0.105f);
        AddContactShadow(quitNode, 0.95f, 0.95f, -0.102f);
        var quitAccent = CreateAccentMat(new Color(0.84f, 0.62f, 0.28f), 0.18f);
        var snufferPivot = new Node3D { Name = "CandleSnufferPivot", Position = Vector3.Zero };
        quitNode.AddChild(snufferPivot);
        snufferPivot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.042f, BottomRadius = 0.048f, Height = 1.62f, RadialSegments = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0.28f, 0f, 0.04f),
            RotationDegrees = new Vector3(0f, 0f, 90f)
        });
        snufferPivot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.24f, Height = 0.40f, RadialSegments = 14 },
            MaterialOverride = quitAccent,
            Position = new Vector3(-0.62f, 0f, 0.16f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        // Hover nameplate anchored cleanly above the seated brass candle snuffer!
        var quitLbl = CreateDiegeticLabel(quitNode, new Vector3(0.0f, 0.95f, 1.55f), parentRotZDeg: -24f, pixelSize: 0.0054f, plaqueWidth: 2.35f, plaqueHeight: 0.60f);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "quit",
            Root = quitNode,
            BasePos = quitPos,
            BaseRotDeg = new Vector3(0f, 0f, -24f),
            HitCenter = quitPos + new Vector3(0f, 0f, 0.25f),
            HitRadius = 1.85f,
            Nameplate = quitLbl,
            AccentMaterial = quitAccent,
            AnimPartA = snufferPivot,
            BaseEmission = 0.18f
        });

        // 8. Carved-Walnut & Brass Tabletop Scroll Lectern resting on a plush dark-obsidian velvet runner pad
        //    (quiets the circular tablecloth gold embroidery behind inter-scroll gaps for crisp AAA focal separation in 03!)
        var scrollRail = new Node3D
        {
            Name = "SaveScrollTabletopLectern",
            Position = new Vector3(5.55f, -3.50f, 0.66f),
            Visible = false
        };
        root.AddChild(scrollRail);
        AddContactShadow(scrollRail, 16.8f, 3.8f, 0.015f);
        var lecternRunnerMat = GothicCharacterFactory.CreatePbrMaterial("pbr_velvet", new Color(0.11f, 0.025f, 0.042f), 0.0f, 0.96f, 0.30f, 0.55f, 0.04f);
        scrollRail.AddChild(new MeshInstance3D
        {
            Name = "LecternVelvetRunner",
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(15.65f, 1.98f, 0.07f), 0.02f),
            MaterialOverride = lecternRunnerMat,
            Position = new Vector3(0f, -0.02f, 0.035f)
        });
        // Sculpted carved-walnut 68-degree Gothic lectern backboard + antique-brass upper crown + warm candlelit reading light (ONLY active when scrolls are open!)
        scrollRail.AddChild(new MeshInstance3D
        {
            Name = "LecternReclinedVelvetBackboard",
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(15.20f, 2.02f, 0.12f), 0.03f),
            MaterialOverride = darkWalnutMat,
            Position = new Vector3(0f, 0.16f, 0.86f),
            RotationDegrees = new Vector3(68f, 0f, 0f)
        });
        scrollRail.AddChild(new MeshInstance3D
        {
            Name = "LecternTopBrassCrown",
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(15.36f, 0.10f, 0.16f), 0.02f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0.54f, 1.80f),
            RotationDegrees = new Vector3(68f, 0f, 0f)
        });
        // Three focused warm amber-rose candlelight pools illuminating EACH scroll individually in genuine 3D PBR relief (zero flat self-lit glow!)
        foreach (var slx in new[] { -5.10f, 0.0f, 5.10f })
        {
            scrollRail.AddChild(new OmniLight3D
            {
                Name = $"ScrollCandleSpot_{slx:F0}",
                Position = new Vector3(slx, -2.5f, 3.0f),
                LightColor = new Color(1.0f, 0.84f, 0.64f),
                LightEnergy = 1.85f,
                OmniRange = 10.5f,
                OmniAttenuation = 1.05f
            });
        }
        scrollRail.AddChild(new MeshInstance3D
        {
            Name = "LecternRunnerGoldTrimFront",
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(15.72f, 0.06f, 0.085f), 0.015f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, -0.99f, 0.045f)
        });
        scrollRail.AddChild(new MeshInstance3D
        {
            Name = "LecternRunnerGoldTrimBack",
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(15.72f, 0.06f, 0.085f), 0.015f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0.95f, 0.045f)
        });
        // Sculpted Gothic carved-walnut & antique-brass 3-bay tabletop scroll lectern visibly cradling all 3 reclined parchment scrolls!
        scrollRail.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(15.20f, 0.38f, 0.22f), 0.04f),
            MaterialOverride = darkWalnutMat,
            Position = new Vector3(0f, -0.60f, 0.12f)
        });
        scrollRail.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(15.35f, 0.09f, 0.12f), 0.025f),
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, -0.76f, 0.21f)
        });
        // Upper rear lectern support bar & 4 visible Gothic A-frame walnut/brass bracket dividers physically supporting the 3 scrolls at 46°!
        scrollRail.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(15.05f, 0.20f, 0.16f), 0.03f),
            MaterialOverride = darkWalnutMat,
            Position = new Vector3(0f, 0.44f, 1.06f)
        });
        float[] easelPillarXs = [-7.50f, -2.55f, 2.55f, 7.50f];
        foreach (var ex in easelPillarXs)
        {
            // Seated walnut plinth foot resting solidly on the crimson velvet shroud
            scrollRail.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.26f, 1.56f, 0.16f), 0.03f),
                MaterialOverride = darkWalnutMat,
                Position = new Vector3(ex, 0.04f, 0.08f)
            });
            // Visible angled Gothic easel cradle arm hugging the 46° reclined scrolls!
            scrollRail.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.18f, 1.52f, 0.14f), 0.025f),
                MaterialOverride = darkWalnutMat,
                Position = new Vector3(ex, -0.06f, 0.64f),
                RotationDegrees = new Vector3(46f, 0f, 0f)
            });
            // Antique-brass corner finial studs capping front & rear lectern feet
            scrollRail.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.13f, Height = 0.26f, RadialSegments = 12, Rings = 8 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(ex, -0.72f, 0.22f)
            });
            scrollRail.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.11f, Height = 0.22f, RadialSegments = 12, Rings = 8 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(ex, 0.50f, 1.16f)
            });
        }

        var saveScrolls = new List<DeskSaveScroll>(3);
        // Refined Gothic display serif calligraphy matching the cathedral title crest (at 68° pitch -> zero oblique stroke aliasing!)
        var scrollTitleFont = Match3Loc.GetDisplaySerifFont();
        var scrollSubFont = Match3Loc.CreateLocalizedTheme().DefaultFont;
        string[] slots = ["slot_1", "slot_2", "slot_3"];
        // True PBR weathered parchment reacting organically to the Blood Moon + 3 warm lectern candlelights (ZERO flat unlit beige emission!)
        var scrollFaceMat = new StandardMaterial3D
        {
            AlbedoTexture = parchmentTex,
            AlbedoColor = new Color(0.95f, 0.86f, 0.71f),
            Roughness = 0.92f,
            Metallic = 0.0f,
            MetallicSpecular = 0.06f,
            EmissionEnabled = true,
            EmissionTexture = parchmentTex,
            Emission = new Color(0.84f, 0.70f, 0.50f),
            EmissionEnergyMultiplier = 0.28f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        var scrollCleanCenterMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.96f, 0.88f, 0.72f, 0.14f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.94f,
            Metallic = 0.0f,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            RenderPriority = 1
        };
        var scrollShadowMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialSoftTexture(),
            AlbedoColor = new Color(0.008f, 0.003f, 0.005f, 0.92f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        // Rich curved top/bottom roller crevice shadow gradient sculpting genuine rolled-vellum depth WITHOUT crowding upper calligraphy!
        var rollerCreviceImg = Image.CreateEmpty(4, 32, false, Image.Format.Rgba8);
        for (var gy = 0; gy < 32; gy++)
        {
            var t = gy / 31f;
            var edgeDist = MathF.Min(t, 1f - t);
            var a = edgeDist < 0.18f ? MathF.Pow(1f - edgeDist / 0.18f, 1.85f) * 0.44f : 0f;
            var c = new Color(0.11f, 0.042f, 0.018f, a);
            for (var gx = 0; gx < 4; gx++)
                rollerCreviceImg.SetPixel(gx, gy, c);
        }
        var rollerCreviceMat = new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(rollerCreviceImg),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            RenderPriority = 2
        };
        var rollerWoodMat = GothicCharacterFactory.CreatePbrMaterial("pbr_walnut", new Color(0.56f, 0.40f, 0.28f), 0.0f, 0.90f, 0.72f, 0.65f, 0.08f);
        for (var i = 0; i < slots.Length; i++)
        {
            var rest = loadPos + new Vector3(0f, 0f, 0.25f);
            // Wider 5.10u spacing pitched cleanly upright at 68° facing the seated camera (zero oblique CJK stroke aliasing!)
            var open = new Vector3(0.45f + i * 5.10f, -3.52f, 1.56f);
            var sNode = new Node3D
            {
                Name = $"DeskSaveScroll_{slots[i]}",
                Position = rest,
                RotationDegrees = new Vector3(68f, 0f, 0f),
                Visible = false
            };
            root.AddChild(sNode);

            // Deep grounded shadow cast directly onto the crimson velvet shroud beneath each reclined scroll (quiets medallion behind gaps!)
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(4.45f, 2.34f) },
                MaterialOverride = scrollShadowMat,
                Position = new Vector3(0.08f, -0.14f, -0.10f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            sNode.AddChild(new MeshInstance3D
            {
                Name = "ScrollVelvetCastShadow",
                Mesh = new QuadMesh { Size = new Vector2(5.10f, 3.35f) },
                MaterialOverride = scrollShadowMat,
                Position = new Vector3(0.16f, -0.26f, -0.68f),
                RotationDegrees = new Vector3(-46f, 0f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            for (var strutSign = -1; strutSign <= 1; strutSign += 2)
            {
                sNode.AddChild(new MeshInstance3D
                {
                    Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.14f, 1.24f, 0.12f), 0.02f),
                    MaterialOverride = darkWalnutMat,
                    Position = new Vector3(strutSign * 1.24f, -0.14f, -0.34f),
                    RotationDegrees = new Vector3(-22f, 0f, 0f)
                });
            }
            // Generous 15%-upscaled illuminated parchment sheets so multi-line save calligraphy reads razor-sharp at 1600x900!
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(3.68f, 1.66f, 0.08f), 0.025f),
                MaterialOverride = scrollParchmentMat
            });
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(3.56f, 1.56f) },
                MaterialOverride = scrollFaceMat,
                Position = new Vector3(0f, 0f, 0.045f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(2.86f, 1.24f) },
                MaterialOverride = scrollCleanCenterMat,
                Position = new Vector3(-0.24f, 0.02f, 0.052f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            sNode.AddChild(new MeshInstance3D
            {
                Name = "ScrollRollerCreviceShadow",
                Mesh = new QuadMesh { Size = new Vector2(3.58f, 1.58f) },
                MaterialOverride = rollerCreviceMat,
                Position = new Vector3(0f, 0f, 0.056f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            float[] rollerYs = [0.85f, -0.85f];
            foreach (var ry in rollerYs)
            {
                sNode.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.115f, BottomRadius = 0.115f, Height = 3.68f, RadialSegments = 14 },
                    MaterialOverride = scrollParchmentMat,
                    Position = new Vector3(0f, ry, 0.03f),
                    RotationDegrees = new Vector3(0f, 0f, 90f)
                });
                sNode.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.084f, BottomRadius = 0.084f, Height = 3.80f, RadialSegments = 14 },
                    MaterialOverride = rollerWoodMat,
                    Position = new Vector3(0f, ry, 0.03f),
                    RotationDegrees = new Vector3(0f, 0f, 90f)
                });
                for (var endSign = -1; endSign <= 1; endSign += 2)
                {
                    sNode.AddChild(new MeshInstance3D
                    {
                        Mesh = new SphereMesh { Radius = 0.115f, Height = 0.23f, RadialSegments = 10, Rings = 6 },
                        MaterialOverride = bronzeMat,
                        Position = new Vector3(endSign * 1.91f, ry, 0.03f)
                    });
                }
            }
            // Authentic sculpted deep-oxblood wax seal with genuine specular bevel & embossed cross (NOT overridden to bright flat red!)
            var sealMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.42f, 0.032f, 0.046f),
                Metallic = 0.0f,
                Roughness = 0.34f,
                MetallicSpecular = 0.36f,
                ClearcoatEnabled = true,
                Clearcoat = 0.45f,
                ClearcoatRoughness = 0.22f
            };
            var sealStampMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.22f, 0.015f, 0.024f),
                Metallic = 0.0f,
                Roughness = 0.62f,
                MetallicSpecular = 0.14f
            };
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(0.68f, 0.68f) },
                MaterialOverride = scrollShadowMat,
                Position = new Vector3(1.28f, -0.36f, 0.056f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.26f, Height = 0.075f, RadialSegments = 20 },
                MaterialOverride = sealMat,
                Position = new Vector3(1.26f, -0.34f, 0.084f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.145f, OuterRadius = 0.220f, Rings = 20, RingSegments = 10 },
                MaterialOverride = sealMat,
                Position = new Vector3(1.26f, -0.34f, 0.122f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.135f, BottomRadius = 0.145f, Height = 0.035f, RadialSegments = 16 },
                MaterialOverride = sealStampMat,
                Position = new Vector3(1.26f, -0.34f, 0.112f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.044f, 0.165f, 0.036f), 0.010f),
                MaterialOverride = sealMat,
                Position = new Vector3(1.26f, -0.34f, 0.128f)
            });
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.145f, 0.044f, 0.036f), 0.010f),
                MaterialOverride = sealMat,
                Position = new Vector3(1.26f, -0.31f, 0.128f)
            });

            // Hand-ruled antique-umber Gothic manuscript border frame & divider printed directly onto the weathered vellum!
            var inkRuleMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.32f, 0.15f, 0.06f, 0.68f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
            };
            sNode.AddChild(new MeshInstance3D
            {
                Name = "ScrollInkDividerRule",
                Mesh = new BoxMesh { Size = new Vector3(2.24f, 0.018f, 0.004f) },
                MaterialOverride = inkRuleMat,
                Position = new Vector3(-0.24f, -0.02f, 0.058f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            foreach (var by in new[] { -0.60f, 0.60f })
            {
                sNode.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(3.16f, 0.014f, 0.004f) },
                    MaterialOverride = inkRuleMat,
                    Position = new Vector3(0f, by, 0.057f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }

            // Two-tier Gothic manuscript typography: bold display-serif header ABOVE rule + quieter antique-umber metadata BELOW rule!
            var sLbl = new Label3D
            {
                Font = scrollTitleFont,
                FontSize = 66,
                PixelSize = 0.0056f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
                Modulate = new Color(0.16f, 0.052f, 0.016f, 0.99f),
                OutlineSize = 2,
                OutlineModulate = new Color(0.24f, 0.095f, 0.035f, 0.36f),
                Position = new Vector3(-0.24f, 0.25f, 0.062f),
                RenderPriority = 6,
                OutlineRenderPriority = 5,
                Shaded = false
            };
            sNode.AddChild(sLbl);

            var sSubLbl = new Label3D
            {
                Font = scrollSubFont,
                FontSize = 52,
                PixelSize = 0.0052f,
                LineSpacing = 4f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
                Modulate = new Color(0.22f, 0.085f, 0.032f, 0.96f),
                OutlineSize = 0,
                Position = new Vector3(-0.24f, -0.26f, 0.062f),
                RenderPriority = 6,
                Shaded = false
            };
            sNode.AddChild(sSubLbl);

            saveScrolls.Add(new DeskSaveScroll
            {
                SlotId = slots[i],
                Root = sNode,
                RestPos = rest,
                OpenPos = open,
                Label = sLbl,
                SubLabel = sSubLbl,
                SealMaterial = sealMat
            });
        }

        // 9. Decorative Center-Foreground Hunter's Guild Signet Press, Wax Stick & Crossed Silver Stake-Bolts
        //    Fills the center slate desk organically when MenuArtifact_Resume is hidden (01/02) — ZERO symmetrical dead desk void!
        var centerSignet = new Node3D
        {
            Name = "MenuCenterSignetDecor",
            Position = new Vector3(5.55f, -8.74f, deskTopZ + 0.05f)
        };
        root.AddChild(centerSignet);
        AddContactShadow(centerSignet, 3.8f, 2.3f, -0.035f);
        // Deep satin oxblood-burgundy sealing wax (low clearcoat -> NEVER flashes pink even at steep grazing angles in 04!)
        var darkSealWaxMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.20f, 0.015f, 0.022f),
            Roughness = 0.44f,
            Metallic = 0.0f,
            MetallicSpecular = 0.14f,
            ClearcoatEnabled = true,
            Clearcoat = 0.14f,
            ClearcoatRoughness = 0.34f,
            EmissionEnabled = false
        };
        centerSignet.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 1.34f, BottomRadius = 1.42f, Height = 0.10f, RadialSegments = 24 },
            MaterialOverride = darkWalnutMat,
            Position = new Vector3(0f, 0f, 0.04f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        centerSignet.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 1.18f, BottomRadius = 1.20f, Height = 0.04f, RadialSegments = 24 },
            MaterialOverride = caseVelvetBedMat,
            Position = new Vector3(0f, 0f, 0.095f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        centerSignet.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 1.15f, OuterRadius = 1.24f, Rings = 28, RingSegments = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.105f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        // Turned walnut & antique-brass Hunter's Guild Wax-Seal Stamp standing slightly off-center
        centerSignet.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.34f, Height = 0.18f, RadialSegments = 16 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(-0.36f, 0.10f, 0.20f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        centerSignet.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.14f, BottomRadius = 0.10f, Height = 0.56f, RadialSegments = 14 },
            MaterialOverride = stockWoodMat,
            Position = new Vector3(-0.36f, 0.10f, 0.54f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        centerSignet.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.17f, Height = 0.34f, RadialSegments = 12, Rings = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(-0.36f, 0.10f, 0.86f)
        });
        // Deep oxblood sealing-wax bar + embossed wax disc + crossed silver vampire-hunter stake-bolts resting snugly inside the brass tray!
        centerSignet.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.84f, 0.16f, 0.14f), 0.025f),
            MaterialOverride = darkSealWaxMat,
            Position = new Vector3(0.32f, -0.26f, 0.17f),
            RotationDegrees = new Vector3(0f, 0f, -18f)
        });
        centerSignet.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.20f, BottomRadius = 0.23f, Height = 0.06f, RadialSegments = 16 },
            MaterialOverride = darkSealWaxMat,
            Position = new Vector3(0.40f, 0.28f, 0.14f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        for (var b = -1; b <= 1; b += 2)
        {
            var bRot = 90f + b * 22f;
            var boltNode = new Node3D
            {
                Position = new Vector3(0.05f, -0.02f, 0.135f + (b > 0 ? 0.03f : 0f)),
                RotationDegrees = new Vector3(0f, 0f, bRot)
            };
            centerSignet.AddChild(boltNode);
            boltNode.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.026f, BottomRadius = 0.026f, Height = 1.65f, RadialSegments = 8 },
                MaterialOverride = silverMat
            });
            // Faceted silver broadhead tip + twin crimson hunter fletching vanes!
            boltNode.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.005f, BottomRadius = 0.070f, Height = 0.24f, RadialSegments = 4 },
                MaterialOverride = silverMat,
                Position = new Vector3(0f, 0.88f, 0f)
            });
            boltNode.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.14f, 0.24f, 0.018f), 0.005f),
                MaterialOverride = waxRedMat,
                Position = new Vector3(0f, -0.66f, 0f)
            });
        }
        // Inlaid antique-gold Hunter Guild ring resting flush inside the crimson velvet signet tray
        centerSignet.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.72f, OuterRadius = 0.77f, Rings = 28, RingSegments = 6 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0f, 0f, 0.118f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });

        // Dramatic crimson Blood-Moon eclipse rim light casting subtle crimson moonlight bounce across the foreground desk & props in 03!
        var bloodMoonLight = new OmniLight3D
        {
            Name = "BloodMoonMenuRimLight",
            Position = new Vector3(5.55f, -1.8f, 7.2f),
            LightColor = new Color(1.0f, 0.20f, 0.26f),
            LightEnergy = 0f,
            OmniRange = 36.0f,
            OmniAttenuation = 1.05f
        };
        root.AddChild(bloodMoonLight);

        return new DiegeticDeskMenuRig(
            root, artifacts, saveScrolls, scrollRail, centerSignet, bloodMoonLight,
            orreryPipMaterials, orreryEclipseCore, orreryCoronaRingMat, orreryPointerNeedle, orreryMoonShader);
    }

    private static ShaderMaterial CreateOrreryMoonShaderMaterial()
    {
        var shader = new Shader
        {
            Code = """
            shader_type spatial;
            render_mode diffuse_burley, specular_schlick_ggx;

            uniform float u_eclipse : hint_range(0.0, 1.0) = 0.0;
            uniform float u_time = 0.0;

            float hash31(vec3 p) {
                p = fract(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return fract((p.x + p.y) * p.z);
            }

            float n3(vec3 p) {
                vec3 i = floor(p);
                vec3 f = fract(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = hash31(i);
                float n100 = hash31(i + vec3(1.0, 0.0, 0.0));
                float n010 = hash31(i + vec3(0.0, 1.0, 0.0));
                float n110 = hash31(i + vec3(1.0, 1.0, 0.0));
                float n001 = hash31(i + vec3(0.0, 0.0, 1.0));
                float n101 = hash31(i + vec3(1.0, 0.0, 1.0));
                float n011 = hash31(i + vec3(0.0, 1.0, 1.0));
                float n111 = hash31(i + vec3(1.0, 1.0, 1.0));
                return mix(
                    mix(mix(n000, n100, f.x), mix(n010, n110, f.x), f.y),
                    mix(mix(n001, n101, f.x), mix(n011, n111, f.x), f.y),
                    f.z);
            }

            void fragment() {
                vec3 n = normalize(NORMAL);
                float ndotv = clamp(dot(n, normalize(VIEW)), 0.0, 1.0);

                // Sculpted lunar maria & carved moonstone relief pattern
                vec3 sp = n * 4.2 + vec3(u_time * 0.08, 0.0, 0.0);
                float maria = n3(sp) * 0.62 + n3(sp * 2.3 + vec3(4.1)) * 0.38;
                float craters = smoothstep(0.32, 0.72, maria);

                vec3 silver_moon = mix(vec3(0.32, 0.40, 0.56), vec3(0.84, 0.90, 0.98), craters);
                vec3 copper_moon = mix(vec3(0.36, 0.12, 0.10), vec3(0.92, 0.44, 0.24), craters);
                vec3 base_col = mix(silver_moon, copper_moon, smoothstep(0.0, 0.62, u_eclipse));

                // Encroaching eclipse umbra shadow -> A15 Black-Core Total Eclipse with glowing fiery crimson corona rim!
                float total_t = smoothstep(0.55, 1.0, u_eclipse);
                float partial_shadow = smoothstep(0.18, 0.68, u_eclipse) * smoothstep(-0.35, 0.42, n.x + (0.5 - u_eclipse) * 1.15);
                vec3 eclipsed = mix(base_col, vec3(0.045, 0.008, 0.016), clamp(partial_shadow * 0.78 + total_t * 0.92 * smoothstep(0.18, 0.62, ndotv), 0.0, 0.96));

                // Luminous corona Fresnel ring burning around the rim at high Ascension!
                float fresnel = pow(1.0 - ndotv, 2.2);
                vec3 rim_col = mix(vec3(0.72, 0.86, 1.0), vec3(1.0, 0.22, 0.16), smoothstep(0.15, 0.85, u_eclipse));
                float rim_power = mix(0.45, 2.45, total_t) * fresnel;

                ALBEDO = eclipsed;
                METALLIC = 0.12;
                ROUGHNESS = mix(0.52, 0.38, craters);
                SPECULAR = 0.28;
                EMISSION = eclipsed * mix(0.36, 0.14, total_t) + rim_col * rim_power;
            }
            """
        };
        return new ShaderMaterial { Shader = shader };
    }

    private static void BuildBookshelfAlcove(Node3D parent, Vector3 basePos, Material oakMat, Material bronzeMat, int seed)
    {
        var shelfRoot = new Node3D { Name = $"StudyBookshelf_{seed}", Position = basePos };
        parent.AddChild(shelfRoot);

        // Tall dark-oak Gothic bookcase frame (width 6.8, depth 1.8, height 16.0 along +Z)
        shelfRoot.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.45f, 1.8f, 16.5f), 0.06f),
            MaterialOverride = oakMat,
            Position = new Vector3(-3.35f, 0f, 8.25f)
        });
        shelfRoot.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.45f, 1.8f, 16.5f), 0.06f),
            MaterialOverride = oakMat,
            Position = new Vector3(3.35f, 0f, 8.25f)
        });
        shelfRoot.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(7.4f, 2.0f, 0.55f), 0.08f),
            MaterialOverride = oakMat,
            Position = new Vector3(0f, 0f, 16.6f)
        });

        // Varied antique leather-bound library volumes (subdued oxblood, midnight slate, forest moss, aged chestnut, parchment-ochre)
        Color[] bookColors =
        [
            new(0.56f, 0.22f, 0.24f), // Subdued aged oxblood leather (ZERO bright uniform red block!)
            new(0.38f, 0.48f, 0.68f), // Weathered cathedral slate-indigo
            new(0.36f, 0.54f, 0.38f), // Antique dark olive-moss leather
            new(0.76f, 0.54f, 0.34f), // Hand-oiled chestnut umber
            new(0.72f, 0.62f, 0.44f), // Aged vellum parchment
            new(0.48f, 0.30f, 0.48f)  // Deep cathedral plum
        ];
        var bookMats = new StandardMaterial3D[bookColors.Length];
        for (var i = 0; i < bookColors.Length; i++)
        {
            var m = GothicCharacterFactory.CreatePbrMaterial("pbr_walnut", bookColors[i], metallic: 0.0f, roughness: 0.84f, normalScale: 0.62f, uvScale: 0.55f, specular: 0.14f);
            m.EmissionEnabled = true;
            m.Emission = bookColors[i] * 0.16f;
            m.EmissionEnergyMultiplier = 0.28f;
            bookMats[i] = m;
        }

        var rng = new Random(seed);
        var lastColorIdx = -1;
        for (var row = 0; row < 4; row++)
        {
            var shelfZ = 1.6f + row * 3.55f;
            shelfRoot.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(6.6f, 1.7f, 0.26f), 0.04f),
                MaterialOverride = oakMat,
                Position = new Vector3(0f, 0f, shelfZ)
            });

            var curX = -2.85f;
            while (curX < 2.45f)
            {
                // Lived-in Gothic scholar's library vignettes: horizontal stacked tomes + apothecary jars & brass orbs!
                if (curX > -1.35f && curX < 1.25f && rng.Next(6) == 0)
                {
                    if ((row + seed) % 2 == 0)
                    {
                        // Two horizontally stacked folio volumes crowned by a tiny antique-brass orb or flask!
                        for (var st = 0; st < 2; st++)
                        {
                            var sMat = bookMats[(row + st * 2) % bookMats.Length];
                            shelfRoot.AddChild(new MeshInstance3D
                            {
                                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(1.18f - st * 0.14f, 1.15f, 0.30f), 0.025f),
                                MaterialOverride = sMat,
                                Position = new Vector3(curX + 0.62f, -0.05f, shelfZ + 0.28f + st * 0.31f),
                                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                            });
                        }
                        shelfRoot.AddChild(new MeshInstance3D
                        {
                            Mesh = new SphereMesh { Radius = 0.26f, Height = 0.52f, RadialSegments = 12, Rings = 8 },
                            MaterialOverride = bronzeMat,
                            Position = new Vector3(curX + 0.62f, -0.05f, shelfZ + 1.02f),
                            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                        });
                    }
                    else
                    {
                        // Sculpted smoked dark-amber / deep-garnet bulbous glass apothecary decanter with glossy clearcoat (ZERO matte cyan cylinder!)
                        var isAmber = row % 2 == 0;
                        var decanterMat = new StandardMaterial3D
                        {
                            AlbedoColor = isAmber ? new Color(0.32f, 0.18f, 0.06f) : new Color(0.34f, 0.05f, 0.08f),
                            Roughness = 0.12f,
                            Metallic = 0.16f,
                            ClearcoatEnabled = true,
                            Clearcoat = 0.92f,
                            ClearcoatRoughness = 0.08f,
                            EmissionEnabled = true,
                            Emission = isAmber ? new Color(0.18f, 0.09f, 0.02f) : new Color(0.18f, 0.02f, 0.04f),
                            EmissionEnergyMultiplier = 0.22f
                        };
                        // Bulbous blown-glass body + tapered neck + flanged bronze lip & cork stopper
                        shelfRoot.AddChild(new MeshInstance3D
                        {
                            Mesh = new SphereMesh { Radius = 0.38f, Height = 0.84f, RadialSegments = 14, Rings = 8 },
                            MaterialOverride = decanterMat,
                            Position = new Vector3(curX + 0.54f, -0.08f, shelfZ + 0.56f),
                            Scale = new Vector3(0.95f, 0.95f, 1.05f),
                            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                        });
                        shelfRoot.AddChild(new MeshInstance3D
                        {
                            Mesh = new CylinderMesh { TopRadius = 0.11f, BottomRadius = 0.18f, Height = 0.42f, RadialSegments = 12 },
                            MaterialOverride = decanterMat,
                            Position = new Vector3(curX + 0.54f, -0.08f, shelfZ + 1.08f),
                            RotationDegrees = new Vector3(90f, 0f, 0f),
                            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                        });
                        shelfRoot.AddChild(new MeshInstance3D
                        {
                            Mesh = new TorusMesh { InnerRadius = 0.10f, OuterRadius = 0.16f, Rings = 14, RingSegments = 6 },
                            MaterialOverride = bronzeMat,
                            Position = new Vector3(curX + 0.54f, -0.08f, shelfZ + 1.24f),
                            RotationDegrees = new Vector3(90f, 0f, 0f),
                            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                        });
                    }
                    curX += 1.32f;
                    continue;
                }

                var bw = 0.28f + (float)rng.NextDouble() * 0.26f;
                var bh = 1.68f + (float)rng.NextDouble() * 1.12f;
                var bd = 1.05f + (float)rng.NextDouble() * 0.34f;
                var colorIdx = rng.Next(bookMats.Length);
                if (colorIdx == lastColorIdx)
                    colorIdx = (colorIdx + 1) % bookMats.Length;
                lastColorIdx = colorIdx;
                var mat = bookMats[colorIdx];
                var lean = curX > 2.00f ? -13f : (float)(rng.NextDouble() * 5.0 - 2.5);
                var bNode = new MeshInstance3D
                {
                    Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(bw, bd, bh), 0.025f),
                    MaterialOverride = mat,
                    Position = new Vector3(curX + bw * 0.5f, -0.06f - (bd - 1.05f) * 0.35f, shelfZ + 0.13f + bh * 0.5f),
                    RotationDegrees = new Vector3(0f, lean, 0f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                shelfRoot.AddChild(bNode);
                if (rng.Next(2) == 0)
                {
                    var spineY = -0.06f - (bd - 1.05f) * 0.35f - bd * 0.50f - 0.01f;
                    shelfRoot.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(bw + 0.02f, 0.06f, 0.10f) },
                        MaterialOverride = bronzeMat,
                        Position = new Vector3(curX + bw * 0.5f, spineY, shelfZ + 0.13f + bh * 0.74f),
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                    });
                    shelfRoot.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(bw + 0.02f, 0.06f, 0.07f) },
                        MaterialOverride = bronzeMat,
                        Position = new Vector3(curX + bw * 0.5f, spineY, shelfZ + 0.13f + bh * 0.26f),
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                    });
                }

                curX += bw + 0.045f;
            }
        }
    }

    private static ArrayMesh CreateDrapedClothMesh(int cols, int rows)
    {
        // Sumptuous heavy crimson velvet shroud with EXACT 1:1 arc-length UV proportions (flatEdgeX=0.684, flatEdgeY=0.528
        // matching 1536x1024 pbr_shroud_albedo.png), generously cushioned rounded shoulders, cascading gravity-weighted
        // corner waterfall pleats, and gently undulating hem pooling (ZERO rigid 90-degree cardboard-box silhouette!).
        const float cx = 5.55f;
        const float boxHalfW = 12.14f;
        const float boxHalfH = 6.22f;
        // Tailored heavy velvet drop that drapes naturally past the box plinth while leaving a full ~0.90u slate gap before the foreground prop row!
        const float skirtOutX = 0.44f;
        const float skirtOutY = 0.34f;
        const float topZ = 0.64f;
        const float deskZ = -4.96f;
        const float flatEdgeX = 0.684f;
        const float flatEdgeY = 0.528f;

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var verts = new Vector3[cols + 1, rows + 1];
        var uvs = new Vector2[cols + 1, rows + 1];

        for (var j = 0; j <= rows; j++)
        {
            var v = (float)j / rows; // 0 = near/front hem (-Y), 1 = far/back hem (+Y)
            var ny = v * 2f - 1f;
            for (var i = 0; i <= cols; i++)
            {
                var u = (float)i / cols;
                var nx = u * 2f - 1f;

                var ax = MathF.Abs(nx);
                var ay = MathF.Abs(ny);
                var sx = MathF.Sign(nx);
                var sy = MathF.Sign(ny);

                // Gently cushioned heavy velvet shoulder roll & rounded corner drape (eliminates razor-sharp box corners & front-left pinch!)
                var rollStartX = flatEdgeX - 0.082f;
                var rollStartY = flatEdgeY - 0.064f;
                var overX = MathF.Max(0f, (ax - rollStartX) / (1f - rollStartX));
                var overY = MathF.Max(0f, (ay - rollStartY) / (1f - rollStartY));
                var dropT = MathF.Sqrt(overX * overX + overY * overY);
                var shoulder = Math.Clamp(dropT, 0f, 1f);
                var smoothDrop = shoulder * shoulder * shoulder * (shoulder * (shoulder * 6f - 15f) + 10f);

                var topFracX = MathF.Min(1f, ax / flatEdgeX);
                var topFracY = MathF.Min(1f, ay / flatEdgeY);

                // Softly gathered corner drape (eliminates sharp bottom-left triangular pinch!)
                var cornerWeight = MathF.Min(overX, overY);
                var cornerRound = cornerWeight * cornerWeight * 0.48f;
                var angle = MathF.Atan2(ny, nx);
                var rawWave = MathF.Sin(angle * 14f) * 0.58f + MathF.Cos(angle * 24f + 0.65f) * 0.42f;
                var positivePleat = 0.5f + 0.5f * rawWave;
                var frontFlute = MathF.Sin(nx * MathF.PI * 7.0f + 0.35f) * 0.24f + MathF.Cos(nx * MathF.PI * 12.0f) * 0.12f;
                var sideFlute = MathF.Sin(ny * MathF.PI * 5.0f) * 0.18f;
                var dropScale = MathF.Pow(smoothDrop, 0.68f);

                var flareX = overX > 0f ? MathF.Max(0.05f, skirtOutX * MathF.Pow(overX, 0.85f) - cornerRound + sideFlute * dropScale * (1f - cornerWeight * 0.92f)) : 0f;
                var flareY = overY > 0f ? MathF.Max(0.05f, skirtOutY * MathF.Pow(overY, 0.85f) - cornerRound + frontFlute * dropScale * (1f - cornerWeight * 0.92f)) : 0f;
                var pleatAmp = dropScale * (0.30f * (1f - cornerWeight * 0.95f));

                var wx = cx + sx * (topFracX * boxHalfW + flareX + positivePleat * pleatAmp * (overX > 0.02f ? 1f : 0.10f));
                var wy = sy * (topFracY * boxHalfH + flareY + positivePleat * pleatAmp * (overY > 0.02f ? 1f : 0.10f));

                var gentleTopContour = (1f - smoothDrop) * (0.065f * (0.5f + 0.5f * MathF.Cos(nx * MathF.PI * 1.25f) * MathF.Cos(ny * MathF.PI * 1.25f)));
                var hemScallop = smoothDrop * (1f - cornerWeight * 0.72f) * (0.14f * positivePleat + 0.06f * MathF.Sin(nx * MathF.PI * 7.0f));
                var wz = Mathf.Lerp(topZ + gentleTopContour, deskZ + hemScallop, MathF.Pow(smoothDrop, 1.12f));

                verts[i, j] = new Vector3(wx, wy, wz);
                uvs[i, j] = new Vector2(u, v);
            }
        }

        for (var j = 0; j < rows; j++)
        {
            for (var i = 0; i < cols; i++)
            {
                var v00 = verts[i, j];
                var v10 = verts[i + 1, j];
                var v11 = verts[i + 1, j + 1];
                var v01 = verts[i, j + 1];

                var uv00 = uvs[i, j];
                var uv10 = uvs[i + 1, j];
                var uv11 = uvs[i + 1, j + 1];
                var uv01 = uvs[i, j + 1];

                // Godot 4 outward (+Z) CW front-face winding so moonlight & normal maps illuminate top surface accurately!
                st.SetUV(uv00);
                st.AddVertex(v00);
                st.SetUV(uv01);
                st.AddVertex(v01);
                st.SetUV(uv11);
                st.AddVertex(v11);

                st.SetUV(uv00);
                st.AddVertex(v00);
                st.SetUV(uv11);
                st.AddVertex(v11);
                st.SetUV(uv10);
                st.AddVertex(v10);
            }
        }

        st.GenerateNormals();
        st.GenerateTangents();
        return st.Commit();
    }

    /// <summary>
    ///     Builds a sculpted hourglass-gathered 3D cathedral curtain fold that physically pinches inward
    ///     toward the antique-gold tie-back cord waist and flares organically above and below.
    /// </summary>
    private static ArrayMesh CreateGatheredCurtainMesh(
        float topRadius,
        float bottomRadius,
        float height,
        float gatherOffsetX,
        float tieFracFromTop)
    {
        const int radialSegs = 20;
        const int heightSegs = 28;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        var verts = new Vector3[radialSegs + 1, heightSegs + 1];
        var uvs = new Vector2[radialSegs + 1, heightSegs + 1];
        var halfH = height * 0.5f;

        for (var j = 0; j <= heightSegs; j++)
        {
            var v = (float)j / heightSegs; // 0 = top rod (+halfH), 1 = bottom hem (-halfH)
            var ly = halfH - v * height;
            // Smooth hourglass cinch right at tieFracFromTop pulling all 4 folds tightly into the brass tie-back cord!
            var dv = (v - tieFracFromTop) / 0.155f;
            var pinch = MathF.Exp(-dv * dv);
            var baseR = Mathf.Lerp(topRadius, bottomRadius, v);
            var rad = baseR * (1f - 0.38f * pinch);
            var cx = gatherOffsetX * pinch * 0.68f;
            // Slight graceful outward flare just below the tie-back waist
            var lowerBelly = MathF.Max(0f, v - tieFracFromTop) * 0.18f;

            for (var i = 0; i <= radialSegs; i++)
            {
                var u = (float)i / radialSegs;
                var ang = u * Mathf.Tau;
                var flute = 1f + 0.08f * MathF.Sin(ang * 3f + v * 4f);
                var rx = cx + MathF.Cos(ang) * rad * flute;
                var rz = MathF.Sin(ang) * (rad * (0.92f + lowerBelly)) * flute;
                verts[i, j] = new Vector3(rx, ly, rz);
                uvs[i, j] = new Vector2(u, v);
            }
        }

        for (var j = 0; j < heightSegs; j++)
        {
            for (var i = 0; i < radialSegs; i++)
            {
                var v00 = verts[i, j];
                var v10 = verts[i + 1, j];
                var v11 = verts[i + 1, j + 1];
                var v01 = verts[i, j + 1];

                var uv00 = uvs[i, j];
                var uv10 = uvs[i + 1, j];
                var uv11 = uvs[i + 1, j + 1];
                var uv01 = uvs[i, j + 1];

                st.SetUV(uv00);
                st.AddVertex(v00);
                st.SetUV(uv10);
                st.AddVertex(v10);
                st.SetUV(uv11);
                st.AddVertex(v11);

                st.SetUV(uv00);
                st.AddVertex(v00);
                st.SetUV(uv11);
                st.AddVertex(v11);
                st.SetUV(uv01);
                st.AddVertex(v01);
            }
        }

        st.GenerateNormals();
        return st.Commit();
    }

    private static Texture2D? LoadSpriteTexture(string fileName) =>
        GothicCharacterFactory.LoadSpriteTexture(fileName);

    private static ImageTexture CreateRadialSoftTexture()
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
                var a = MathF.Exp(-4.2f * r2) * Math.Clamp(1f - MathF.Sqrt(r2), 0f, 1f);
                img.SetPixel(x, y, new Color(1f, 1f, 1f, Math.Clamp(a, 0f, 1f)));
            }
        }

        return ImageTexture.CreateFromImage(img);
    }

    private static ImageTexture CreateSoftBeamTexture()
    {
        const int w = 64;
        const int h = 128;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        for (var y = 0; y < h; y++)
        {
            var v = y / (float)(h - 1);
            var fy = MathF.Sin(v * MathF.PI) * MathF.Pow(1f - v * 0.55f, 1.3f);
            for (var x = 0; x < w; x++)
            {
                var nx = (x / (float)(w - 1)) * 2f - 1f;
                var fx = MathF.Exp(-3.6f * nx * nx) * Math.Clamp(1f - MathF.Pow(MathF.Abs(nx), 2.5f), 0f, 1f);
                img.SetPixel(x, y, new Color(1f, 1f, 1f, Math.Clamp(fx * fy, 0f, 1f)));
            }
        }

        return ImageTexture.CreateFromImage(img);
    }
}
