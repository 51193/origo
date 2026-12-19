using System;
using Godot;

namespace Origo.Match3Demo;

/// <summary>
///     Blood-Moon Gothic Cathedral UI theme and stylebox factory for the Match-3
///     Roguelike HUD, Main Menu, Hextech Augment tarot cards, Active Skill grimoire
///     slots, and Game Over / Victory modals.
/// </summary>
public static class GothicUiTheme
{
    public static readonly Color ParchmentIvory = new(0.93f, 0.89f, 0.80f);
    public static readonly Color MutedParchment = new(0.70f, 0.67f, 0.62f);
    public static readonly Color BurnishedGold = new(0.86f, 0.72f, 0.42f);
    public static readonly Color BrightGold = new(0.98f, 0.86f, 0.52f);
    public static readonly Color AntiqueBronze = new(0.55f, 0.44f, 0.27f);
    public static readonly Color BloodCrimson = new(0.76f, 0.16f, 0.22f);
    public static readonly Color ObsidianBg = new(0.055f, 0.058f, 0.095f, 0.92f);

    /// <summary>
    ///     Builds the complete Gothic Blood-Moon <see cref="Theme" /> on top of the
    ///     CJK-capable font from <see cref="Match3Loc.CreateLocalizedTheme" />.
    /// </summary>
    public static Theme CreateTheme()
    {
        var theme = Match3Loc.CreateLocalizedTheme();

        // Default Gothic obsidian panel with antique-bronze carved frame.
        theme.SetStylebox("panel", "PanelContainer", CreatePanelBox(
            ObsidianBg, AntiqueBronze, borderWidth: 2, cornerRadius: 4, shadowSize: 8));

        // Default forged-iron Gothic button states.
        theme.SetStylebox("normal", "Button", CreateButtonBox(
            new Color(0.095f, 0.105f, 0.165f, 0.96f),
            new Color(0.46f, 0.37f, 0.23f),
            borderWidth: 2));
        theme.SetStylebox("hover", "Button", CreateButtonBox(
            new Color(0.17f, 0.11f, 0.16f, 0.98f),
            BurnishedGold,
            borderWidth: 2));
        theme.SetStylebox("pressed", "Button", CreateButtonBox(
            new Color(0.24f, 0.08f, 0.13f, 1.0f),
            BrightGold,
            borderWidth: 2));
        theme.SetStylebox("disabled", "Button", CreateButtonBox(
            new Color(0.07f, 0.075f, 0.11f, 0.75f),
            new Color(0.24f, 0.23f, 0.28f),
            borderWidth: 1));
        theme.SetStylebox("focus", "Button", CreateButtonBox(
            new Color(0.13f, 0.12f, 0.19f, 0.96f),
            BurnishedGold,
            borderWidth: 2));

        theme.SetColor("font_color", "Button", ParchmentIvory);
        theme.SetColor("font_hover_color", "Button", BrightGold);
        theme.SetColor("font_pressed_color", "Button", Colors.White);
        theme.SetColor("font_disabled_color", "Button", new Color(0.45f, 0.45f, 0.52f));
        theme.SetColor("font_outline_color", "Button", new Color(0.02f, 0.02f, 0.05f, 0.85f));
        theme.SetConstant("outline_size", "Button", 2);

        // Warm parchment labels with subtle dark drop-shadow for crisp contrast.
        theme.SetColor("font_color", "Label", ParchmentIvory);
        theme.SetColor("font_shadow_color", "Label", new Color(0.02f, 0.02f, 0.05f, 0.80f));
        theme.SetConstant("shadow_offset_x", "Label", 1);
        theme.SetConstant("shadow_offset_y", "Label", 1);

        // Antique-gold hairline separator.
        var sep = new StyleBoxLine
        {
            Color = new Color(0.55f, 0.44f, 0.27f, 0.55f),
            Thickness = 1
        };
        theme.SetStylebox("separator", "HSeparator", sep);

        return theme;
    }

    /// <summary>Creates a Gothic obsidian-and-gold framed <see cref="StyleBoxFlat" /> for panels and modals.</summary>
    public static StyleBoxFlat CreatePanelBox(
        Color bgColor,
        Color borderColor,
        int borderWidth = 2,
        int cornerRadius = 4,
        int shadowSize = 10,
        Color? shadowColor = null) => new()
        {
            BgColor = bgColor,
            BorderColor = borderColor,
            BorderWidthLeft = borderWidth,
            BorderWidthRight = borderWidth,
            BorderWidthTop = borderWidth,
            BorderWidthBottom = borderWidth,
            CornerRadiusTopLeft = cornerRadius,
            CornerRadiusTopRight = cornerRadius,
            CornerRadiusBottomLeft = cornerRadius,
            CornerRadiusBottomRight = cornerRadius,
            ShadowSize = shadowSize,
            ShadowColor = shadowColor ?? new Color(0f, 0f, 0f, 0.58f),
            ShadowOffset = new Vector2(0f, 3f)
        };

