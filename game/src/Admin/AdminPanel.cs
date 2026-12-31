using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Game.Admin;

/// <summary>The control window: navigation, live preview with camera controls, activity feed and settings pages.</summary>
public sealed partial class AdminPanel : Control
{
    private readonly List<(Page Page, Button Tab)> _pages = new();
    private Services _s = null!;
    private Label _birds = null!, _fps = null!, _worldName = null!, _worldWhy = null!, _stageText = null!;
    private Label _pageTitle = null!;
    private TextureRect _worldPicture = null!;
    private Label _drive = null!, _twitch = null!; private TextureRect _twitchIcon = null!;
    private Button _broadcast = null!, _events = null!;
    private Control _empty = null!, _stage = null!, _driveBox = null!;
    private Page _current = null!; private PreviewPane _preview = null!;
    public void Drive(bool on) { _s.Yard.Yard.Driving = on; if (on) _preview.TakeKeys(); }
    private double _tick; private Action _emptyNote = () => { };

    public void Setup(Services s, Main app)
    {
        _s = s; Name = "ControlWindow"; Ui.SetAccent(new Color(s.Worlds.Current.Accent)); _theme = Ui.CreateTheme();
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var bg = new ColorRect(); Ui.Paint(() => bg.Color = Ui.Bg); bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); AddChild(bg);
        var root = new HBoxContainer(); root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); root.AddThemeConstantOverride("separation", 0); AddChild(root); var set = s.Settings;

        _side = new PanelContainer(); root.AddChild(_side); var sideCol = new VBoxContainer(); sideCol.AddThemeConstantOverride("separation", 10); _side.AddChild(sideCol); var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill }; sideCol.AddChild(scroll);
        var nav = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; nav.AddThemeConstantOverride("separation", 1); scroll.AddChild(nav); BuildWorldCard(nav);
        var find = new LineEdit { PlaceholderText = "Find a setting", ClearButtonEnabled = true, RightIcon = Icons.Get("search", 15) }; sideCol.AddChild(find);
        root.AddChild(new Splitter(true, true, () => _side.Size.X, v => set.Change(x => x.Layout.Navigation = Math.Clamp(v, NavMin, NavMax)), () => set.Change(x => x.Layout.Navigation = 0)));

        var centre = Margin(7, 14); centre.SizeFlagsHorizontal = SizeFlags.ExpandFill; root.AddChild(centre); _centre = new VBoxContainer(); _centre.AddThemeConstantOverride("separation", 6); centre.AddChild(_centre); var above = new VBoxContainer(); above.AddThemeConstantOverride("separation", 10); _centre.AddChild(above); _above = above;
        BuildTop(above); BuildPreview(above); BuildCameraBar(above); BuildStageBar(above);
        _centre.AddChild(new Splitter(false, true, () => _holder.Size.Y, v => set.Change(x => x.Layout.Preview = Math.Clamp(v, PreviewMin, MostPreview)), () => set.Change(x => x.Layout.Preview = 0)));
        var board = new ActivityBoard { SizeFlagsVertical = SizeFlags.ExpandFill }; _centre.AddChild(board); board.Setup(s);

        root.AddChild(new Splitter(true, false, () => _right.Size.X, v => set.Change(x => x.Layout.Settings = Math.Clamp(v, SettingsMin, MostSettings)), () => set.Change(x => x.Layout.Settings = 0)));
        _right = new PanelContainer(); root.AddChild(_right);
        var rcol = new VBoxContainer(); rcol.AddThemeConstantOverride("separation", 12); _right.AddChild(rcol); _pageTitle = Ui.Heading("", 25); _pageTitle.ClipText = true; rcol.AddChild(_pageTitle);
        var results = new VBoxContainer { Visible = false, SizeFlagsVertical = SizeFlags.ExpandFill }; results.AddThemeConstantOverride("separation", 2); rcol.AddChild(results); find.TextChanged += t => Search(t, results, find); find.TextSubmitted += _ => { if (results.GetChildCount() > 0 && results.GetChild(0) is Button b) b.EmitSignal(BaseButton.SignalName.Pressed); };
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
            foreach (var (icon, p) in pages) { p.Setup(s, app, this); p.Visible = false; if (p.Header is { } h) rcol.AddChild(h); rcol.AddChild(p); var tab = Ui.Button(p.Short, () => { find.Text = ""; Search("", results, find); Open(p); }, null, icon, "NavButton"); tab.Alignment = HorizontalAlignment.Left; tab.ClipText = true; if (p.Short != p.Title) tab.TooltipText = p.Title; box.AddChild(tab); _pages.Add((p, tab)); if (p.Secret) tab.Visible = false; }
        }
        Resized += Arrange; set.Changed += Arrange; _above.Resized += Arrange; Arrange();
        Open(_pages[0].Page); ShowWorld(); ApplyTheme();

        nav.AddChild(new Control { CustomMinimumSize = new Vector2(0, 12), SizeFlagsVertical = SizeFlags.ExpandFill }); var made = Ui.Label("  Made by TooManyHooks", Ui.Dim, 13); nav.AddChild(made); nav.SizeFlagsVertical = SizeFlags.ExpandFill;
        s.Flock.SelectionChanged += () => { if (s.Flock.SelectedId != null) Open(_pages.First(p => p.Page is OstrichesPage).Page); };
        s.Yard.SelectionChanged += () => { if (s.Yard.Selected) OpenPage("Vehicle"); }; s.Signs.SelectionChanged += () => { if (s.Signs.SelectedId != null) (OpenPage("Worlds")).OpenPart(ScenePage.SignsPart); };
        s.Bus.Subscribe<WorldChanged>(_ => ShowWorld());
    }

    /// <summary>What changed in each version, over the whole window.</summary>
    public void ShowLog() => Sheet.Show(this, "Update log", new LogView());

    // ---- Sizes the streamer can change ---------------------------------------------------------------

    private const float NavMin = 150, NavMax = 420, SettingsMin = 370, CentreMin = 500, PreviewMin = 120, BoardMin = 130;
    private PanelContainer _side = null!, _right = null!; private VBoxContainer _centre = null!, _above = null!; private Control _holder = null!; private readonly List<Action> _folds = new();
    private float MostSettings => Math.Max(SettingsMin, Size.X - _side.CustomMinimumSize.X - CentreMin);
    private float MostPreview => Math.Max(PreviewMin, _centre.Size.Y - (_above.Size.Y - _holder.Size.Y) - BoardMin - 24);

    /// <summary>Applies the wanted sizes as far as the window allows. The wanted ones stay saved for a larger window.</summary>
    private void Arrange()
    {
        var l = _s.Settings.Current.Layout; var b = _s.Settings.Current.Broadcast; void Set(Control c, Vector2 size) { if (c.CustomMinimumSize.DistanceTo(size) > 0.5f) c.SetDeferred(Control.PropertyName.CustomMinimumSize, size); }
        float nav = l.Navigation > 0 ? Math.Clamp(l.Navigation, NavMin, NavMax) : 218, right = l.Settings > 0 ? l.Settings : 432; nav = Math.Min(nav, Math.Max(NavMin, Size.X - SettingsMin - CentreMin)); Set(_side, new Vector2(nav, 0)); Set(_right, new Vector2(Math.Clamp(right, SettingsMin, Math.Max(SettingsMin, Size.X - nav - CentreMin)), 0));
        // Little room: the buttons above the preview keep only their icons.
        bool narrow = Size.X - _side.CustomMinimumSize.X - _right.CustomMinimumSize.X < 790; if (narrow != _narrow) { _narrow = narrow; ShowBroadcastState(); _tick = 0; if (narrow) _events.Text = ""; }
        // Unless chosen otherwise, the preview is as tall as its picture needs and the activity list gets the rest.
        float high = l.Preview > 0 ? l.Preview : Math.Min(_centre.Size.X * b.Height / b.Width, Math.Max(160, _centre.Size.Y - 300)); Set(_holder, new Vector2(0, Math.Clamp(high, PreviewMin, MostPreview)));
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

    private void ShowWorld()
    {
        var w = _s.Worlds.Current;
        // Every change of a theme in use restyles the whole window, so it is taken off while the colours change.
        if (Theme != null) { GetWindow().Theme = null; Theme = null; Ui.SetAccent(new Color(w.Accent)); ApplyTheme(); } _worldPicture.Texture = ScenePage.Picture(w.Id); _worldName.Text = w.Name;
    }

    private void BuildTop(VBoxContainer col)
    {
        var top = new HBoxContainer(); top.AddThemeConstantOverride("separation", 7); col.AddChild(top);
        Label Stat(string icon) { var pic = new TextureRect { Texture = Icons.Get(icon), StretchMode = TextureRect.StretchModeEnum.KeepCentered }; Ui.Paint(() => pic.Modulate = Ui.Accent); top.AddChild(pic); var l = Ui.Label(""); top.AddChild(l); top.AddChild(new Control { CustomMinimumSize = new Vector2(10, 0) }); return l; }
        _birds = Stat("bird"); _fps = Stat("gauge"); _birds.ClipText = false; _twitch = Stat("chat"); _twitch.MouseFilter = MouseFilterEnum.Stop; _twitch.MouseDefaultCursorShape = CursorShape.PointingHand; _twitch.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) OpenPage("Twitch and OBS").OpenPart(StreamPage.TwitchPart); }; top.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _broadcast = Ui.Button("", () => { if (_s.Output.IsOpen) _s.Output.Close(); else _s.Output.Open(); }, null, "screen"); top.AddChild(_broadcast);
        _events = Ui.Button("", () => { if (_s.Alerts.Window.Running) _s.Alerts.Window.Close(); else if (_s.Alerts.OpenWindow() is { } wrong) { GD.PushWarning(wrong); OpenPage("Twitch and OBS").OpenPart(StreamPage.OverlayPart); } }, "Shows alerts with sound, video, text and the talking ostrich", "bell"); top.AddChild(_events);
        _s.Output.VisibilityChanged += ShowBroadcastState; ShowBroadcastState();
    }

    private void BuildPreview(VBoxContainer col)
    {
        var holder = _holder = new Control { CustomMinimumSize = new Vector2(0, 200) }; col.AddChild(holder);
        var view = _preview = new PreviewPane(_s) { TooltipText = "" }; view.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); holder.AddChild(view);
        _drive = Ui.Label("Driving.  W A S D: steer   Space: slide   Esc: stop", null, 14); var dbox = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore }; dbox.AddThemeStyleboxOverride("panel", Ui.Box(() => new Color(Ui.Bg, .85f), 6, 12, 5)); dbox.AddChild(_drive); holder.AddChild(dbox); dbox.Position = new Vector2(10, 10); dbox.VisibilityChanged += () => { }; _driveBox = dbox;
        // An empty farm says what to do next.
        var mid = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore }; mid.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); holder.AddChild(mid); _empty = mid; var box = new PanelContainer(); box.AddThemeStyleboxOverride("panel", Ui.Box(() => new Color(Ui.Panel, .94f), 10, 24, 20)); mid.AddChild(box); var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 10); box.AddChild(v);
        v.AddChild(Ui.Heading("No ostriches yet", 21)); var note = Ui.Note("Every chatter gets one. Sign in with Twitch, or add some test viewers."); note.CustomMinimumSize = new Vector2(290, 0); v.AddChild(note); var connect = Ui.Button("Connect Twitch", () => OpenPage("Twitch and OBS").OpenPart(StreamPage.TwitchPart), null, "chat"); v.AddChild(connect); _emptyNote = () => { bool on = _s.Twitch.State == Core.Twitch.TwitchState.Live; connect.Visible = !on; string t = on ? "Twitch is connected. The first chatter brings the first ostrich." : "Every chatter gets one. Sign in with Twitch, or add some test viewers."; if (note.Text != t) note.Text = t; }; v.AddChild(Ui.Button("Add 10 test viewers", () => _s.Audience.AddViewers(10), null, "plus", "PrimaryButton"));
    }

    /// <summary>Camera presets one click away.</summary>
    private void BuildCameraBar(VBoxContainer col)
    {
        var bar = new HFlowContainer(); bar.AddThemeConstantOverride("h_separation", 6); bar.AddThemeConstantOverride("v_separation", 6); col.AddChild(bar);
        void Fill()
        {
            foreach (var c in bar.GetChildren()) c.QueueFree();
            foreach (var (p, _) in _s.Camera.Presets().Take(9)) bar.AddChild(Ui.Button(p.Name, () => _s.Camera.Apply(p, true), "Move the camera here", null, "Chip"));
            var help = Ui.Label("Mouse controls", Ui.Dim, 14); help.MouseFilter = MouseFilterEnum.Stop; help.TooltipText = "Click: select an ostrich\nRight-drag: look, with W A S D Q E to move\nMiddle-drag: pan\nAlt + left-drag: orbit\nWheel: move closer"; help.CustomMinimumSize = new Vector2(0, 28); help.VerticalAlignment = VerticalAlignment.Center; bar.AddChild(help);
        }
        _s.Camera.PresetsChanged += Fill; Fill();
    }

    /// <summary>Shown only while somebody has the fence.</summary>
    private void BuildStageBar(VBoxContainer col)
    {
        var box = new PanelContainer { Visible = false }; box.AddThemeStyleboxOverride("panel", Ui.Box(() => new Color(Ui.Accent, .17f), 7, 12, 6)); col.AddChild(box); _stage = box; var h = new HBoxContainer(); box.AddChild(h);
        _stageText = Ui.Label(""); _stageText.SizeFlagsHorizontal = SizeFlags.ExpandFill; _stageText.ClipText = true; h.AddChild(_stageText); h.AddChild(Ui.Button("Stop all", () => _s.Celebrations.Cancel(), "Ends this show and empties the line", "stop", "FlatButton"));
    }

    private void Search(string text, VBoxContainer results, LineEdit box)
    {
        foreach (var c in results.GetChildren()) { results.RemoveChild(c); c.QueueFree(); }
        text = text.Trim(); results.Visible = text != ""; _current.Visible = text == ""; if (_current.Header is { } own) { if (text != "") own.Visible = false; else _current.Refresh(); } _pageTitle.Text = text == "" ? _current.Title : "Settings"; if (text == "") return;
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hits = _pages.Where(p => !p.Page.Secret).SelectMany(p => p.Page.Entries.Select(e => (p.Page, Entry: e))).Where(x => words.All(w => $"{x.Entry.Name} {x.Entry.Section} {x.Page.Title}".Contains(w, StringComparison.OrdinalIgnoreCase))).OrderBy(x => x.Entry.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : 1).Take(14).ToList();
        foreach (var (page, entry) in hits) { var b = Ui.Button($"{entry.Name}   in {page.Title}, {entry.Section}", () => { box.Text = ""; Search("", results, box); Open(page); page.Find(entry); }, null, null, "FlatButton"); b.Alignment = HorizontalAlignment.Left; b.ClipText = true; results.AddChild(b); }
        if (hits.Count == 0) results.AddChild(Ui.Note("Nothing is called that. Try a shorter word, such as \"name\" or \"grass\"."));
    }

    public OstrichesPage Ostriches => _pages.Select(p => p.Page).OfType<OstrichesPage>().First();
    public Page OpenPage(string title) { var p = _pages.First(p => p.Page.Title == title).Page; Open(p); return p; }

    private void Open(Page page)
    {
        _current = page; _pageTitle.Text = page.Title;
        foreach (var (p, tab) in _pages) { p.Visible = p == page; if (p.Header is { } h && p != page) h.Visible = false; tab.ThemeTypeVariation = p == page ? "NavButtonOn" : "NavButton"; }
        // The vehicle's page is a surprise: only clicking the vehicle leads there, and it is gone again after leaving.
        foreach (var (p, tab) in _pages) if (p.Secret) tab.Visible = p == page || _s.Yard.Yard.Driving;
        if (page is not VehiclePage) _s.Yard.Select(false);
        page.Refresh(); page.Live(); foreach (var f in _folds) f();
    }

    private bool _narrow; private string Say(string text) => _narrow ? "" : text;
    private void ShowBroadcastState() { _broadcast.TooltipText = _s.Output.IsOpen ? "Hide broadcast window" : "Show broadcast window"; _broadcast.Text = Say(_broadcast.TooltipText); _broadcast.ThemeTypeVariation = _s.Output.IsOpen ? "" : "PrimaryButton"; }

    public override void _Process(double delta)
    {
        if ((_tick -= delta) > 0) return;
        _tick = 0.25;
        // Nothing to draw while minimised; the broadcast continues unaffected.
        if (_s.Tray.Hidden || GetWindow().Mode == Window.ModeEnum.Minimized) return;
        _current.Live(); _events.Text = Say(_s.Alerts.Window.Running ? "Hide overlay window" : "Show overlay window"); _events.TooltipText = (_s.Alerts.Window.Running ? "Hide" : "Show") + " the overlay window: alerts with sound, video, pictures, text and the talking ostrich";
        int n = _s.Simulation.Flock.Count, waiting = _s.Simulation.WaitingCount; _empty.Visible = n == 0 && !_s.Yard.Yard.Driving; _driveBox.Visible = _s.Yard.Yard.Driving; if (n == 0) _emptyNote(); _twitch.Text = _s.Twitch.State switch { Core.Twitch.TwitchState.Live => _s.Twitch.Account?.Login ?? "Live", Core.Twitch.TwitchState.SignedOut => "Twitch off", Core.Twitch.TwitchState.WaitingForApproval => "Approve on Twitch", _ => "Connecting" };
        _birds.Text = $"{n} {(n == 1 ? "ostrich" : "ostriches")}{(waiting > 0 ? $", {waiting} waiting" : "")}"; _fps.Text = $"{Engine.GetFramesPerSecond():0} fps";
        _worldWhy.Text = _s.Worlds.Next is { } next ? $"Changing to {next.Name}" : _s.Worlds.ActiveProgram is { } p ? $"Because {p} is running" : _s.Worlds.By != "" ? _s.Worlds.By : "Chosen by you";
        var shows = _s.Celebrations.Shows; _stage.Visible = shows.Count > 0; if (shows.Count > 0) _stageText.Text = $"{shows[0].Event.Viewer.DisplayName} {(_s.Celebrations.OnStage != null ? "is on the fence" : "is on the way to the fence")}{(shows.Count > 1 ? $", {shows.Count - 1} in line" : "")}";
    }
}

