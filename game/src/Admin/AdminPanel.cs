using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Game.World;
using OstrichFarm.Game.Systems;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Game.Admin;

/// <summary>The control window: navigation, live preview with camera controls, activity feed and settings pages.</summary>
public sealed partial class AdminPanel : Control
{
    private readonly List<(Page Page, Button Tab)> _pages = new();
    private Services _s = null!;
    private Label _birds = null!, _fps = null!, _worldName = null!, _worldWhy = null!, _stageText = null!;
    private Label _pageTitle = null!, _pageAbout = null!; private ActivityBoard _board = null!;
    private TextureRect _worldPicture = null!;
    private Label _drive = null!, _twitch = null!; private TextureRect _twitchIcon = null!;
    private Button _broadcast = null!, _events = null!, _eye = null!;
    private Control _empty = null!, _stage = null!, _driveBox = null!;
    private Page _current = null!; private PreviewPane _preview = null!;
    private VBoxContainer _room = null!; private int _built; private double _rest = 1;
    /// <summary>Pages that are not in the window do not go with it.</summary>
    public override void _ExitTree() { foreach (var (p, _) in _pages) if (p.GetParent() == null) { if (p.Header is { } h && h.GetParent() == null) h.QueueFree(); p.QueueFree(); } }
    public void Drive(bool on) { _s.Yard.Yard.Driving = on; if (on) _preview.TakeKeys(); }
    public FindOstrich Finder { get; private set; } = null!; public PreviewPane Preview => _preview;
    private double _tick; private Action _emptyNote = () => { };

