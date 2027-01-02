using System;
using System.Linq;
using Godot;
using OstrichFarm.Core.App;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

/// <summary>Something larger over the window it belongs to, closed with Escape, the cross, or a click beside it.</summary>
public sealed partial class Sheet : ColorRect
{
    private static Sheet? _open;
    public static void Show(Control over, string title, Control content)
    {
        if (_open != null && IsInstanceValid(_open)) _open.QueueFree(); var s = _open = new Sheet { Color = new Color(0, 0, 0, 0.62f), Theme = over.Theme, ZIndex = 50 }; over.AddChild(s); s.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); s.Build(title, content);
    }
    private void Build(string title, Control content)
    {
        var mid = new CenterContainer { MouseFilter = MouseFilterEnum.Pass }; mid.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); AddChild(mid); var box = new PanelContainer(); var look = new StyleBoxFlat { BgColor = new Color("#22292a"), ContentMarginLeft = 26, ContentMarginRight = 26, ContentMarginTop = 20, ContentMarginBottom = 24 }; look.SetCornerRadiusAll(10); box.AddThemeStyleboxOverride("panel", look); mid.AddChild(box);
        var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 12); box.AddChild(v); var head = new HBoxContainer(); v.AddChild(head); var h = Ui.Heading(title, 26); h.SizeFlagsHorizontal = SizeFlags.ExpandFill; head.AddChild(h); var close = Ui.Button("", Close, "Close", "close", "FlatButton"); head.AddChild(close); v.AddChild(content); content.SizeFlagsVertical = SizeFlags.ExpandFill;
        void Fit() => v.CustomMinimumSize = new Vector2(Math.Min(720, Size.X - 100), Math.Min(content is LogView ? 640 : 0, Size.Y - 110)); Resized += Fit; Fit(); GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) Close(); }; close.GrabFocus();
    }
    private void Close() { _open = null; QueueFree(); }
    public override void _Input(InputEvent e) { if (e is InputEventKey { Pressed: true, Keycode: Key.Escape }) { GetViewport().SetInputAsHandled(); Close(); } }
}

/// <summary>What changed in each version. It comes with the app, so it can be read without the internet.</summary>
public sealed partial class LogView : VBoxContainer
{
    public LogView()
    {
        using var f = FileAccess.Open("res://config/changelog.md", FileAccess.ModeFlags.Read); var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill }; AddChild(scroll); var m = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; m.AddThemeConstantOverride("margin_right", 16); scroll.AddChild(m); var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 6); m.AddChild(v);
        foreach (var x in LogVersion.Read(f?.GetAsText() ?? ""))
        {
            if (v.GetChildCount() > 0) v.AddChild(new Control { CustomMinimumSize = new Vector2(0, 14) }); v.AddChild(Ui.Heading(x.Title, 20)); string group = "";
            foreach (var (g, text) in x.Points) { if (g != group) { group = g; var t = Ui.Label(g, Ui.Accent); t.AddThemeFontOverride("font", Ui.BoldFont); v.AddChild(t); } var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", 9); v.AddChild(h); var dot = Ui.Label("\u2022", Ui.Dim); dot.SizeFlagsVertical = SizeFlags.ShrinkBegin; h.AddChild(dot); var l = Ui.Note(text); l.AddThemeColorOverride("font_color", Ui.Text); l.SizeFlagsHorizontal = SizeFlags.ExpandFill; h.AddChild(l); }
        }
        if (Release.Info.Page != "") { var web = Ui.Button("All versions on GitHub", () => Release.Browse(Release.Info.Page + "/releases"), "Opens your browser", "globe"); web.SizeFlagsHorizontal = SizeFlags.ShrinkBegin; AddChild(web); }
    }
}

/// <summary>
/// Appears when there is a newer version, and asks. It only downloads after a click on Download, and only installs after another one.
/// </summary>
public sealed partial class UpdateBar : PanelContainer
{
    private readonly UpdateCheck _u; private readonly SettingsService _set; private readonly bool _wide; private readonly Label _title, _text; private readonly ProgressBar _bar = new() { ShowPercentage = false, CustomMinimumSize = new Vector2(0, 8) }; private readonly Button _go, _later, _skip, _news; private double _in; private string _shown = ""; private bool _hidden;