/// <summary>Shows the broadcast image and turns mouse input into camera movement or ostrich selection.</summary>
public sealed partial class PreviewPane : AspectRatioContainer
{
    private readonly Services _s;
    private readonly TextureRect _view;
    private bool _look, _pan, _orbit;
    private Vector2 _press;

    public PreviewPane(Services s)
    {
        _s = s; Name = "Preview";
        _view = new TextureRect { Texture = s.Output.Picture.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, Material = Systems.BroadcastOutput.SeeThroughView, FocusMode = FocusModeEnum.Click, MouseFilter = MouseFilterEnum.Stop };
        AddChild(new Checkers(s)); AddChild(_view); _view.GuiInput += OnInput;
        void Fit() => Ratio = s.Settings.Current.Broadcast.Width / (float)s.Settings.Current.Broadcast.Height;
        s.Settings.Changed += Fit; Fit();
    }

    /// <summary>Selects the nearest thing under the pointer: an ostrich, a sign or the vehicle.</summary>
    private void Pick(Vector2 pixel)
    {
        var cam = _s.Camera.Camera; var o = cam.ProjectRayOrigin(pixel); var d = cam.ProjectRayNormal(pixel); var bird = _s.Flock.HitTest(o, d); var car = _s.Yard.HitTest(o, d); var sign = _s.Signs.HitTest(o, d);
        float best = Math.Min(bird?.Distance ?? float.MaxValue, Math.Min(car ?? float.MaxValue, sign?.Distance ?? float.MaxValue)); bool any = best < float.MaxValue;
        // First clear the others, so that only one page opens.
        string? id = any && bird?.Distance == best ? bird?.Id : null, text = any && id == null && sign?.Distance == best ? sign?.Id : null; bool vehicle = any && id == null && text == null;
        if (id == null) _s.Flock.Select(null); if (text == null) _s.Signs.Select(null); if (!vehicle) _s.Yard.Select(false); _s.Flock.Select(id); _s.Signs.Select(text); _s.Yard.Select(vehicle);
    }

    public void TakeKeys() => _view.GrabFocus();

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
                    if (b.Pressed) { _orbit = b.AltPressed; _press = b.Position; }
                    else { if (!_orbit && b.Position.DistanceTo(_press) < 5) Pick(b.Position / _view.Size * _s.Output.Stage.Size); _orbit = false; }
                    break;
            }
            _view.AcceptEvent();
        }
        else if (e is InputEventMouseMotion m) { if (_look) cam.Look(m.Relative); else if (_pan) cam.Pan(m.Relative); else if (_orbit) cam.Orbit(m.Relative); }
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
        Steer(); if (!_look || _s.Yard.Yard.Driving) return;
        static float K(Key k) => Input.IsPhysicalKeyPressed(k) ? 1 : 0;
        _s.Camera.Fly(new Vector3(K(Key.D) - K(Key.A), K(Key.E) - K(Key.Q), K(Key.S) - K(Key.W)) * (Input.IsKeyPressed(Key.Shift) ? 3 : 1), (float)delta);
    }
}
