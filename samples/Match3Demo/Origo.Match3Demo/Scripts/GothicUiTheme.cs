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

    /// <summary>Applies royal blood-crimson + gilded-gold CTA styling to a primary action button.</summary>
    public static void ApplyCrimsonPrimaryButton(Button btn)
    {
        ArgumentNullException.ThrowIfNull(btn);
        btn.AddThemeStyleboxOverride("normal", CreateButtonBox(
            new Color(0.32f, 0.075f, 0.12f, 0.98f), BurnishedGold, borderWidth: 2));
        btn.AddThemeStyleboxOverride("hover", CreateButtonBox(
            new Color(0.46f, 0.105f, 0.165f, 1.0f), BrightGold, borderWidth: 2));
        btn.AddThemeStyleboxOverride("pressed", CreateButtonBox(
            new Color(0.24f, 0.05f, 0.085f, 1.0f), BrightGold, borderWidth: 2));
        btn.AddThemeStyleboxOverride("disabled", CreateButtonBox(
            new Color(0.14f, 0.08f, 0.10f, 0.72f), new Color(0.32f, 0.25f, 0.22f), borderWidth: 1));
        btn.AddThemeColorOverride("font_color", BrightGold);
        btn.AddThemeColorOverride("font_hover_color", Colors.White);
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

    /// <summary>Applies gilded title outline & shadow styling to modal headers.</summary>
    public static void StyleGildedTitle(Label label, int fontSize, Color? color = null)
    {
        ArgumentNullException.ThrowIfNull(label);
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color ?? BrightGold);
        label.AddThemeColorOverride("font_outline_color", new Color(0.03f, 0.02f, 0.05f, 0.95f));
        label.AddThemeConstantOverride("outline_size", 5);
    }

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