    /// <summary>Creates a textured ornate Gothic Tarot Card <see cref="StyleBoxTexture" /> backed by bespoke card frame art.</summary>
    public static StyleBox CreateOrnateTarotCardStyle(string textureFile, Color fallbackBg, Color fallbackBorder)
    {
        var tex = GothicCharacterFactory.LoadSpriteTexture(textureFile);
        if (tex is null)
            return CreatePanelBox(fallbackBg, fallbackBorder, borderWidth: 3, cornerRadius: 6, shadowSize: 18);

        return new StyleBoxTexture
        {
            Texture = tex,
            TextureMarginLeft = 20,
            TextureMarginRight = 20,
            TextureMarginTop = 20,
            TextureMarginBottom = 20,
            ContentMarginLeft = 0,
            ContentMarginRight = 0,
            ContentMarginTop = 0,
            ContentMarginBottom = 0
        };
    }

    /// <summary>Creates a sculpted hammered-metal Gothic button <see cref="StyleBoxTexture" /> backed by bespoke button art.</summary>
    public static StyleBox CreateTexturedButtonStyle(
        string textureFile,
        Color modulate,
        Color fallbackBg,
        Color fallbackBorder,
        int padH = 18,
        int padV = 6)
    {
        var tex = GothicCharacterFactory.LoadSpriteTexture(textureFile);
        if (tex is null)
            return CreateSculptedButtonBox(fallbackBg, fallbackBorder);

        return new StyleBoxTexture
        {
            Texture = tex,
            ModulateColor = modulate,
            TextureMarginLeft = 24,
            TextureMarginRight = 24,
            TextureMarginTop = 10,
            TextureMarginBottom = 10,
            ContentMarginLeft = padH,
            ContentMarginRight = padH,
            ContentMarginTop = padV,
            ContentMarginBottom = padV
        };
    }

    /// <summary>Applies sculpted dark-forged Gothic secondary styling for reroll and utility buttons.</summary>
    public static void ApplyGhostSecondaryButton(Button btn, Color accentBorder)
    {
        ArgumentNullException.ThrowIfNull(btn);
        var tintNorm = new Color(
            0.78f + accentBorder.R * 0.22f,
            0.78f + accentBorder.G * 0.22f,
            0.78f + accentBorder.B * 0.22f,
            0.94f);
        var tintHover = new Color(1.0f, 0.96f, 0.88f, 1.0f);
        var tintDis = new Color(0.54f, 0.52f, 0.58f, 0.65f);
        btn.AddThemeStyleboxOverride("normal", CreateTexturedButtonStyle(
            "ui_btn_ghost.png", tintNorm, new Color(0.055f, 0.048f, 0.080f, 0.86f), accentBorder, padH: 14, padV: 4));
        btn.AddThemeStyleboxOverride("hover", CreateTexturedButtonStyle(
            "ui_btn_ghost.png", tintHover, new Color(0.12f, 0.095f, 0.16f, 0.96f), BrightGold, padH: 14, padV: 4));
        btn.AddThemeStyleboxOverride("pressed", CreateTexturedButtonStyle(
            "ui_btn_ghost.png", new Color(0.84f, 0.78f, 0.68f, 1.0f), new Color(0.17f, 0.12f, 0.22f, 0.98f), accentBorder, padH: 14, padV: 4));
        btn.AddThemeStyleboxOverride("disabled", CreateTexturedButtonStyle(
            "ui_btn_ghost.png", tintDis, new Color(0.035f, 0.035f, 0.055f, 0.56f), new Color(0.28f, 0.26f, 0.32f, 0.52f), padH: 14, padV: 4));
        btn.AddThemeColorOverride("font_color", new Color(0.96f, 0.93f, 0.85f));
        btn.AddThemeColorOverride("font_hover_color", BrightGold);
        btn.AddThemeColorOverride("font_disabled_color", new Color(0.52f, 0.50f, 0.56f));
    }

