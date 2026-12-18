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

        var interactive = boxOpen > 0.45f && !draftPending;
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

            var liftZ = slot.HoverAmount * 0.36f - slot.PressBounce * 0.14f;
            slot.Root.Position = slot.BasePos + new Vector3(0f, 0f, liftZ);
            slot.Root.RotationDegrees = new Vector3(-2.4f * slot.HoverAmount, 0f, 0f);
            slot.RimMaterial.EmissionEnergyMultiplier = slot.Purchased
                ? 0.05f
                : (slot.IsPairHint ? 0.52f : 0.24f) + slot.HoverAmount * 0.55f;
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

        // 4 left-wall antique-bronze category plaques marking the 4 velvet compartments
        const float plaqueZ = -4.22f;
        (float Y, Color Col)[] rows =
        [
            (3.96f, new Color(1.0f, 0.80f, 0.36f)),
            (1.32f, new Color(0.58f, 0.86f, 1.0f)),
            (-1.32f, new Color(0.96f, 0.48f, 0.62f)),
            (-3.96f, new Color(0.82f, 0.62f, 1.0f))
        ];

        var brassMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.95f, 0.84f, 0.58f), 0.65f, 0.42f, 0.45f, 0.45f, 0.45f);
        var cradleMat = new StandardMaterial3D { AlbedoColor = new Color(0.055f, 0.032f, 0.048f), Roughness = 0.96f, Metallic = 0.0f };
        var cradleRimMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.62f, 0.50f, 0.30f), 0.62f, 0.46f, 0.35f, 0.55f, 0.40f);
        var pinMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.84f, 0.70f, 0.44f), 0.65f, 0.40f, 0.40f, 0.50f, 0.45f);
        var walnutDividerMat = GothicCharacterFactory.CreatePbrMaterial("pbr_walnut", new Color(0.80f, 0.66f, 0.58f), 0.0f, 0.82f, 0.75f, 0.34f, 0.22f);

        foreach (var (ry, rcol) in rows)
        {
            var tagRoot = new Node3D { Position = new Vector3(-3.85f, ry, plaqueZ) };
            tagRoot.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(3.25f, 1.55f, 0.24f), 0.06f),
                MaterialOverride = brassMat
            });
            var lbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 50,
                PixelSize = 0.0082f,
                Modulate = rcol,
                OutlineModulate = new Color(0.05f, 0.03f, 0.04f),
                OutlineSize = 10,
                Position = new Vector3(0f, 0f, 0.14f),
                Shaded = false
            };
            tagRoot.AddChild(lbl);
            _plaquesRoot.AddChild(tagRoot);
            _categoryLabels.Add(lbl);

            // Subtle vertical walnut bay-separator ribs dividing each shelf row into 3 physical bays
            float[] dividerXs = [4.20f, 10.10f];
            foreach (var dx in dividerXs)
            {
                _plaquesRoot.AddChild(new MeshInstance3D
                {
                    Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(0.14f, 2.08f, 0.42f), 0.03f),
                    MaterialOverride = walnutDividerMat,
                    Position = new Vector3(dx, ry, plaqueZ - 0.14f)
                });
            }
        }

        // 4×3 = 12 fixed uniform physical shelf bays (every item occupies its own fixed display bay!)
        float[] colXs = [1.25f, 7.15f, 13.05f];
        var baySize = new Vector3(5.35f, 1.96f, 0.34f);
        var pinMesh = new SphereMesh { Radius = 0.055f, Height = 0.11f, RadialSegments = 8, Rings = 5 };
        var cradleMesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(baySize.X - 0.18f, baySize.Y - 0.16f, 0.08f), 0.03f);

        for (var i = 0; i < ArsenalCatalog.ShopShelfTotalSlots; i++)
        {
            var row = i / ArsenalCatalog.ShopShelfCols;
            var col = i % ArsenalCatalog.ShopShelfCols;
            var pos = new Vector3(colXs[col], rows[row].Y, plaqueZ);

            // Always-visible dark recessed velvet display cradle + subtle antique-bronze frame & corner pins (empty shelf bay!)
            var cradleRoot = new Node3D { Name = $"ShopBayCradle_{i}", Position = new Vector3(pos.X, pos.Y, plaqueZ - 0.24f) };
            cradleRoot.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(baySize.X - 0.06f, baySize.Y - 0.06f, 0.04f) },
                MaterialOverride = cradleRimMat,
                Position = new Vector3(0f, 0f, -0.02f)
            });
            cradleRoot.AddChild(new MeshInstance3D { Mesh = cradleMesh, MaterialOverride = cradleMat });
            float[] sxList = [-1f, 1f];
            float[] syList = [-1f, 1f];
            foreach (var sx in sxList)
            {
                foreach (var sy in syList)
                {
                    cradleRoot.AddChild(new MeshInstance3D
                    {
                        Mesh = pinMesh,
                        MaterialOverride = pinMat,
                        Position = new Vector3(sx * (baySize.X * 0.5f - 0.24f), sy * (baySize.Y * 0.5f - 0.22f), 0.055f)
                    });
                }
            }
            _plaquesRoot.AddChild(cradleRoot);

            var root = new Node3D { Name = $"ShopPlaque_{i}", Position = pos, Visible = false };
            var bodyMat = GothicCharacterFactory.CreatePbrMaterial("pbr_walnut", new Color(0.42f, 0.34f, 0.44f), 0.0f, 0.86f, 1.0f, 0.38f, 0.20f);
            var rimMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.75f, 0.60f, 0.32f),
                Metallic = 0.80f,
                Roughness = 0.28f,
                EmissionEnabled = true,
                Emission = new Color(0.75f, 0.60f, 0.32f),
                EmissionEnergyMultiplier = 0.24f
            };

            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(baySize.X + 0.14f, baySize.Y + 0.14f, 0.20f) },
                MaterialOverride = rimMat,
                Position = new Vector3(0f, 0f, -0.09f)
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(baySize.X, baySize.Y, baySize.Z) },
                MaterialOverride = bodyMat
            });
            // Four antique-brass corner stud rivets giving every plaque handcrafted curio-cabinet relief
            foreach (var sx in sxList)
            {
                foreach (var sy in syList)
                {
                    root.AddChild(new MeshInstance3D
                    {
                        Mesh = pinMesh,
                        MaterialOverride = pinMat,
                        Position = new Vector3(sx * (baySize.X * 0.5f - 0.14f), sy * (baySize.Y * 0.5f - 0.14f), baySize.Z * 0.5f + 0.01f),
                        Scale = Vector3.One * 0.72f
                    });
                }
            }

            var halfW = baySize.X * 0.5f;
            var titleLbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 42,
                PixelSize = 0.0074f,
                HorizontalAlignment = HorizontalAlignment.Left,
                Modulate = GothicUiTheme.ParchmentIvory,
                OutlineModulate = new Color(0.03f, 0.02f, 0.04f),
                OutlineSize = 8,
                Position = new Vector3(-halfW + 0.24f, 0.52f, baySize.Z * 0.5f + 0.02f),
                Shaded = false
            };
            root.AddChild(titleLbl);

            var descLbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 31,
                PixelSize = 0.0066f,
                HorizontalAlignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Width = (baySize.X - 0.52f) / 0.0066f,
                Modulate = GothicUiTheme.MutedParchment,
                OutlineModulate = new Color(0.03f, 0.02f, 0.04f),
                OutlineSize = 6,
                Position = new Vector3(-halfW + 0.24f, -0.02f, baySize.Z * 0.5f + 0.02f),
                Shaded = false
            };
            root.AddChild(descLbl);

            var priceLbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 48,
                PixelSize = 0.0076f,
                HorizontalAlignment = HorizontalAlignment.Right,
                Modulate = new Color(1.0f, 0.85f, 0.32f),
                OutlineModulate = new Color(0.04f, 0.02f, 0.04f),
                OutlineSize = 9,
                Position = new Vector3(halfW - 0.24f, 0.52f, baySize.Z * 0.5f + 0.02f),
                Shaded = false
            };
            root.AddChild(priceLbl);

            var statusLbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 27,
                PixelSize = 0.0062f,
                HorizontalAlignment = HorizontalAlignment.Right,
                Modulate = new Color(0.76f, 0.82f, 0.94f),
                OutlineModulate = new Color(0.03f, 0.02f, 0.04f),
                OutlineSize = 6,
                Position = new Vector3(halfW - 0.24f, -0.66f, baySize.Z * 0.5f + 0.02f),
                Shaded = false
            };
            root.AddChild(statusLbl);

            _plaquesRoot.AddChild(root);
            _slots.Add(new ShopPlaqueSlot
            {
                Root = root,
                BasePos = pos,
                Size = baySize,
                BodyMaterial = bodyMat,
                RimMaterial = rimMat,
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
                slot.Purchased = true;
                slot.CanAfford = false;
                continue;
            }

            slot.Root.Visible = true;
            var offer = offers[offerIdx];
            var (title, desc, borderCol, isPair) = DescribeOffer(lang, offer, weapons, accessories, mercs);
            var (canBuy, blockReason) = EvaluateBuyState(
                isEn, offer, gold, sanctumHp, sanctumMaxHp, weapons, accessories, mercs, maxMercs);

            slot.Purchased = offer.Purchased;
            slot.CanAfford = canBuy;
            slot.IsPairHint = isPair;

            slot.TitleLabel.Text = isPair && !offer.Purchased ? $"★ {title}" : title;
            slot.TitleLabel.Modulate = offer.Purchased
                ? new Color(0.45f, 0.44f, 0.48f)
                : (isPair ? GothicUiTheme.BrightGold : GothicUiTheme.ParchmentIvory);
            slot.DescLabel.Text = desc;
            slot.DescLabel.Modulate = offer.Purchased ? new Color(0.36f, 0.35f, 0.40f) : GothicUiTheme.MutedParchment;

            slot.PriceLabel.Text = offer.Purchased ? Match3Loc.Tr(lang, "shop.sold") : $"{offer.Cost}g";
            slot.PriceLabel.Modulate = offer.Purchased
                ? new Color(0.48f, 0.46f, 0.50f)
                : (canBuy ? new Color(1.0f, 0.86f, 0.34f) : new Color(0.95f, 0.38f, 0.38f));

            slot.StatusLabel.Text = offer.Purchased
                ? string.Empty
                : (offer.Locked
                    ? $"🔒 {Match3Loc.Tr(lang, "shop.locked")}"
                    : (blockReason is not null
                        ? blockReason
                        : (isEn ? "LMB Buy • RMB Lock" : "左键买 • 右键锁")));
            slot.StatusLabel.Modulate = offer.Locked
                ? GothicUiTheme.BrightGold
                : (blockReason is not null ? new Color(0.96f, 0.48f, 0.44f) : new Color(0.68f, 0.72f, 0.82f));

            var activeRim = offer.Purchased ? new Color(0.24f, 0.22f, 0.26f) : (isPair ? GothicUiTheme.BrightGold : borderCol);
            slot.RimMaterial.AlbedoColor = activeRim;
            slot.RimMaterial.Emission = activeRim;
            slot.BodyMaterial.AlbedoColor = offer.Purchased
                ? new Color(0.22f, 0.20f, 0.24f)
                : new Color(0.46f, 0.36f, 0.48f);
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
                var titleM = ownedM is not null ? $"{mName} {new string('★', ownedM.Star)}+1" : mName;
                return (titleM, mDesc, new Color(0.92f, 0.44f, 0.58f), false);

            case ShopOfferKind.AugmentScroll:
                return (Match3Loc.Tr(lang, "shop.scroll.name"), Match3Loc.Tr(lang, "shop.scroll.desc"), new Color(0.82f, 0.50f, 1.0f), false);

            default:
                return (Match3Loc.Tr(lang, "shop.elixir.name"), Match3Loc.Tr(lang, "shop.elixir.desc"), new Color(0.38f, 0.92f, 0.68f), false);
        }
    }

    private sealed class ShopPlaqueSlot
    {
        public required Node3D Root { get; init; }
        public Vector3 BasePos { get; init; }
        public Vector3 Size { get; init; }
        public required StandardMaterial3D BodyMaterial { get; init; }
        public required StandardMaterial3D RimMaterial { get; init; }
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
