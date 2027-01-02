using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

/// <summary>The editor for one alert: its words and their formatting, capsules, picture, video, sound, and where everything stands.</summary>
public sealed partial class LayoutEditor : Window
{
    private static readonly (string Tab, string Name)[] Tabs = [("headline", "Headline"), ("details", "Details"), ("message", "Message"), ("image", "Picture"), ("video", "Video"), ("sound", "Sound"), ("head", "Talking ostrich"), ("frame", "Backdrop")];
    private Services _s = null!; private string _id = "", _tab = "headline", _part = "headline"; private Canvas _canvas = null!; private VBoxContainer _side = null!; private OptionButton _title = null!; public event Action<string>? Switched; private readonly List<Action> _sync = new(); private readonly List<Alert> _undo = new(); private CheckButton _live = null!; private readonly Dictionary<string, Button> _tabs = new(); private bool _syncing; private RichEdit _text = null!;
    private AlertHost H => _s.Alerts; private Alert A => H.Book.Get(_id) ?? AlertBook.Fresh(AlertKind.Raid); private AlertBox B => A[_part]; private bool Words => _tab is "headline" or "details" or "message";
    /// <summary>What is being changed: one of the parts, or "sound".</summary>
    public string Part { get => _tab; set { if (_tab != value) _text.Forget(); _tab = value; if (value != "sound") _part = value; Sync(); _scroll.ScrollVertical = 0; } }
    public Rect2 PartOnScreen(string part) => new(_canvas.GlobalPosition + _canvas.Place(A[part]).Position, _canvas.Place(A[part]).Size); private ScrollContainer _scroll = null!;
    public RichEdit Typing => _text;