    /// <summary>Applies tier-distinct hammered-metal Gothic CTA button plates (Silver Steel / Gold Bronze / Iridescent Prismatic).</summary>
    public static void ApplyTierPrimaryButton(Button btn, Origo.Match3Demo.Logic.AugmentRarity rarity)
    {
        ArgumentNullException.ThrowIfNull(btn);
        btn.AddThemeFontOverride("font", Match3Loc.GetDisplaySerifFont());
        switch (rarity)
        {
            case Origo.Match3Demo.Logic.AugmentRarity.Prismatic:
                btn.AddThemeStyleboxOverride("normal", CreateTexturedButtonStyle(
                    "ui_btn_prism.png", Colors.White, new Color(0.16f, 0.12f, 0.28f, 0.98f), new Color(0.84f, 0.88f, 0.98f)));
                btn.AddThemeStyleboxOverride("hover", CreateTexturedButtonStyle(
                    "ui_btn_prism.png", new Color(1.16f, 1.12f, 1.18f), new Color(0.24f, 0.17f, 0.40f, 1.0f), BrightGold));
                btn.AddThemeStyleboxOverride("pressed", CreateTexturedButtonStyle(
                    "ui_btn_prism.png", new Color(0.84f, 0.82f, 0.88f), new Color(0.12f, 0.08f, 0.22f, 1.0f), BrightGold));
                btn.AddThemeColorOverride("font_color", new Color(1.0f, 0.95f, 0.84f));
                btn.AddThemeColorOverride("font_hover_color", Colors.White);
                break;

            case Origo.Match3Demo.Logic.AugmentRarity.Gold:
                btn.AddThemeStyleboxOverride("normal", CreateTexturedButtonStyle(
                    "ui_btn_gold.png", Colors.White, new Color(0.28f, 0.17f, 0.045f, 0.98f), BrightGold));
                btn.AddThemeStyleboxOverride("hover", CreateTexturedButtonStyle(
                    "ui_btn_gold.png", new Color(1.16f, 1.12f, 1.04f), new Color(0.42f, 0.25f, 0.07f, 1.0f), BrightGold));
                btn.AddThemeStyleboxOverride("pressed", CreateTexturedButtonStyle(
                    "ui_btn_gold.png", new Color(0.85f, 0.80f, 0.72f), new Color(0.22f, 0.13f, 0.035f, 1.0f), BrightGold));
                btn.AddThemeColorOverride("font_color", new Color(1.0f, 0.97f, 0.88f));
                btn.AddThemeColorOverride("font_hover_color", Colors.White);
                btn.AddThemeColorOverride("font_outline_color", new Color(0.08f, 0.04f, 0.01f, 0.95f));
                btn.AddThemeConstantOverride("outline_size", 3);
                break;

            default:
                btn.AddThemeStyleboxOverride("normal", CreateTexturedButtonStyle(
                    "ui_btn_silver.png", Colors.White, new Color(0.13f, 0.17f, 0.25f, 0.98f), new Color(0.78f, 0.86f, 0.95f)));
                btn.AddThemeStyleboxOverride("hover", CreateTexturedButtonStyle(
                    "ui_btn_silver.png", new Color(1.14f, 1.16f, 1.20f), new Color(0.20f, 0.26f, 0.38f, 1.0f), Colors.White));
                btn.AddThemeStyleboxOverride("pressed", CreateTexturedButtonStyle(
                    "ui_btn_silver.png", new Color(0.84f, 0.86f, 0.90f), new Color(0.09f, 0.13f, 0.20f, 1.0f), Colors.White));
                btn.AddThemeColorOverride("font_color", new Color(0.95f, 0.97f, 1.0f));
                btn.AddThemeColorOverride("font_hover_color", Colors.White);
                break;
        }
    }

    /// <summary>Applies royal blood-crimson &amp; hammered-gold textured CTA button styling with >12:1 luminous ivory-gold contrast.</summary>
    public static void ApplyCrimsonPrimaryButton(Button btn)
    {
        ArgumentNullException.ThrowIfNull(btn);
        btn.AddThemeFontSizeOverride("font_size", 16);
        btn.AddThemeStyleboxOverride("normal", CreateTexturedButtonStyle(
            "ui_btn_crimson.png", new Color(0.82f, 0.76f, 0.78f), new Color(0.28f, 0.055f, 0.095f, 0.98f), BrightGold));
        btn.AddThemeStyleboxOverride("hover", CreateTexturedButtonStyle(
            "ui_btn_crimson.png", new Color(1.08f, 1.00f, 0.98f), new Color(0.42f, 0.085f, 0.140f, 1.0f), BrightGold));
        btn.AddThemeStyleboxOverride("pressed", CreateTexturedButtonStyle(
            "ui_btn_crimson.png", new Color(0.76f, 0.70f, 0.70f), new Color(0.20f, 0.040f, 0.070f, 1.0f), BrightGold));
        btn.AddThemeStyleboxOverride("disabled", CreateTexturedButtonStyle(
            "ui_btn_ghost.png", new Color(0.58f, 0.50f, 0.52f, 0.70f), new Color(0.14f, 0.08f, 0.10f, 0.72f), new Color(0.32f, 0.25f, 0.22f)));
        btn.AddThemeColorOverride("font_color", new Color(1.0f, 0.96f, 0.82f));
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
        btn.AddThemeColorOverride("font_focus_color", new Color(1.0f, 0.96f, 0.82f));
        btn.AddThemeColorOverride("font_outline_color", new Color(0.06f, 0.01f, 0.02f, 0.95f));
        btn.AddThemeConstantOverride("outline_size", 2);
    }