    public void Setup(Services s, Main app)
    {
        _s = s; Name = "ControlWindow"; _accent = s.Settings.Current.Look.Accent; Ui.SetAccent(new Color(s.Worlds.Current.Accent)); _theme = Ui.CreateTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var bg = new ColorRect(); Ui.Paint(() => bg.Color = Ui.Bg); bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); AddChild(bg);
        var root = new HBoxContainer(); root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); root.AddThemeConstantOverride("separation", 0); AddChild(root); var set = s.Settings;

        _side = new PanelContainer(); root.AddChild(_side); var sideCol = new VBoxContainer(); sideCol.AddThemeConstantOverride("separation", 10); _side.AddChild(sideCol); var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill }; sideCol.AddChild(scroll);
        var nav = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; nav.AddThemeConstantOverride("separation", 1); scroll.AddChild(nav); BuildWorldCard(nav);
        var find = new LineEdit { PlaceholderText = "Find a setting", ClearButtonEnabled = true }; Ui.Paint(() => find.RightIcon = Icons.Get("search", 15, Ui.Dim)); sideCol.AddChild(Finder = new FindOstrich(s, this)); sideCol.AddChild(find);
        root.AddChild(new Splitter(true, true, () => _side.Size.X, v => set.Change(x => x.Layout.Navigation = Math.Clamp(v, NavMin, NavMax)), () => set.Change(x => x.Layout.Navigation = 0)));

        // Each column scrolls for itself. Otherwise the tallest one would push the lower end of all three out of a small window.
        _middle = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsHorizontal = SizeFlags.ExpandFill }; root.AddChild(_middle); var centre = Margin(7, 14); centre.SizeFlagsHorizontal = SizeFlags.ExpandFill; centre.SizeFlagsVertical = SizeFlags.ExpandFill; _middle.AddChild(centre); _middle.Resized += Later; _centre = new VBoxContainer(); _centre.AddThemeConstantOverride("separation", 6); centre.AddChild(_centre); var above = new VBoxContainer(); above.AddThemeConstantOverride("separation", 10); _centre.AddChild(above); _above = above;
        BuildTop(above); BuildPreview(above); BuildCameraBar(above); BuildStageBar(above);
        _centre.AddChild(_split = new Splitter(false, true, () => _holder.Size.Y, v => set.Change(x => x.Layout.Preview = Math.Clamp(v, PreviewMin, MostPreview)), () => set.Change(x => x.Layout.Preview = 0)));
        var board = _board = new ActivityBoard { SizeFlagsVertical = SizeFlags.ExpandFill }; _centre.AddChild(board); board.Setup(s);

        root.AddChild(new Splitter(true, false, () => _right.Size.X, v => set.Change(x => x.Layout.Settings = Math.Clamp(v, SettingsMin, MostSettings)), () => set.Change(x => x.Layout.Settings = 0)));
        _right = new PanelContainer(); root.AddChild(_right);
        var rcol = new VBoxContainer(); rcol.AddThemeConstantOverride("separation", 11); _right.AddChild(rcol); var over = new VBoxContainer(); over.AddThemeConstantOverride("separation", 0); rcol.AddChild(over); _pageTitle = Ui.Heading("", 25); _pageTitle.ClipText = true; over.AddChild(_pageTitle); _pageAbout = Ui.Label("", Ui.Dim, 14); _pageAbout.ClipText = true; over.AddChild(_pageAbout);
        var hits = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill, Visible = false }; rcol.AddChild(hits); var results = new VBoxContainer { Visible = false, SizeFlagsHorizontal = SizeFlags.ExpandFill }; results.AddThemeConstantOverride("separation", 2); hits.AddChild(results); results.VisibilityChanged += () => hits.Visible = results.Visible; find.TextChanged += t => Search(t, results, find); find.TextSubmitted += _ => { if (results.GetChildCount() > 0 && results.GetChild(0) is Button b) b.EmitSignal(BaseButton.SignalName.Pressed); };
        foreach (var (group, pages) in new (string, (string, Page)[])[] {
            ("Farm", [("home", new DashboardPage()), ("bird", new OstrichesPage()), ("globe", new ScenePage()), ("camera", new CameraPage()), ("car", new VehiclePage())]),
            ("Stream events", [("megaphone", new ShowsPage()), ("gift", new RewardsPage()), ("bell", new OverlaysPage())]),
            ("Setup", [("plug", new StreamPage()), ("palette", new GraphicsPage()), ("disk", new AppPage()), ("wrench", new DeveloperPage()), ("chat", new FeedbackPage())]) })
        {
            nav.AddChild(new Control { CustomMinimumSize = new Vector2(0, 7) }); var box = new VBoxContainer(); box.AddThemeConstantOverride("separation", 1); Button head = null!;
            head = Ui.Button(group, () => set.Change(x => { if (!x.Layout.Closed.Remove(group)) x.Layout.Closed.Add(group); }), "Fold or unfold", "down", "FlatButton"); head.Alignment = HorizontalAlignment.Left; head.AddThemeFontSizeOverride("font_size", 13); head.ClipText = true; nav.AddChild(head); nav.AddChild(box);
            // A folded group shows by its colour that the open page is inside.
            void Fold() { bool shut = set.Current.Layout.Closed.Contains(group); box.Visible = !shut; head.Icon = Icons.Get(shut ? "right" : "down", 13); var c = shut && _current != null && pages.Any(p => p.Item2 == _current) ? Ui.Accent : Ui.Dim; foreach (var k in new[] { "font_color", "icon_normal_color" }) head.AddThemeColorOverride(k, c); }
            _folds.Add(Fold); set.Changed += Fold;
            foreach (var (icon, p) in pages) { p.Setup(s, app, this); _room = rcol; var tab = Ui.Button(p.Short, () => { find.Text = ""; Search("", results, find); Open(p); }, null, icon, "NavButton"); tab.Alignment = HorizontalAlignment.Left; tab.ClipText = true; if (p.Short != p.Title) tab.TooltipText = p.Title; box.AddChild(tab); _pages.Add((p, tab)); if (p.Secret) tab.Visible = false; }
        }
        Resized += Later; set.Changed += Later; _above.Resized += Later; Arrange();
        Open(_pages[0].Page); ShowWorld(); ApplyTheme();

        nav.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12), SizeFlagsVertical = SizeFlags.ExpandFill }); var made = Ui.Label("  Made by TooManyHooks", Ui.Dim, 13); nav.AddChild(made); nav.SizeFlagsVertical = SizeFlags.ExpandFill;
        // A click on an ostrich helps the page that is open, if it can use one. Only otherwise it leads to Ostriches.
        s.Flock.SelectionChanged += () => { if (s.Flock.SelectedId is { } id && _current != Ostriches && !_current.Takes(id, s.Simulation.Get(id)?.Profile.DisplayName ?? "")) Open(Ostriches); };
        s.Yard.SelectionChanged += () => { if (s.Yard.Selected) OpenPage("Vehicle"); }; s.Signs.SelectionChanged += () => { if (s.Signs.SelectedId != null) (OpenPage("Worlds")).OpenPart(ScenePage.SignsPart); };
        s.Bus.Subscribe<WorldChanged>(_ => ShowWorld()); set.Changed += () => { var l = set.Current.Look; if (l.Theme != Ui.Skin.Id || l.Accent != _accent) Restyle(() => Ui.Use(l.Theme, _accent = l.Accent)); };
    }

    /// <summary>For the acceptance test: everything that lies outside the window or its panel and that no scrolling can reach.</summary>
    public List<string> Unreachable()
    {
        var bad = new List<string>(); var all = GetGlobalRect().Grow(1);
        void Look(Node n, Rect2 room, bool down, bool across)
        {
            foreach (var x in n.GetChildren()) { if (x is Window || x is not Control { Visible: true } c) continue; if (c.Name == "LayoutEditor" || c is TextureRect or ColorRect) continue; var r = c.GetGlobalRect(); if (r.Size.X < 1 || r.Size.Y < 1) continue;
                bool wide = !across && (r.Position.X < room.Position.X - 1 || r.End.X > room.End.X + 1), high = !down && (r.Position.Y < room.Position.Y - 1 || r.End.Y > room.End.Y + 1);
                if (wide || high) { bad.Add($"{c.GetClass()} {(c is Button b ? b.Text : c is Label l ? l.Text : "")} {r.Position.X:0},{r.Position.Y:0} to {r.End.X:0},{r.End.Y:0}, room to {room.End.X:0},{room.End.Y:0}"); continue; }
                if (c is ScrollContainer s) Look(s, s.GetGlobalRect(), s.VerticalScrollMode != ScrollContainer.ScrollMode.Disabled, s.HorizontalScrollMode != ScrollContainer.ScrollMode.Disabled); else if (c is not PreviewPane and not ItemList and not RichTextLabel) Look(c, room, down, across); }
        }
        Look(this, all, false, false); return bad.Distinct().Take(12).ToList();
    }

    /// <summary>What changed in each version, over the whole window.</summary>
    public void ShowLog() => Sheet.Show(this, "Update log", new LogView());

    // ---- Sizes the streamer can change ---------------------------------------------------------------

    private const float NavMin = 150, NavMax = 420, SettingsMin = 432, CentreMin = 470, PreviewMin = 120, BoardMin = 130;
    private PanelContainer _side = null!, _right = null!; private ScrollContainer _middle = null!; private VBoxContainer _centre = null!, _above = null!; private Control _holder = null!, _split = null!; private readonly List<Action> _folds = new();
    private float MostSettings => Math.Max(SettingsMin, Size.X - _side.CustomMinimumSize.X - CentreMin);
    private float MostPreview => Math.Max(PreviewMin, Tall - Around - BoardMin - 24);
    /// <summary>The height of everything above the activity list except the preview. Taken from what the parts need, not from their present size: that still belongs to the previous arrangement.</summary>
    private float Around => _above.GetCombinedMinimumSize().Y - (_holder.Visible ? _holder.GetCombinedMinimumSize().Y : 0);
    /// <summary>Arranging changes sizes, and changed sizes ask for arranging. Once per picture at most, so this can never go round in circles and fill the engine's queue.</summary>
    private void Later() => _arrange = true;
    private bool _arrange;

    /// <summary>What the middle column has without scrolling.</summary>
    private float Tall => _middle.Size.Y - 28;
    /// <summary>Applies the wanted sizes as far as the window allows. The wanted ones stay saved for a larger window.</summary>
    private void Arrange()
    {
        var l = _s.Settings.Current.Layout; var b = _s.Settings.Current.Broadcast; void Set(Control c, Vector2 size) { if (c.CustomMinimumSize.DistanceTo(size) > 0.5f) c.SetDeferred(Control.PropertyName.CustomMinimumSize, size); }
        float nav = l.Navigation > 0 ? Math.Clamp(l.Navigation, NavMin, NavMax) : 218, right = l.Settings > 0 ? l.Settings : 432; nav = Math.Min(nav, Math.Max(NavMin, Size.X - SettingsMin - CentreMin)); Set(_side, new Vector2(nav, 0)); Set(_right, new Vector2(Math.Clamp(right, SettingsMin, Math.Max(SettingsMin, Size.X - nav - CentreMin)), 0));
        // Little room: the buttons above the preview keep only their icons.
        bool narrow = Size.X - _side.CustomMinimumSize.X - _right.CustomMinimumSize.X < 740; if (narrow != _narrow) { _narrow = narrow; ShowButtons(); }
        bool hide = l.HidePreview; if (_holder.Visible == hide) { _holder.Visible = !hide; _split.Visible = !hide; ShowButtons(); }
        // Unless chosen otherwise, the preview is as tall as its picture needs and the activity list gets the rest.
        float high = l.Preview > 0 ? l.Preview : Math.Min(_centre.Size.X * b.Height / b.Width, Math.Max(160, Tall - 300)); Set(_holder, new Vector2(0, Math.Clamp(high, PreviewMin, MostPreview)));
    }

    private Theme _theme = null!;
    private void ApplyTheme() { Theme = _theme; GetWindow().Theme = _theme; }

    private static MarginContainer Margin(int x, int y) { var m = new MarginContainer(); foreach (var (k, v) in new[] { ("left", x), ("right", x), ("top", y), ("bottom", y) }) m.AddThemeConstantOverride("margin_" + k, v); return m; }

    /// <summary>The head of the window is a picture of the world on screen.</summary>
    private void BuildWorldCard(VBoxContainer nav)
    {
        nav.AddChild(Ui.Heading("Ostrich Farm", 21)); nav.AddChild(new LiveBadge(_s.Live, _s.Twitch)); nav.AddChild(new Control { CustomMinimumSize = new Vector2(0, 5) });
        _worldPicture = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, CustomMinimumSize = new Vector2(0, 80), MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.PointingHand, TooltipText = "Change the world", ClipContents = true }; nav.AddChild(_worldPicture);
        _worldPicture.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) OpenPage("Worlds").OpenPart(ScenePage.WorldsPart); };
        var edge = new Panel { MouseFilter = MouseFilterEnum.Ignore }; edge.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); var f = Ui.Box(() => Colors.Transparent, 0, 0, 0, () => Ui.Accent, 0); f.DrawCenter = false; f.BorderWidthBottom = 4; edge.AddThemeStyleboxOverride("panel", f); _worldPicture.AddChild(edge);
        _worldName = Ui.Label("", null, 16); _worldName.ThemeTypeVariation = "AccentLabel"; _worldName.AddThemeFontOverride("font", Ui.BoldFont); nav.AddChild(_worldName); _worldWhy = Ui.Label("", Ui.Dim, 13); _worldWhy.ClipText = true; nav.AddChild(_worldWhy); nav.AddChild(new UpdateBar(Main.Instance!.Updates, _s.Settings, false));
    }

    private string _accent = ""; private Control _stats = null!; private HBoxContainer _pills = null!;
    /// <summary>Hides the frame rate first, then Twitch, which the navigation shows as well.</summary>
    private void Fit()
    {
        var all = _pills.GetChildren().OfType<Control>().ToArray(); if (all.Length < 3) return; float birds = all[0].GetCombinedMinimumSize().X, fps = all[1].GetCombinedMinimumSize().X + 7, chat = all[2].GetCombinedMinimumSize().X + 7, room = _stats.Size.X; bool showChat = birds + chat <= room, showFps = showChat && birds + chat + fps <= room;
        if (all[2].Visible != showChat) all[2].Visible = showChat; if (all[1].Visible != showFps) all[1].Visible = showFps; float high = all[0].GetCombinedMinimumSize().Y; if (_stats.CustomMinimumSize.Y != high) _stats.CustomMinimumSize = new Vector2(0, high);
    }
    /// <summary>For the test: the widest things that can stand there.</summary>
    public string Crowd() { _birds.Text = "150 ostriches, 1250 waiting"; _twitch.Text = "a_name_of_twenty_five_let"; Fit(); return string.Join(" ", _pills.GetChildren().OfType<Control>().Select(c => c.Visible ? 1 : 0)); }

    /// <summary>Changes the colours of everything, here and in the windows that share the theme.</summary>
    private void Restyle(Action change)
    {
        // Every change of a theme in use restyles the whole window, so it is taken off while the colours change.
        // That goes for every window that shares it, such as the overlay editor, even while it is hidden.
        if (Theme == null) { change(); return; } var before = Ui.Accent; var skin = Ui.Skin; var recolor = Ui.Recolor();
        var others = FindChildren("*", "Window", true, false).OfType<Window>().Where(x => x.Theme == _theme).ToList(); var sheets = FindChildren("*", "Control", true, false).OfType<Control>().Where(x => x.Theme == _theme).ToList(); foreach (var x in others) x.Theme = null; foreach (var x in sheets) x.Theme = null;
        GetWindow().Theme = null; Theme = null; change(); if (Ui.Accent != before || Ui.Skin != skin) { recolor(this); foreach (var (p, _) in _pages) { if (p.GetParent() == null) recolor(p); if (p.Header is { } h && h.GetParent() == null) recolor(h); } _board.Repaint(); }
        ApplyTheme(); foreach (var x in others) x.Theme = _theme; foreach (var x in sheets) x.Theme = _theme; _current.Refresh(); foreach (var f in _folds) f();
    }

    private void ShowWorld()
    {
        var w = _s.Worlds.Current;
Restyle(() => Ui.SetAccent(new Color(w.Accent)));
        _worldPicture.Texture = ScenePage.Picture(w.Id); _worldName.Text = w.Name;
    }

    private void BuildTop(VBoxContainer col)
    {
        var top = new HBoxContainer(); top.AddThemeConstantOverride("separation", 7); col.AddChild(top);
        // The capsules never make the window wider. When room is short, the less important ones step back first.
        _stats = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipContents = true, MouseFilter = MouseFilterEnum.Ignore }; top.AddChild(_stats); var pills = new HBoxContainer(); pills.AddThemeConstantOverride("separation", 7); _stats.AddChild(pills); _pills = pills; _stats.Resized += Fit; pills.MinimumSizeChanged += Fit;
        Label Stat(string icon) { var pill = new PanelContainer { ThemeTypeVariation = "Stat", SizeFlagsVertical = SizeFlags.ShrinkCenter }; var inside = new HBoxContainer(); inside.AddThemeConstantOverride("separation", 7); pill.AddChild(inside); var pic = new TextureRect { Texture = Icons.Get(icon), StretchMode = TextureRect.StretchModeEnum.KeepCentered }; Ui.Paint(() => pic.Modulate = Ui.Accent); inside.AddChild(pic); var l = Ui.Label("", null, 14); inside.AddChild(l); pills.AddChild(pill); return l; }
        _birds = Stat("bird"); _fps = Stat("gauge"); _birds.ClipText = false; _twitch = Stat("chat"); _twitch.MouseFilter = MouseFilterEnum.Stop; _twitch.MouseDefaultCursorShape = CursorShape.PointingHand; _twitch.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) OpenPage("Twitch and OBS").OpenPart(StreamPage.TwitchPart); };
        // The same look for all three: filled while there is something to show, plain while it is on screen.
        Button Small(Action press, string icon) { var b = Ui.Button("", press, null, null, "SmallPrimary"); b.Icon = Icons.Get(icon, 15); b.SizeFlagsVertical = SizeFlags.ShrinkCenter; top.AddChild(b); return b; }
        _eye = Small(() => _s.Settings.Change(x => x.Layout.HidePreview = !x.Layout.HidePreview), "eye");
        _broadcast = Small(() => { if (_s.Output.IsOpen) _s.Output.Close(); else _s.Output.Open(); }, "screen");
        _events = Small(() => { if (_s.Alerts.Window.Running) _s.Alerts.Window.Close(); else if (_s.Alerts.OpenWindow() is { } wrong) { GD.PushWarning(wrong); OpenPage("Twitch and OBS").OpenPart(StreamPage.OverlayPart); } }, "bell");
        _s.Output.VisibilityChanged += ShowButtons; ShowButtons();
    }

    private void BuildPreview(VBoxContainer col)
    {
        var holder = _holder = new Control { CustomMinimumSize = new Vector2(0, 200) }; col.AddChild(holder);
        var view = _preview = new PreviewPane(_s, this) { TooltipText = "" }; view.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); holder.AddChild(view);
        _drive = Ui.Label("Driving.  W A S D: steer   Space: slide   Esc: stop", null, 14); var dbox = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore }; dbox.AddThemeStyleboxOverride("panel", Ui.Box(() => new Color(Ui.Bg, .85f), 6, 12, 5)); dbox.AddChild(_drive); holder.AddChild(dbox); dbox.Position = new Vector2(10, 10); dbox.VisibilityChanged += () => { }; _driveBox = dbox;
        // An empty farm says what to do next, until somebody is there or it is closed.
        var mid = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore }; mid.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); holder.AddChild(mid); _empty = mid; var box = new PanelContainer(); box.AddThemeStyleboxOverride("panel", Ui.Box(() => new Color(Ui.Panel, .95f), 10, 20, 16)); mid.AddChild(box);
        var roll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; box.AddChild(roll); var v = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; v.AddThemeConstantOverride("separation", 9); roll.AddChild(v); HBoxContainer Row() { var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", 8); v.AddChild(h); return h; }
        void Fit() => roll.CustomMinimumSize = new Vector2(330, Math.Min(v.GetCombinedMinimumSize().Y, Math.Max(60, holder.Size.Y - 44))); holder.Resized += Fit; v.MinimumSizeChanged += Fit;
        var head = Row(); var title = Ui.Heading("No ostriches yet", 21); title.SizeFlagsHorizontal = SizeFlags.ExpandFill; head.AddChild(title); head.AddChild(Ui.Button("", () => Done(), "Close", "close", "FlatButton"));
        var note = Ui.Note(""); v.AddChild(note); var go = Row(); var connect = Ui.Button("Connect Twitch", () => OpenPage("Twitch and OBS").OpenPart(StreamPage.TwitchPart), null, "chat"); go.AddChild(connect); go.AddChild(Ui.Button("Add 10 test viewers", () => _s.Audience.AddViewers(10), null, "plus", "PrimaryButton")); v.AddChild(new HSeparator());
        var live = new LiveBadge(_s.Live, _s.Twitch); v.AddChild(live); var up = Main.Instance!.Updates; var ver = Row(); var said = Ui.Label("", null, 14); ver.AddChild(said);
        ver.AddChild(Ui.Button("", () => { if (_s.Settings.Current.Updates.Skip != "") _s.Settings.Change(s => s.Updates.Skip = ""); up.Look(); }, "Look for a newer version", "refresh", "FlatButton")); v.AddChild(new UpdateBar(up, _s.Settings, false)); var log = Ui.Button("Change notes", ShowLog, "What is new in each version", "text"); log.SizeFlagsHorizontal = SizeFlags.ShrinkBegin; v.AddChild(log);
        void Done() { _emptyDone = true; mid.Hide(); } if (_s.Simulation.Flock.Count > 0) Done(); _s.Bus.Subscribe<Core.Events.OstrichSpawned>(_ => Done()); _emptyNote = () =>
        {
            bool on = _s.Twitch.State == Core.Twitch.TwitchState.Live; connect.Visible = !on; void Say(Label l, string t) { if (l.Text != t) l.Text = t; } Say(note, on ? "Twitch is connected. The first chatter brings the first ostrich." : "Every chatter gets one. Sign in with Twitch, or add some test viewers.");
            Say(said, $"Version {Release.Version}" + up.State switch { Core.App.UpdateState.Checking => ", checking", Core.App.UpdateState.Current => ", up to date", Core.App.UpdateState.Available => $", {up.Offer!.Version} is out", Core.App.UpdateState.Downloading => ", downloading the new one", Core.App.UpdateState.Ready => ", the new one is ready", _ => up.Problem != "" ? ", could not check" : "" }); said.TooltipText = up.Problem;
        };
    }
    private bool _emptyDone;
    /// <summary>For the test.</summary>
    public bool StartCard => _empty.Visible;

    /// <summary>Camera presets one click away.</summary>
    private void BuildCameraBar(VBoxContainer col)
    {
        var bar = new HFlowContainer(); bar.AddThemeConstantOverride("h_separation", 6); bar.AddThemeConstantOverride("v_separation", 6); col.AddChild(bar);
        void Fill()
        {
            foreach (var c in bar.GetChildren()) c.QueueFree();
            foreach (var (p, _) in _s.Camera.Presets().Take(9)) bar.AddChild(Ui.Button(p.Name, () => _s.Camera.Apply(p, true), "Move the camera here", null, "Chip"));
            var help = Ui.Label("Mouse controls", Ui.Dim, 14); help.MouseFilter = MouseFilterEnum.Stop; help.TooltipText = "Click: select an ostrich\nHold on the selected ostrich: pick it up and carry it\nDouble-click: open it under Ostriches\nRight-drag: look, with W A S D Q E to move\nMiddle-drag: pan\nAlt + left-drag: orbit\nWheel: move closer"; help.CustomMinimumSize = new Vector2(0, 28); help.VerticalAlignment = VerticalAlignment.Center; bar.AddChild(help);
        }
        _s.Camera.PresetsChanged += Fill; Fill();
    }

    /// <summary>Shown only while somebody has the fence.</summary>
    private void BuildStageBar(VBoxContainer col)
    {
        var box = new PanelContainer { Visible = false }; box.AddThemeStyleboxOverride("panel", Ui.Box(() => new Color(Ui.Accent, .17f), 7, 12, 6)); col.AddChild(box); _stage = box; var h = new HBoxContainer(); box.AddChild(h);
        _stageText = Ui.Label(""); _stageText.SizeFlagsHorizontal = SizeFlags.ExpandFill; _stageText.ClipText = true; h.AddChild(_stageText); _stageFree = Ui.Button("Free", () => { if (_s.Celebrations.Shows.FirstOrDefault(x => x.Open) is { } x) OstrichesPage.Free(_s, x.Event.Viewer.UserId); }, "Lets it jump down from the fence", null, "Small"); h.AddChild(_stageFree); _stageGlow = Glow.On_(_stageFree); h.AddChild(Ui.Button("Stop all", () => _s.Celebrations.Cancel(), "Ends this show and empties the line", "stop", "FlatButton"));
    }

    private Button _stageFree = null!; private Glow _stageGlow = null!;
    private void Search(string text, VBoxContainer results, LineEdit box)
    {
        foreach (var c in results.GetChildren()) { results.RemoveChild(c); c.QueueFree(); }
        text = text.Trim(); results.Visible = text != ""; _current.Visible = text == ""; if (_current.Header is { } own) { if (text != "") own.Visible = false; else _current.Refresh(); } _pageTitle.Text = text == "" ? _current.Title : "Settings"; if (text == "") return;
        foreach (var (p, _) in _pages) p.Make(); var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hits = _pages.Where(p => !p.Page.Secret).SelectMany(p => p.Page.Entries.Select(e => (p.Page, Entry: e))).Where(x => words.All(w => $"{x.Entry.Name} {x.Entry.Section} {x.Page.Title}".Contains(w, StringComparison.OrdinalIgnoreCase))).OrderBy(x => x.Entry.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : 1).Take(14).ToList();
        foreach (var (page, entry) in hits) { var b = Ui.Button($"{entry.Name}   in {page.Title}, {entry.Section}", () => { box.Text = ""; Search("", results, box); Open(page); page.Find(entry); }, null, null, "FlatButton"); b.Alignment = HorizontalAlignment.Left; b.ClipText = true; results.AddChild(b); }
        if (hits.Count == 0) results.AddChild(Ui.Note("Nothing is called that. Try a shorter word, such as \"name\" or \"grass\"."));
    }

    /// <summary>A double click always leads to the ostrich, whatever page is open.</summary>
    public void ShowOstrich(string id) { _s.Flock.Select(id); Open(Ostriches); }
    public Page Showing => _current;
    public OstrichesPage Ostriches { get { var p = _pages.Select(p => p.Page).OfType<OstrichesPage>().First(); p.Make(); return p; } }
    public Page OpenPage(string title) { var p = _pages.First(p => p.Page.Title == title).Page; Open(p); return p; }

    private void Open(Page page)
    {
        _current = page; bool other = _pageTitle.Text != page.Title; _pageTitle.Text = page.Title; _pageAbout.Text = page.About; page.Make();
        // Only the open page is part of the window. Hidden ones would still be restyled and laid out with every change.
        foreach (var (p, tab) in _pages)
        {
            p.Visible = p == page; if (p.Header is { } h && p != page) h.Visible = false; bool there = p.GetParent() != null;
            if (p == page && !there) { if (p.Header is { } own && own.GetParent() == null) _room.AddChild(own); _room.AddChild(p); } else if (p != page && there) { if (p.Header is { } gone) _room.RemoveChild(gone); _room.RemoveChild(p); } tab.ThemeTypeVariation = p == page ? "NavButtonOn" : "NavButton";
        }
        // The vehicle's page is a surprise: only clicking the vehicle leads there, and it is gone again after leaving.
        foreach (var (p, tab) in _pages) if (p.Secret) tab.Visible = p == page || _s.Yard.Yard.Driving;
        if (page is not VehiclePage) _s.Yard.Select(false);
        page.Refresh(); page.Live(); foreach (var f in _folds) f();
        // A short fade shows that the page is another one.
        page.Modulate = Colors.White; if (other && IsInsideTree() && _s.Settings.Current.Look.Motion) { page.Modulate = new Color(1, 1, 1, .2f); page.CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic).TweenProperty(page, "modulate:a", 1f, 0.16); }
    }

    private bool _narrow; private string Say(string text) => _narrow ? "" : text;
    private void ShowButtons()
    {
        void Set(Button b, bool on, string what, string more) { string verb = on ? "Hide " : "Show ", text = Say(verb + what); if (b.Text != text) b.Text = text; b.TooltipText = verb + more; string look = on ? "Small" : "SmallPrimary"; if (b.ThemeTypeVariation != look) b.ThemeTypeVariation = look; }
        if (_eye == null || _events == null) return; Set(_eye, !_s.Settings.Current.Layout.HidePreview, "preview", "the farm in this window. Hidden, it saves work for the graphics card."); Set(_broadcast, _s.Output.IsOpen, "broadcast", "the broadcast window for OBS"); Set(_events, _s.Alerts.Window.Running, "overlays", "the overlay window: alerts with sound, video, pictures, text and the talking ostrich");
    }

    public override void _Process(double delta)
    {
        if (_arrange) { _arrange = false; Arrange(); }
        // The other pages are prepared one at a time, so that opening them is instant later.
        if (_built < _pages.Count && (_rest -= delta) < 0) { _rest = 0.15; _pages[_built++].Page.Make(); }
        if ((_tick -= delta) > 0) return;
        _tick = 0.25;
        // Nothing to draw while minimised; the broadcast continues unaffected.
        if (_s.Tray.Hidden || GetWindow().Mode == Window.ModeEnum.Minimized) return;
        _current.Live(); ShowButtons();
        int n = _s.Simulation.Flock.Count, waiting = _s.Simulation.WaitingCount; _empty.Visible = !_emptyDone && !_s.Yard.Yard.Driving; _driveBox.Visible = _s.Yard.Yard.Driving; if (_empty.Visible) _emptyNote(); _twitch.Text = _s.Twitch.State switch { Core.Twitch.TwitchState.Live => _s.Twitch.Account?.Login ?? "Live", Core.Twitch.TwitchState.SignedOut => "Twitch off", Core.Twitch.TwitchState.WaitingForApproval => "Approve on Twitch", _ => "Connecting" };
        _birds.Text = $"{n} {(n == 1 ? "ostrich" : "ostriches")}{(waiting > 0 ? $", {waiting} waiting" : "")}"; _fps.Text = $"{Engine.GetFramesPerSecond():0} fps";
        _worldWhy.Text = _s.Worlds.Next is { } next ? $"Changing to {next.Name}" : _s.Worlds.ActiveProgram is { } p ? $"Because {p} is running" : _s.Worlds.By != "" ? _s.Worlds.By : "Chosen by you";
        var shows = _s.Celebrations.Shows; _stage.Visible = shows.Count > 0; _stageFree.Visible = _stageGlow.On = shows.Count > 0 && shows[0].Open; if (shows.Count > 0) _stageText.Text = $"{shows[0].Event.Viewer.DisplayName} {(_s.Celebrations.OnStage != null ? "is on the fence" : "is on the way to the fence")}{(shows.Count > 1 ? $", {shows.Count - 1} in line" : "")}";
    }
}

