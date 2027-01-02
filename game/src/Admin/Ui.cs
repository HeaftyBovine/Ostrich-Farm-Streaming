using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

/// <summary>
/// Theme and small building blocks for the control window. The window takes its colour from the world on screen:
/// SetAccent repaints every shared style, so nothing has to be rebuilt.
/// </summary>
public static class Ui
{
    /// <summary>The theme the streamer has chosen.</summary>
    public static Skin Skin { get; private set; } = Skin.All[0];
    public static Color Text { get; private set; } = new(Skin.Text); public static Color Dim { get; private set; } = new(Skin.Dim); public static Color Good { get; private set; } = new(Skin.Good); public static Color Bad { get; private set; } = new(Skin.Bad);
    /// <summary>What can be read on the accent.</summary>
    public static Color Ink => Skin.Contrast(Accent, Dark) >= Skin.Contrast(Accent, Colors.White) ? Dark : Colors.White;
    private static readonly Color Dark = new("#15191a");
    private static readonly List<Action> Painters = new();
    public static Color Accent { get; private set; } = new("#f0b44c");
    public static FontVariation BodyFont { get; } = Font("body", 430, "body-ext"); public static FontVariation BoldFont { get; } = Font("body", 650, "body-ext"); public static FontVariation HeadFont { get; } = Font("heading", 700, "body-ext");

    private static Color Shade(string basis, float tint) => new Color(basis).Lerp(Accent, tint * Skin.Tint);
    public static Color Bg => Shade(Skin.Bg, .035f); public static Color Panel => Shade(Skin.Panel, .05f); public static Color Raised => Shade(Skin.Raised, .08f); public static Color Hover => Shade(Skin.Hover, .12f); public static Color Line => Shade(Skin.Line, .12f);
    /// <summary>Groups of settings stand a little off the panel.</summary>
    public static Color Group => Panel.Lerp(Raised, Skin.Id == "contrast" ? 0 : .42f);

    private static FontVariation Font(string file, int weight, string fallback)
    {
        var f = new FontVariation { BaseFont = GD.Load<FontFile>($"res://assets/ui/{file}.woff2"), VariationOpentype = new Godot.Collections.Dictionary { [TextServerManager.GetPrimaryInterface().NameToTag("wght")] = weight } };
        f.Fallbacks = [GD.Load<FontFile>($"res://assets/ui/{fallback}.woff2"), ThemeDB.FallbackFont]; return f;
    }

    private static bool _painted; private static Color _world = new("#f0b44c"); private static string _accent = Skin.FromWorld;
    /// <summary>The colour of the world on screen, which the window takes on unless another accent was chosen.</summary>
    public static void SetAccent(Color c) { _world = c; Repaint(); }
    /// <summary>True when something has changed. The result of Recolor then has to be applied to everything that is already there.</summary>
    public static bool Use(string theme, string accent) { var s = Skin.Of(theme); if (s == Skin && accent == _accent) return false; (Skin, _accent) = (s, accent); (Text, Dim, Good, Bad) = (new(s.Text), new(s.Dim), new(s.Good), new(s.Bad)); Repaint(true); return true; }
    public static Color AccentOf(Skin s, string accent, Color world) => s.Fit(accent == Skin.FromWorld ? world : accent != Skin.FromTheme && Color.HtmlIsValid(accent) ? new Color(accent) : new Color(s.Accent));
    private static void Repaint(bool all = false) { var c = AccentOf(Skin, _accent, _world); if (c == Accent && _painted && !all) return; _painted = true; Accent = c; foreach (var p in Painters) p(); }

    /// <summary>Labels and pictures keep the colour they were made with. This exchanges the colours of the old theme for those of the new one.</summary>
    public static Action<Node> Recolor()
    {
        var old = new[] { Text, Dim, Good, Bad, Accent }; return root =>
        {
            var now = new[] { Text, Dim, Good, Bad, Accent }; int At(Color c) { for (int i = 0; i < old.Length; i++) if (old[i].IsEqualApprox(c)) return i; return -1; }
            void Go(Node n) { if (n is Control c) { if (c is Label && c.HasThemeColorOverride("font_color") && At(c.GetThemeColor("font_color")) is >= 0 and var k) c.AddThemeColorOverride("font_color", now[k]); if (c is TextureRect && At(c.Modulate) is >= 0 and var m) c.Modulate = now[m]; } foreach (var x in n.GetChildren()) Go(x); } Go(root);
        };
    }
    /// <summary>Remembers the shared styles made so far. The result forgets the later ones, so a closed window can be freed.</summary>
    public static Action Scope() { int n = Painters.Count; return () => Painters.RemoveRange(n, Painters.Count - n); }
    /// <summary>Runs now and again whenever the accent changes.</summary>
    public static void Paint(Action a) { Painters.Add(a); a(); }

    /// <summary>A box whose colour follows the accent.</summary>
    public static StyleBoxFlat Box(Func<Color> c, int radius = 6, int padX = 12, int padY = 6, Func<Color>? border = null, int width = 1)
    {
        var s = new StyleBoxFlat { ContentMarginLeft = padX, ContentMarginRight = padX, ContentMarginTop = padY, ContentMarginBottom = padY }; s.SetCornerRadiusAll(radius); if (border != null) s.SetBorderWidthAll(width);
        Paint(() => { s.BgColor = c(); if (border != null) s.BorderColor = border(); }); return s;
    }