    /// <param name="wide">With the update log and Skip beside the main button.</param>
    public UpdateBar(UpdateCheck updates, SettingsService set, bool wide)
    {
        (_u, _set, _wide) = (updates, set, wide); var look = new StyleBoxFlat { BgColor = new Color("#2f4a3a"), ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 9, ContentMarginBottom = 11 }; look.SetCornerRadiusAll(7); AddThemeStyleboxOverride("panel", look); var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 6); AddChild(v);
        _title = Ui.Label("", Colors.White); _title.AddThemeFontOverride("font", Ui.BoldFont); _title.AutowrapMode = TextServer.AutowrapMode.WordSmart; v.AddChild(_title); _text = Ui.Note(""); _text.AddThemeColorOverride("font_color", new Color("#d5e4d8")); v.AddChild(_text); v.AddChild(_bar);
        var row = new HFlowContainer(); row.AddThemeConstantOverride("h_separation", 6); row.AddThemeConstantOverride("v_separation", 6); v.AddChild(row); _go = Ui.Button("", Go, null, null, "PrimaryButton"); row.AddChild(_go); _news = Ui.Button("What's new", () => { if (_u.Offer is { } o) Release.Browse(o.Page); }, "Opens your browser"); row.AddChild(_news);
        _later = Ui.Button("Later", () => { if (_u.State == UpdateState.Downloading) _u.Cancel(); else _hidden = true; _in = 0; }); row.AddChild(_later); _skip = Ui.Button("Skip this version", () => { if (_u.Offer is { } o) _set.Change(s => s.Updates.Skip = o.Version.ToString()); _in = 0; }, "You will be asked again for the next one", null, "FlatButton"); row.AddChild(_skip); Fill();
    }
    private void Go()
    {
        if (_u.State == UpdateState.Available) { if (Release.Installed && _u.Offer!.File != "") _u.Download(); else Release.Browse(_u.Offer!.Page); } else if (_u.State == UpdateState.Ready) { if (Main.Instance?.Install(_u.Path) is { } wrong) _text.Text = wrong; } _in = 0;
    }
    /// <summary>The state in one sentence, for the settings page.</summary>
    public static string Says(UpdateCheck u) => u.Problem != "" ? u.Problem : u.State switch { UpdateState.Off => "This copy does not know where updates come from.", UpdateState.Checking => "Asking GitHub.", UpdateState.Current => $"This is the newest version. Checked at {u.Checked?.ToLocalTime():HH:mm}.", UpdateState.Idle => "Not checked yet.", _ => "" };
    private void Fill()
    {
        Visible = _u.Prompt && !(_hidden && _u.State == UpdateState.Available); if (!Visible || _u.Offer is not { } o) return; _bar.Visible = _u.State == UpdateState.Downloading; _bar.Value = _u.Progress * 100; bool own = Release.Installed && o.File != ""; string now = $"{_u.State}{o.Version}{_u.Problem}"; if (now == _shown) return; _shown = now; bool offer = _u.State == UpdateState.Available;
        _title.Text = _u.State switch { UpdateState.Downloading => $"Downloading version {o.Version}", UpdateState.Ready => $"Version {o.Version} is ready", _ => $"Version {o.Version} is available" }; _text.Text = _u.Problem != "" ? _u.Problem : _u.State switch { UpdateState.Ready => "Installing closes Ostrich Farm for a moment. Everything you have set up stays.", UpdateState.Downloading => "", _ => own ? $"You have {_u.Current}. The download is {o.Size / 1048576.0:0} MB." : $"You have {_u.Current}." }; _text.Visible = _text.Text != "";
        _go.Visible = _u.State != UpdateState.Downloading; _go.Text = _u.State == UpdateState.Ready ? "Install now" : own ? "Download" : "Open download page"; _news.Visible = offer && own && _wide; _skip.Visible = offer; _later.Visible = _u.State != UpdateState.Ready || !_wide; _later.Text = _u.State == UpdateState.Downloading ? "Cancel" : "Later"; if (_u.State == UpdateState.Ready) _later.Visible = false;
    }
    public override void _Process(double delta) { if ((_in -= delta) > 0) return; _in = 0.25; Fill(); }
}