/// <summary>Type a few letters and choose a chatter who is in the farm.</summary>
public sealed partial class FindOstrich : VBoxContainer
{
    private const int Most = 6; private readonly Services _s; private readonly AdminPanel _panel; private readonly LineEdit _box; private readonly VBoxContainer _hits = new(); private List<(string Id, string Name)> _found = new(); private int _at;
    public LineEdit Box => _box; public IReadOnlyList<(string Id, string Name)> Found => _found;
    public FindOstrich(Services s, AdminPanel panel)
    {
        (_s, _panel) = (s, panel); AddThemeConstantOverride("separation", 2); _hits.AddThemeConstantOverride("separation", 1); AddChild(_hits); _hits.Visible = false;
        _box = new LineEdit { PlaceholderText = "Find Ostrich", ClearButtonEnabled = true, MaxLength = 30, TooltipText = "Type part of a name. Enter selects the first one." }; AddChild(_box); Ui.Paint(() => _box.RightIcon = Icons.Get("bird", 15, Ui.Dim));
        _box.TextChanged += _ => { _at = 0; Look(); }; _box.TextSubmitted += _ => Take(_at); _box.GuiInput += Keys; s.Bus.Subscribe<OstrichSpawned>(_ => Later()); s.Bus.Subscribe<OstrichRemoved>(_ => Later());
    }
    private void Later() { if (_box.Text.Trim() != "") Look(); }

