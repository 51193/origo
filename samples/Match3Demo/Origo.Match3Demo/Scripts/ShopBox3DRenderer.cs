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
            if (!_slots[hitIdx].Purchased && _slots[hitIdx].CanAfford)
            {
                var beforeOffers = battle.TryGetData<string>(Match3Keys.BattleShopOffersJson).value;
                battle.InvokeStrategy(Match3Keys.ShopBuyActive, JsonSerializer.Serialize(new ShopBuyRequest(hitIdx)));
                var afterOffers = battle.TryGetData<string>(Match3Keys.BattleShopOffersJson).value;
                if (!string.Equals(beforeOffers, afterOffers, StringComparison.Ordinal))
                {
                    _slots[hitIdx].PressBounce = 1f;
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
                Match3AudioManager.Play(Match3Sfx.TileRevert, 1.15f);
                GetViewport().SetInputAsHandled();
            }
        }
        else if (mb.ButtonIndex == MouseButton.Right)
        {
            if (!_slots[hitIdx].Purchased)
            {
                _slots[hitIdx].PressBounce = 0.7f;
                Match3AudioManager.Play(Match3Sfx.UiClick);
                battle.InvokeStrategy(Match3Keys.ShopToggleLockActive, JsonSerializer.Serialize(new ShopLockRequest(hitIdx)));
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

        var brassMat = GothicCharacterFactory.CreatePbrMaterial("pbr_bronze", new Color(0.95f, 0.85f, 0.68f), 0.82f, 0.30f, 1.1f, 0.55f);
        foreach (var (ry, rcol) in rows)
        {
            var tagRoot = new Node3D { Position = new Vector3(-3.65f, ry, plaqueZ) };
            tagRoot.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(3.45f, 1.55f, 0.24f), 0.06f),
                MaterialOverride = brassMat
            });
            var lbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 54,
                PixelSize = 0.0085f,
                Modulate = rcol,
                OutlineModulate = new Color(0.05f, 0.03f, 0.04f),
                OutlineSize = 10,
                Position = new Vector3(0f, 0f, 0.14f),
                Shaded = false
            };
            tagRoot.AddChild(lbl);
            _plaquesRoot.AddChild(tagRoot);
            _categoryLabels.Add(lbl);
        }

        // 5 interactive 3D Beveled Shop Item Plaques resting inside the 4 compartments
        (Vector3 Pos, Vector3 Size)[] slotLayouts =
        [
            (new Vector3(2.45f, 3.96f, plaqueZ), new Vector3(7.45f, 1.98f, 0.34f)),   // Slot 0: Weapon 1
            (new Vector3(10.85f, 3.96f, plaqueZ), new Vector3(7.45f, 1.98f, 0.34f)),  // Slot 1: Weapon 2
            (new Vector3(6.65f, 1.32f, plaqueZ), new Vector3(15.85f, 1.98f, 0.34f)),  // Slot 2: Relic Accessory
            (new Vector3(6.65f, -1.32f, plaqueZ), new Vector3(15.85f, 1.98f, 0.34f)), // Slot 3: Gothic Mercenary
            (new Vector3(6.65f, -3.96f, plaqueZ), new Vector3(15.85f, 1.98f, 0.34f))  // Slot 4: Supply & Scroll
        ];

        for (var i = 0; i < slotLayouts.Length; i++)
        {
            var (pos, size) = slotLayouts[i];
            var root = new Node3D { Name = $"ShopPlaque_{i}", Position = pos };

            var bodyMat = GothicCharacterFactory.CreatePbrMaterial("pbr_walnut", new Color(0.42f, 0.34f, 0.44f), 0.08f, 0.82f, 0.75f, 0.35f);
            var rimMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.75f, 0.60f, 0.32f),
                Metallic = 0.80f,
                Roughness = 0.28f,
                EmissionEnabled = true,
                Emission = new Color(0.75f, 0.60f, 0.32f),
                EmissionEnergyMultiplier = 0.25f
            };

            // Outer glowing metallic rim backing + chamfered dark-wood face block
            root.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(new Vector3(size.X + 0.16f, size.Y + 0.16f, size.Z - 0.08f), 0.06f),
                MaterialOverride = rimMat,
                Position = new Vector3(0f, 0f, -0.04f)
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = GothicCharacterFactory.CreateBeveledBoxMesh(size, 0.08f),
                MaterialOverride = bodyMat
            });

            var halfW = size.X * 0.5f;
            var titleLbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 52,
                PixelSize = 0.0082f,
                HorizontalAlignment = HorizontalAlignment.Left,
                Modulate = GothicUiTheme.ParchmentIvory,
                OutlineModulate = new Color(0.03f, 0.02f, 0.04f),
                OutlineSize = 8,
                Position = new Vector3(-halfW + 0.34f, 0.38f, size.Z * 0.5f + 0.02f),
                Shaded = false
            };
            root.AddChild(titleLbl);

            var descLbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 36,
                PixelSize = 0.0072f,
                HorizontalAlignment = HorizontalAlignment.Left,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Width = (size.X - 3.35f) / 0.0072f,
                Modulate = GothicUiTheme.MutedParchment,
                OutlineModulate = new Color(0.03f, 0.02f, 0.04f),
                OutlineSize = 6,
                Position = new Vector3(-halfW + 0.34f, -0.14f, size.Z * 0.5f + 0.02f),
                Shaded = false
            };
            root.AddChild(descLbl);

            var priceLbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 58,
                PixelSize = 0.0085f,
                HorizontalAlignment = HorizontalAlignment.Right,
                Modulate = new Color(1.0f, 0.85f, 0.32f),
                OutlineModulate = new Color(0.04f, 0.02f, 0.04f),
                OutlineSize = 10,
                Position = new Vector3(halfW - 0.34f, 0.28f, size.Z * 0.5f + 0.02f),
                Shaded = false
            };
            root.AddChild(priceLbl);

            var statusLbl = new Label3D
            {
                Font = _cjkFont,
                FontSize = 32,
                PixelSize = 0.0068f,
                HorizontalAlignment = HorizontalAlignment.Right,
                Modulate = new Color(0.76f, 0.82f, 0.94f),
                OutlineModulate = new Color(0.03f, 0.02f, 0.04f),
                OutlineSize = 6,
                Position = new Vector3(halfW - 0.34f, -0.44f, size.Z * 0.5f + 0.02f),
                Shaded = false
            };
            root.AddChild(statusLbl);

            _plaquesRoot.AddChild(root);
            _slots.Add(new ShopPlaqueSlot
            {
                Root = root,
                BasePos = pos,
                Size = size,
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
        var gold = battle.TryGetData<int>(Match3Keys.BattleGold).value;
        var sanctumHp = battle.TryGetData<int>(Match3Keys.BattleSanctumHp).value;
        var sanctumMaxHp = Math.Max(1, battle.TryGetData<int>(Match3Keys.BattleSanctumMaxHp).value);

        var key = $"{lang}|{gold}|{sanctumHp}/{sanctumMaxHp}|{offersJson}|{weaponsJson}|{accJson}|{mercsJson}";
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

        var isEn = string.Equals(lang, Match3Loc.LangEn, StringComparison.Ordinal);
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (i >= offers.Count)
            {
                slot.Root.Visible = false;
                continue;
            }

            slot.Root.Visible = true;
            var offer = offers[i];
            var (title, desc, borderCol, isPair) = DescribeOffer(lang, offer, weapons, accessories, mercs);
            var canBuy = !offer.Purchased && gold >= offer.Cost && (offer.Kind != ShopOfferKind.SanctumHeal || sanctumHp < sanctumMaxHp);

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
                : (canBuy ? new Color(1.0f, 0.86f, 0.34f) : new Color(0.95f, 0.36f, 0.38f));

            slot.StatusLabel.Text = offer.Purchased
                ? string.Empty
                : (offer.Locked
                    ? $"🔒 {Match3Loc.Tr(lang, "shop.locked")}"
                    : (isEn ? "LMB Buy • RMB Lock" : "左键购买 • 右键锁定"));
            slot.StatusLabel.Modulate = offer.Locked ? GothicUiTheme.BrightGold : new Color(0.68f, 0.72f, 0.82f);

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
        public bool Purchased { get; set; }
        public bool CanAfford { get; set; }
        public bool IsPairHint { get; set; }
        public float HoverAmount { get; set; }
        public float PressBounce { get; set; }
    }
}
