using System;
using System.Collections.Generic;
using Godot;

namespace OstrichFarm.Game.Admin;

/// <summary>The colours of the control window. Tint: how much of the accent mixes into the surfaces.</summary>
public sealed record Skin(string Id, string Name, string Bg, string Panel, string Raised, string Hover, string Line, string Text, string Dim, string Good, string Bad, string Accent, float Tint = 0, bool Light = false)
{
    public const string FromWorld = "world", FromTheme = "theme";
    public static readonly Skin[] All =
    [
        new("charcoal", "Charcoal", "#121616", "#1a1f20", "#272d2f", "#343c3e", "#333a3c", "#e9ece8", "#a1aaa8", "#7fd08a", "#f08474", "#f0b44c", 1),
        new("midnight", "Midnight", "#0a111f", "#111b2e", "#1d2b46", "#293c5e", "#253657", "#e8eefb", "#9fb0cd", "#7fd6a0", "#ff9385", "#7fb2ff"),
        new("barn", "Barn red", "#230e0c", "#331613", "#4c241f", "#63312a", "#592c26", "#fbefe0", "#dbb4a4", "#a3dc92", "#ffab98", "#ffc24b"),
        new("meadow", "Meadow", "#0e1913", "#15241b", "#22382b", "#2f4a39", "#2a4334", "#e8f3ea", "#9dbba6", "#8fdc86", "#ff9f8c", "#a4d977"),
        new("savanna", "Savanna", "#171109", "#241b0f", "#3a2d19", "#4d3c23", "#46361f", "#f7efdf", "#c6b591", "#b5d77c", "#ff9a80", "#ff9f5a"),
        new("dusk", "Dusk", "#160f1f", "#20162c", "#342544", "#46335b", "#402e54", "#f3ecfb", "#b9a6cf", "#8fdba6", "#ff94a2", "#d79bff"),
        new("daylight", "Daylight", "#e3eaee", "#f6f9fa", "#dde6eb", "#cad7de", "#c6d3da", "#18232a", "#4d5f68", "#1c7436", "#ad2f27", "#a8352a", 0, true),
        new("contrast", "High contrast", "#000000", "#000000", "#1f1f1f", "#3d3d3d", "#8c8c8c", "#ffffff", "#e2e2e2", "#7dff8f", "#ffa79b", "#ffe14d"),
    ];
    public static Skin Of(string id) => Array.Find(All, s => s.Id == id) ?? All[0];

    private static float Part(float c) => c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
    private static float Light_(Color c) => 0.2126f * Part(c.R) + 0.7152f * Part(c.G) + 0.0722f * Part(c.B);
    /// <summary>1 to 21, as the accessibility guidelines count it. 4.5 is enough for text.</summary>
    public static float Contrast(Color a, Color b) { float x = Light_(a), y = Light_(b); return (Math.Max(x, y) + 0.05f) / (Math.Min(x, y) + 0.05f); }
    /// <summary>Any colour as an accent of this theme: darkened or lightened until it can be read on it.</summary>
    public Color Fit(Color c)
    {
        c.A = 1; var on = new Color(Panel); var far = Light ? Colors.Black : Colors.White; for (int i = 0; i < 40 && Contrast(c, on) < 4.6f; i++) c = c.Lerp(far, 0.06f); return c;
    }
}

/// <summary>A theme to choose, shown as a small picture of the window in its colours.</summary>
public sealed partial class SkinTile : Button
{
    private readonly Skin _skin; private readonly Services _s; private bool _on;
    public SkinTile(Skin skin, Services s, Action pick)
    {
        (_skin, _s) = (skin, s); CustomMinimumSize = new Vector2(150, 92); SizeFlagsHorizontal = SizeFlags.ExpandFill; MouseDefaultCursorShape = CursorShape.PointingHand; TooltipText = skin.Name; Pressed += pick; foreach (var k in new[] { "normal", "hover", "pressed", "hover_pressed", "focus", "disabled" }) AddThemeStyleboxOverride(k, new StyleBoxEmpty());
        MouseEntered += QueueRedraw; MouseExited += QueueRedraw; FocusEntered += QueueRedraw; FocusExited += QueueRedraw;
    }
    public void Sync() { _on = Ui.Skin == _skin; QueueRedraw(); }
    public override void _Draw()
    {
        void Box(float x, float y, float w, float h, Color c, int round = 0, Color? edge = null, int wide = 0) { var b = new StyleBoxFlat { BgColor = c }; b.SetCornerRadiusAll(round); if (edge is { } e) { b.BorderColor = e; b.SetBorderWidthAll(wide); } DrawStyleBox(b, new Rect2(x, y, w, h)); }
        Color C(string c) => new(c); float w = Size.X, h = Size.Y; var accent = Ui.AccentOf(_skin, _skin.Id == "charcoal" ? Skin.FromWorld : Skin.FromTheme, new Color(_s.Worlds.Current.Accent)); var edge = _on ? Ui.Accent : IsHovered() || HasFocus() ? Ui.Text : Ui.Line;
        Box(0, 0, w, h, C(_skin.Bg), 8, edge, _on || HasFocus() ? 3 : 1); float side = w * .25f; Box(5, 5, side, h - 10, C(_skin.Panel), 4); Box(9, 11, side - 8, 9, new Color(accent, .22f), 2); Box(9, 11, 2, 9, accent); for (int i = 0; i < 3; i++) Box(9, 26 + i * 9, (side - 8) * (i == 1 ? .6f : .8f), 3, C(_skin.Dim), 1);
        float x = side + 10, r = w - x - 6; Box(x, 5, r, h - 10, C(_skin.Panel), 4); DrawString(Ui.HeadFont, new Vector2(x + 8, 24), _skin.Name, HorizontalAlignment.Left, r - 12, 15, C(_skin.Text)); Box(x + 8, 33, r - 16, 24, C(_skin.Panel).Lerp(C(_skin.Raised), .42f), 4); Box(x + 13, 40, (r - 26) * .45f, 3, C(_skin.Text), 1); Box(x + 13, 47, (r - 26) * .32f, 3, C(_skin.Dim), 1); Box(x + r - 35, 40, 20, 10, accent, 5); Box(x + 8, 64, (r - 16) * .5f, 15, accent, 4); Box(x + 12 + (r - 16) * .5f, 64, (r - 16) * .5f - 4, 15, C(_skin.Raised), 4);
    }
}