    /// <summary>Names that begin with the letters come first, then names that contain them.</summary>
    public static List<(string Id, string Name)> Match(IEnumerable<(string Id, string Name)> all, string text)
    {
        text = text.Trim().TrimStart('@'); return text == "" ? [] : all.Where(x => x.Name.Contains(text, StringComparison.OrdinalIgnoreCase)).OrderBy(x => x.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(x => x.Name.Length).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).Take(Most).ToList();
    }
    private void Look()
    {
        _found = Match(_s.Simulation.Flock.Select(o => (o.Id, o.Profile.DisplayName)), _box.Text); _at = Math.Clamp(_at, 0, Math.Max(0, _found.Count - 1)); foreach (var c in _hits.GetChildren()) { _hits.RemoveChild(c); c.QueueFree(); } _hits.Visible = _box.Text.Trim() != "";
        for (int i = 0; i < _found.Count; i++) { int k = i; var b = Ui.Button(_found[i].Name, () => Take(k), null, null, i == _at ? "NavButtonOn" : "NavButton"); b.Alignment = HorizontalAlignment.Left; b.ClipText = true; b.FocusMode = FocusModeEnum.None; _hits.AddChild(b); }
        if (_found.Count == 0) _hits.AddChild(Ui.Note("Nobody in the farm is called that."));
    }
    private void Take(int i) { if (i < 0 || i >= _found.Count) return; string id = _found[i].Id; _box.Text = ""; _box.ReleaseFocus(); Look(); if (_s.Flock.SelectedId == id) _panel.ShowOstrich(id); else _s.Flock.Select(id); }
    private void Keys(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } k || _found.Count == 0 && k.Keycode != Key.Escape) return;
        switch (k.Keycode)
        {
            case Key.Down: _at = (_at + 1) % _found.Count; Look(); break; case Key.Up: _at = (_at + _found.Count - 1) % _found.Count; Look(); break;
            case Key.Tab: _box.Text = _found[_at].Name; _box.CaretColumn = _box.Text.Length; _at = 0; Look(); break; case Key.Escape: _box.Text = ""; Look(); break; default: return;
        }
        _box.AcceptEvent();
    }
}