    public static Theme CreateTheme()
    {
        var t = new Theme { DefaultFontSize = 15, DefaultFont = BodyFont }; var none = Colors.Transparent;
        Paint(() => t.SetColor("font_color", "Label", Text));
        t.SetTypeVariation("AccentLabel", "Label"); Paint(() => t.SetColor("font_color", "AccentLabel", Accent));
        StyleBoxFlat Focus(int r) { var f = Box(() => none, r, 12, 6, () => Accent, 2); f.DrawCenter = false; return f; }
        void Buttons(string cls, string? from, Func<Color> normal, Func<Color> hover, Func<Color> pressed, Func<Color> font, int radius = 6, int padX = 12, int padY = 6)
        {
            if (from != null) t.SetTypeVariation(cls, from);
            t.SetStylebox("normal", cls, Box(normal, radius, padX, padY)); t.SetStylebox("hover", cls, Box(hover, radius, padX, padY)); t.SetStylebox("pressed", cls, Box(pressed, radius, padX, padY)); t.SetStylebox("hover_pressed", cls, Box(pressed, radius, padX, padY)); t.SetStylebox("disabled", cls, Box(() => new Color(normal(), normal().A * .45f), radius, padX, padY)); t.SetStylebox("focus", cls, Focus(radius));
            Paint(() => { foreach (var k in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color", "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_focus_color", "icon_hover_pressed_color" }) t.SetColor(k, cls, font()); foreach (var k in new[] { "font_disabled_color", "icon_disabled_color" }) t.SetColor(k, cls, new Color(font(), .45f)); });
            Paint(() => t.SetColor("font_disabled_color", cls, new Color(Dim, .55f))); t.SetConstant("h_separation", cls, 9);
        }
        Buttons("Button", null, () => Raised, () => Hover, () => Line, () => Text); Buttons("OptionButton", null, () => Raised, () => Hover, () => Line, () => Text, 6, 10, 5);
        Buttons("PrimaryButton", "Button", () => Accent, () => Accent.Lightened(.15f), () => Accent.Darkened(.1f), () => Ink); t.SetFont("font", "PrimaryButton", BoldFont);
        Buttons("SmallPrimary", "Button", () => Accent, () => Accent.Lightened(.15f), () => Accent.Darkened(.1f), () => Ink, 5, 9, 3); t.SetFont("font", "SmallPrimary", BoldFont); Buttons("Small", "Button", () => Raised, () => Hover, () => Line, () => Text, 5, 9, 3); foreach (var c in new[] { "SmallPrimary", "Small" }) { t.SetFontSize("font_size", c, 13); t.SetConstant("h_separation", c, 6); }
        Buttons("FlatButton", "Button", () => none, () => Raised, () => Raised, () => Text); Buttons("HeadingButton", "Button", () => none, () => none, () => none, () => Text, 4, 0, 4); t.SetFont("font", "HeadingButton", BoldFont); t.SetFontSize("font_size", "HeadingButton", 16);
        Buttons("NavButton", "Button", () => none, () => Raised, () => Raised, () => Text, 6, 10, 6); t.SetConstant("h_separation", "NavButton", 11);
        t.SetTypeVariation("NavButtonOn", "NavButton"); foreach (var k in new[] { "normal", "hover", "pressed" }) { var on = Box(() => new Color(Accent, Skin.Light ? .13f : .16f), 6, 10, 6, () => Accent, 0); on.BorderWidthLeft = 3; t.SetStylebox(k, "NavButtonOn", on); } Paint(() => { foreach (var k in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_focus_color" }) t.SetColor(k, "NavButtonOn", Accent); }); t.SetFont("font", "NavButtonOn", BoldFont);
        Buttons("TabOn", "Button", () => Accent, () => Accent, () => Accent, () => Ink, 5, 8, 4); t.SetFont("font", "TabOn", BoldFont); Buttons("TabOff", "Button", () => none, () => Hover, () => Hover, () => Text, 5, 8, 4);
        Buttons("Chip", "Button", () => Raised, () => Hover, () => Accent, () => Text, 14, 13, 4);

        t.SetStylebox("normal", "LineEdit", Box(() => Bg, 6, 10, 6, () => Line)); t.SetStylebox("focus", "LineEdit", Box(() => none, 6, 10, 6, () => Accent, 2)); t.SetStylebox("read_only", "LineEdit", Box(() => Panel, 6, 10, 6));
        Paint(() => t.SetColor("font_placeholder_color", "LineEdit", new Color(Dim, .8f))); Paint(() => t.SetColor("font_color", "LineEdit", Text)); Paint(() => t.SetColor("font_uneditable_color", "LineEdit", Text)); Paint(() => { t.SetColor("caret_color", "LineEdit", Accent); t.SetColor("selection_color", "LineEdit", new Color(Accent, .35f)); });
        foreach (var (k, v) in new[] { ("normal", "normal"), ("focus", "focus"), ("read_only", "read_only") }) t.SetStylebox(k, "TextEdit", t.GetStylebox(v, "LineEdit")); Paint(() => t.SetColor("font_color", "TextEdit", Text)); Paint(() => t.SetColor("font_placeholder_color", "TextEdit", new Color(Dim, .8f)));
        t.SetStylebox("panel", "PanelContainer", Box(() => Panel, 0, 14, 14)); t.SetTypeVariation("Group", "PanelContainer"); t.SetStylebox("panel", "Group", Box(() => Group, 9, 13, 7, () => Skin.Id == "contrast" ? Line : Group)); t.SetTypeVariation("Stat", "PanelContainer"); t.SetStylebox("panel", "Stat", Box(() => Group, 13, 8, 3)); t.SetTypeVariation("Well", "PanelContainer"); t.SetStylebox("panel", "Well", Box(() => Bg, 7, 4, 4));
        t.SetStylebox("panel", "PopupMenu", Box(() => Raised, 7, 8, 8, () => Hover)); t.SetStylebox("hover", "PopupMenu", Box(() => new Color(Accent, .22f), 5)); t.SetConstant("v_separation", "PopupMenu", 7); Paint(() => t.SetColor("font_color", "PopupMenu", Text)); Paint(() => t.SetColor("font_hover_color", "PopupMenu", Text));
        t.SetStylebox("panel", "TooltipPanel", Box(() => Hover, 6, 10, 7)); Paint(() => t.SetColor("font_color", "TooltipLabel", Text));
        t.SetStylebox("panel", "ItemList", Box(() => Bg, 7, 6, 6)); foreach (var k in new[] { "selected", "selected_focus", "hovered_selected", "hovered_selected_focus" }) t.SetStylebox(k, "ItemList", Box(() => new Color(Accent, .22f), 5)); t.SetStylebox("hovered", "ItemList", Box(() => Raised, 5)); t.SetStylebox("focus", "ItemList", Focus(7)); Paint(() => t.SetColor("font_color", "ItemList", Text)); Paint(() => t.SetColor("font_selected_color", "ItemList", Text)); Paint(() => t.SetColor("font_hovered_color", "ItemList", Text)); t.SetConstant("v_separation", "ItemList", 7);
        t.SetStylebox("normal", "RichTextLabel", Box(() => Bg, 7, 12, 9)); Paint(() => t.SetColor("default_color", "RichTextLabel", Text)); t.SetFont("normal_font", "RichTextLabel", BodyFont);
        t.SetStylebox("slider", "HSlider", Box(() => Line, 3, 0, 3)); t.SetStylebox("grabber_area", "HSlider", Box(() => Accent, 3, 0, 3)); t.SetStylebox("grabber_area_highlight", "HSlider", Box(() => Accent, 3, 0, 3));
        foreach (var k in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" }) t.SetStylebox(k, "CheckBox", new StyleBoxEmpty { ContentMarginLeft = 2, ContentMarginRight = 4, ContentMarginTop = 3, ContentMarginBottom = 3 }); t.SetStylebox("focus", "CheckBox", Focus(6)); t.SetConstant("h_separation", "CheckBox", 9); foreach (var k in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color" }) { Paint(() => t.SetColor(k, "CheckBox", Text)); Paint(() => t.SetColor(k, "CheckButton", Text)); }
        Paint(() => { string line = "#" + Dim.ToHtml(false), fill = "#" + Accent.ToHtml(false); t.SetIcon("radio_unchecked", "CheckBox", Icons.Svg($"<circle cx='9' cy='9' r='7' fill='none' stroke='{line}' stroke-width='2'/>", 18, 18)); t.SetIcon("radio_checked", "CheckBox", Icons.Svg($"<circle cx='9' cy='9' r='7' fill='none' stroke='{fill}' stroke-width='2'/><circle cx='9' cy='9' r='3.6' fill='{fill}'/>", 18, 18)); });
        t.SetStylebox("focus", "CheckButton", Focus(6)); foreach (var k in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" }) t.SetStylebox(k, "CheckButton", new StyleBoxEmpty { ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = 3, ContentMarginBottom = 3 });
        foreach (var (k, a) in new[] { ("scroll", 0f), ("scroll_focus", 0f), ("grabber", .10f), ("grabber_highlight", .25f), ("grabber_pressed", .35f) }) t.SetStylebox(k, "VScrollBar", Box(() => a == 0 ? none : new Color(Text, a + (Skin.Light ? .12f : .04f)), 4, 4, 4));
        Paint(() =>
        {
            string on = Accent.ToHtml(false), off = Hover.ToHtml(false); Texture2D Switch(bool v) => Icons.Svg($"<rect x='0' y='0' width='40' height='22' rx='11' fill='#{(v ? on : off)}'/><circle cx='{(v ? 29 : 11)}' cy='11' r='8' fill='{(v ? "#" + Ink.ToHtml(false) : Skin.Light ? "#ffffff" : "#" + Text.ToHtml(false))}'/>", 40, 22);
            t.SetIcon("checked", "CheckButton", Switch(true)); t.SetIcon("unchecked", "CheckButton", Switch(false));
            var knob = Icons.Svg($"<circle cx='9' cy='9' r='8' fill='#{Panel.ToHtml(false)}'/><circle cx='9' cy='9' r='6.500' fill='#{on}'/>", 18, 18); t.SetIcon("grabber", "HSlider", knob); t.SetIcon("grabber_highlight", "HSlider", Icons.Svg($"<circle cx='9' cy='9' r='8' fill='#{Text.ToHtml(false)}'/>", 18, 18)); t.SetIcon("grabber_disabled", "HSlider", knob);
        });
        Paint(() => t.SetIcon("arrow", "OptionButton", Icons.Get("down", 14, Text))); t.SetConstant("arrow_margin", "OptionButton", 9);
        Paint(() => { t.SetColor("clear_button_color", "LineEdit", Dim); t.SetColor("clear_button_color_pressed", "LineEdit", Accent); });
        // The arrows of number fields. Their pictures are coloured, because the field does not always use the colours meant for them.
        Paint(() => { foreach (var (d, path) in new[] { ("up", "M1.500 5.500L6 1.500L10.500 5.500"), ("down", "M1.500 1.500L6 5.500L10.500 1.500") }) foreach (var (state, c) in new[] { ("", Text), ("_hover", Accent), ("_pressed", Accent), ("_disabled", new Color(Dim, .5f)) }) { t.SetIcon(d + state, "SpinBox", Icons.Svg($"<path d='{path}' fill='none' stroke='#{c.ToHtml(false)}' stroke-opacity='{(state == "_disabled" ? ".5" : "1")}' stroke-width='1.800' stroke-linecap='round' stroke-linejoin='round'/>", 12, 7)); t.SetColor($"{d}{state}_icon_modulate", "SpinBox", Colors.White); } });
        t.SetConstant("separation", "VBoxContainer", 8); t.SetConstant("separation", "HBoxContainer", 8);
        return t;
    }

    public static Label Label(string text, Color? color = null, int size = 15)
    {
        var l = new Label { Text = text }; if (color is { } c) l.AddThemeColorOverride("font_color", c); l.AddThemeFontSizeOverride("font_size", size); return l;
    }
    public static Label Heading(string text, int size = 22) { var l = Label(text, null, size); l.AddThemeFontOverride("font", HeadFont); return l; }
    public static Label Note(string text) { var l = Label(text, Dim, 14); l.AutowrapMode = TextServer.AutowrapMode.WordSmart; l.AddThemeConstantOverride("line_spacing", 4); return l; }

    /// <summary>Shows a file or folder in Explorer. If it is gone, the nearest folder that still exists.</summary>
    public static void ShowFolder(string path)
    {
        string? p = path; while (p != null && !System.IO.File.Exists(p) && !System.IO.Directory.Exists(p)) p = System.IO.Path.GetDirectoryName(p); if (p != null) OS.ShellShowInFileManager(System.IO.Path.GetFullPath(p), System.IO.Directory.Exists(p));
    }

    public static Button Button(string text, Action onPress, string? tip = null, string? icon = null, string? style = null)
    {
        var b = new Button { Text = text, TooltipText = tip ?? "", MouseDefaultCursorShape = Control.CursorShape.PointingHand }; if (icon != null) b.Icon = Icons.Get(icon); if (style != null) b.ThemeTypeVariation = style; b.Pressed += onPress; return b;
    }
}

/// <summary>A soft pulse around a button that is worth pressing right now.</summary>
public sealed partial class Glow : Control
{
    private double _t; private bool _on; private readonly Button _b; private readonly StringName _plain;
    public bool On { get => _on; set { if (_on == value) return; _on = value; Visible = value; SetProcess(value); _b.ThemeTypeVariation = value ? "PrimaryButton" : _plain; } }
    private Glow(Button b) { _b = b; _plain = b.ThemeTypeVariation; MouseFilter = MouseFilterEnum.Ignore; SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); Visible = false; }
    public override void _Ready() => SetProcess(_on);
    public static Glow On_(Button b) { var g = new Glow(b); b.AddChild(g); return g; }
    public override void _Process(double delta) { if (!IsVisibleInTree()) return; _t += delta; QueueRedraw(); }
    public override void _Draw()
    {
        float k = 0.5f + 0.5f * Mathf.Sin((float)_t * 4); for (int i = 1; i <= 4; i++) { var box = new StyleBoxFlat { DrawCenter = false, BorderColor = new Color(Ui.Accent, (0.25f + 0.6f * k) * (1 - i / 5f)) }; box.SetBorderWidthAll(2); box.SetCornerRadiusAll(6 + i * 2); DrawStyleBox(box, new Rect2(Vector2.Zero, Size).Grow(i * 2)); }
    }
}

/// <summary>One setting on a page, so it can be found by name.</summary>
public sealed record SettingEntry(string Name, string Section, Control Row, Action Reveal) { public Func<bool>? Useful { get; init; } }

/// <summary>A scrolling settings page. Rows read their value through a getter, so they always show the real state.</summary>
public abstract partial class Page : ScrollContainer
{
    private readonly VBoxContainer _body = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly List<Action> _refresh = new(), _live = new();
    private readonly List<SettingEntry> _entries = new();
    private Container _target = null!, _host = null!;
    private string _section = ""; private Action _reveal = () => { }, _openPart = () => { };
    protected Services S { get; private set; } = null!;
    protected Main App { get; private set; } = null!; protected AdminPanel Panel { get; private set; } = null!;
    public abstract string Title { get; }
    /// <summary>One line under the title that says what the page is for.</summary>
    public virtual string About => "";
    /// <summary>In the menu, where long titles do not fit.</summary>
    public virtual string Short => Title;
    /// <summary>Left out of the menu and the search.</summary>
    public virtual bool Secret => false;
    public IReadOnlyList<SettingEntry> Entries => _entries.Where(e => e.Useful?.Invoke() ?? true).ToList();
    /// <summary>Stays above the page while it scrolls.</summary>
    public Control? Header { get; protected set; }

    public void Setup(Services s, Main app, AdminPanel panel)
    {
        (S, App, Panel) = (s, app, panel); HorizontalScrollMode = ScrollMode.Disabled; SizeFlagsVertical = SizeFlags.ExpandFill;
        Visible = false; s.Settings.Changed += Refresh;
    }
    private bool _made;
    /// <summary>Pages are built when they are first needed, or one after the other once the farm is open. That way nobody waits for all of them.</summary>
    public void Make()
    {
        if (_made) return; _made = true; var margin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; margin.AddThemeConstantOverride("margin_right", 14); AddChild(margin); margin.AddChild(_body);
        _target = _host = _body; Build(); if (Order != null) { _target = _host = _body; var back = Ui.Button("Original order", () => Order = new(), "Puts all parts back where they were", null, "FlatButton"); _body.AddChild(back); OnRefresh(Sort); OnRefresh(() => back.Visible = !Sorted); } Run();
    }

    protected abstract void Build();
    private void Run() { foreach (var r in _refresh) r(); }
    /// <summary>Only for the page that is open. The others catch up when they are opened.</summary>
    public void Refresh() { if (Visible && _made) Run(); }
    /// <summary>Called a few times per second while the page is visible.</summary>
    public void Live() { if (_made) foreach (var r in _live) r(); }
    private int _building; private void Enter(string name, string section, Control row) { int part = _building; _entries.Add(new(name, section, row, _reveal) { Useful = () => On(part) }); }
    protected void OnRefresh(Action a) => _refresh.Add(a);
    protected void OnLive(Action a) => _live.Add(a);

    /// <summary>Scrolls to a setting and lights it up for a moment.</summary>
    public async void Find(SettingEntry e)
    {
        e.Reveal(); Refresh(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        ScrollVertical = Math.Max(0, (int)(e.Row.GlobalPosition.Y - _body.GlobalPosition.Y - 60)); var t = CreateTween(); e.Row.Modulate = new Color(2.2f, 2.0f, 1.3f); t.TweenProperty(e.Row, "modulate", Colors.White, 1.4);
    }

    /// <summary>For pages whose sections can be put in another order: the titles as the streamer wants them. Null: they stay where they are.</summary>
    protected virtual List<string>? Order { get => null; set { } }
    private readonly List<(string Title, Control Box, Control Grip)> _movable = new();

    /// <summary>Starts a group of settings that can be folded away.</summary>
    protected void Section(string title, bool open = true)
    {
        var group = new PanelContainer { ThemeTypeVariation = "Group" }; var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 4); group.AddChild(box);
        var body = new VBoxContainer { Visible = open }; Button head = null!;
        void Set(bool v) { body.Visible = v; head.Icon = Icons.Get(v ? "down" : "right", 15); }
        head = Ui.Button(title, () => Set(!body.Visible), null, open ? "down" : "right", "HeadingButton"); head.Alignment = HorizontalAlignment.Left; head.IconAlignment = HorizontalAlignment.Right; Set(open);
        if (Order == null) box.AddChild(head); else { var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 4); box.AddChild(row); var grip = Grip(title, group); row.AddChild(grip); head.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(head); _movable.Add((title, group, grip)); }
        box.AddChild(body); body.AddChild(new Control { CustomMinimumSize = new Vector2(0, 2) }); _host.AddChild(group); _target = body; _section = title;
        var part = _openPart; _reveal = () => { part(); Set(true); };
    }

    // ---- Moving sections -----------------------------------------------------------------------------

    private Control? _dragged; private double _scrolled;
    private Control Grip(string title, Control box)
    {
        var g = new TextureRect { Texture = Icons.Get("grip", 20), StretchMode = TextureRect.StretchModeEnum.KeepCentered, CustomMinimumSize = new Vector2(22, 26), MouseFilter = MouseFilterEnum.Stop, FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.Drag, TooltipText = $"Drag to move {title}. With the keyboard: the up and down arrows.", Modulate = Ui.Dim };
        void Look() => g.Modulate = _dragged == box || g.HasFocus() ? Ui.Accent : Ui.Dim; g.FocusEntered += Look; g.FocusExited += Look;
        g.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b) { _dragged = b.Pressed ? box : null; foreach (var m in _movable) m.Box.Modulate = b.Pressed && m.Box != box ? new Color(1, 1, 1, .45f) : Colors.White; Look(); g.AcceptEvent(); if (!b.Pressed) Keep(); }
            else if (e is InputEventMouseMotion && _dragged == box) { Follow(); g.AcceptEvent(); }
            else if (e is InputEventKey { Pressed: true, Keycode: Key.Up or Key.Down } k) { int at = At(box), to = at + (k.Keycode == Key.Up ? -1 : 1); if (to >= 0 && to < _movable.Count) { Move(at, to); Keep(); g.GrabFocus(); EnsureControlVisible(g); } g.AcceptEvent(); }
        }; return g;
    }
    private int At(Control box) => _movable.FindIndex(m => m.Box == box);
    /// <summary>Neighbours change places once the pointer is well into the other one, and not again before the page has been laid out.</summary>
    private void Follow()
    {
        if (_moved == Engine.GetProcessFrames()) return; int at = At(_dragged!); float y = GetGlobalMousePosition().Y, top = _movable[at].Box.GlobalPosition.Y; int to = at > 0 && y < _movable[at - 1].Box.GlobalPosition.Y + _movable[at - 1].Box.Size.Y * 0.4f ? at - 1 : at < _movable.Count - 1 && y > _movable[at + 1].Box.GlobalPosition.Y + _movable[at + 1].Box.Size.Y * 0.6f ? at + 1 : at < _movable.Count - 1 && y > top + Math.Max(_movable[at].Box.Size.Y, _movable[at + 1].Box.Size.Y) ? at + 1 : at; if (to == at) return; Move(at, to); _moved = Engine.GetProcessFrames() + 1;
    }
    private ulong _moved;
    private void Move(int at, int to) { int place = _movable[to].Box.GetIndex(); var m = _movable[at]; _movable.RemoveAt(at); _movable.Insert(to, m); m.Box.GetParent().MoveChild(m.Box, place); }
    private void Keep() { var now = _movable.Select(m => m.Title).ToList(); if (!now.SequenceEqual(Order!)) Order = now; }
    private List<string> _first = new();
    private void Sort()
    {
        // Sections from a later version come after the one they were built behind.
        if (_dragged != null || Order is not { } want || _movable.Count == 0) return; if (_first.Count == 0) _first = _movable.Select(m => m.Title).ToList(); var order = want.Where(_first.Contains).Distinct().ToList(); for (int i = 0; i < _first.Count; i++) if (!order.Contains(_first[i])) order.Insert(i == 0 ? 0 : order.IndexOf(_first[i - 1]) + 1, _first[i]);
        for (int i = 0; i < order.Count; i++) { int at = _movable.FindIndex(m => m.Title == order[i]); if (at != i) Move(at, i); }
    }
    protected bool Sorted => _movable.Select(m => m.Title).SequenceEqual(_first);
    /// <summary>For the acceptance test.</summary>
    public IReadOnlyList<string> Sections => _movable.Select(m => m.Title).ToList();
    /// <summary>Long pages scroll along while something is dragged to their edge.</summary>
    public override void _Process(double delta)
    {
        if (_dragged == null) return; float y = GetGlobalMousePosition().Y - GlobalPosition.Y, by = y < 40 ? y - 40 : y > Size.Y - 40 ? y - Size.Y + 40 : 0; if (by == 0) { _scrolled = 0; return; } _scrolled += by * 9 * delta; int whole = (int)_scrolled; if (whole == 0) return; _scrolled -= whole; ScrollVertical += whole; Follow();
    }

    private readonly Dictionary<int, Func<bool>> _onlyWhen = new(); private bool On(int part) => !_onlyWhen.TryGetValue(part, out var w) || w();
    /// <summary>Leaves a part out while it makes no sense.</summary>
    protected void PartOnlyWhen(int part, Func<bool> when) => _onlyWhen[part] = when;
    private readonly List<Action> _tabs = new();
    /// <summary>Opens a part by number. For the search, the acceptance test and screenshots.</summary>
    public void OpenPart(int i) { if (i < _tabs.Count) _tabs[i](); }

    /// <summary>Splits the rest of the page into switchable parts. Only the open part is visible.</summary>
    protected void Parts(Func<int, bool> usable, params (string Name, Action Build)[] parts)
    {
        var well = new PanelContainer { ThemeTypeVariation = "Well" }; _body.AddChild(well); var bar = new HBoxContainer(); bar.AddThemeConstantOverride("separation", 2); well.AddChild(bar); var made = new List<(VBoxContainer Box, Button Tab)>();
        int open = 0;
        void Show() { if (!On(open)) { Open(0); return; } for (int i = 0; i < made.Count; i++) { made[i].Tab.Visible = On(i); made[i].Box.Visible = i == open && usable(i); } }
        void Open(int k) { Part = open = k; Show(); for (int i = 0; i < made.Count; i++) made[i].Tab.ThemeTypeVariation = i == k ? "TabOn" : "TabOff"; }
        foreach (var (name, build) in parts)
        {
            int k = _building = made.Count; var tab = Ui.Button(name, () => Open(k), null, null, "TabOff"); tab.SizeFlagsHorizontal = SizeFlags.ExpandFill; bar.AddChild(tab); _tabs.Add(() => Open(k)); _openPart = () => Open(k);
            var box = new VBoxContainer(); _body.AddChild(box); made.Add((box, tab)); _target = _host = box; build();
        }
        _target = _host = _body; Open(0); _refresh.Add(Show); _live.Add(Show);
    }

    /// <summary>Puts the following rows into a box, so they can be hidden together. Give the result to EndGroup.</summary>
    protected Container BeginGroup(Container box) { var old = _target; _target = box; return old; }
    protected void EndGroup(Container old) => _target = old;
    /// <summary>Like a group, but whole sections go into the box.</summary>
    protected void Block(Container box, Action build) { var (host, target) = (_host, _target); _host = _target = box; build(); (_host, _target) = (host, target); }

    /// <summary>Pictures to choose from.</summary>
    protected void Tiles(string folder, IEnumerable<(string Id, string Name)> items, Func<string> now, Action<string> pick)
    {
        var grid = Add(new GridContainer { Columns = 3 }); grid.AddThemeConstantOverride("h_separation", 8); grid.AddThemeConstantOverride("v_separation", 8);
        foreach (var (id, name) in items)
        {
            var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; box.AddThemeConstantOverride("separation", 3); grid.AddChild(box); string path = $"res://assets/ui/{folder}/{id}.jpg";
            var b = new TextureButton { TextureNormal = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null, IgnoreTextureSize = true, StretchMode = TextureButton.StretchModeEnum.KeepAspectCovered, CustomMinimumSize = new Vector2(110, 74), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipContents = true, MouseDefaultCursorShape = CursorShape.PointingHand }; box.AddChild(b); b.Pressed += () => pick(id);
            var frame = new StyleBoxFlat { DrawCenter = false }; frame.SetBorderWidthAll(3); var edge = new Panel { MouseFilter = MouseFilterEnum.Ignore }; edge.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); edge.AddThemeStyleboxOverride("panel", frame); b.AddChild(edge); var label = Ui.Label(name, null, 14); label.ClipText = true; box.AddChild(label); bool over = false;
            void Look() { bool on = now() == id; frame.BorderColor = on ? Ui.Accent : over || b.HasFocus() ? Ui.Text : Colors.Transparent; label.AddThemeColorOverride("font_color", on ? Ui.Accent : Ui.Text); }
            b.MouseEntered += () => { over = true; Look(); }; b.MouseExited += () => { over = false; Look(); }; b.FocusEntered += Look; b.FocusExited += Look; OnRefresh(Look); Ui.Paint(Look); Entry(name, b);
        }
    }

    protected T Add<T>(T c) where T : Control { _target.AddChild(c); return c; }
    protected void Note(string s) => Add(Ui.Note(s));

    protected HBoxContainer Buttons(params (string Text, Action Do)[] buttons)
    {
        var h = new HBoxContainer(); foreach (var (t, d) in buttons) { var b = Ui.Button(t, d); b.SizeFlagsHorizontal = SizeFlags.ExpandFill; h.AddChild(b); Enter(t, _section, b); }
        return Add(h);
    }
    /// <summary>Lets the search find something that is not an ordinary row.</summary>
    protected void Entry(string name, Control c) => Enter(name, _section, c);

    /// <summary>A place on this computer, with a way to go there.</summary>
    protected void Place(string name, Func<string> path)
    {
        var h = new HBoxContainer(); var l = new LineEdit { Editable = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(120, 0) }; h.AddChild(l); h.AddChild(Ui.Button("Open folder", () => Ui.ShowFolder(path()), null, "folder"));
        if (name != "") Add(Ui.Label(name)); Add(h); Enter(name == "" ? _section + " folder" : name, _section, h); OnRefresh(() => { l.Text = path(); l.TooltipText = path(); l.CaretColumn = l.Text.Length; });
    }

    protected Button Primary(string text, Action a) { var b = Add(Ui.Button(text, a, null, null, "PrimaryButton")); Enter(text, _section, b); return b; }

    protected HBoxContainer Row(string name, string? tip, Control? control = null, bool find = true)
    {
        var h = new HBoxContainer { TooltipText = tip ?? "", MouseFilter = MouseFilterEnum.Pass, CustomMinimumSize = new Vector2(0, 30) }; var l = Ui.Label(name); l.CustomMinimumSize = new Vector2(120, 0); l.SizeFlagsHorizontal = SizeFlags.ExpandFill; l.AutowrapMode = TextServer.AutowrapMode.WordSmart; h.AddChild(l); if (control != null) h.AddChild(control);
        if (find) Enter(name, _section, h); return Add(h);
    }

    protected void Slider(string name, double min, double max, double step, Func<double> get, Action<double> set, string suffix = "", string? tip = null, bool live = false, Func<double, string>? text = null)
    {
        var h = Row(name, tip); var s = new HSlider { MinValue = min, MaxValue = max, Step = step, CustomMinimumSize = new Vector2(150, 22), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var v = Ui.Label("", Ui.Dim); v.CustomMinimumSize = new Vector2(60, 0); v.HorizontalAlignment = HorizontalAlignment.Right; h.AddChild(s); h.AddChild(v);
        if (text != null) v.CustomMinimumSize = new Vector2(92, 0); void Show(double x) => v.Text = text != null ? text(x) : x.ToString(step >= 1 ? "0" : step >= 0.1 ? "0.0" : "0.00") + suffix;
        s.ValueChanged += x => { Show(x); set(x); };
        bool dragging = false; s.DragStarted += () => dragging = true; s.DragEnded += _ => dragging = false;
        // The wheel scrolls the page. It must not change a value the pointer happens to be over.
        s.Scrollable = false;
        void Sync() { if (dragging) return; double x = get(); s.SetValueNoSignal(x); Show(x); }
        _refresh.Add(Sync); if (live) _live.Add(Sync);
    }

    protected void Color(string name, Func<Color> get, Action<Color> set)
    {
        var c = new ColorPickerButton { CustomMinimumSize = new Vector2(150, 30), EditAlpha = false }; Row(name, null, c);
        c.ColorChanged += v => set(v); _refresh.Add(() => { if (!c.GetPopup().Visible) c.Color = get(); });
    }

    protected SpinBox Number(string name, double min, double max, double step, Func<double> get, Action<double> set, string suffix = "", bool live = false)
    {
        var s = new SpinBox { MinValue = min, MaxValue = max, Step = step, Format = suffix == "" ? "" : "%s " + suffix, CustomMinimumSize = new Vector2(130, 0), AllowGreater = false }; Row(name, null, s);
        s.ValueChanged += x => set(x);
        void Sync() { if (!s.GetLineEdit().HasFocus()) s.SetValueNoSignal(get()); }
        _refresh.Add(Sync); if (live) _live.Add(Sync);
        return s;
    }

    protected void Toggle(string name, Func<bool> get, Action<bool> set, string? tip = null)
    {
        var c = new CheckButton(); Row(name, tip, c); c.Toggled += v => set(v); _refresh.Add(() => c.SetPressedNoSignal(get()));
    }

    protected void Choice(string name, string[] options, Func<int> get, Action<int> set, string? tip = null)
    {
        var o = new OptionButton { CustomMinimumSize = new Vector2(190, 0), FitToLongestItem = false }; foreach (var x in options) o.AddItem(x); Row(name, tip, o);
        o.ItemSelected += i => set((int)i); _refresh.Add(() => o.Select(get()));
    }

    /// <summary>For parts of a page that several pages share.</summary>
    internal void Pick(string name, string[] options, Func<int> get, Action<int> set) => Choice(name, options, get, set);
    internal SettingsService Settings => S.Settings;

    /// <summary>Somebody clicked an ostrich in the preview. True when this page can use it and wants to stay open.</summary>
    public virtual bool Takes(string viewerId, string name) => false;
    /// <summary>The part that is open, for pages with parts.</summary>
    protected int Part { get; private set; }

    protected Label Value(string name, Func<string> get)
    {
        var v = Ui.Label(""); v.HorizontalAlignment = HorizontalAlignment.Right; v.AddThemeFontOverride("font", Ui.BoldFont); var h = Row(name, null, v); h.CustomMinimumSize = new Vector2(0, 24); void Sync() => v.Text = get(); _live.Add(Sync); _refresh.Add(Sync); return v;
    }
}

/// <summary>The gap between two panels. Drag it to resize them, double-click it for the normal size.</summary>
public sealed partial class Splitter : Control
{
    private readonly bool _upright; private readonly Func<float> _get; private readonly Action<float> _set; private readonly Action _reset; private bool _over, _drag; private float _from, _start;
    /// <summary>Upright splitters move left and right. <paramref name="set"/> receives the wanted size of the panel it belongs to.</summary>
    public Splitter(bool upright, bool grows, Func<float> get, Action<float> set, Action reset)
    {
        (_upright, _get, _set, _reset, _sign) = (upright, get, set, reset, grows ? 1 : -1); CustomMinimumSize = upright ? new Vector2(9, 0) : new Vector2(0, 11); MouseDefaultCursorShape = upright ? CursorShape.Hsize : CursorShape.Vsize; TooltipText = "Drag to resize, double-click for the normal size";
        MouseEntered += () => { _over = true; QueueRedraw(); }; MouseExited += () => { _over = false; QueueRedraw(); };
    }
    private readonly int _sign;
    public override void _GuiInput(InputEvent e)
    {
        float At(InputEventMouse m) => _upright ? m.GlobalPosition.X : m.GlobalPosition.Y;
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b) { if (b is { Pressed: true, DoubleClick: true }) { _drag = false; _reset(); } else { _drag = b.Pressed; _from = At(b); _start = _get(); } QueueRedraw(); AcceptEvent(); }
        else if (e is InputEventMouseMotion m && _drag) { _set(_start + _sign * (At(m) - _from)); AcceptEvent(); }
    }
    public override void _Draw() { var c = Size / 2; var half = _upright ? new Vector2(1, 17) : new Vector2(17, 1); DrawRect(new Rect2(c - half, half * 2), _over || _drag ? Ui.Accent : Ui.Line); }
}
