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
    /// <summary>Live handles for the Gothic study chamber backdrop, dynamic moonlight tint, and sconces.</summary>
    public sealed record StudyChamberRig(
        Node3D Root,
        StandardMaterial3D WindowSkyMaterial,
        StandardMaterial3D WindowHaloMaterial,
        List<StandardMaterial3D> VolumetricBeamMaterials,
        List<MeshInstance3D> WindowCurtains,
        List<OmniLight3D> SconceLights,
        List<Node3D> SconceFlames,
        OmniLight3D SeatedFillLight);

    /// <summary>Live handles for the GPU vertex-animated embroidered velvet shroud draping the collector's box.</summary>
    public sealed record VelvetShroudRig(
        Node3D Root,
        MeshInstance3D ClothMesh,
        ShaderMaterial ClothShader,
        List<Node3D> CornerTassels,
        OmniLight3D HoverLight);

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
        public required StandardMaterial3D SealMaterial { get; init; }
        public float HoverAmount { get; set; }
        public bool HasSave { get; set; }
    }

    /// <summary>Collection of all interactive foreground desk artifacts and fan-out save scrolls.</summary>
    public sealed record DiegeticDeskMenuRig(
        Node3D Root,
        List<DeskMenuArtifact> Artifacts,
        List<DeskSaveScroll> SaveScrolls,
        OmniLight3D BloodMoonRimLight);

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
            new Color(0.76f, 0.78f, 0.88f),
            metallic: 0.0f,
            roughness: 0.88f,
            normalScale: 1.05f,
            uvScale: 0.14f,
            specular: 0.18f);
        var stoneTrimMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_slate",
            new Color(0.52f, 0.54f, 0.64f),
            metallic: 0.0f,
            roughness: 0.86f,
            normalScale: 0.85f,
            uvScale: 0.22f,
            specular: 0.20f);
        var oakPanelMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_walnut",
            new Color(0.68f, 0.54f, 0.46f),
            metallic: 0.0f,
            roughness: 0.80f,
            normalScale: 0.78f,
            uvScale: 0.26f,
            specular: 0.24f);
        var bronzeMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_bronze",
            new Color(0.98f, 0.84f, 0.54f),
            metallic: 0.68f,
            roughness: 0.38f,
            normalScale: 0.45f,
            uvScale: 0.42f,
            specular: 0.50f);
        var drapeMat = GothicCharacterFactory.CreatePbrMaterial(
            "pbr_velvet",
            new Color(0.62f, 0.14f, 0.24f),
            metallic: 0.0f,
            roughness: 0.90f,
            normalScale: 0.45f,
            uvScale: 0.34f,
            specular: 0.10f);
        drapeMat.EmissionEnabled = true;
        drapeMat.Emission = new Color(0.16f, 0.025f, 0.045f);
        drapeMat.EmissionEnergyMultiplier = 0.42f;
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

        // Left & right full-height stone walls flanking the Gothic window
        AddWallBlock("StudyWallLeft", new Vector3(22.0f, 1.4f, 34.0f), new Vector3(-14.4f, wallY, 9.5f), wallMat);
        AddWallBlock("StudyWallRight", new Vector3(22.0f, 1.4f, 34.0f), new Vector3(25.5f, wallY, 9.5f), wallMat);
        // Lower wall under windowsill + upper wall above window arch
        AddWallBlock("StudyWallLower", new Vector3(18.6f, 1.4f, 7.6f), new Vector3(centerX, wallY, floorZ + 3.6f), wallMat);
        AddWallBlock("StudyWallUpper", new Vector3(22.0f, 1.4f, 14.0f), new Vector3(centerX, wallY, 18.8f), wallMat);
        // Sculpted stone upper cornice beam along the back wall (remains behind the overhead camera!)
        AddWallBlock("StudyCorniceBeam", new Vector3(58.0f, 1.6f, 0.72f), new Vector3(centerX, wallY - 0.55f, 12.6f), stoneTrimMat);
        // Angled stone side walls creating a cozy enclosed study chamber at wide seated POV
        var leftSideWall = new MeshInstance3D
        {
            Name = "StudyChamberSideL",
            Mesh = new BoxMesh { Size = new Vector3(1.2f, 36.0f, 32.0f) },
            MaterialOverride = wallMat,
            Position = new Vector3(-22.5f, -2.0f, 8.5f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(leftSideWall);
        var rightSideWall = new MeshInstance3D
        {
            Name = "StudyChamberSideR",
            Mesh = new BoxMesh { Size = new Vector3(1.2f, 36.0f, 32.0f) },
            MaterialOverride = wallMat,
            Position = new Vector3(33.6f, -2.0f, 8.5f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(rightSideWall);

        // Dark carved oak wainscoting dado panel + cornice rail running along the lower study wall
        AddWallBlock("OakWainscot", new Vector3(58.0f, 0.45f, 6.2f), new Vector3(centerX, wallY - 0.85f, floorZ + 3.2f), oakPanelMat);
        AddWallBlock("OakDadoRail", new Vector3(58.0f, 0.72f, 0.42f), new Vector3(centerX, wallY - 0.95f, -0.55f), oakPanelMat);
        // Deep sculpted stone windowsill & jambs framing the moonlit cathedral window (Z in [-0.2, +11.8])
        AddWallBlock("WindowSill", new Vector3(19.2f, 2.2f, 0.65f), new Vector3(centerX, wallY - 0.25f, -0.25f), stoneTrimMat);
        AddWallBlock("WindowJambL", new Vector3(1.05f, 2.1f, 12.6f), new Vector3(-3.65f, wallY - 0.10f, 5.95f), stoneTrimMat);
        AddWallBlock("WindowJambR", new Vector3(1.05f, 2.1f, 12.6f), new Vector3(14.75f, wallY - 0.10f, 5.95f), stoneTrimMat);
        AddWallBlock("WindowLintel", new Vector3(19.8f, 2.1f, 1.05f), new Vector3(centerX, wallY - 0.10f, 11.95f), stoneTrimMat);

        // 2. Luminous Moonlit Cathedral Window Exterior View (env_moon_window.png) recessed behind the stone mullions!
        var moonTex = LoadSpriteTexture("env_moon_window.png");
        var windowSkyMat = new StandardMaterial3D
        {
            AlbedoTexture = moonTex,
            AlbedoColor = new Color(0.95f, 0.98f, 1.04f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            EmissionTexture = moonTex,
            Emission = new Color(0.76f, 0.88f, 1.05f),
            EmissionEnergyMultiplier = 0.88f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        var windowBackdrop = new MeshInstance3D
        {
            Name = "MoonlitWindowBackdrop",
            Mesh = new QuadMesh { Size = new Vector2(18.2f, 12.4f) },
            MaterialOverride = windowSkyMat,
            Position = new Vector3(centerX, wallY + 0.95f, 5.95f),
            RotationDegrees = new Vector3(90f, 0f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        root.AddChild(windowBackdrop);

        // Soft moon-halo glow quad centered over the full moon inside the arched cathedral window
        var haloMat = new StandardMaterial3D
        {
            AlbedoTexture = CreateRadialSoftTexture(),
            AlbedoColor = new Color(0.72f, 0.86f, 1.0f, 0.38f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        root.AddChild(new MeshInstance3D
        {
            Name = "WindowMoonHalo",
            Mesh = new QuadMesh { Size = new Vector2(9.2f, 9.2f) },
            MaterialOverride = haloMat,
            Position = new Vector3(centerX - 0.2f, wallY + 0.55f, 7.6f),
            RotationDegrees = new Vector3(90f, 0f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });

        // 3. Sculpted 3D Gothic Stone Window Mullions, Transoms & Pointed Arch Ribs
        float[] mullionXs = [centerX - 3.6f, centerX + 3.6f];
        foreach (var mx in mullionXs)
            AddWallBlock($"WinStoneMullion_{mx:F1}", new Vector3(0.42f, 0.55f, 12.2f), new Vector3(mx, wallY + 0.45f, 5.95f), stoneTrimMat);
        AddWallBlock("WinStoneTransomMid", new Vector3(18.0f, 0.48f, 0.42f), new Vector3(centerX, wallY + 0.45f, 4.1f), stoneTrimMat);
        AddWallBlock("WinStoneTransomTop", new Vector3(18.0f, 0.48f, 0.42f), new Vector3(centerX, wallY + 0.45f, 8.4f), stoneTrimMat);

        // Gothic pointed-arch corner spandrels framing the top of the window
        var archL = new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.75f, 0.72f, 6.8f), 0.08f),
            MaterialOverride = stoneTrimMat,
            Position = new Vector3(centerX - 6.8f, wallY + 0.25f, 10.1f),
            RotationDegrees = new Vector3(0f, -42f, 0f)
        };
        var archR = new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.75f, 0.72f, 6.8f), 0.08f),
            MaterialOverride = stoneTrimMat,
            Position = new Vector3(centerX + 6.8f, wallY + 0.25f, 10.1f),
            RotationDegrees = new Vector3(0f, 42f, 0f)
        };
        root.AddChild(archL);
        root.AddChild(archR);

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
                var cx = centerX + side * (7.85f + fold * 0.88f);
                var drape = new MeshInstance3D
                {
                    Name = $"StudyCurtain_{(side < 0 ? "L" : "R")}_{fold}",
                    Mesh = new CylinderMesh
                    {
                        TopRadius = 0.46f + (fold % 2) * 0.08f,
                        BottomRadius = 0.62f + (fold % 2) * 0.10f,
                        Height = 14.5f,
                        RadialSegments = 10
                    },
                    MaterialOverride = drapeMat,
                    Position = new Vector3(cx, wallY - 1.10f + (fold % 2) * 0.22f, 4.6f),
                    RotationDegrees = new Vector3(90f, 0f, 0f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                root.AddChild(drape);
                windowCurtains.Add(drape);
            }
        }

        // 5. Built-in Dark-Oak Gothic Bookshelves flanking the window (Left & Right alcoves)
        BuildBookshelfAlcove(root, new Vector3(-11.2f, wallY - 0.95f, -0.2f), oakPanelMat, bronzeMat, seed: 301);
        BuildBookshelfAlcove(root, new Vector3(22.3f, wallY - 0.95f, -0.2f), oakPanelMat, bronzeMat, seed: 509);

        // 6. Twin Forged-Bronze Gothic Wall Sconces with Warm Flickering Candles (Rembrandt warm-vs-cool contrast!)
        var sconceLights = new List<OmniLight3D>(2);
        var sconceFlames = new List<Node3D>(2);
        var waxMat = new StandardMaterial3D { AlbedoColor = new Color(0.82f, 0.74f, 0.60f), Roughness = 0.70f };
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

            // Ornate diamond brass wall backplate + curved arm + cup
            sRoot.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.88f, 0.22f, 2.25f), 0.06f),
                MaterialOverride = bronzeMat
            });
            sRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.09f, Height = 1.25f, RadialSegments = 8 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(0f, -0.58f, -0.20f)
            });
            sRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.34f, BottomRadius = 0.18f, Height = 0.24f, RadialSegments = 14 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(0f, -1.12f, -0.05f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });
            sRoot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.17f, BottomRadius = 0.19f, Height = 1.15f, RadialSegments = 12 },
                MaterialOverride = waxMat,
                Position = new Vector3(0f, -1.12f, 0.62f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });

            var flame = new Node3D { Position = new Vector3(0f, -1.12f, 1.38f) };
            sRoot.AddChild(flame);
            flame.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.11f, Height = 0.34f, RadialSegments = 10, Rings = 6 },
                MaterialOverride = flameCoreMat,
                Scale = new Vector3(0.85f, 0.85f, 1.6f)
            });
            flame.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(2.2f, 2.2f) },
                MaterialOverride = flameHaloMat,
                RotationDegrees = new Vector3(90f, 0f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            sconceFlames.Add(flame);

            var sLight = new OmniLight3D
            {
                Name = $"SconceLight_{i}",
                Position = new Vector3(0f, -1.85f, 1.85f),
                LightColor = new Color(1.0f, 0.66f, 0.30f),
                LightEnergy = 3.10f,
                OmniRange = 24.0f,
                OmniAttenuation = 1.05f
            };
            sRoot.AddChild(sLight);
            sconceLights.Add(sLight);
        }

        // Warm Rembrandt front-fill hearth/desk-lamp light positioned gently above the seated hunter
        // so the draped velvet front folds, carved walnut relief, and foreground desk heirlooms gleam!
        var seatedFillLight = new OmniLight3D
        {
            Name = "SeatedStudyWarmFillLight",
            Position = new Vector3(centerX, -14.8f, 5.2f),
            LightColor = new Color(1.0f, 0.80f, 0.56f),
            LightEnergy = 1.65f,
            OmniRange = 30.0f,
            OmniAttenuation = 1.08f
        };
        root.AddChild(seatedFillLight);

        // 7. Three Soft Volumetric Moonlight Shafts streaming diagonally from the arched window onto the shrouded desk!
        var beamTex = CreateSoftBeamTexture();
        var beamMats = new List<StandardMaterial3D>(3);
        (Vector3 Pos, Vector2 Size, Vector3 RotDeg)[] shafts =
        [
            (new Vector3(centerX - 3.0f, 5.4f, 4.6f), new Vector2(6.8f, 18.0f), new Vector3(36f, 0f, -10f)),
            (new Vector3(centerX + 0.8f, 5.2f, 4.2f), new Vector2(7.6f, 19.0f), new Vector3(36f, 0f, -8f)),
            (new Vector3(centerX + 5.2f, 5.6f, 4.4f), new Vector2(6.2f, 17.5f), new Vector3(36f, 0f, -12f))
        ];
        for (var i = 0; i < shafts.Length; i++)
        {
            var (pos, size, rot) = shafts[i];
            var mat = new StandardMaterial3D
            {
                AlbedoTexture = beamTex,
                AlbedoColor = new Color(0.68f, 0.84f, 1.0f, 0.085f),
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

        return new StudyChamberRig(root, windowSkyMat, haloMat, beamMats, windowCurtains, sconceLights, sconceFlames, seatedFillLight);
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

        var mesh = CreateDrapedClothMesh(cols: 44, rows: 30);
        var shader = new Shader
        {
            Code = """
            shader_type spatial;
            render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

            uniform sampler2D u_albedo : source_color, filter_linear_mipmap_anisotropic;
            uniform sampler2D u_normal : hint_normal, filter_linear_mipmap_anisotropic;
            uniform float u_lift : hint_range(0.0, 1.0) = 0.0;
            uniform float u_hover : hint_range(0.0, 1.0) = 0.0;
            uniform float u_time = 0.0;
            uniform float u_blood_moon : hint_range(0.0, 1.0) = 0.0;

            varying float v_edge_mask;
            varying float v_fade;

            void vertex() {
                // UV.y = 0 at near/front hem (-Y), UV.y = 1 at far/back hem (+Y)
                float front_w = clamp(1.0 - UV.y * 1.15, 0.0, 1.0);
                float wave_phase = UV.y * 8.5 - u_lift * 15.0;

                // Subtle idle breathing breeze on skirt hems
                float skirt_mask = max(abs(UV.x * 2.0 - 1.0), abs(UV.y * 2.0 - 1.0));
                float hem_flutter = smoothstep(0.68, 1.0, skirt_mask) * 0.055 * sin(u_time * 1.9 + UV.x * 9.0 + UV.y * 6.0);
                VERTEX.z += hem_flutter;

                // Interactive hover: gently lifts & ripples the front-center hem toward the seated hunter
                if (u_hover > 0.001) {
                    float h_mask = pow(clamp(1.0 - UV.y * 1.45, 0.0, 1.0), 1.6);
                    float h_center = 1.0 - 0.45 * pow(UV.x * 2.0 - 1.0, 2.0);
                    VERTEX.z += u_hover * h_mask * h_center * (0.72 + 0.14 * sin(u_time * 4.2 + UV.x * 7.0));
                    VERTEX.y += u_hover * h_mask * 0.48;
                }

                // Cinematic cloth peel & pull-back (front hem sweeps up & back over the far side of the box!)
                if (u_lift > 0.001) {
                    // Progressive wave: front (UV.y=0) peels back smoothly first, exposing front gems & chest while back trails!
                    float local_t = clamp((u_lift * 1.48) - UV.y * 0.48, 0.0, 1.0);
                    float ease = local_t * local_t * (3.0 - 2.0 * local_t);
                    float arc_lift = sin(ease * 3.14159) * (4.8 + 2.2 * front_w);
                    float billow = sin(wave_phase + UV.x * 5.2) * 0.58 * sin(local_t * 3.14159);
                    float pinch_x = (VERTEX.x - 5.55) * (0.14 * ease * front_w);

                    VERTEX.y += ease * 15.2;
                    VERTEX.z += arc_lift + ease * 2.2 + billow;
                    VERTEX.x -= pinch_x;
                }

                v_edge_mask = smoothstep(0.70, 0.96, skirt_mask);
                v_fade = 1.0 - smoothstep(0.80, 0.995, u_lift);
            }

            void fragment() {
                vec4 tex = texture(u_albedo, UV);
                vec3 nrm = texture(u_normal, UV).rgb;

                // Distinguish gold/silver embroidery stitches (higher luminance/warmth) from matte oxblood velvet nap
                float lum = dot(tex.rgb, vec3(0.299, 0.587, 0.114));
                float gold_mask = smoothstep(0.26, 0.48, lum);

                vec3 velvet_tint = mix(vec3(0.96, 0.92, 0.94), vec3(1.06, 0.82, 0.84), u_blood_moon * 0.5);
                vec3 col = tex.rgb * velvet_tint;

                // Authentic crushed-velvet grazing sheen Fresnel (dark head-on, warm plum-crimson silk sheen at grazing angles)
                float ndotv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
                float velvet_sheen = pow(1.0 - ndotv, 2.6) * (1.0 - gold_mask) * 0.24;
                col += vec3(0.45, 0.09, 0.14) * velvet_sheen;

                // Subtle warm-gold self-illumination on embroidery + rich velvet sheen so draped folds read clearly!
                float shimmer = 0.82 + 0.18 * sin(u_time * 4.5 + UV.x * 12.0 - UV.y * 8.0);
                vec3 emit = vec3(0.96, 0.78, 0.36) * gold_mask * (0.16 + u_hover * 0.48 * shimmer);
                emit += vec3(0.24, 0.04, 0.07) * (1.0 - gold_mask) * 0.32;
                emit += vec3(0.52, 0.14, 0.18) * v_edge_mask * u_hover * 0.18;

                ALBEDO = col;
                NORMAL_MAP = nrm;
                NORMAL_MAP_DEPTH = mix(0.65, 1.15, gold_mask);
                METALLIC = mix(0.0, 0.68, gold_mask);
                ROUGHNESS = mix(0.92, 0.34, gold_mask);
                SPECULAR = mix(0.10, 0.52, gold_mask);
                EMISSION = emit;
                ALPHA = v_fade;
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

        // Four sculpted antique-gold braided corner tassels resting at the four draped skirt corners
        var goldMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.98f, 0.82f, 0.42f), 0.70f, 0.36f, 0.40f, 0.50f, 0.50f);
        var tassels = new List<Node3D>(4);
        Vector3[] tasselPositions =
        [
            new(-7.05f, -6.75f, -4.84f),
            new(18.15f, -6.75f, -4.84f),
            new(-7.05f, 6.75f, -4.84f),
            new(18.15f, 6.75f, -4.84f)
        ];
        for (var i = 0; i < tasselPositions.Length; i++)
        {
            var tNode = new Node3D { Name = $"ShroudTassel_{i}", Position = tasselPositions[i] };
            tNode.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.18f, Height = 0.36f, RadialSegments = 10, Rings = 6 },
                MaterialOverride = goldMat,
                Position = new Vector3(0f, 0f, 0.16f)
            });
            tNode.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.10f, BottomRadius = 0.24f, Height = 0.44f, RadialSegments = 10 },
                MaterialOverride = goldMat,
                Position = new Vector3(0f, -0.14f, 0.06f),
                RotationDegrees = new Vector3(25f, 0f, 0f)
            });
            root.AddChild(tNode);
            tassels.Add(tNode);
        }

        // Dedicated warm-gold hover spotlight above the embroidered central guild crest
        var hoverLight = new OmniLight3D
        {
            Name = "ShroudHoverLight",
            Position = new Vector3(5.55f, -1.2f, 3.6f),
            LightColor = new Color(1.0f, 0.86f, 0.55f),
            LightEnergy = 0.42f,
            OmniRange = 13.5f,
            OmniAttenuation = 1.35f
        };
        root.AddChild(hoverLight);

        return new VelvetShroudRig(root, clothMesh, clothMat, tassels, hoverLight);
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
        var silverMat = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.88f, 0.94f), Metallic = 0.84f, Roughness = 0.24f };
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

        var scrollParchmentMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.94f, 0.88f, 0.74f),
            Roughness = 0.86f,
            EmissionEnabled = true,
            Emission = new Color(0.92f, 0.84f, 0.68f),
            EmissionEnergyMultiplier = 0.34f
        };

        Label3D CreateDiegeticLabel(Node3D parent, Vector3 offset, float parentRotZDeg = 0f, float pixelSize = 0.0064f)
        {
            // Counter-rotate parent Z angle so every 3D nameplate stays perfectly level & museum-crisp!
            var holder = new Node3D
            {
                Position = offset,
                RotationDegrees = new Vector3(0f, 0f, -parentRotZDeg)
            };
            parent.AddChild(holder);
            var lbl = new Label3D
            {
                Font = cjkFont,
                FontSize = 52,
                PixelSize = pixelSize,
                Modulate = new Color(0.98f, 0.93f, 0.80f),
                OutlineModulate = new Color(0.03f, 0.02f, 0.04f, 0.98f),
                OutlineSize = 16,
                Billboard = BaseMaterial3D.BillboardModeEnum.Disabled,
                RotationDegrees = new Vector3(71f, 0f, 0f),
                Shaded = false,
                NoDepthTest = true
            };
            holder.AddChild(lbl);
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

        // 1. START NEW RUN -> Delicate Open-Center Gilded Astrolabe Crest Ring floating over the embroidered shroud centerpiece!
        var startPos = new Vector3(5.55f, -0.35f, 0.84f);
        var startNode = new Node3D { Name = "MenuArtifact_Start", Position = startPos };
        root.AddChild(startNode);
        var startAccent = CreateAccentMat(new Color(1.0f, 0.84f, 0.42f), 0.42f);
        var crestRing = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 1.62f, OuterRadius = 1.72f, Rings = 36, RingSegments = 10 },
            MaterialOverride = startAccent,
            RotationDegrees = new Vector3(90f, 0f, 0f)
        };
        startNode.AddChild(crestRing);
        var startLbl = CreateDiegeticLabel(startNode, new Vector3(0f, 1.85f, 1.95f), 0f, 0.0086f);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "start",
            Root = startNode,
            BasePos = startPos,
            BaseRotDeg = Vector3.Zero,
            HitCenter = new Vector3(5.55f, -0.90f, 0.74f),
            HitRadius = 5.6f,
            Nameplate = startLbl,
            AccentMaterial = startAccent,
            AnimPartA = crestRing,
            BaseEmission = 0.42f
        });

        // 2. RESUME CURRENT RUN -> Sculpted 3D Silver Hunter's Crossbow Bolt resting on carved oak stand (when paused mid-run)
        var resumePos = new Vector3(5.55f, -8.55f, deskTopZ + 0.18f);
        var resumeNode = new Node3D { Name = "MenuArtifact_Resume", Position = resumePos, Visible = false };
        root.AddChild(resumeNode);
        var resumeAccent = CreateAccentMat(new Color(0.80f, 0.92f, 1.0f), 0.36f);
        resumeNode.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(3.15f, 0.72f, 0.18f), 0.04f),
            MaterialOverride = leatherMat,
            Position = new Vector3(0f, 0f, -0.05f)
        });
        resumeNode.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.065f, BottomRadius = 0.065f, Height = 3.25f, RadialSegments = 10 },
            MaterialOverride = silverMat,
            Position = new Vector3(0f, 0f, 0.14f),
            RotationDegrees = new Vector3(0f, 0f, 90f)
        });
        resumeNode.AddChild(new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(0.30f, 0.62f, 0.14f) },
            MaterialOverride = resumeAccent,
            Position = new Vector3(1.75f, 0f, 0.14f),
            RotationDegrees = new Vector3(0f, 0f, -90f)
        });
        resumeNode.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.68f, 0.34f, 0.06f) },
            MaterialOverride = waxRedMat,
            Position = new Vector3(-1.22f, 0f, 0.16f)
        });
        var resumeLbl = CreateDiegeticLabel(resumeNode, new Vector3(0f, 0.65f, 1.05f), 0f, 0.0066f);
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
            BaseEmission = 0.36f
        });

        // 3. CONTINUE LAST RUN -> Foreground Embossed Leather Chronicle Grimoire (center-left of desk apron)
        var contPos = new Vector3(0.35f, -8.55f, deskTopZ + 0.24f);
        var contNode = new Node3D { Name = "MenuArtifact_Continue", Position = contPos, RotationDegrees = new Vector3(0f, 0f, 8f) };
        root.AddChild(contNode);
        var contAccent = CreateAccentMat(new Color(0.95f, 0.76f, 0.34f), 0.20f);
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
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(2.38f, 2.95f, 0.40f), 0.05f),
            MaterialOverride = leatherMat
        });
        contNode.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.24f, 2.78f, 0.32f) },
            MaterialOverride = paperMat,
            Position = new Vector3(0.07f, 0f, 0.02f)
        });
        // Hinged top cover pivot so hovering cracks the chronicle gently open!
        var coverPivot = new Node3D { Name = "GrimoireCoverPivot", Position = new Vector3(-1.14f, 0f, 0.22f) };
        contNode.AddChild(coverPivot);
        coverPivot.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(2.35f, 2.92f, 0.07f), 0.02f),
            MaterialOverride = leatherMat,
            Position = new Vector3(1.14f, 0f, 0f)
        });
        coverPivot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.20f, 2.76f) },
            MaterialOverride = grimoireMat,
            Position = new Vector3(1.16f, 0f, 0.044f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        coverPivot.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.38f, 0.24f, 0.13f), 0.02f),
            MaterialOverride = contAccent,
            Position = new Vector3(2.28f, 0f, 0.02f)
        });
        var contLight = new OmniLight3D
        {
            Position = new Vector3(0f, -0.3f, 1.55f),
            LightColor = new Color(1.0f, 0.80f, 0.42f),
            LightEnergy = 0.42f,
            OmniRange = 4.8f
        };
        contNode.AddChild(contLight);
        var contLbl = CreateDiegeticLabel(contNode, new Vector3(0f, 1.45f, 1.32f), parentRotZDeg: 8f);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "continue",
            Root = contNode,
            BasePos = contPos,
            BaseRotDeg = new Vector3(0f, 0f, 8f),
            HitCenter = contPos + new Vector3(0f, 0f, 0.25f),
            HitRadius = 1.95f,
            Nameplate = contLbl,
            AccentMaterial = contAccent,
            LocalLight = contLight,
            AnimPartA = coverPivot,
            BaseEmission = 0.20f
        });

        // 4. LOAD SAVES -> Foreground Antique Brass Scroll Cradle with 3 Rolled Parchment Scrolls (far-left desk apron)
        var loadPos = new Vector3(-5.15f, -8.50f, deskTopZ + 0.22f);
        var loadNode = new Node3D { Name = "MenuArtifact_Load", Position = loadPos, RotationDegrees = new Vector3(0f, 0f, 16f) };
        root.AddChild(loadNode);
        var loadAccent = CreateAccentMat(new Color(0.88f, 0.72f, 0.38f), 0.18f);
        loadNode.AddChild(new MeshInstance3D
        {
            Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(2.45f, 1.32f, 0.22f), 0.04f),
            MaterialOverride = bronzeMat
        });
        for (var s = -1; s <= 1; s++)
        {
            loadNode.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.21f, BottomRadius = 0.21f, Height = 2.18f, RadialSegments = 14 },
                MaterialOverride = scrollParchmentMat,
                Position = new Vector3(0f, s * 0.33f, 0.28f + (s == 0 ? 0.16f : 0f)),
                RotationDegrees = new Vector3(0f, 0f, 90f)
            });
            loadNode.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 0.19f, OuterRadius = 0.25f, Rings = 14, RingSegments = 6 },
                MaterialOverride = waxRedMat,
                Position = new Vector3(0f, s * 0.33f, 0.28f + (s == 0 ? 0.16f : 0f)),
                RotationDegrees = new Vector3(0f, 90f, 0f)
            });
        }
        var loadLbl = CreateDiegeticLabel(loadNode, new Vector3(0f, 1.15f, 1.25f), parentRotZDeg: 16f);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "load_toggle",
            Root = loadNode,
            BasePos = loadPos,
            BaseRotDeg = new Vector3(0f, 0f, 16f),
            HitCenter = loadPos + new Vector3(0f, 0f, 0.35f),
            HitRadius = 1.90f,
            Nameplate = loadLbl,
            AccentMaterial = loadAccent,
            BaseEmission = 0.18f
        });

        // 5. DIFFICULTY TOGGLE (Normal <-> Blood Moon) -> Cast-Brass Blood-Moon Astrolabe Dial (center-right desk apron)
        var diffPos = new Vector3(10.75f, -8.55f, deskTopZ + 0.18f);
        var diffNode = new Node3D { Name = "MenuArtifact_Difficulty", Position = diffPos };
        root.AddChild(diffNode);
        var diffAccent = CreateAccentMat(new Color(0.65f, 0.84f, 1.0f), 0.34f);
        var dialTex = LoadSpriteTexture("prop_compass_dial.png");
        var dialMat = new StandardMaterial3D
        {
            AlbedoTexture = dialTex,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.36f,
            Metallic = 0.35f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        // Sculpted stepped pedestal + outer gimbal ring + inner rotating astrolabe armillary
        diffNode.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 1.24f, BottomRadius = 1.38f, Height = 0.24f, RadialSegments = 28 },
            MaterialOverride = bronzeMat,
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        diffNode.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.20f, 2.20f) },
            MaterialOverride = dialMat,
            Position = new Vector3(0f, 0f, 0.13f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        var outerRingPivot = new Node3D { Name = "AstrolabeOuterRing", Position = new Vector3(0f, 0f, 0.56f) };
        diffNode.AddChild(outerRingPivot);
        outerRingPivot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.94f, OuterRadius = 1.06f, Rings = 30, RingSegments = 10 },
            MaterialOverride = bronzeMat,
            RotationDegrees = new Vector3(62f, 0f, 0f)
        });
        var innerOrbPivot = new Node3D { Name = "AstrolabeMoonOrb", Position = new Vector3(0f, 0f, 0.56f) };
        diffNode.AddChild(innerOrbPivot);
        innerOrbPivot.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.62f, OuterRadius = 0.72f, Rings = 26, RingSegments = 10 },
            MaterialOverride = diffAccent,
            RotationDegrees = new Vector3(28f, 35f, 0f)
        });
        innerOrbPivot.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.32f, Height = 0.64f, RadialSegments = 16, Rings = 10 },
            MaterialOverride = diffAccent
        });
        var diffLight = new OmniLight3D
        {
            Position = new Vector3(0f, 0f, 1.85f),
            LightColor = new Color(0.66f, 0.84f, 1.0f),
            LightEnergy = 0.72f,
            OmniRange = 5.8f
        };
        diffNode.AddChild(diffLight);
        var diffLbl = CreateDiegeticLabel(diffNode, new Vector3(0f, 1.35f, 1.48f), parentRotZDeg: 0f);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "difficulty",
            Root = diffNode,
            BasePos = diffPos,
            BaseRotDeg = Vector3.Zero,
            HitCenter = diffPos + new Vector3(0f, 0f, 0.55f),
            HitRadius = 1.95f,
            Nameplate = diffLbl,
            AccentMaterial = diffAccent,
            LocalLight = diffLight,
            AnimPartA = outerRingPivot,
            AnimPartB = innerOrbPivot,
            BaseEmission = 0.34f
        });

        // 6. LANGUAGE TOGGLE (ZH / EN) -> Foreground Illuminated Manuscript Folio + Inkwell & Standing Quill (far-right desk apron)
        var langPos = new Vector3(15.95f, -8.50f, deskTopZ + 0.10f);
        var langNode = new Node3D { Name = "MenuArtifact_Language", Position = langPos, RotationDegrees = new Vector3(0f, 0f, -14f) };
        root.AddChild(langNode);
        var langAccent = CreateAccentMat(new Color(0.95f, 0.84f, 0.52f), 0.20f);
        var manuscriptTex = LoadSpriteTexture("prop_parchment_manuscript.png");
        var folioMat = new StandardMaterial3D
        {
            AlbedoTexture = manuscriptTex,
            AlbedoColor = new Color(0.96f, 0.92f, 0.84f),
            Roughness = 0.86f,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        langNode.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(2.14f, 2.72f, 0.06f) },
            MaterialOverride = scrollParchmentMat
        });
        langNode.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.08f, 2.64f) },
            MaterialOverride = folioMat,
            Position = new Vector3(0f, 0f, 0.038f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        // Standing brass inkwell + luminous ivory-feather quill pivot that dips gracefully when clicked!
        var inkMat = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.10f, 0.18f), Metallic = 0.35f, Roughness = 0.16f, ClearcoatEnabled = true, Clearcoat = 0.8f };
        langNode.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.36f, Height = 0.48f, RadialSegments = 8 },
            MaterialOverride = inkMat,
            Position = new Vector3(1.02f, 0.68f, 0.24f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        var quillPivot = new Node3D { Name = "MenuQuillPivot", Position = new Vector3(1.02f, 0.68f, 0.46f) };
        langNode.AddChild(quillPivot);
        var quillTex = LoadSpriteTexture("prop_quill_feather.png");
        var quillMat = new StandardMaterial3D
        {
            AlbedoTexture = quillTex,
            AlbedoColor = new Color(1.0f, 0.96f, 0.88f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.68f,
            EmissionEnabled = true,
            EmissionTexture = quillTex,
            Emission = new Color(0.95f, 0.90f, 0.80f),
            EmissionEnergyMultiplier = 0.24f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
        };
        quillPivot.AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(2.20f, 2.20f) },
            MaterialOverride = quillMat,
            Position = new Vector3(0.32f, 0.12f, 0.86f),
            RotationDegrees = new Vector3(72f, -10f, -18f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        var langLbl = CreateDiegeticLabel(langNode, new Vector3(-0.10f, 1.35f, 1.32f), parentRotZDeg: -14f);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "language",
            Root = langNode,
            BasePos = langPos,
            BaseRotDeg = new Vector3(0f, 0f, -14f),
            HitCenter = langPos + new Vector3(0.15f, 0f, 0.40f),
            HitRadius = 1.95f,
            Nameplate = langLbl,
            AccentMaterial = langAccent,
            AnimPartA = quillPivot,
            BaseEmission = 0.20f
        });

        // 7. QUIT GAME -> Brass Candle Snuffer resting beside the left-side flickering chamberstick!
        var quitPos = new Vector3(-10.70f, -2.75f, deskTopZ + 0.18f);
        var quitNode = new Node3D { Name = "MenuArtifact_Quit", Position = quitPos };
        root.AddChild(quitNode);
        var quitAccent = CreateAccentMat(new Color(1.0f, 0.62f, 0.24f), 0.28f);
        var snufferPivot = new Node3D { Name = "CandleSnufferPivot", Position = new Vector3(0.65f, -1.10f, 1.05f) };
        quitNode.AddChild(snufferPivot);
        snufferPivot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.045f, Height = 1.75f, RadialSegments = 8 },
            MaterialOverride = bronzeMat,
            Position = new Vector3(0.45f, -0.55f, 0f),
            RotationDegrees = new Vector3(0f, 0f, 38f)
        });
        snufferPivot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.10f, BottomRadius = 0.28f, Height = 0.44f, RadialSegments = 14 },
            MaterialOverride = quitAccent,
            Position = new Vector3(-0.15f, 0.12f, 0.12f),
            RotationDegrees = new Vector3(90f, 0f, 0f)
        });
        var quitLbl = CreateDiegeticLabel(quitNode, new Vector3(-0.35f, 0.25f, 2.55f), parentRotZDeg: 0f, pixelSize: 0.0064f);
        artifacts.Add(new DeskMenuArtifact
        {
            ActionId = "quit",
            Root = quitNode,
            BasePos = quitPos,
            BaseRotDeg = Vector3.Zero,
            HitCenter = quitPos + new Vector3(0f, 0f, 0.85f),
            HitRadius = 1.95f,
            Nameplate = quitLbl,
            AccentMaterial = quitAccent,
            AnimPartA = snufferPivot,
            BaseEmission = 0.28f
        });

        // 8. Three Physical Fan-Out Candlelit Parchment Save Scrolls (rise cleanly above the left foreground desk!)
        var saveScrolls = new List<DeskSaveScroll>(3);
        string[] slots = ["slot_1", "slot_2", "slot_3"];
        for (var i = 0; i < slots.Length; i++)
        {
            var rest = loadPos + new Vector3(0f, 0f, 0.25f);
            var open = new Vector3(-5.85f + i * 3.85f, -7.25f, deskTopZ + 3.25f + (i == 1 ? 0.30f : 0f));
            var sNode = new Node3D
            {
                Name = $"DeskSaveScroll_{slots[i]}",
                Position = rest,
                RotationDegrees = new Vector3(71f, 0f, (1 - i) * 3f),
                Visible = false
            };
            root.AddChild(sNode);

            sNode.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(3.15f, 1.32f, 0.08f), 0.02f),
                MaterialOverride = scrollParchmentMat
            });
            // Top & bottom antique-brass scroll rollers
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.09f, Height = 3.38f, RadialSegments = 10 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(0f, 0.68f, 0.02f),
                RotationDegrees = new Vector3(0f, 0f, 90f)
            });
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.09f, Height = 3.38f, RadialSegments = 10 },
                MaterialOverride = bronzeMat,
                Position = new Vector3(0f, -0.68f, 0.02f),
                RotationDegrees = new Vector3(0f, 0f, 90f)
            });
            var sealMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.76f, 0.12f, 0.16f),
                Metallic = 0.0f,
                Roughness = 0.34f,
                ClearcoatEnabled = true,
                Clearcoat = 0.65f,
                EmissionEnabled = true,
                Emission = new Color(0.72f, 0.12f, 0.16f),
                EmissionEnergyMultiplier = 0.32f
            };
            sNode.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.24f, Height = 0.08f, RadialSegments = 14 },
                MaterialOverride = sealMat,
                Position = new Vector3(1.25f, -0.35f, 0.07f),
                RotationDegrees = new Vector3(90f, 0f, 0f)
            });

            var sLbl = new Label3D
            {
                Font = cjkFont,
                FontSize = 38,
                PixelSize = 0.0076f,
                Modulate = new Color(0.14f, 0.08f, 0.05f),
                OutlineModulate = new Color(0.98f, 0.94f, 0.84f, 0.72f),
                OutlineSize = 5,
                Position = new Vector3(-0.18f, 0.04f, 0.09f),
                Shaded = false
            };
            sNode.AddChild(sLbl);

            saveScrolls.Add(new DeskSaveScroll
            {
                SlotId = slots[i],
                Root = sNode,
                RestPos = rest,
                OpenPos = open,
                Label = sLbl,
                SealMaterial = sealMat
            });
        }

        // Dramatic crimson Blood-Moon eclipse rim light (0 energy in Normal, glows eerie crimson in Blood Moon!)
        var bloodMoonLight = new OmniLight3D
        {
            Name = "BloodMoonMenuRimLight",
            Position = new Vector3(5.55f, 11.5f, 9.5f),
            LightColor = new Color(1.0f, 0.18f, 0.24f),
            LightEnergy = 0f,
            OmniRange = 36.0f,
            OmniAttenuation = 1.15f
        };
        root.AddChild(bloodMoonLight);

        return new DiegeticDeskMenuRig(root, artifacts, saveScrolls, bloodMoonLight);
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

        Color[] bookColors =
        [
            new(0.28f, 0.08f, 0.10f),
            new(0.10f, 0.14f, 0.24f),
            new(0.11f, 0.20f, 0.14f),
            new(0.26f, 0.18f, 0.11f),
            new(0.18f, 0.10f, 0.22f)
        ];
        var bookMats = new StandardMaterial3D[bookColors.Length];
        for (var i = 0; i < bookColors.Length; i++)
            bookMats[i] = new StandardMaterial3D { AlbedoColor = bookColors[i], Roughness = 0.84f };

        var rng = new Random(seed);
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
            while (curX < 2.55f)
            {
                var bw = 0.34f + (float)rng.NextDouble() * 0.24f;
                var bh = 1.95f + (float)rng.NextDouble() * 0.85f;
                var mat = bookMats[rng.Next(bookMats.Length)];
                var lean = curX > 2.05f ? -11f : (float)(rng.NextDouble() * 4.0 - 2.0);
                var bNode = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(bw, 1.25f, bh) },
                    MaterialOverride = mat,
                    Position = new Vector3(curX + bw * 0.5f, -0.10f, shelfZ + 0.13f + bh * 0.5f),
                    RotationDegrees = new Vector3(0f, lean, 0f),
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                shelfRoot.AddChild(bNode);
                if (rng.Next(3) == 0)
                {
                    shelfRoot.AddChild(new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(bw + 0.02f, 0.06f, 0.12f) },
                        MaterialOverride = bronzeMat,
                        Position = new Vector3(curX + bw * 0.5f, -0.74f, shelfZ + 0.13f + bh * 0.72f),
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                    });
                }

                curX += bw + 0.04f;
            }
        }
    }

    private static ArrayMesh CreateDrapedClothMesh(int cols, int rows)
    {
        // Collector's box outer envelope incl. bronze brackets & relief lockplate:
        // X in [-6.56, 17.66] (halfW = 12.11), Y in [-6.18, 6.18] (halfH = 6.18).
        // Shroud drapes cleanly OUTSIDE every wall, corner bracket, and front lockplate down to the slate desk!
        const float cx = 5.55f;
        const float boxHalfW = 12.26f;
        const float boxHalfH = 6.32f;
        const float skirtOutX = 0.58f;
        const float skirtOutY = 0.48f;
        const float topZ = 0.74f;
        const float deskZ = -4.92f;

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

                // Map interior [-0.72, +0.72] onto the box top; outer [0.72, 1.00] cascades smoothly down OUTSIDE the walls!
                const float flatEdge = 0.72f;
                var ax = MathF.Abs(nx);
                var ay = MathF.Abs(ny);
                var sx = MathF.Sign(nx);
                var sy = MathF.Sign(ny);

                float wx;
                float wy;
                float wz;

                var overX = MathF.Max(0f, (ax - flatEdge) / (1f - flatEdge));
                var overY = MathF.Max(0f, (ay - flatEdge) / (1f - flatEdge));
                var dropT = MathF.Sqrt(overX * overX + overY * overY);
                var clampedDrop = Math.Clamp(dropT, 0f, 1.15f);

                // Smooth rounded waterfall over box shoulder
                var shoulder = Math.Clamp(clampedDrop, 0f, 1f);
                var smoothDrop = shoulder * shoulder * (3f - 2f * shoulder);

                // Horizontal position expands onto box edge then flares subtly outward as the skirt hangs toward the slate desk
                var topFracX = MathF.Min(1f, ax / flatEdge);
                var topFracY = MathF.Min(1f, ay / flatEdge);
                var flareX = overX > 0f ? skirtOutX * MathF.Pow(overX, 1.15f) : 0f;
                var flareY = overY > 0f ? skirtOutY * MathF.Pow(overY, 1.15f) : 0f;

                // Organic fluted velvet folds around the hanging skirt!
                var angle = MathF.Atan2(ny, nx);
                var foldAmp = smoothDrop * 0.24f * (1f - 0.25f * MathF.Abs(MathF.Cos(angle * 2f)));
                var foldWave = MathF.Sin(angle * 16f) * 0.65f + MathF.Cos(angle * 28f + 0.7f) * 0.35f;

                wx = cx + sx * (topFracX * boxHalfW + flareX + foldWave * foldAmp * (overX > 0.05f ? 1f : 0.25f));
                wy = sy * (topFracY * boxHalfH + flareY + foldWave * foldAmp * (overY > 0.05f ? 1f : 0.25f));

                // Subtle soft cloth drape contour on top + full vertical waterfall drop on sides
                var gentleTopSag = (1f - smoothDrop) * (0.045f * MathF.Cos(nx * MathF.PI * 1.5f) * MathF.Cos(ny * MathF.PI * 1.5f));
                var hemScallop = smoothDrop * 0.10f * MathF.Abs(foldWave);
                wz = Mathf.Lerp(topZ + gentleTopSag, deskZ + hemScallop, MathF.Pow(smoothDrop, 0.85f));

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