/// <summary>Shows the broadcast image and turns mouse input into camera movement or ostrich selection.</summary>
public sealed partial class PreviewPane : AspectRatioContainer
{
    private readonly Services _s;
    private readonly TextureRect _view;
    private bool _look, _pan, _orbit;
    private Vector2 _press;

    private readonly AdminPanel _panel; private bool _twice;
    public PreviewPane(Services s, AdminPanel panel)
    {
        _s = s; _panel = panel; Name = "Preview";
        _view = new TextureRect { Texture = s.Output.Picture.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, Material = Systems.BroadcastOutput.SeeThroughView, FocusMode = FocusModeEnum.Click, MouseFilter = MouseFilterEnum.Stop };
        AddChild(new Checkers(s)); AddChild(_view); _view.GuiInput += OnInput;
        void Fit() => Ratio = s.Settings.Current.Broadcast.Width / (float)s.Settings.Current.Broadcast.Height;
        s.Settings.Changed += Fit; Fit();
    }

    /// <summary>Selects the nearest thing under the pointer: an ostrich, a sign or the vehicle.</summary>
    private void Pick(Vector2 pixel, bool twice)
    {
        var cam = _s.Camera.Camera; var o = cam.ProjectRayOrigin(pixel); var d = cam.ProjectRayNormal(pixel); var bird = _s.Flock.HitTest(o, d); var car = _s.Yard.HitTest(o, d); var sign = _s.Signs.HitTest(o, d);
        float best = Math.Min(bird?.Distance ?? float.MaxValue, Math.Min(car ?? float.MaxValue, sign?.Distance ?? float.MaxValue)); bool any = best < float.MaxValue;
        // First clear the others, so that only one page opens.
        string? id = any && bird?.Distance == best ? bird?.Id : null, text = any && id == null && sign?.Distance == best ? sign?.Id : null; bool vehicle = any && id == null && text == null;
        if (id == null) _s.Flock.Select(null); if (text == null) _s.Signs.Select(null); if (!vehicle) _s.Yard.Select(false); _s.Flock.Select(id); _s.Signs.Select(text); _s.Yard.Select(vehicle); if (twice && id != null) _panel.ShowOstrich(id);
    }