    /// <summary>Applies Gothic grimoire slot styling for an active skill button (ready, aiming, or cooldown).</summary>
    public static void ApplySkillSlotButton(Button btn, bool ready, bool aiming)
    {
        ArgumentNullException.ThrowIfNull(btn);
        if (aiming)
        {
            btn.AddThemeStyleboxOverride("normal", CreateButtonBox(
                new Color(0.07f, 0.20f, 0.28f, 0.98f), new Color(0.42f, 0.92f, 1.0f), borderWidth: 2));
            btn.AddThemeStyleboxOverride("hover", CreateButtonBox(
                new Color(0.10f, 0.26f, 0.36f, 1.0f), new Color(0.65f, 0.98f, 1.0f), borderWidth: 2));
            btn.AddThemeColorOverride("font_color", new Color(0.75f, 0.98f, 1.0f));
        }
        else if (ready)
        {
            btn.AddThemeStyleboxOverride("normal", CreateButtonBox(
                new Color(0.12f, 0.10f, 0.16f, 0.96f), BurnishedGold, borderWidth: 2));
            btn.AddThemeStyleboxOverride("hover", CreateButtonBox(
                new Color(0.22f, 0.14f, 0.18f, 0.98f), BrightGold, borderWidth: 2));
            btn.AddThemeColorOverride("font_color", BrightGold);
        }
        else
        {
            btn.AddThemeStyleboxOverride("disabled", CreateButtonBox(
                new Color(0.06f, 0.065f, 0.10f, 0.82f), new Color(0.26f, 0.24f, 0.28f), borderWidth: 1));
            btn.AddThemeColorOverride("font_disabled_color", new Color(0.50f, 0.48f, 0.54f));
        }
    }

    /// <summary>Applies gilded Gothic serif display typography, outline &amp; shadow styling to ceremonial headers.</summary>
    public static void StyleGildedTitle(Label label, int fontSize, Color? color = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        label.AddThemeFontOverride("font", Match3Loc.GetDisplaySerifFont());
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color ?? BrightGold);
        label.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.02f, 0.05f, 0.95f));
        label.AddThemeConstantOverride("outline_size", 5);
    }

    /// <summary>Creates a sculpted double-bevel forged-metal Gothic button box with top specular highlight and grounded shadow.</summary>
    public static StyleBoxFlat CreateSculptedButtonBox(Color bg, Color borderColor) => new()
    {
        BgColor = bg,
        BorderColor = borderColor,
        BorderBlend = true,
        BorderWidthLeft = 2,
        BorderWidthRight = 2,
        BorderWidthTop = 3,
        BorderWidthBottom = 2,
        CornerRadiusTopLeft = 4,
        CornerRadiusTopRight = 4,
        CornerRadiusBottomLeft = 4,
        CornerRadiusBottomRight = 4,
        ShadowSize = 6,
        ShadowColor = new Color(0f, 0f, 0f, 0.56f),
        ShadowOffset = new Vector2(0f, 2f),
        ContentMarginLeft = 14,
        ContentMarginRight = 14,
        ContentMarginTop = 6,
        ContentMarginBottom = 6
    };

    private static StyleBoxFlat CreateButtonBox(Color bg, Color border, int borderWidth) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = borderWidth,
        BorderWidthRight = borderWidth,
        BorderWidthTop = borderWidth,
        BorderWidthBottom = borderWidth,
        CornerRadiusTopLeft = 3,
        CornerRadiusTopRight = 3,
        CornerRadiusBottomLeft = 3,
        CornerRadiusBottomRight = 3,
        ContentMarginLeft = 10,
        ContentMarginRight = 10,
        ContentMarginTop = 5,
        ContentMarginBottom = 5
    };
}
