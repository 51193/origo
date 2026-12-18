using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Godot;
using Origo.Core.Abstractions.Entity;
using Origo.Core.Abstractions.Lifecycle;
using Origo.GodotAdapter;
using Origo.Match3Demo.Logic;
using Origo.Match3Demo.Logic.Strategies;

namespace Origo.Match3Demo;

/// <summary>
///     Renders and drives the interactive 3D diegetic Black Market Shop plaques resting
///     directly inside the 4 damask-velvet wooden organizer compartments of the opened
///     3D tabletop game box. Supports 3D mouse-ray hover lift/tilt, left-click purchase,
///     and right-click lock/unlock directly on the 3D blocks (no opaque 2D shop menu!).
/// </summary>
public partial class ShopBox3DRenderer : Node
{
    private readonly Match3Entry _entry;
    private readonly List<ShopPlaqueSlot> _slots = [];
    private readonly List<Label3D> _categoryLabels = [];

    private ISessionRun? _trackedSession;
    private Node3D? _trackedBox;
    private Node3D? _plaquesRoot;
    private Font? _cjkFont;
    private string _renderedKey = string.Empty;
    private int _hoveredSlot = -1;

    /// <summary>Creates the 3D shop renderer bound to <paramref name="entry" />.</summary>
    public ShopBox3DRenderer(Match3Entry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        _entry = entry;
    }

    /// <inheritdoc />
    public override void _ExitTree()
    {
        _slots.Clear();
        _categoryLabels.Clear();
        _plaquesRoot = null;
        _trackedBox = null;
        _trackedSession = null;
    }

    /// <inheritdoc />
    public override void _Process(double delta)
    {
        if (!_entry.Context.Persistence.Lifecycle.IsBootstrapCompleted)
            return;

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || board is null || battle is null)
            return;

        var stage = board.GetNodeFromSnd<Node3D>("main");
        var box = stage?.GetNodeOrNull<Node3D>("GameBoxInterior");
        if (stage is null || box is null || !GodotObject.IsInstanceValid(box))
            return;

        if (!ReferenceEquals(session, _trackedSession) || !ReferenceEquals(box, _trackedBox) ||
            _plaquesRoot is null || !GodotObject.IsInstanceValid(_plaquesRoot))
        {
            _trackedSession = session;
            _trackedBox = box;
            _renderedKey = string.Empty;
            _hoveredSlot = -1;
            BuildPlaques(box);
        }

        var boxOpen = Match3EffectsController.GameBoxOpenAmount;
        var shopOpen = battle.TryGetData<bool>(Match3Keys.BattleShopOpen).value;
        var draftPending = HasPendingAugmentDraft(battle);
        var visible = boxOpen > 0.08f && shopOpen;
        if (_plaquesRoot is not null && GodotObject.IsInstanceValid(_plaquesRoot))
            _plaquesRoot.Visible = visible;

        if (!visible)
        {
            _hoveredSlot = -1;
            return;
        }

        SyncPlaqueContents(battle);

        // Suppress passive mouse-position hover during deterministic visual audits (eliminates stray Xvfb center-cursor highlight!)
        var interactive = boxOpen > 0.45f && !draftPending && !Match3EffectsController.AuditTransitionOverride.HasValue;
        var cam = stage.GetNodeOrNull<Camera3D>("Camera3D");
        _hoveredSlot = interactive && cam is not null && GodotObject.IsInstanceValid(cam)
            ? PickShopSlotAtScreenPos(cam, cam.GetViewport().GetMousePosition())
            : -1;

        var dt = (float)Math.Clamp(delta, 0.0, 0.1);
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (!GodotObject.IsInstanceValid(slot.Root))
                continue;

            var isHovered = i == _hoveredSlot && !slot.Purchased;
            var targetHover = isHovered ? 1f : 0f;
            slot.HoverAmount = Mathf.Lerp(slot.HoverAmount, targetHover, Mathf.Min(1f, dt * 14f));
            slot.PressBounce = MathF.Max(0f, slot.PressBounce - dt * 5.5f);