    public void TakeKeys() => _view.GrabFocus();

    // ---- Carrying an ostrich ------------------------------------------------------------------------

    private const float PinchAt = 1.75f, Lift = 1.1f; private string? _grip, _held; private double _gripTime; private Vector3 _hand;
    public string? Carrying => _held;
    private Vector2 Pixel(Vector2 local) => local / _view.Size * _s.Output.Stage.Size;
    private bool OverSelected(Vector2 local) => _s.Flock.SelectedId is { } id && _s.Simulation.Get(id) is { Leaving: false, Abducted: false } && _s.Camera.Camera is var cam && _s.Flock.HitTest(cam.ProjectRayOrigin(Pixel(local)), cam.ProjectRayNormal(Pixel(local)))?.Id == id;

    /// <summary>Where the hand is in the farm: above the ground under the pointer. With a camera too low to see the ground from above, in the plane of the picture instead.</summary>
    private Vector3 Hand()
    {
        var cam = _s.Camera.Camera; var p = Pixel(_view.GetLocalMousePosition()); var o = cam.ProjectRayOrigin(p); var d = cam.ProjectRayNormal(p); float h = PinchAt + Lift;
        if (o.Y - h > 1 && d.Y < -0.03f && (h - o.Y) / d.Y is var t && t < 90) return o + d * t - Vector3.Up * PinchAt;
        var n = cam.GlobalBasis.Z with { Y = 0 }; if (n.LengthSquared() < 0.01f) return _hand; n = n.Normalized(); float k = (_hand - o).Dot(n) / Math.Min(-0.05f, d.Dot(n)); var at = o + d * Math.Clamp(k, 1, 60) - Vector3.Up * PinchAt; return at with { Y = Math.Clamp(at.Y, 0.2f, 4) };
    }