    public void Setup(Services s)
    {
        _s = s; Name = "LayoutEditor"; Title = "Ostrich Farm Overlay Editor"; Size = new Vector2I(1380, 800); MinSize = new Vector2I(1120, 620); InitialPosition = WindowInitialPosition.CenterMainWindowScreen; Theme = GetWindowOf().Theme; Visible = false; CloseRequested += Finish;
        var bg = new ColorRect(); Ui.Paint(() => bg.Color = Ui.Bg); bg.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); AddChild(bg); var root = new HBoxContainer(); root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); root.AddThemeConstantOverride("separation", 0); AddChild(root);
        var m = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; foreach (var x in new[] { "left", "right", "top", "bottom" }) m.AddThemeConstantOverride("margin_" + x, 16); root.AddChild(m); var left = new VBoxContainer(); left.AddThemeConstantOverride("separation", 10); m.AddChild(left);
        var top = new HBoxContainer(); top.AddThemeConstantOverride("separation", 10); left.AddChild(top); _title = new OptionButton { FitToLongestItem = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TooltipText = "The alert you are changing. Choose another one here." }; _title.AddThemeFontOverride("font", Ui.BoldFont); _title.AddThemeFontSizeOverride("font_size", 18); _title.ItemSelected += i => { string id = H.Book.All[(int)i].Id; Edit(id); Switched?.Invoke(id); }; top.AddChild(_title);
        top.AddChild(Ui.Label("Stays for")); var (stay, again) = AlertForms.Duration(() => H.Book.Get(_id), a => { if (_syncing) return; Remember(); H.Book.Save(a); }); stay.CustomMinimumSize = new Vector2(110, 0); top.AddChild(stay); _sync.Add(again); _live = new CheckButton { Text = "Show in the overlay window", TooltipText = "The alert stays there while you edit it. Real alerts wait." }; _live.Toggled += _ => Hold(); top.AddChild(_live);
        var tabs = new HBoxContainer(); tabs.AddThemeConstantOverride("separation", 3); left.AddChild(tabs); foreach (var (p, name) in Tabs) { var b = Ui.Button(name, () => Part = p, null, null, "TabOff"); tabs.AddChild(b); _tabs[p] = b; } tabs.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); var lines = new CheckButton { Text = "Guides", ButtonPressed = s.Settings.Current.Layout.Guides, TooltipText = "Thin lines at the quarters and the middle. Parts catch on them. They are never part of the alert." }; lines.Toggled += on => { s.Settings.Change(x => x.Layout.Guides = on); _canvas.Redraw(); }; tabs.AddChild(lines); tabs.AddChild(Ui.Button("Undo", Undo, "Ctrl + Z"));
        var frame = new AspectRatioContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill, StretchMode = AspectRatioContainer.StretchModeEnum.Fit }; left.AddChild(frame); void Shape() { var a = s.Settings.Current.Alerts; frame.Ratio = a.Width / (float)a.Height; } Shape(); s.Settings.Changed += Shape; _canvas = new Canvas(this); frame.AddChild(_canvas);
        var hint = Ui.Note("Drag a part to move it and pull a corner to resize it. Arrow keys move it in small steps, with Shift in larger ones."); left.AddChild(hint); var bottom = new HBoxContainer(); left.AddChild(bottom); bottom.AddChild(Ui.Button("Play", () => { _live.ButtonPressed = false; H.Director.Test(A, Facts); }, "Shows it with sound in the overlay window", "play")); bottom.AddChild(Ui.Button("Use this layout for all alerts", () => { Remember(); H.Book.CopyLayout(A); }, "Places, letters, colors and capsules. Every alert keeps its own text.")); bottom.AddChild(new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }); bottom.AddChild(Ui.Button("Done", Finish, null, null, "PrimaryButton"));
        var right = new PanelContainer { CustomMinimumSize = new Vector2(400, 0) }; root.AddChild(right); var scroll = _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }; right.AddChild(scroll); var pad = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; pad.AddThemeConstantOverride("margin_right", 14); scroll.AddChild(pad); _side = new VBoxContainer(); _side.AddThemeConstantOverride("separation", 8); pad.AddChild(_side); Properties();
        H.Book.Changed += _ => { if (!Visible) return; Sync(); Hold(); }; WindowInput += OnInput;
    }
    private Window GetWindowOf() => GetParent().GetWindow();

    public void Edit(string id) { if (id != _id) _text.Forget(); _id = id; _undo.Clear(); _title.Clear(); foreach (var a in H.Book.All) { _title.AddItem(a.Name); if (a.Id == id) _title.Select(_title.ItemCount - 1); } Theme = GetWindowOf().Theme; if (!Visible) { Show(); _live.SetPressedNoSignal(!H.ObsConnected); } GrabFocus(); H.ShowHeadFor(AlertForms.Tester); Sync(); Hold(); }
    private AlertFacts Facts => AlertFacts.Sample(A, AlertForms.Tester);
    private void Hold() { if (_live.ButtonPressed && Visible) H.Director.Hold(A, Facts); else { H.Director.Hold(null); if (Visible && H.Director.Current == null) H.ShowHeadFor(AlertForms.Tester); } }
    private void Finish() { Hide(); H.Director.Hold(null); if (H.Director.Current == null) H.Head.Hide(); }

    // ---- Changes ---------------------------------------------------------------------------------

    private void Remember() { if (_undo.Count == 0 || _undo[^1] != A) _undo.Add(A); if (_undo.Count > 60) _undo.RemoveAt(0); }
    private void Undo() { while (_undo.Count > 0) { var a = _undo[^1]; _undo.RemoveAt(_undo.Count - 1); if (a == A) continue; H.Book.Save(a); return; } }
    private double _lastEdit; private string _lastWhat = "";
    /// <summary>Quick repeated changes of one value, such as a slider, are undone together.</summary>
    private void Step(string what) { double now = Time.GetTicksMsec(); if (what != _lastWhat || now - _lastEdit > 900) Remember(); (_lastWhat, _lastEdit) = (what, now); }
    private void Change(string what, Func<AlertBox, AlertBox> f) { if (_syncing) return; Step(what); H.Book.Save(A.With(_part, f(B))); }
    private void Whole(string what, Func<Alert, Alert> f) { if (_syncing) return; Step(what); H.Book.Save(f(A)); }
    private void Sync() { _syncing = true; foreach (var (p, b) in _tabs) { b.ThemeTypeVariation = p == _tab ? "TabOn" : "TabOff"; } foreach (var a in _sync) a(); _canvas.QueueRedraw(); _canvas.Lay(); _syncing = false; }

    private void OnInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true } k) return; if (k.CtrlPressed && k.Keycode == Key.Z && GuiGetFocusOwner() is not (LineEdit or TextEdit)) { Undo(); SetInputAsHandled(); return; }
        if (GuiGetFocusOwner() is RichEdit && k.CtrlPressed && (k.Keycode is Key.B or Key.I or Key.U) && _format.TryGetValue(k.Keycode, out var f) && GuiGetFocusOwner() is RichEdit) { f(); SetInputAsHandled(); return; }
        if (GuiGetFocusOwner() is LineEdit or TextEdit or HSlider or RichEdit || _tab == "sound") return;
        var d = k.Keycode switch { Key.Left => new Vector2(-1, 0), Key.Right => new Vector2(1, 0), Key.Up => new Vector2(0, -1), Key.Down => new Vector2(0, 1), _ => Vector2.Zero }; if (d == Vector2.Zero) return; var s = _s.Settings.Current.Alerts; d *= k.ShiftPressed ? 20 : 2; Change("nudge", b => b with { X = b.X + d.X / s.Width, Y = b.Y + d.Y / s.Height }); SetInputAsHandled();
    }
    private readonly Dictionary<Key, Action> _format = new();

    // ---- The right side ----------------------------------------------------------------------------

    private void Properties()
    {
        VBoxContainer at = _side; void Group(Func<bool> when, Action build) { var old = at; var g = new VBoxContainer(); g.AddThemeConstantOverride("separation", 8); old.AddChild(g); at = g; build(); at = old; _sync.Add(() => g.Visible = when()); }
        Control Row(string name, Control c) { var h = new HBoxContainer { CustomMinimumSize = new Vector2(0, 32) }; var l = Ui.Label(name); l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; h.AddChild(l); h.AddChild(c); at.AddChild(h); return h; } void Head(string t) => at.AddChild(Ui.Heading(t, 17)); void Note(Func<string> t) { var n = Ui.Note(""); at.AddChild(n); _sync.Add(() => { n.Text = t(); n.Visible = n.Text != ""; }); }
        SpinBox Num(string name, double lo, double hi, double step, Func<double> get, Action<float> set) { var n = new SpinBox { MinValue = lo, MaxValue = hi, Step = step, CustomMinimumSize = new Vector2(112, 0) }; n.ValueChanged += v => { if (!_syncing) set((float)v); }; _sync.Add(() => { if (!n.GetLineEdit().HasFocus()) n.SetValueNoSignal(get()); }); return n; } SpinBox Box(string name, double lo, double hi, double step, Func<double> get, Func<AlertBox, float, AlertBox> set) => Num(name, lo, hi, step, get, v => Change(name, b => set(b, v)));
        ColorPickerButton Col(string name, Func<string> get, Action<string> set) { var c = new ColorPickerButton { CustomMinimumSize = new Vector2(112, 30), EditAlpha = false }; c.ColorChanged += v => set("#" + v.ToHtml(false)); _sync.Add(() => { if (!c.GetPopup().Visible) c.Color = new Color(get() == "" ? "#14181a" : get()); }); return c; }
        CheckButton Switch(string name, Func<bool> get, Action<bool> set) { var c = new CheckButton(); c.Toggled += v => { if (!_syncing) set(v); }; _sync.Add(() => c.SetPressedNoSignal(get())); Row(name, c); return c; }

        Group(() => _tab != "sound", () => Switch("Visible", () => B.Visible, v => Change("visible", b => b with { Visible = v })));
        Group(() => Words, () => Lettering(Row, Num, Col)); Group(() => Words || _tab == "frame", () => Shapes(Head, Row, Switch, Box, Col));

        AlertForms.Source Media(string what, string hint, MediaKind[] files, Func<string> get, Func<Alert, string, Alert> set, Func<string, MediaLink> read, params (string, string)[] included) { var f = new AlertForms.Source(what, hint, files, get, v => Whole(what, a => set(a, v)), read, () => H.ProblemOf(_id), included); at.AddChild(f); _sync.Add(() => f.Sync(_id)); _forms.Add(f); return f; }
        void Percent(string name, Func<float> get, Func<Alert, float, Alert> set) { var h = new HSlider { MinValue = 0, MaxValue = 100, Step = 1, CustomMinimumSize = new Vector2(170, 0), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }; h.ValueChanged += v => Whole(name, a => set(a, (float)v / 100)); _sync.Add(() => h.SetValueNoSignal(get() * 100)); Row(name, h); }
        Group(() => _tab == "image", () => { Head("Picture or GIF"); Media("picture", "https://example.com/picture.png", [MediaKind.Image], () => A.Picture, (a, v) => a with { Picture = v, Image = a.Image with { Visible = true } }, s => MediaLink.For(MediaKind.Image, s)); });
        Group(() => _tab == "sound", () => { Head("Sound"); Media("sound", "https://example.com/sound.mp3", [MediaKind.Audio, MediaKind.Video], () => A.Sound, (a, v) => a with { Sound = v }, s => MediaLink.For(MediaKind.Audio, s), AlertHost.Sounds); Group(() => A.Sound != "", () => Percent("Volume", () => A.SoundVolume, (a, v) => a with { SoundVolume = v })); });
        Group(() => _tab == "video", () =>
        {
            Head("Video"); Media("video", "YouTube link, or link to a video", [MediaKind.Video, MediaKind.Audio, MediaKind.Image], () => A.Media, (a, v) => a with { Media = v }, s => MediaLink.Parse(s)); Group(() => A.Media != "", () =>
            {
                Switch("Show the video", () => A.ShowVideo, v => Whole("showVideo", a => a with { ShowVideo = v })); Note(() => !A.ShowVideo && MediaLink.Parse(A.Media).Kind == MediaKind.YouTube ? "YouTube's rules for embedded videos ask for a visible player of at least 200 x 200 pixels. For sound only, a file of your own is the safe way." : "");
                Percent("Volume", () => A.MediaVolume, (a, v) => a with { MediaVolume = v }); Row("Start at second", Num("mediaStart", 0, 86400, 1, () => A.MediaStart > 0 ? A.MediaStart : MediaLink.Parse(A.Media).Start, v => Whole("mediaStart", a => a with { MediaStart = v })));
            });
        });
        Group(() => _tab == "head", () => Note(() => "The ostrich of the chatter, in its own colors, cosmetics and look. Its beak only moves while a message that the viewer wrote is shown."));

        Group(() => _tab != "sound", () =>
        {
            Head("Place"); var s = _s.Settings.Current.Alerts; void Place(string n, Func<double> g, Func<AlertBox, float, AlertBox> f, double lo) => Row(n, Box(n, lo, 6000, 1, () => Math.Round(g()), f));
            Place("From the left", () => B.X * s.Width, (b, v) => b with { X = v / s.Width }, -s.Width); Place("From the top", () => B.Y * s.Height, (b, v) => b with { Y = v / s.Height }, -s.Height); Place("Width", () => B.W * s.Width, (b, v) => b with { W = v / s.Width }, 60); Place("Height", () => B.H * s.Height, (b, v) => b with { H = v / s.Height }, 34);
            var q = new HBoxContainer(); at.AddChild(q); foreach (var (n, f) in new (string, Func<AlertBox, AlertBox>)[] { ("Center across", b => b with { X = 0.5f - b.W / 2 }), ("Center down", b => b with { Y = 0.5f - b.H / 2 }) }) { var b = Ui.Button(n, () => Change(n, f)); b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; q.AddChild(b); }
            var z = new HBoxContainer(); at.AddChild(z); foreach (var (n, up) in new[] { ("To the front", true), ("To the back", false) }) { var b = Ui.Button(n, () => { Remember(); var order = Alert.Parts.OrderBy(p => A[p].Order).Where(p => p != _part).ToList(); if (up) order.Add(_part); else order.Insert(0, _part); H.Book.Save(order.Select((p, i) => (p, i)).Aggregate(A, (a, x) => a.With(x.p, a[x.p] with { Order = x.i }))); }); b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; z.AddChild(b); }
            at.AddChild(Ui.Button("Original layout", () => { Remember(); var o = AlertBook.Fresh(A.Kind); H.Book.Save(Alert.Parts.Aggregate(A, (a, p) => a.With(p, o[p] with { Text = a[p].Text }))); }, "For all parts of this alert. The words stay."));
        });
    }
    private readonly List<AlertForms.Source> _forms = new(); private double _judge;
    public override void _Process(double delta) { if (!Visible || (_judge -= delta) > 0) return; _judge = 0.5; foreach (var f in _forms) if (f.IsVisibleInTree()) f.Judge(); }

    /// <summary>The field for the words with the usual buttons of a text editor above it.</summary>
    private void Lettering(Func<string, Control, Control> row, Func<string, double, double, double, Func<double>, Action<float>, SpinBox> num, Func<string, Func<string>, Action<string>, ColorPickerButton> col)
    {
        var host = (VBoxContainer)_side.GetChild(_side.GetChildCount() - 1); _text = new RichEdit(); LetterStyle Now() => _text.Here;
        // With words marked only they change. Otherwise the whole text does, and single words lose their exception.
        void Apply(string what, Func<LetterStyle, LetterStyle> some, Func<AlertBox, AlertBox> all, Func<LetterStyle, LetterStyle> clear) { if (_syncing) return; if (_text.HasSelection) { _next = what; _text.Format(some); } else Change(what, b => all(b) with { Text = _text.Without(clear) }); }
        var fonts = Fonts.Shipped.Concat(Fonts.Files().Select(f => ("file:" + f, f))).Concat(ScenePage.Installed).ToList(); var font = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FitToLongestItem = false, FocusMode = Control.FocusModeEnum.None, TooltipText = "Font" }; foreach (var (_, n) in fonts) font.AddItem(n);
        font.ItemSelected += i => { string f = fonts[(int)i].Item1; Apply("font", s => s with { Font = f == B.Font ? "" : f == "" ? "standard" : f }, b => b with { Font = f }, s => s with { Font = "" }); }; var size = num("size", 8, 400, 1, () => Now().Size > 0 ? Now().Size : B.Size, v => Apply("size", s => s with { Size = v }, b => b with { Size = v }, s => s with { Size = 0 })); size.TooltipText = "Size"; size.CustomMinimumSize = new Vector2(92, 0);
        var one = new HBoxContainer(); host.AddChild(one); one.AddChild(font); one.AddChild(size); var bar = new HBoxContainer(); bar.AddThemeConstantOverride("separation", 3); host.AddChild(bar);
        var marks = new List<(Button Button, Func<bool> On)>(); Button Tool(string text, string tip, Func<bool> on, Action act, Action<Button>? look = null) { var b = Ui.Button(text, act, tip); b.FocusMode = Control.FocusModeEnum.None; b.CustomMinimumSize = new Vector2(34, 32); look?.Invoke(b); bar.AddChild(b); marks.Add((b, on)); return b; }
        bool IsBold() => _text.All(s => RichLayout.Bold(s, B)); bool IsItalic() => B.Italic || _text.All(s => s.Italic) && _text.HasSelection; bool IsUnder() => B.Underline || _text.All(s => s.Underline) && _text.HasSelection;
        void Bold() { bool on = !IsBold(); Apply("bold", s => s with { Bold = on }, b => b with { Bold = on }, s => s with { Bold = null }); } void Italic() { bool on = !IsItalic(); Apply("italic", s => s with { Italic = on }, b => b with { Italic = on }, s => s with { Italic = false }); } void Under() { bool on = !IsUnder(); Apply("underline", s => s with { Underline = on }, b => b with { Underline = on }, s => s with { Underline = false }); } void Raise(Offset to) { var set = _text.All(s => s.Script == to) ? Offset.Normal : to; _next = "script"; _text.Format(s => s with { Script = set }); }
        _format[Key.B] = Bold; _format[Key.I] = Italic; _format[Key.U] = Under;
        Tool("B", "Bold (Ctrl + B)", IsBold, Bold, b => b.AddThemeFontOverride("font", Ui.BoldFont)); Tool("I", "Italic (Ctrl + I)", IsItalic, Italic, b => b.AddThemeFontOverride("font", new FontVariation { BaseFont = Ui.BodyFont, VariationTransform = new Transform2D(new Vector2(1, 0), new Vector2(0.25f, 1), Vector2.Zero) }));
        Tool("U", "Underline (Ctrl + U)", IsUnder, Under, b => b.Draw += () => b.DrawLine(new(b.Size.X / 2 - 6, b.Size.Y - 8), new(b.Size.X / 2 + 6, b.Size.Y - 8), b.ThemeTypeVariation == "TabOn" ? new Color("#15191a") : Ui.Text, 1.5f)); Tool("x\u00b2", "Superscript", () => _text.All(s => s.Script == Offset.Super), () => Raise(Offset.Super)); Tool("x\u2082", "Subscript", () => _text.All(s => s.Script == Offset.Sub), () => Raise(Offset.Sub));
        var color = col("color", () => Now().Color == "" ? B.Color : Now().Color, c => Apply("color", s => s with { Color = c }, b => b with { Color = c }, s => s with { Color = "" })); color.FocusMode = Control.FocusModeEnum.None; color.CustomMinimumSize = new Vector2(38, 32); color.TooltipText = "Color of the letters"; bar.AddChild(color);
        foreach (var (a, icon, tip) in new[] { (AlertAlign.Left, "left", "Left"), (AlertAlign.Center, "center", "Centered"), (AlertAlign.Right, "rightalign", "Right") }) Tool("", tip, () => B.Align == a, () => Change("align", b => b with { Align = a }), b => { b.Icon = Icons.Get(icon, 17); b.IconAlignment = HorizontalAlignment.Center; });
        host.AddChild(_text); _text.Edited += t => { string what = _next; _next = "text"; Change(what, b => b with { Text = t }); }; void Look() { bool was = _syncing; _syncing = true; foreach (var (b, on) in marks) b.ThemeTypeVariation = on() ? "TabOn" : ""; string f = RichLayout.Name(Now(), B); font.Select(Math.Max(0, fonts.FindIndex(x => x.Item1 == f))); if (!size.GetLineEdit().HasFocus()) size.SetValueNoSignal(Now().Size > 0 ? Now().Size : B.Size); if (!color.GetPopup().Visible) color.Color = new Color(Now().Color == "" ? B.Color : Now().Color); _syncing = was; }
        _text.Moved += Look; _sync.Add(() => { if (Words) { _text.Load(B); Look(); } }); var help = Ui.Note("Mark words to format only those. With nothing marked, the whole text changes."); host.AddChild(help);
        var chips = new HFlowContainer(); chips.AddThemeConstantOverride("h_separation", 5); chips.AddThemeConstantOverride("v_separation", 5); host.AddChild(chips); string shown = ""; _sync.Add(() => { string now = A.Kind.ToString(); if (now == shown) return; shown = now; foreach (var c in chips.GetChildren()) { chips.RemoveChild(c); c.QueueFree(); } foreach (var w in AlertFacts.WordsOf(A.Kind)) { var b = Ui.Button("{" + w + "}", () => _text.Type("{" + w + "}"), "Is replaced by the real " + w + ". A line without a value is left out.", null, "Chip"); b.FocusMode = Control.FocusModeEnum.None; chips.AddChild(b); } });
        row("Outline", num("outline", 0, 40, 1, () => B.Outline, v => Change("outline", b => b with { Outline = v }))); row("Outline color", col("outlineColor", () => B.OutlineColor, c => Change("outlineColor", b => b with { OutlineColor = c })));
    }
    private string _next = "text"; private bool _guides => _s.Settings.Current.Layout.Guides;

    private void Shapes(Action<string> head, Func<string, Control, Control> row, Func<string, Func<bool>, Action<bool>, CheckButton> turn, Func<string, double, double, double, Func<double>, Func<AlertBox, float, AlertBox>, SpinBox> num, Func<string, Func<string>, Action<string>, ColorPickerButton> col)
    {
        var host = (VBoxContainer)_side.GetChild(_side.GetChildCount() - 1); head("Shape"); var title = (Label)host.GetChild(host.GetChildCount() - 1); var note = Ui.Note(""); host.AddChild(note); _sync.Add(() => { title.Text = _tab == "frame" ? "Backdrop" : "Capsule"; note.Text = _tab == "frame" ? "Holds the whole alert together. Drag it to the size you need." : "Holds this text and adapts to its length."; }); var grid = new GridContainer { Columns = 4 }; grid.AddThemeConstantOverride("h_separation", 6); grid.AddThemeConstantOverride("v_separation", 6); host.AddChild(grid);
        string Now() => B.Capsule != "" ? B.Capsule : B.Back != "" && Words ? "plate" : "none"; void Pick(string id) => Change("capsule", b =>
        {
            if (Capsule.Get(id) is { } k) { b = b with { Capsule = id, Back = k.Back, Edge = k.Edge, EdgeWidth = k.EdgeWidth, BackOpacity = 1, Visible = true }; return _tab == "frame" ? b : b with { Color = k.Text, Outline = 0 }; }
            if (id == Capsule.Own) return b with { Capsule = id, BackOpacity = 1, Visible = true }; bool dark = new Color(b.Color).Luminance < 0.35f; b = b with { Capsule = "", Back = id == "plate" ? "#14181a" : "", BackOpacity = 0.75f }; return dark ? b with { Color = "#ffffff", Outline = id == "plate" ? 0 : 5 } : b;
        });
        var tiles = new Dictionary<string, Tile>(); foreach (var (id, name) in new[] { ("none", "None"), ("plate", "Plate") }.Concat(Capsule.All.Select(k => (k.Id, k.Name))).Append((Capsule.Own, "Own picture"))) { var t = new Tile(id, name); t.Pressed += () => Pick(id); grid.AddChild(t); _sync.Add(() => { t.Visible = id != "plate" || Words; t.On = Now() == id; }); tiles[id] = t; }
        // Behind a whole alert other shapes are useful than around a few words.
        _sync.Add(() => { int at = 2; foreach (var id in _tab == "frame" ? Capsule.BackdropOrder : Capsule.All.Select(k => k.Id)) { if (tiles[id].GetIndex() != at) grid.MoveChild(tiles[id], at); at++; } });
        var own = new AlertForms.Source("picture", "https://example.com/frame.svg", [MediaKind.Image], () => B.CapsuleFile, v => Change("capsuleFile", b => b with { CapsuleFile = v }), s => MediaLink.For(MediaKind.Image, s), () => ""); host.AddChild(own); _sync.Add(() => { own.Visible = Now() == Capsule.Own; if (own.Visible) own.Sync(_id + _tab); }); _forms.Add(own);
        void Only(Func<bool> when, params Control[] c) => _sync.Add(() => { foreach (var x in c) x.Visible = when(); }); var hug = turn("As large as the text", () => B.Hug, v => Change("hug", b => b with { Hug = v })); Only(() => Words && B.Capsule != "", hug.GetParent<Control>());
        Only(() => Now() is not ("none" or Capsule.Own), row("Color of the shape", col("back", () => B.Back, c => Change("back", b => b with { Back = c })))); Only(() => Capsule.Get(B.Capsule) != null, row("Edge", num("edgeWidth", 0, 30, 1, () => B.EdgeWidth, (b, v) => b with { EdgeWidth = v })), row("Color of the edge", col("edge", () => B.Edge, c => Change("edge", b => b with { Edge = c })))); Only(() => Now() != "none", row("Strength in percent", num("backOpacity", 0, 100, 5, () => Math.Round(B.BackOpacity * 100), (b, v) => b with { BackOpacity = v / 100 })));
        var tail = Ui.Note(""); host.AddChild(tail); _sync.Add(() => { tail.Text = !Capsule.CanPoint(B.Capsule) || _tab == "frame" ? "" : AlertFacts.OnlyTheirWords(B.Text) ? A.Head.Visible ? "It points at the talking ostrich, because it holds only what the viewer wrote." : "" : "It does not point at the ostrich, because this text is yours and not the viewer's. Only a text that is just {message} does."; tail.Visible = tail.Text != ""; });
    }

    /// <summary>A small drawing of one shape to choose.</summary>
    private sealed partial class Tile : BaseButton
    {
        private readonly string _id, _name; private bool _on; public bool On { set { if (_on == value) return; _on = value; QueueRedraw(); } }
        public Tile(string id, string name) { (_id, _name) = (id, name); CustomMinimumSize = new Vector2(84, 74); TooltipText = name; MouseDefaultCursorShape = CursorShape.PointingHand; MouseEntered += QueueRedraw; MouseExited += QueueRedraw; FocusEntered += QueueRedraw; FocusExited += QueueRedraw; SizeFlagsHorizontal = SizeFlags.ExpandFill; }
        public override void _Draw()
        {
            var b = new StyleBoxFlat { BgColor = IsHovered() ? Ui.Hover : Ui.Raised, BorderColor = _on ? Ui.Accent : HasFocus() ? Ui.Text : Colors.Transparent }; b.SetCornerRadiusAll(6); b.SetBorderWidthAll(2); DrawStyleBox(b, new Rect2(Vector2.Zero, Size)); var c = new Vector2(Size.X / 2, 29);
            if (Capsule.Get(_id) is { } k) { const float s = 0.24f; var size = _id == Capsule.Ribbon ? new Vector2(46, 24) : _id == Capsule.Sign ? new Vector2(56, 26) : _id == Capsule.Bubble ? new Vector2(56, 28) : _id == Capsule.Board ? new Vector2(50, 28) : _id is Capsule.Card or Capsule.Ticket ? new Vector2(58, 34) : new Vector2(58, 40); var at = c - size / 2 - new Vector2(0, _id is Capsule.Sign or Capsule.Bubble ? 4 : 0); System.Numerics.Vector2? aim = Capsule.CanPoint(_id) ? new(20, 240) : null; CapsuleArt.Draw(this, new AlertBox { Capsule = _id, Back = k.Back, Edge = k.Edge, EdgeWidth = k.EdgeWidth, BackOpacity = 1 }, at, size, aim, s); }
            else if (_id == "plate") DrawStyleBox(new StyleBoxFlat { BgColor = new Color("#0b0e0f"), CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5, CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5 }, new Rect2(c - new Vector2(28, 13), new Vector2(56, 26))); else if (_id == Capsule.Own) DrawTextureRect(Icons.Get("folder", 24), new Rect2(c - new Vector2(12, 12), new Vector2(24, 24)), false); else DrawLine(c + new Vector2(-12, 10), c + new Vector2(12, -10), Ui.Dim, 2);
            DrawString(Ui.BodyFont, new Vector2(2, Size.Y - 8), _name, HorizontalAlignment.Center, Size.X - 4, 12, _on ? Ui.Accent : Ui.Text);
        }
    }

    // ---- The picture -----------------------------------------------------------------------------

    private sealed partial class Canvas : Control
    {
        private readonly LayoutEditor _e; private readonly Dictionary<string, Control> _parts = new(); private int _grab = -1; private Vector2 _from; private AlertBox _start = new(); private bool _moved; private Vector2 _guide = new(-1, -1); private const float Handle = 9;
        public Canvas(LayoutEditor e)
        {
            _e = e; ClipContents = true; FocusMode = FocusModeEnum.Click; Resized += Lay; var over = new Overlay(this) { MouseFilter = MouseFilterEnum.Ignore, ZIndex = 100 }; over.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            foreach (var p in Alert.Parts)
            {
                Control c; if (p == "head") c = new TextureRect { Texture = e.H.Head.View.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Material = BroadcastOutput.SeeThroughView };
                else if (p == "video") { var v = new PanelContainer(); v.AddThemeStyleboxOverride("panel", Ui.Box(() => new Color("#050607"), 0, 8, 8)); var l = Ui.Label("Video", new Color("#c9d1cf"), 18); l.HorizontalAlignment = HorizontalAlignment.Center; l.VerticalAlignment = VerticalAlignment.Center; l.AutowrapMode = TextServer.AutowrapMode.WordSmart; v.AddChild(l); c = v; }
                else if (p == "image") { var v = new PanelContainer(); v.AddThemeStyleboxOverride("panel", new StyleBoxEmpty()); var t = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered }; v.AddChild(t); var l = Ui.Label("Picture", new Color("#c9d1cf"), 18); l.HorizontalAlignment = HorizontalAlignment.Center; l.VerticalAlignment = VerticalAlignment.Center; l.AutowrapMode = TextServer.AutowrapMode.WordSmart; v.AddChild(l); c = v; }
                else c = new Words { Frame = p == "frame" };
                c.MouseFilter = MouseFilterEnum.Ignore; _parts[p] = c; AddChild(c); foreach (var x in c.GetChildren().OfType<Control>()) x.MouseFilter = MouseFilterEnum.Ignore;
            }
            AddChild(over); _over = over;
        }
        private readonly Overlay _over; private string? _picture; private readonly Dictionary<string, Texture2D?> _pictures = new();
        /// <summary>Files the preview can show. Pictures from the web only appear in the overlay window.</summary>
        private Texture2D? Picture(string source)
        {
            if (_pictures.TryGetValue(source, out var t)) return t; var m = MediaLink.For(MediaKind.Image, source); Image? img = null;
            if (m.IsFile) { string end = Path.GetExtension(m.Source).ToLowerInvariant(); if (end is ".png" or ".jpg" or ".jpeg" or ".webp") img = Image.LoadFromFile(m.Source); else if (end == ".svg") { img = new Image(); if (img.LoadSvgFromString(File.ReadAllText(m.Source), 2) != Error.Ok) img = null; } } if (_pictures.Count > 40) _pictures.Clear();
            return _pictures[source] = img != null && !img.IsEmpty() ? ImageTexture.CreateFromImage(img) : null;
        }
        public void Redraw() => _over.QueueRedraw();
        public Rect2 Place(AlertBox b) => new(b.X * Size.X, b.Y * Size.Y, b.W * Size.X, b.H * Size.Y);
        private float K => Size.X / _e._s.Settings.Current.Alerts.Width;

        public void Lay()
        {
            if (Size.X < 10) return; var a = _e.A; var facts = _e.Facts;
            foreach (var (p, c) in _parts)
            {
                var b = a[p]; var r = Place(b); c.Position = r.Position; c.Size = r.Size; c.ZIndex = 10 + b.Order; bool shown = b.Visible && (p != "video" || a.ShowVideo); c.Modulate = new Color(1, 1, 1, shown ? 1 : 0.28f); c.Visible = shown || _e._part == p;
                if (p == "video") { ((Label)c.GetChild(0)).Text = a.Media == "" ? "Video" : MediaLink.Parse(a.Media).Kind switch { MediaKind.YouTube => "YouTube video", MediaKind.Image => "Picture", MediaKind.Audio => "Sound only", _ => "Video" }; if (a.Media == "" && _e._part != p) c.Visible = false; continue; }
                if (p == "image")
                {
                    if (a.Picture == "" && _e._part != p) c.Visible = false; if (_picture != a.Picture) { _picture = a.Picture; var m = MediaLink.For(MediaKind.Image, _picture); var t = Picture(a.Picture); ((TextureRect)c.GetChild(0)).Texture = t; ((Label)c.GetChild(1)).Text = t != null ? "" : m.Kind == MediaKind.None ? "Picture" : m.IsFile ? "Picture " + Path.GetFileName(m.Source) : "Picture from the web"; } continue;
                }
                if (c is not Words w) continue; w.Text = p == "frame" ? null : facts.Rich(b.Text); w.Box = b; w.K = K; w.Own = b.Capsule == Capsule.Own ? Picture(b.CapsuleFile) : null; if (p == "frame" && b.Capsule == "" && _e._part != p) c.Visible = false;
                w.Aim = a.Head.Visible && a.Head is var hb && Capsule.CanPoint(b.Capsule) && AlertFacts.OnlyTheirWords(b.Text) ? new Vector2((hb.X + hb.W * .62f) * Size.X, (hb.Y + hb.H * .36f) * Size.Y) - r.Position : null; w.QueueRedraw();
            }
            _over.QueueRedraw();
        }

        public override void _Draw() { const int q = 16; DrawRect(new Rect2(Vector2.Zero, Size), new Color("#4a5159")); for (int y = 0; y * q < Size.Y; y++) for (int x = y % 2; x * q < Size.X; x += 2) DrawRect(new Rect2(x * q, y * q, q, q), new Color("#555d66")); }

        private Vector2[] Corners(Rect2 r) => [r.Position, new(r.End.X, r.Position.Y), new(r.Position.X, r.End.Y), r.End];
        public override void _GuiInput(InputEvent e)
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } m)
            {
                if (!m.Pressed) { _grab = -1; _guide = new(-1, -1); _over.QueueRedraw(); return; } GrabFocus(); var own = Corners(Place(_e.B)); int c = Array.FindIndex(own, p => p.DistanceTo(m.Position) < Handle * 1.6f);
                if (c < 0) { var hit = Alert.Parts.Where(p => _parts[p].Visible && Place(_e.A[p]).HasPoint(m.Position)).OrderByDescending(p => _e.A[p].Order).ToList(); if (hit.Count == 0) return; if (!hit.Contains(_e._part) || _e._tab == "sound") _e.Part = hit[0]; else if (m.DoubleClick) _e.Part = hit[(hit.IndexOf(_e._part) + 1) % hit.Count]; }
                _grab = c < 0 ? 4 : c; _from = m.Position; _start = _e.B; _moved = false; AcceptEvent();
            }
            else if (e is InputEventMouseMotion v)
            {
                if (_grab < 0) { int c = Array.FindIndex(Corners(Place(_e.B)), p => p.DistanceTo(v.Position) < Handle * 1.6f); MouseDefaultCursorShape = c is 0 or 3 ? CursorShape.Fdiagsize : c is 1 or 2 ? CursorShape.Bdiagsize : Alert.Parts.Any(p => _parts[p].Visible && Place(_e.A[p]).HasPoint(v.Position)) ? CursorShape.Move : CursorShape.Arrow; return; }
                var d = (v.Position - _from) / Size; if (!_moved && (v.Position - _from).Length() < 3) return; if (!_moved) { _e.Remember(); _moved = true; } var b = _start; _guide = new(-1, -1);
                if (_grab == 4) { float x = Snap(b.X + d.X, b.W, 0, Size.X, v.AltPressed), y = Snap(b.Y + d.Y, b.H, 1, Size.Y, v.AltPressed); b = b with { X = x, Y = y }; }
                else { float l = b.X, t = b.Y, r = b.X + b.W, u = b.Y + b.H; if (_grab is 0 or 2) l = Math.Min(l + d.X, r - 0.03f); else r = Math.Max(r + d.X, l + 0.03f); if (_grab is 0 or 1) t = Math.Min(t + d.Y, u - 0.03f); else u = Math.Max(u + d.Y, t + 0.03f); b = b with { X = l, Y = t, W = r - l, H = u - t }; }
                _e.H.Book.Save(_e.A.With(_e._part, b)); AcceptEvent();
            }
        }
        /// <summary>Catches the middle, the edges and a small margin. Alt switches it off.</summary>
        private float Snap(float at, float length, int axis, float pixels, bool off)
        {
            if (off) return at; float near = 7 / pixels; foreach (var line in _e._guides ? [0.5f, 0.25f, 0.75f, 0, 1, 0.05f, 0.95f] : new[] { 0.5f, 0, 1, 0.05f, 0.95f }) foreach (var mine in new[] { length / 2, 0, length }) if (Math.Abs(at + mine - line) < near) { if (axis == 0) _guide.X = line; else _guide.Y = line; return line - mine; } return at;
        }

        /// <summary>One text in its capsule, broken into lines and shrunk like on the page.</summary>
        private sealed partial class Words : Control
        {
            public RichText? Text; public AlertBox Box = new(); public float K = 1; public bool Frame; public Texture2D? Own; public Vector2? Aim; private readonly StyleBoxFlat _plate = new();
            public override void _Draw()
            {
                bool shape = Box.Capsule != ""; var kind = Capsule.Get(Box.Capsule); if (Frame) { Cover(Vector2.Zero, Size); return; } if (Text == null || Text.Length == 0) return;
                if (!shape && Box.Back != "") { _plate.BgColor = new Color(new Color(Box.Back), Box.BackOpacity); _plate.SetCornerRadiusAll((int)(14 * K)); DrawStyleBox(_plate, new Rect2(Vector2.Zero, Size)); }
                var (px, py) = Capsule.Pad(kind, Size.X / K, Size.Y / K); float grow = kind?.Grow ?? 0; var pad = shape ? new Vector2(px, py) * K : Box.Back == "" ? Vector2.Zero : new Vector2(24, 14) * K; var room = shape ? new Vector2(Capsule.Room(Size.X, pad.X, grow), Capsule.Room(Size.Y, pad.Y, grow)) : Size - pad * 2; float k = K; RichLayout l;
                while (true) { l = new RichLayout(Text, Box, k, room.X); if (Box.Size * k <= 4 || l.Height <= room.Y + 1 && l.Widest <= room.X + 1) break; k *= 0.94f; }
                if (!shape) { l.Draw(this, pad + new Vector2(0, (room.Y - l.Height) / 2), room.X); return; } var words = new Vector2(Box.Hug ? l.Widest + 1 : room.X, l.Height); var body = Box.Hug ? new Vector2(Math.Min(Size.X, Capsule.Around(words.X, pad.X, grow)), Math.Min(Size.Y, Capsule.Around(words.Y, pad.Y, grow))) : Size;
                var at = new Vector2(!Box.Hug || Box.Align == AlertAlign.Left ? 0 : Box.Align == AlertAlign.Right ? Size.X - body.X : (Size.X - body.X) / 2, (Size.Y - body.Y) / 2); Cover(at, body); l.Draw(this, at + (body - words) / 2, words.X);
            }
            private void Cover(Vector2 at, Vector2 size) { if (Box.Capsule == Capsule.Own) { if (Own != null) DrawTextureRect(Own, new Rect2(at, size), false, new Color(1, 1, 1, Box.BackOpacity)); else DrawRect(new Rect2(at, size), new Color(1, 1, 1, .25f), false, 2); } else CapsuleArt.Draw(this, Box, at, size, Aim is { } a ? new((a.X - at.X) / K, (a.Y - at.Y) / K) : null, K); }
        }

        /// <summary>The frame around the selected part, above everything.</summary>
        private sealed partial class Overlay(Canvas c) : Control
        {
            public override void _Draw()
            {
                // Lines to align with: quarters and the middle. They exist only in this window, never in the alert itself.
                if (c._e._guides) foreach (float q in new[] { .25f, .5f, .75f }) { float x = MathF.Round(q * Size.X) + .5f, y = MathF.Round(q * Size.Y) + .5f; DrawLine(new(x, 0), new(x, Size.Y), new Color(0, 0, 0, .16f), 3); DrawLine(new(0, y), new(Size.X, y), new Color(0, 0, 0, .16f), 3); DrawLine(new(x, 0), new(x, Size.Y), new Color(1, 1, 1, .24f), 1); DrawLine(new(0, y), new(Size.X, y), new Color(1, 1, 1, .24f), 1); }
                if (c._guide.X >= 0) DrawLine(new(c._guide.X * Size.X, 0), new(c._guide.X * Size.X, Size.Y), Ui.Accent); if (c._guide.Y >= 0) DrawLine(new(0, c._guide.Y * Size.Y), new(Size.X, c._guide.Y * Size.Y), Ui.Accent);
                foreach (var p in Alert.Parts) if (p != c._e._part && c._parts[p].Visible) DrawRect(c.Place(c._e.A[p]), new Color(1, 1, 1, .28f), false, 1); var r = c.Place(c._e.B); DrawRect(r, Ui.Accent, false, 2); foreach (var k in c.Corners(r)) { DrawCircle(k, Handle * .72f, Ui.Bg); DrawCircle(k, Handle * .5f, Ui.Accent); }
            }
        }
    }
}