            var liftZ = slot.HoverAmount * 0.34f - slot.PressBounce * 0.14f;
            slot.Root.Position = slot.BasePos + new Vector3(0f, 0f, liftZ);
            // Rest 100% flush parallel to shelf bays (ZERO parallax tilt drift against empty alcoves!) — gently tilt ONLY on hover!
            slot.Root.RotationDegrees = new Vector3(-2.4f * slot.HoverAmount, 0f, 0f);
            slot.RimMaterial.EmissionEnergyMultiplier = slot.Purchased
                ? 0.04f
                : (slot.IsPairHint ? 0.58f : 0.14f) + slot.HoverAmount * 0.52f;
        }
    }

    /// <inheritdoc />
    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton mb || !mb.Pressed)
            return;
        if (Match3EffectsController.GameBoxOpenAmount <= 0.45f)
            return;

        var session = _entry.Runtime.SessionManager.ForegroundSession;
        var board = session?.FindByName(Match3Keys.BoardEntityName);
        var battle = session?.FindByName(Match3Keys.BattleEntityName);
        if (session is null || board is null || battle is null)
            return;
        if (!battle.TryGetData<bool>(Match3Keys.BattleShopOpen).value || HasPendingAugmentDraft(battle))
            return;

        var stage = board.GetNodeFromSnd<Node3D>("main");
        var cam = stage?.GetNodeOrNull<Camera3D>("Camera3D");
        if (cam is null || !GodotObject.IsInstanceValid(cam))
            return;

        var hitIdx = PickShopSlotAtScreenPos(cam, mb.Position);
        if (hitIdx < 0 || hitIdx >= _slots.Count)
            return;

        if (mb.ButtonIndex == MouseButton.Left)
        {
            var slot = _slots[hitIdx];
            if (slot.OfferIndex >= 0 && !slot.Purchased && slot.CanAfford)
            {
                var beforeOffers = battle.TryGetData<string>(Match3Keys.BattleShopOffersJson).value;
                battle.InvokeStrategy(Match3Keys.ShopBuyActive, JsonSerializer.Serialize(new ShopBuyRequest(slot.OfferIndex)));
                var afterOffers = battle.TryGetData<string>(Match3Keys.BattleShopOffersJson).value;
                if (!string.Equals(beforeOffers, afterOffers, StringComparison.Ordinal))
                {
                    slot.PressBounce = 1f;
                    Match3AudioManager.Play(Match3Sfx.ShopBuy);
                }
                else
                {
                    Match3AudioManager.Play(Match3Sfx.TileRevert, 1.15f);
                }

                GetViewport().SetInputAsHandled();
            }
            else
            {
                if (Match3Telemetry.HasListeners)
                {
                    Match3Telemetry.Emit("shop_buy", new Dictionary<string, object?>
                    {
                        ["slot_idx"] = hitIdx,
                        ["offer_idx"] = slot.OfferIndex,
                        ["accepted"] = false,
                        ["reason"] = slot.Purchased ? "already_purchased" : "cannot_afford_or_blocked"
                    });
                }

                Match3AudioManager.Play(Match3Sfx.TileRevert, 1.15f);
                GetViewport().SetInputAsHandled();
            }
        }
        else if (mb.ButtonIndex == MouseButton.Right)
        {
            var slot = _slots[hitIdx];
            if (slot.OfferIndex >= 0 && !slot.Purchased)
            {
                slot.PressBounce = 0.7f;
                Match3AudioManager.Play(Match3Sfx.UiClick);
                battle.InvokeStrategy(Match3Keys.ShopToggleLockActive, JsonSerializer.Serialize(new ShopLockRequest(slot.OfferIndex)));
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private void BuildPlaques(Node3D box)
    {
        var existing = box.GetNodeOrNull<Node3D>("ShopPlaques3D");
        if (existing is not null && GodotObject.IsInstanceValid(existing))
            existing.QueueFree();

        _slots.Clear();
        _categoryLabels.Clear();
        _cjkFont ??= Match3Loc.CreateLocalizedTheme().DefaultFont;

        _plaquesRoot = new Node3D { Name = "ShopPlaques3D", Visible = false };
        box.AddChild(_plaquesRoot);

        // Forward shelf Z (-3.14) & calibrated row Ys (+0.11..+0.19 clearance above every shelf top) -> ZERO Row 1/4 border or icon slicing!
        const float plaqueZ = -3.14f;
        var serifFont = Match3Loc.GetDisplaySerifFont();
        (float Y, Color Col)[] rows =
        [
            (3.96f, new Color(0.92f, 0.80f, 0.52f)),
            (1.40f, new Color(0.92f, 0.80f, 0.56f)),
            (-1.16f, new Color(0.92f, 0.78f, 0.54f)),
            (-3.68f, new Color(0.92f, 0.80f, 0.56f))
        ];

        var brassMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.86f, 0.72f, 0.40f), 0.54f, 0.48f, 0.42f, 0.45f, 0.24f);
        // Understated dark stained-walnut & tarnished-bronze non-interactive shelf category plaques (clearly subordinate to clickable item cards!)
        var categoryRimMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.44f, 0.35f, 0.20f), 0.34f, 0.70f, 0.32f, 0.45f, 0.12f);
        var categoryPlaqueMat = GothicCharacterFactory.CreatePbrMaterial("pbr_walnut", new Color(0.22f, 0.14f, 0.11f), 0.02f, 0.92f, 0.52f, 0.45f, 0.06f);
        categoryPlaqueMat.EmissionEnabled = true;
        categoryPlaqueMat.Emission = new Color(0.055f, 0.032f, 0.020f);
        categoryPlaqueMat.EmissionEnergyMultiplier = 0.22f;
        // Soft translucent recessed shadow tint for empty bays so the sumptuous crimson damask wallpaper shines right through!
        var emptyCushionMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.06f, 0.014f, 0.024f, 0.44f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Roughness = 0.96f,
            Metallic = 0.0f,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var emptyAlcoveRimMat = GothicCharacterFactory.CreatePbrMaterial("pbr_walnut", new Color(0.30f, 0.19f, 0.14f), 0.0f, 0.90f, 0.58f, 0.40f, 0.08f);
        var pinMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.76f, 0.62f, 0.34f), 0.42f, 0.56f, 0.38f, 0.50f, 0.16f);
        // Quiet matte tarnished-antique-bronze filigree for empty alcove crests (ZERO specular white diamond glare!)
        var filigreeMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.48f, 0.37f, 0.20f),
            Metallic = 0.14f,
            Roughness = 0.88f,
            MetallicSpecular = 0.05f,
            EmissionEnabled = true,
            Emission = new Color(0.22f, 0.16f, 0.07f),
            EmissionEnergyMultiplier = 0.06f
        };
        // Warm overhead curiosity-cabinet brass showcase lights casting cozy golden pools onto stocked relics & velvet bays!
        float[] showcaseXs = [1.25f, 7.15f, 13.05f];
        foreach (var scx in showcaseXs)
        {
            _plaquesRoot.AddChild(new OmniLight3D
            {
                Name = $"ShopCabinetShowcaseLight_{scx:F0}",
                Position = new Vector3(scx, 2.55f, plaqueZ + 2.35f),
                LightColor = new Color(1.0f, 0.82f, 0.50f),
                LightEnergy = 1.65f,
                OmniRange = 9.8f,
                OmniAttenuation = 1.25f
            });
            _plaquesRoot.AddChild(new OmniLight3D
            {
                Name = $"ShopCabinetShowcaseLowerLight_{scx:F0}",
                Position = new Vector3(scx, -2.55f, plaqueZ + 2.35f),
                LightColor = new Color(1.0f, 0.80f, 0.48f),
                LightEnergy = 1.55f,
                OmniRange = 9.8f,
                OmniAttenuation = 1.25f
            });
        }
        // Glare-proof UNSHADED deep matte obsidian-velvet price plate (100% immune to directional specular blowout across middle shelves!)
        var priceTagMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.055f, 0.034f, 0.032f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var priceRimMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.76f, 0.60f, 0.28f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
        };
        var walnutDividerMat = GothicCharacterFactory.CreatePbrMaterial("pbr_walnut", new Color(0.74f, 0.58f, 0.46f), 0.0f, 0.86f, 0.75f, 0.34f, 0.14f);
        var plaqueShadowMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.005f, 0.002f, 0.007f, 0.86f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var overhangGradImg = Image.CreateEmpty(4, 32, false, Image.Format.Rgba8);
        for (var gy = 0; gy < 32; gy++)
        {
            var ga = MathF.Pow(1f - gy / 31f, 2.0f) * 0.62f;
            var gc = new Color(0.01f, 0.005f, 0.01f, ga);
            for (var gx = 0; gx < 4; gx++)
                overhangGradImg.SetPixel(gx, gy, gc);
        }
        var overhangShadowMat = new StandardMaterial3D
        {
            AlbedoTexture = ImageTexture.CreateFromImage(overhangGradImg),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };

        var pinMesh = new SphereMesh { Radius = 0.042f, Height = 0.084f, RadialSegments = 8, Rings = 5 };
        float[] sxList = [-1f, 1f];
        float[] syList = [-1f, 1f];

        foreach (var (ry, rcol) in rows)
        {
            var tagRoot = new Node3D { Position = new Vector3(-3.85f, ry, plaqueZ) };
            // Grounded drop-shadow behind riveted brass category nameplate
            tagRoot.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(3.62f, 1.56f) },
                MaterialOverride = plaqueShadowMat,
                Position = new Vector3(0.08f, -0.10f, -0.18f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            tagRoot.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(3.30f, 1.24f, 0.14f), 0.04f),
                MaterialOverride = categoryRimMat,
                Position = new Vector3(0f, 0f, -0.05f)
            });
            tagRoot.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(3.16f, 1.10f, 0.18f), 0.035f),
                MaterialOverride = categoryPlaqueMat,
                Position = new Vector3(0f, 0f, -0.01f)
            });
            foreach (var sx in sxList)
            {
                foreach (var sy in syList)
                {
                    tagRoot.AddChild(new MeshInstance3D
                    {
                        Mesh = pinMesh,
                        MaterialOverride = pinMat,
                        Position = new Vector3(sx * 1.44f, sy * 0.44f, 0.13f),
                        Scale = Vector3.One * 0.75f
                    });
                }
            }
            var lbl = new Label3D
            {
                Font = serifFont,
                FontSize = 58,
                PixelSize = 0.0072f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
                Modulate = rcol,
                OutlineModulate = new Color(0.04f, 0.02f, 0.01f),
                OutlineSize = 8,
                Position = new Vector3(0f, 0f, 0.145f),
                Shaded = false
            };
            tagRoot.AddChild(lbl);
            _plaquesRoot.AddChild(tagRoot);
            _categoryLabels.Add(lbl);

            // Vertical walnut bay-separator ribs dividing each shelf row cleanly into 3 physical cubbies
            float[] dividerXs = [4.20f, 10.10f];
            foreach (var dx in dividerXs)
            {
                _plaquesRoot.AddChild(new MeshInstance3D
                {
                    Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.14f, 2.04f, 0.42f), 0.03f),
                    MaterialOverride = walnutDividerMat,
                    Position = new Vector3(dx, ry, plaqueZ - 0.56f)
                });
            }
        }

        // 4×3 = 12 physical 3D curio plaques seated cleanly ABOVE each walnut shelf top with uniform unclipped borders on ALL 4 rows!
        float[] colXs = [1.25f, 7.15f, 13.05f];
        var baySize = new Vector3(5.32f, 1.60f, 0.24f);

        for (var i = 0; i < ArsenalCatalog.ShopShelfTotalSlots; i++)
        {
            var row = i / ArsenalCatalog.ShopShelfCols;
            var col = i % ArsenalCatalog.ShopShelfCols;
            var pos = new Vector3(colXs[col], rows[row].Y, plaqueZ);

            // Empty bay: recessed sheer dark-velvet niche aligned cleanly inside each shelf bay (ZERO shelf occlusion on Row 1 or Row 4!)
            var cradleRoot = new Node3D { Name = $"ShopBayCradle_{i}", Position = new Vector3(pos.X, pos.Y, plaqueZ - 0.42f) };
            // Soft graduated upper-shelf overhang recess shadow casting natural cabinet depth onto every bay
            cradleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(baySize.X - 0.16f, 0.62f) },
                MaterialOverride = overhangShadowMat,
                Position = new Vector3(0f, baySize.Y * 0.5f - 0.24f, 0.06f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            cradleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(baySize.X - 0.18f, baySize.Y - 0.18f) },
                MaterialOverride = emptyCushionMat,
                Position = new Vector3(0f, 0f, 0.02f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            // Slim carved walnut inner niche molding framing the recessed crimson damask backplane (no heavy filled box!)
            foreach (var sx in sxList)
            {
                cradleRoot.AddChild(new MeshInstance3D
                {
                    Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.08f, baySize.Y - 0.12f, 0.09f), 0.018f),
                    MaterialOverride = emptyAlcoveRimMat,
                    Position = new Vector3(sx * (baySize.X * 0.5f - 0.08f), 0f, 0.05f)
                });
            }
            // Subdued recessed tarnished-bronze filigree inlay embossed softly over the open damask velvet bay
            var emptyInlayMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.46f, 0.35f, 0.20f),
                Metallic = 0.42f,
                Roughness = 0.66f,
                MetallicSpecular = 0.16f,
                EmissionEnabled = true,
                Emission = new Color(0.28f, 0.20f, 0.09f),
                EmissionEnergyMultiplier = 0.05f
            };
            cradleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(baySize.X - 0.40f, 0.018f, 0.014f) },
                MaterialOverride = emptyInlayMat,
                Position = new Vector3(0f, baySize.Y * 0.5f - 0.14f, 0.06f)
            });
            cradleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(baySize.X - 0.40f, 0.018f, 0.014f) },
                MaterialOverride = emptyInlayMat,
                Position = new Vector3(0f, -baySize.Y * 0.5f + 0.14f, 0.06f)
            });
            cradleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(1.24f, 0.034f, 0.014f) },
                MaterialOverride = emptyInlayMat,
                Position = new Vector3(0f, 0f, 0.062f)
            });
            cradleRoot.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.28f, 0.28f, 0.018f), 0.008f),
                MaterialOverride = emptyInlayMat,
                Position = new Vector3(0f, 0f, 0.062f),
                RotationDegrees = new Vector3(0f, 0f, 45f)
            });
            foreach (var sx in sxList)
            {
                foreach (var sy in syList)
                {
                    cradleRoot.AddChild(new MeshInstance3D
                    {
                        Mesh = pinMesh,
                        MaterialOverride = pinMat,
                        Position = new Vector3(sx * (baySize.X * 0.5f - 0.22f), sy * (baySize.Y * 0.5f - 0.20f), 0.09f),
                        Scale = Vector3.One * 0.65f
                    });
                }
            }
            _plaquesRoot.AddChild(cradleRoot);

            var root = new Node3D
            {
                Name = $"ShopPlaque_{i}",
                Position = pos,
                RotationDegrees = Vector3.Zero,
                Visible = false
            };
            // Sculpted low walnut shelf plinth foot + twin brass clips seated flush on the wood shelf top (ZERO misaligned overhang!)
            root.AddChild(new MeshInstance3D
            {
                Name = "PlaqueShelfStandFoot",
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(baySize.X - 0.36f, 0.14f, 0.42f), 0.025f),
                MaterialOverride = walnutDividerMat,
                Position = new Vector3(0f, -baySize.Y * 0.5f - 0.06f, 0.02f)
            });
            foreach (var fx in sxList)
            {
                root.AddChild(new MeshInstance3D
                {
                    Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.42f, 0.10f, 0.48f), 0.02f),
                    MaterialOverride = brassMat,
                    Position = new Vector3(fx * (baySize.X * 0.34f), -baySize.Y * 0.5f - 0.08f, 0.04f)
                });
            }
            // Grounded soft contact shadow strip projected directly onto the sunlit wooden shelf lip beneath every stocked plaque!
            root.AddChild(new MeshInstance3D
            {
                Name = "ShelfContactShadow",
                Mesh = new QuadMesh { Size = new Vector2(baySize.X + 0.08f, 0.68f) },
                MaterialOverride = plaqueShadowMat,
                Position = new Vector3(0.04f, -baySize.Y * 0.5f - 0.10f, 0.22f),
                RotationDegrees = new Vector3(90f, 0f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            // Grounded soft drop-shadow behind each stocked curio plaque against the velvet back wall
            root.AddChild(new MeshInstance3D
            {
                Mesh = new QuadMesh { Size = new Vector2(baySize.X + 0.36f, baySize.Y + 0.30f) },
                MaterialOverride = plaqueShadowMat,
                Position = new Vector3(0.08f, -0.10f, -0.18f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            // 100% opaque deep smooth matte obsidian-velvet plaque backing -> razor-sharp >15:1 contrast with ZERO damask/grain bleed behind descriptions!
            var bodyMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.068f, 0.044f, 0.046f),
                Metallic = 0.0f,
                Roughness = 0.96f,
                MetallicSpecular = 0.04f,
                EmissionEnabled = true,
                Emission = new Color(0.028f, 0.018f, 0.022f),
                EmissionEnergyMultiplier = 0.20f
            };
            var rimMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.78f, 0.64f, 0.35f),
                Metallic = 0.58f,
                Roughness = 0.44f,
                MetallicSpecular = 0.24f,
                EmissionEnabled = true,
                Emission = new Color(0.64f, 0.48f, 0.22f),
                EmissionEnergyMultiplier = 0.16f
            };

            root.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(baySize.X + 0.08f, baySize.Y + 0.08f, 0.20f), 0.04f),
                MaterialOverride = rimMat,
                Position = new Vector3(0f, 0f, -0.05f)
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(baySize.X, baySize.Y, baySize.Z), 0.035f),
                MaterialOverride = bodyMat
            });
            // Real 3D cabinet upper-shelf overhang shadow cast onto the top ~26% of every stocked card face (eliminates "unlit 2D card" seam!)
            root.AddChild(new MeshInstance3D
            {
                Name = "PlaqueTopShelfShadow",
                Mesh = new QuadMesh { Size = new Vector2(baySize.X + 0.06f, 0.54f) },
                MaterialOverride = overhangShadowMat,
                Position = new Vector3(0f, baySize.Y * 0.5f - 0.23f, baySize.Z * 0.5f + 0.026f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
            // Delicate antique-gold horizontal filigree divider rule cleanly clear below the generous price escutcheon!
            root.AddChild(new MeshInstance3D
            {
                Name = "PlaqueHeaderRule",
                Mesh = new BoxMesh { Size = new Vector3(baySize.X - 1.72f, 0.022f, 0.02f) },
                MaterialOverride = filigreeMat,
                Position = new Vector3(0.62f, 0.22f, baySize.Z * 0.5f + 0.015f)
            });
            foreach (var sx in sxList)
            {
                foreach (var sy in syList)
                {
                    root.AddChild(new MeshInstance3D
                    {
                        Mesh = pinMesh,
                        MaterialOverride = pinMat,
                        Position = new Vector3(sx * (baySize.X * 0.5f - 0.14f), sy * (baySize.Y * 0.5f - 0.14f), baySize.Z * 0.5f + 0.01f),
                        Scale = Vector3.One * 0.68f
                    });
                }
            }

            var halfW = baySize.X * 0.5f;
            // Glare-proof flush dark obsidian price escutcheon with generous vertical padding inside the 1.60u bay!
            root.AddChild(new MeshInstance3D
            {
                Name = "PriceCoinBadgeRim",
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.98f, 0.43f, 0.018f), 0.008f),
                MaterialOverride = priceRimMat,
                Position = new Vector3(halfW - 0.60f, 0.49f, baySize.Z * 0.5f + 0.012f)
            });
            root.AddChild(new MeshInstance3D
            {
                Name = "PriceCoinBadge",
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.90f, 0.36f, 0.022f), 0.008f),
                MaterialOverride = priceTagMat,
                Position = new Vector3(halfW - 0.60f, 0.49f, baySize.Z * 0.5f + 0.018f)
            });

            // Bespoke Gothic Relic / Mercenary Circular Medallion Artwork mounted cleanly with generous top & bottom padding inside the 1.60u bay!
            var iconSprite = new Sprite3D
            {
                Name = "RelicMedallionIcon",
                Position = new Vector3(-halfW + 0.78f, 0.0f, baySize.Z * 0.5f + 0.035f),
                PixelSize = 1.16f / 224f,
                Shaded = false,
                DoubleSided = false,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic
            };
            root.AddChild(iconSprite);

            // Crisp 2x-supersampled BILINEAR typography (TextureFilter=Linear -> ZERO mipmap atlas bleed or glyph top-edge slicing!)
            var textLeftX = -halfW + 1.48f;
            var textMaxW = baySize.X - 1.66f;

            var titleLbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 36,
                PixelSize = 0.0080f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
                HorizontalAlignment = HorizontalAlignment.Left,
                Modulate = new Color(1.0f, 0.96f, 0.86f),
                OutlineModulate = new Color(0.02f, 0.01f, 0.02f),
                OutlineSize = 5,
                Position = new Vector3(textLeftX, 0.47f, baySize.Z * 0.5f + 0.036f),
                Shaded = false
            };
            root.AddChild(titleLbl);

            var descLbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 32,
                PixelSize = 0.0084f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                LineSpacing = 2.0f,
                Width = textMaxW / 0.0084f,
                Modulate = new Color(0.97f, 0.94f, 0.86f),
                OutlineModulate = new Color(0.02f, 0.01f, 0.02f),
                OutlineSize = 5,
                Position = new Vector3(textLeftX, 0.14f, baySize.Z * 0.5f + 0.036f),
                Shaded = false
            };
            root.AddChild(descLbl);

            var priceLbl = new Label3D
            {
                Font = serifFont,
                FontSize = 36,
                PixelSize = 0.0070f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Modulate = new Color(1.0f, 0.92f, 0.44f),
                OutlineModulate = new Color(0.02f, 0.01f, 0.01f),
                OutlineSize = 4,
                Position = new Vector3(halfW - 0.60f, 0.505f, baySize.Z * 0.5f + 0.034f),
                Shaded = false
            };
            root.AddChild(priceLbl);

            // Crisp golden synergy badge with generous breathing margin cleanly above the bottom card border!
            var statusLbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 30,
                PixelSize = 0.0084f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.Linear,
                HorizontalAlignment = HorizontalAlignment.Right,
                Modulate = new Color(1.0f, 0.92f, 0.45f),
                OutlineModulate = new Color(0.02f, 0.01f, 0.02f),
                OutlineSize = 5,
                Position = new Vector3(halfW - 0.34f, -0.45f, baySize.Z * 0.5f + 0.036f),
                Shaded = false
            };
            root.AddChild(statusLbl);

            _plaquesRoot.AddChild(root);
            _slots.Add(new ShopPlaqueSlot
            {
                Root = root,
                CradleRoot = cradleRoot,
                BasePos = pos,
                Size = baySize,
                BodyMaterial = bodyMat,
                RimMaterial = rimMat,
                IconSprite = iconSprite,
                TitleLabel = titleLbl,
                DescLabel = descLbl,
                PriceLabel = priceLbl,
                StatusLabel = statusLbl
            });
        }
    }

    private void SyncPlaqueContents(ISndEntity battle)
    {
        var sysBb = _entry.Context.State.Blackboard.SystemBlackboard;
        var (foundLang, savedLang) = sysBb.TryGet<string>(Match3Keys.SystemLangKey);
        var lang = foundLang && !string.IsNullOrWhiteSpace(savedLang) ? savedLang.ToLowerInvariant() : Match3Loc.LangZh;

        var offersJson = battle.TryGetData<string>(Match3Keys.BattleShopOffersJson).value ?? "[]";
        var weaponsJson = battle.TryGetData<string>(Match3Keys.BattleWeaponsJson).value ?? "[]";
        var accJson = battle.TryGetData<string>(Match3Keys.BattleAccessoriesJson).value ?? "[]";
        var mercsJson = battle.TryGetData<string>(Match3Keys.BattleMercenariesJson).value ?? "[]";
        var ownedAugsJson = battle.TryGetData<string>(Match3Keys.AugmentsOwnedJson).value ?? "[]";
        var gold = battle.TryGetData<int>(Match3Keys.BattleGold).value;
        var sanctumHp = battle.TryGetData<int>(Match3Keys.BattleSanctumHp).value;
        var sanctumMaxHp = Math.Max(Match3Keys.BattleDefaultSanctumHp, battle.TryGetData<int>(Match3Keys.BattleSanctumMaxHp).value);

        var key = $"{lang}|{gold}|{sanctumHp}/{sanctumMaxHp}|{offersJson}|{weaponsJson}|{accJson}|{mercsJson}|{ownedAugsJson}";
        if (string.Equals(key, _renderedKey, StringComparison.Ordinal))
            return;
        _renderedKey = key;

        string[] secKeys = ["shop.sec.weapons", "shop.sec.relic", "shop.sec.merc", "shop.sec.supply"];
        for (var r = 0; r < _categoryLabels.Count && r < secKeys.Length; r++)
            _categoryLabels[r].Text = Match3Loc.Tr(lang, secKeys[r]);

        var offers = ArsenalCatalog.DeserializeShopOffers(offersJson);
        var weapons = ArsenalCatalog.DeserializeWeapons(weaponsJson);
        var accessories = AugmentCatalog.DeserializeStringList(accJson);
        var mercs = ArsenalCatalog.DeserializeMercenaries(mercsJson);
        var maxMercs = AugmentCatalog.EvaluateStats(AugmentCatalog.DeserializeStringList(ownedAugsJson)).MaxMercenaries;

        var isEn = string.Equals(lang, Match3Loc.LangEn, StringComparison.Ordinal);

        // Map each stocked offer onto its fixed physical shelf bay (0..11)
        var bayToOfferIdx = new int[_slots.Count];
        Array.Fill(bayToOfferIdx, -1);
        for (var idx = 0; idx < offers.Count; idx++)
        {
            var bay = offers[idx].SlotIndex;
            if (bay < 0 || bay >= _slots.Count || bayToOfferIdx[bay] >= 0)
            {
                // Fallback for legacy saves without SlotIndex
                var row = offers[idx].Kind switch
                {
                    ShopOfferKind.Weapon => 0,
                    ShopOfferKind.Accessory => 1,
                    ShopOfferKind.Mercenary => 2,
                    _ => 3
                };
                bay = -1;
                for (var c = 0; c < ArsenalCatalog.ShopShelfCols; c++)
                {
                    var candidate = row * ArsenalCatalog.ShopShelfCols + c;
                    if (candidate < _slots.Count && bayToOfferIdx[candidate] < 0)
                    {
                        bay = candidate;
                        break;
                    }
                }
            }

            if (bay >= 0 && bay < _slots.Count)
                bayToOfferIdx[bay] = idx;
        }

        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            var offerIdx = bayToOfferIdx[i];
            slot.OfferIndex = offerIdx;
            if (offerIdx < 0)
            {
                slot.Root.Visible = false;
                slot.CradleRoot.Visible = true;
                slot.Purchased = true;
                slot.CanAfford = false;
                continue;
            }

            slot.Root.Visible = true;
            slot.CradleRoot.Visible = false;
            var offer = offers[offerIdx];
            var (title, desc, _, isPair) = DescribeOffer(lang, offer, weapons, accessories, mercs);
            var (canBuy, blockReason) = EvaluateBuyState(
                isEn, offer, gold, sanctumHp, sanctumMaxHp, weapons, accessories, mercs, maxMercs);

            slot.Purchased = offer.Purchased;
            slot.CanAfford = canBuy;
            slot.IsPairHint = isPair;

            // Bind bespoke circular Gothic Relic / Mercenary portrait medallion artwork!
            var iconFile = ResolveOfferIconFile(offer);
            var iconTex = GothicCharacterFactory.LoadSpriteTexture(iconFile);
            slot.IconSprite.Texture = iconTex;
            if (iconTex is not null)
                slot.IconSprite.PixelSize = 1.24f / MathF.Max(1f, iconTex.GetWidth());
            slot.IconSprite.Modulate = offer.Purchased ? new Color(0.42f, 0.40f, 0.44f, 0.72f) : Colors.White;

            slot.TitleLabel.Text = isPair && !offer.Purchased ? $"★ {title}" : title;
            slot.TitleLabel.Modulate = offer.Purchased
                ? new Color(0.45f, 0.44f, 0.48f)
                : (isPair ? GothicUiTheme.BrightGold : GothicUiTheme.ParchmentIvory);
            slot.DescLabel.Text = desc;
            slot.DescLabel.Modulate = offer.Purchased ? new Color(0.36f, 0.35f, 0.40f) : new Color(0.97f, 0.94f, 0.86f);

            slot.PriceLabel.Text = offer.Purchased ? Match3Loc.Tr(lang, "shop.sold") : $"{offer.Cost}g";
            slot.PriceLabel.Modulate = offer.Purchased
                ? new Color(0.48f, 0.46f, 0.50f)
                : (canBuy ? new Color(1.0f, 0.86f, 0.34f) : new Color(0.95f, 0.38f, 0.38f));

            // Crisp status tag ONLY when relevant (Pair Hint / Locked / Blocked) — clean 2D legend in top header!
            slot.StatusLabel.Text = offer.Purchased
                ? string.Empty
                : (offer.Locked
                    ? $"❖ {Match3Loc.Tr(lang, "shop.locked")}"
                    : (blockReason is not null
                        ? blockReason
                        : (isPair ? Match3Loc.Tr(lang, "shop.pair_hint") : string.Empty)));
            slot.StatusLabel.Modulate = offer.Locked || isPair
                ? GothicUiTheme.BrightGold
                : new Color(0.96f, 0.48f, 0.44f);

            // Uniform warm antique-bronze border for regular stocked plaques; ONLY Pair Hint glows luminous gilded-gold!
            var activeRim = offer.Purchased
                ? new Color(0.28f, 0.24f, 0.26f)
                : (isPair ? GothicUiTheme.BrightGold : new Color(0.72f, 0.58f, 0.34f));
            slot.RimMaterial.AlbedoColor = activeRim;
            slot.RimMaterial.Emission = activeRim;
            slot.BodyMaterial.AlbedoColor = offer.Purchased
                ? new Color(0.042f, 0.034f, 0.038f)
                : new Color(0.074f, 0.048f, 0.050f);
        }
    }

    private static bool HasPendingAugmentDraft(ISndEntity battle)
    {
        var pendingJson = battle.TryGetData<string>(Match3Keys.AugmentsPendingChoicesJson).value;
        return !string.IsNullOrWhiteSpace(pendingJson) &&
               AugmentCatalog.DeserializeStringList(pendingJson).Count > 0;
    }

    private int PickShopSlotAtScreenPos(Camera3D cam, Vector2 screenPos)
    {
        var origin = cam.ProjectRayOrigin(screenPos);
        var dir = cam.ProjectRayNormal(screenPos);
        if (Mathf.Abs(dir.Z) < 0.0001f)
            return -1;

        var bestIdx = -1;
        var bestT = float.MaxValue;
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (!GodotObject.IsInstanceValid(slot.Root) || !slot.Root.Visible)
                continue;

            var center = slot.Root.GlobalPosition;
            var frontZ = center.Z + slot.Size.Z * 0.5f;
            var t = (frontZ - origin.Z) / dir.Z;
            if (t <= 0f || t >= bestT)
                continue;

            var hit = origin + dir * t;
            var halfW = slot.Size.X * 0.5f + 0.12f;
            var halfH = slot.Size.Y * 0.5f + 0.12f;
            if (Mathf.Abs(hit.X - center.X) <= halfW && Mathf.Abs(hit.Y - center.Y) <= halfH)
            {
                bestT = t;
                bestIdx = i;
            }
        }

        return bestIdx;
    }

    private static (bool CanBuy, string? BlockReason) EvaluateBuyState(
        bool isEn,
        ShopOfferState offer,
        int gold,
        int sanctumHp,
        int sanctumMaxHp,
        List<OwnedWeaponState> weapons,
        List<string> accessories,
        List<OwnedMercenaryState> mercs,
        int maxMercs)
    {
        if (offer.Purchased)
            return (false, null);

        switch (offer.Kind)
        {
            case ShopOfferKind.Weapon:
                var ownedW = weapons.Find(w => string.Equals(w.Id, offer.ItemId, StringComparison.Ordinal));
                if (ownedW is not null)
                {
                    if (ownedW.Level >= ArsenalCatalog.DefaultEvolveLevel || ownedW.Evolved)
                        return (false, isEn ? "Max Level" : "已满级");
                }
                else if (weapons.Count >= ArsenalCatalog.MaxWeaponSlots)
                {
                    return (false, isEn ? $"Weapons Full ({weapons.Count}/{ArsenalCatalog.MaxWeaponSlots})" : $"武器栏满 ({weapons.Count}/{ArsenalCatalog.MaxWeaponSlots})");
                }
                break;

            case ShopOfferKind.Accessory:
                if (accessories.Contains(offer.ItemId))
                    return (false, isEn ? "Owned" : "已拥有");
                if (accessories.Count >= ArsenalCatalog.MaxAccessorySlots)
                    return (false, isEn ? $"Relics Full ({accessories.Count}/{ArsenalCatalog.MaxAccessorySlots})" : $"圣物栏满 ({accessories.Count}/{ArsenalCatalog.MaxAccessorySlots})");
                break;

            case ShopOfferKind.Mercenary:
                var ownedM = mercs.Find(m => string.Equals(m.Id, offer.ItemId, StringComparison.Ordinal));
                if (ownedM is not null)
                {
                    if (ownedM.Star >= 3)
                        return (false, isEn ? "Max Star" : "已满星");
                }
                else if (mercs.Count >= maxMercs)
                {
                    return (false, isEn ? $"Squad Full ({mercs.Count}/{maxMercs})" : $"佣兵栏满 ({mercs.Count}/{maxMercs})");
                }
                break;

            case ShopOfferKind.SanctumHeal:
                if (sanctumHp >= sanctumMaxHp && sanctumMaxHp >= 10)
                    return (false, isEn ? "Sanctum Maxed" : "护盾已达上限");
                break;
        }

        if (gold < offer.Cost)
            return (false, isEn ? "Low Gold" : "金币不足");

        return (true, null);
    }

    private static (string Title, string Desc, Color Border, bool PairHint) DescribeOffer(
        string lang,
        ShopOfferState offer,
        List<OwnedWeaponState> weapons,
        List<string> accessories,
        List<OwnedMercenaryState> mercs)
    {
        switch (offer.Kind)
        {
            case ShopOfferKind.Weapon:
                var wDef = ArsenalCatalog.FindWeapon(offer.ItemId);
                if (wDef is null)
                    return (offer.ItemId, string.Empty, GothicUiTheme.AntiqueBronze, false);
                var ownedW = weapons.Find(w => string.Equals(w.Id, wDef.Id, StringComparison.Ordinal));
                var (wName, wDesc) = Match3Loc.TrArsenal(lang, wDef.Id, wDef.Name, wDef.Description);
                var titleW = ownedW is not null ? $"{wName} Lv.{ownedW.Level}→{ownedW.Level + 1}" : wName;
                return (titleW, wDesc, new Color(0.95f, 0.76f, 0.34f), accessories.Contains(wDef.PairAccessoryId));

            case ShopOfferKind.Accessory:
                var aDef = ArsenalCatalog.FindAccessory(offer.ItemId);
                if (aDef is null)
                    return (offer.ItemId, string.Empty, GothicUiTheme.AntiqueBronze, false);
                var (aName, aDesc) = Match3Loc.TrArsenal(lang, aDef.Id, aDef.Name, aDef.Description);
                return (aName, aDesc, new Color(0.55f, 0.82f, 1.0f), weapons.Exists(w => string.Equals(w.Id, aDef.PairWeaponId, StringComparison.Ordinal)));

            case ShopOfferKind.Mercenary:
                var mDef = ArsenalCatalog.FindMercenary(offer.ItemId);
                if (mDef is null)
                    return (offer.ItemId, string.Empty, GothicUiTheme.AntiqueBronze, false);
                var ownedM = mercs.Find(m => string.Equals(m.Id, mDef.Id, StringComparison.Ordinal));
                var (mName, mDesc) = Match3Loc.TrArsenal(lang, mDef.Id, mDef.Name, mDef.Description);
                // Compact star-upgrade tag (e.g. ★2→3) guarantees crisp separation from the top-right brass price badge!
                var titleM = ownedM is not null ? $"{mName} ★{ownedM.Star}→{ownedM.Star + 1}" : mName;
                return (titleM, mDesc, new Color(0.92f, 0.44f, 0.58f), false);

            case ShopOfferKind.AugmentScroll:
                return (Match3Loc.Tr(lang, "shop.scroll.name"), Match3Loc.Tr(lang, "shop.scroll.desc"), new Color(0.82f, 0.50f, 1.0f), false);

            default:
                return (Match3Loc.Tr(lang, "shop.elixir.name"), Match3Loc.Tr(lang, "shop.elixir.desc"), new Color(0.84f, 0.72f, 0.42f), false);
        }
    }

    private static string ResolveOfferIconFile(ShopOfferState offer) => offer.Kind switch
    {
        ShopOfferKind.Weapon => offer.ItemId switch
        {
            "holy_water" => "ui_shop_holywater.png",
            "storm_staff" => "ui_shop_storm.png",
            "whirl_blade" => "ui_shop_gear.png",
            "blood_scythe" => "ui_shop_scythe.png",
            "sanctum_hammer" => "ui_shop_anvil.png",
            _ => "ui_shop_weapon.png"
        },
        ShopOfferKind.Accessory => offer.ItemId switch
        {
            "forged_anvil" => "ui_shop_anvil.png",
            "crimson_chalice" => "ui_shop_chalice.png",
            "silver_quiver" => "ui_shop_quiver.png",
            "clockwork_gear" => "ui_shop_gear.png",
            "lightning_crest" => "ui_shop_storm.png",
            "alchemy_tar" => "ui_shop_tar.png",
            _ => "ui_shop_relic.png"
        },
        ShopOfferKind.Mercenary => offer.ItemId switch
        {
            "merc_crossbow" => "ui_shop_merc_crossbow.png",
            "merc_nun" => "ui_shop_merc_nun.png",
            "merc_paladin" => "ui_shop_merc_paladin.png",
            _ => "ui_shop_merc_whip.png"
        },
        ShopOfferKind.AugmentScroll => "ui_shop_scroll.png",
        _ => "ui_shop_supply.png"
    };

    private sealed class ShopPlaqueSlot
    {
        public required Node3D Root { get; init; }
        public required Node3D CradleRoot { get; init; }
        public Vector3 BasePos { get; init; }
        public Vector3 Size { get; init; }
        public required StandardMaterial3D BodyMaterial { get; init; }
        public required StandardMaterial3D RimMaterial { get; init; }
        public required Sprite3D IconSprite { get; init; }
        public required Label3D TitleLabel { get; init; }
        public required Label3D DescLabel { get; init; }
        public required Label3D PriceLabel { get; init; }
        public required Label3D StatusLabel { get; init; }
        public int OfferIndex { get; set; } = -1;
        public bool Purchased { get; set; }
        public bool CanAfford { get; set; }
        public bool IsPairHint { get; set; }
        public float HoverAmount { get; set; }
        public float PressBounce { get; set; }
    }
}