    private void Carry(float dt)
    {
        bool down = (Input.IsMouseButtonPressed(MouseButton.Left) || Test) && _view.IsVisibleInTree() && _view.Size is { X: > 8, Y: > 8 };
        if (_grip != null)
        {
            _gripTime += dt; if (!down) _grip = null;
            else if (_gripTime > 0.18 || _view.GetLocalMousePosition().DistanceTo(_press) > 5)
            {
                string id = _grip; _grip = null; _s.Roof.Drop(id); _s.Celebrations.Drop(id); if (!_s.Simulation.PickUp(id)) return; _held = id; _hand = _s.Simulation.Get(id)!.Body.Position.ToGodot(); _view.MouseDefaultCursorShape = CursorShape.Drag;
            }
        }
        if (_held is not { } bird) return;
        if (_s.Simulation.Get(bird) is not { Carried: true }) { Let(); return; }
        _hand = _hand.Lerp(Hand(), 1 - MathF.Exp(-14 * dt)); _s.Simulation.CarryTo(bird, _hand.ToNumerics()); if (!down) { _s.Simulation.PutDown(bird); Let(); }
    }
    private void Let() { _held = null; _view.MouseDefaultCursorShape = CursorShape.Arrow; }
    /// <summary>For the acceptance test, which has no real mouse button.</summary>
    internal bool Test; internal void Grip(string id) { _grip = id; _gripTime = 1; }