/// <summary>Writes a report or suggestion and opens it in the developer's form. The person sees all of it and sends it themselves.</summary>
public sealed partial class FeedbackForm : VBoxContainer
{
    /// <param name="details">What helps to find a mistake. Never anything about viewers or accounts.</param>
    public FeedbackForm(Func<string> details)
    {
        AddThemeConstantOverride("separation", 10); bool form = Release.Info.FeedbackForm != ""; var kinds = new HBoxContainer(); kinds.AddThemeConstantOverride("separation", 18); AddChild(kinds); var group = new ButtonGroup(); var bad = new CheckBox { Text = "Something is wrong", ButtonGroup = group, ButtonPressed = true }; var idea = new CheckBox { Text = "I have a suggestion", ButtonGroup = group }; kinds.AddChild(bad); kinds.AddChild(idea);
        var text = new TextEdit { CustomMinimumSize = new Vector2(0, 150), WrapMode = TextEdit.LineWrappingMode.Boundary, PlaceholderText = "What did you do, what happened, and what did you expect?" }; AddChild(text); idea.Toggled += on => text.PlaceholderText = on ? "What would you like, and what would it be good for?" : "What did you do, what happened, and what did you expect?";
        var with = new CheckButton { Text = "Add technical details", ButtonPressed = true }; AddChild(with); var box = new TextEdit { Editable = false, CustomMinimumSize = new Vector2(0, 120), WrapMode = TextEdit.LineWrappingMode.Boundary, Text = details() }; box.AddThemeFontSizeOverride("font_size", 13); box.AddThemeColorOverride("font_readonly_color", new Color("#b9c1bd")); AddChild(box); with.Toggled += on => box.Visible = on; VisibilityChanged += () => { if (IsVisibleInTree()) box.Text = details(); };
        AddChild(Ui.Note("That is everything that is added: no names, chat or accounts.")); var row = new HFlowContainer(); row.AddThemeConstantOverride("h_separation", 8); AddChild(row); var said = Ui.Note(""); AddChild(said); string All() => Feedback.Text(bad.ButtonPressed, text.Text, with.ButtonPressed ? box.Text : "");
        bool Empty() { if (text.Text.Trim() != "") return false; said.Text = "Write a few words first."; text.GrabFocus(); return true; }
        if (form) row.AddChild(Ui.Button("Continue in the browser", () => { if (Empty()) return; var (url, whole) = Feedback.Link(Release.Info.FeedbackForm, bad.ButtonPressed, text.Text, with.ButtonPressed ? box.Text : ""); if (!Release.Info.Fills) { DisplayServer.ClipboardSet(All()); Release.Browse(Release.Info.FeedbackForm); said.Text = "Your text has been copied and the form is open in your browser. Paste it there with Ctrl+V and press Submit."; return; } if (!whole) DisplayServer.ClipboardSet(All()); Release.Browse(url); said.Text = "The form is open in your browser. Press Submit there to send it." + (whole ? "" : " It was too long for the link, so the complete text has been copied. You can paste it there."); }, null, "globe", "PrimaryButton"));
        row.AddChild(Ui.Button("Copy", () => { if (Empty()) return; DisplayServer.ClipboardSet(All()); said.Text = "Copied. You can paste it into a message to the developer."; }, "Copies everything as text")); if (!form) said.Text = "The form of the developer is not connected in this version. Copy the text and send it to TooManyHooks.";
    }

    /// <summary>For the welcome screen, where there is no farm to measure.</summary>
    public static string Basics() => $"Ostrich Farm {Release.Version}{(Release.Exported ? "" : " (source)")}\n{OS.GetDistributionName()} {OS.GetVersion()}\n{OS.GetProcessorName()}, {System.Environment.ProcessorCount} threads\n{RenderingServer.GetVideoAdapterName()}\n";
}

/// <summary>The way to the developer.</summary>
public sealed partial class FeedbackPage : Page
{
    public override string Title => "Feedback"; public override string About => "Report a problem or suggest something";
    protected override void Build()
    {
        Section("Report or suggest"); Note("This goes to TooManyHooks, who makes Ostrich Farm. The app itself sends nothing."); Entry("Report a problem or suggest something", Add(new FeedbackForm(Details)));
    }
    private string Details() { var c = S.Settings.Current; return FeedbackForm.Basics() + $"World {S.Worlds.Current.Id}, look {c.Graphics.OstrichStyle}, filter {c.Graphics.Filter}, picture {c.Broadcast.Width} x {c.Broadcast.Height}\nOstriches {S.Simulation.Flock.Count}, {Engine.GetFramesPerSecond():0} fps, Twitch {S.Twitch.State}\n" + string.Join(", ", GameLog.Snapshot().Where(l => l.Level == LogLevel.Error).GroupBy(l => l.Source).Select(g => $"{g.Count()} errors in {g.Key}")); }
}