    /// <summary>The usual sign for "nothing here", behind a transparent picture.</summary>
    private sealed partial class Checkers : Control
    {
        private readonly Services _s;
        public Checkers(Services s) { _s = s; MouseFilter = MouseFilterEnum.Ignore; ClipContents = true; s.Settings.Changed += QueueRedraw; }
        public override void _Draw()
        {
            if (!_s.Settings.Current.SeeThrough) return; const int q = 14; DrawRect(new Rect2(Vector2.Zero, Size), new Color("#5b626b"));
            for (int y = 0; y * q < Size.Y; y++) for (int x = y % 2; x * q < Size.X; x += 2) DrawRect(new Rect2(x * q, y * q, q, q), new Color("#6d757f"));
        }
    }

    private void OnInput(InputEvent e)
    {
        if (e is InputEventKey k && _s.Yard.Yard.Driving) { if (k is { Pressed: true, Keycode: Key.Escape }) _s.Yard.Yard.Driving = false; _view.AcceptEvent(); return; }
        var cam = _s.Camera;
        if (e is InputEventMouseButton b)
        {
            switch (b.ButtonIndex)
            {
                case MouseButton.Right: _look = b.Pressed; break;
                case MouseButton.Middle: _pan = b.Pressed; break;
                case MouseButton.WheelUp when b.Pressed: cam.Dolly(1); break;
                case MouseButton.WheelDown when b.Pressed: cam.Dolly(-1); break;
                case MouseButton.Left:
                    if (b.Pressed) { _orbit = b.AltPressed; _press = b.Position; _twice = b.DoubleClick; if (!_orbit && !_twice && !_s.Yard.Yard.Driving && OverSelected(b.Position)) { _grip = _s.Flock.SelectedId; _gripTime = 0; } }
                    else if (_held == null) { _grip = null; if (!_orbit && b.Position.DistanceTo(_press) < 5) Pick(b.Position / _view.Size * _s.Output.Stage.Size, _twice); _orbit = false; }
                    break;
            }
            _view.AcceptEvent();
        }
        else if (e is InputEventMouseMotion m) { if (_look) cam.Look(m.Relative); else if (_pan) cam.Pan(m.Relative); else if (_orbit) cam.Orbit(m.Relative); else if (_held == null) _view.MouseDefaultCursorShape = OverSelected(m.Position) ? CursorShape.PointingHand : CursorShape.Arrow; }
    }

    /// <summary>Keyboard while the preview has the focus, or a controller.</summary>
    private void Steer()
    {
        var y = _s.Yard.Yard; if (!y.Driving) { y.Throttle = y.Steer = 0; y.Handbrake = false; return; }
        bool keys = _view.HasFocus() && GetWindow().HasFocus(); float K(Key a, Key b) => keys && (Input.IsPhysicalKeyPressed(a) || Input.IsPhysicalKeyPressed(b)) ? 1 : 0; float stick = Input.GetJoyAxis(0, JoyAxis.LeftX); if (Math.Abs(stick) < 0.15f) stick = 0;
        y.Throttle = Math.Clamp(K(Key.W, Key.Up) - K(Key.S, Key.Down) + Input.GetJoyAxis(0, JoyAxis.TriggerRight) - Input.GetJoyAxis(0, JoyAxis.TriggerLeft), -1, 1); y.Steer = Math.Clamp(K(Key.A, Key.Left) - K(Key.D, Key.Right) - stick, -1, 1); y.Handbrake = K(Key.Space, Key.Space) > 0 || Input.IsJoyButtonPressed(0, JoyButton.A);
    }

    public override void _Process(double delta)
    {
        Steer(); Carry((float)delta); if (!_look || _s.Yard.Yard.Driving) return;
        static float K(Key k) => Input.IsPhysicalKeyPressed(k) ? 1 : 0;
        _s.Camera.Fly(new Vector3(K(Key.D) - K(Key.A), K(Key.E) - K(Key.Q), K(Key.S) - K(Key.W)) * (Input.IsKeyPressed(Key.Shift) ? 3 : 1), (float)delta);
    }
}
