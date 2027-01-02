using System;
using System.Linq;
using Godot;
using OstrichFarm.Core.Twitch;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

/// <summary>Says whether the channel is live, in one word that can be read from across the room, with a button to look again.</summary>
public sealed partial class LiveBadge : HBoxContainer
{
    private static readonly Color Red = new("#e0322f"), Grey = new("#3b4345");
    private readonly StreamWatch _live; private readonly TwitchConnection _twitch; private readonly PanelContainer _pill = new(); private readonly StyleBoxFlat _box = new(); private readonly Label _word; private readonly Label? _side; private readonly Button _again; private double _in; private string _shown = "";

    public LiveBadge(StreamWatch live, TwitchConnection twitch)
    {
        (_live, _twitch) = (live, twitch); AddThemeConstantOverride("separation", 7); _box.SetCornerRadiusAll(5); _box.ContentMarginLeft = _box.ContentMarginRight = 9; _box.ContentMarginTop = _box.ContentMarginBottom = 2; _pill.AddThemeStyleboxOverride("panel", _box); _pill.SizeFlagsVertical = SizeFlags.ShrinkCenter; AddChild(_pill);
        _word = Ui.Label("", Colors.White, 13); _word.AddThemeFontOverride("font", Ui.BoldFont); _pill.AddChild(_word); _side = Ui.Label("", Ui.Dim, 13); _side.SizeFlagsHorizontal = SizeFlags.ExpandFill; _side.ClipText = true; AddChild(_side);
        _again = Ui.Button("", live.Refresh, "Ask Twitch again", "refresh", "FlatButton"); _again.SizeFlagsVertical = SizeFlags.ShrinkCenter; AddChild(_again); Fill();
    }

    public static string Word(StreamWatch w) => w.State switch { LiveState.Live => w.Confirming ? "Ending?" : "Live", LiveState.Offline => "Offline", LiveState.SignedOut => "Not signed in", _ => w.Problem != "" ? "Unknown" : "Checking" };
    /// <summary>When Twitch was last asked, and when it will be asked again.</summary>
    public static string Clock(StreamWatch w)
    {
        if (w.State == LiveState.SignedOut) return ""; if (w.Checking) return "Asking Twitch."; string next = w.NextIn >= 90 ? $"{w.NextIn / 60:0} min" : $"{Math.Ceiling(w.NextIn / 5) * 5:0} s"; string text = w.Confirming ? $"Twitch says the stream has ended. Looking again in {next}." : w.Problem != "" ? $"{w.Problem} Trying again in {next}." : $"Next check in {next}."; return w.Checked is { } at ? $"Checked at {at.ToLocalTime():HH:mm}. {text}" : text;
    }
    public static string Since(DateTimeOffset from) { var t = DateTimeOffset.UtcNow - from; return t.TotalMinutes < 1 ? "just now" : t.TotalHours < 1 ? $"{t.Minutes} min" : $"{(int)t.TotalHours} h {t.Minutes} min"; }

    private void Fill()
    {
        string word = Word(_live), side = _live is { State: LiveState.Live, Info.Started: { } s } ? $"{_twitch.Account?.Login} for {Since(s)}".Replace("for just now", "just now") : _live.State == LiveState.SignedOut ? "" : _twitch.Account?.Login ?? "", tip = Clock(_live); string all = word + side; _again.Disabled = _live.Checking || _live.State == LiveState.SignedOut; _pill.TooltipText = tip;
        if (all == _shown) return; _shown = all; _word.Text = word; _side!.Text = side; _box.BgColor = _live.State == LiveState.Live ? Red : Grey;
    }
    public override void _Process(double delta) { if ((_in -= delta) > 0) return; _in = 0.25; Fill(); }
}

/// <summary>
/// A barn wall in the red of the farm's own barn: planks, white boards along its right edge, and a door brace behind the button. Only
/// drawn again when its size changes.
/// </summary>
public sealed partial class BarnWall : Control
{
    public static readonly Color Red = new("#8e2f26"), Cream = new("#f6eddc"), Shade = new("#5e1d18"), Sun = new("#ffc24b"); private const float Trim = 26;
    public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; Resized += QueueRedraw; }
    public override void _Draw()
    {
        DrawRect(new(Vector2.Zero, Size), Red); float wide = 74; int n = (int)(Size.X / wide) + 1; for (int i = 0; i < n; i++) { if (i % 3 == 1) DrawRect(new(i * wide, 0, Math.Min(wide, Size.X - i * wide), Size.Y), new Color(Shade, 0.16f)); DrawRect(new(i * wide, 0, 3, Size.Y), new Color(Shade, 0.55f)); DrawRect(new(i * wide + 3, 0, 1.5f, Size.Y), new Color(Cream, 0.07f)); }
        // The boards along the edge of the opening, and their shadow on the wall.
        float x = Size.X - Trim; DrawRect(new(x - 7, 0, 7, Size.Y), new Color(Shade, 0.6f)); DrawRect(new(x, 0, Trim, Size.Y), Cream); DrawRect(new(x + Trim - 5, 0, 5, Size.Y), new Color("#d5c6ab")); foreach (float y in new[] { 0.06f, 0.5f, 0.94f }) foreach (float dx in new[] { 8f, 16f }) DrawCircle(new(x + dx - 1, Size.Y * y + (dx - 12)), 2.2f, new Color("#a89878"));
    }
}

/// <summary>The first thing on screen. It costs little: pictures with a few moving things between them, and the farm is only loaded when the streamer opens it.</summary>
public sealed partial class WelcomeScreen : Control
{
    private SettingsService _settings = null!; private TwitchConnection _twitch = null!; private StreamWatch _live = null!; private Label _note = null!, _state = null!, _about = null!, _clock = null!, _hint = null!, _word = null!, _codeText = null!; private Button _open = null!, _sign = null!, _again = null!; private Control _code = null!, _row = null!; private readonly StyleBoxFlat _pill = new(); private double _in; private string? _device; private bool _busy;

    private static StyleBoxFlat Flat(Color c, int x, int y, int round = 6) { var b = new StyleBoxFlat { BgColor = c, ContentMarginLeft = x, ContentMarginRight = x, ContentMarginTop = y, ContentMarginBottom = y }; b.SetCornerRadiusAll(round); return b; }
    /// <summary>Buttons in the colors of the wall instead of those of the control window.</summary>
    private static Button Knob(string text, Action act, Color back, Color ink, int size, int y, string? icon = null)
    {
        var b = Ui.Button(text, act, null, icon); foreach (var (k, c) in new[] { ("normal", back), ("hover", back.Lightened(0.14f)), ("pressed", back.Darkened(0.12f)), ("disabled", back.Darkened(0.25f)) }) b.AddThemeStyleboxOverride(k, Flat(c, 18, y)); var focus = Flat(Colors.Transparent, 18, y); focus.DrawCenter = false; focus.SetBorderWidthAll(3); focus.BorderColor = Colors.White; focus.SetExpandMarginAll(4); focus.SetCornerRadiusAll(9); b.AddThemeStyleboxOverride("focus", focus);
        foreach (var k in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color", "font_hover_pressed_color", "font_disabled_color", "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_focus_color" }) b.AddThemeColorOverride(k, ink); b.AddThemeFontOverride("font", Ui.BoldFont); b.AddThemeFontSizeOverride("font_size", size); return b;
    }
    private static Label Words(int size, Color c, bool bold = false) { var l = Ui.Note(""); l.AddThemeColorOverride("font_color", c); l.AddThemeFontSizeOverride("font_size", size); if (bold) l.AddThemeFontOverride("font", Ui.BoldFont); l.Visible = false; return l; }

    public void Setup(SettingsService settings, TwitchConnection twitch, StreamWatch live, Core.App.UpdateCheck updates, Action open)
    {
        (_settings, _twitch, _live) = (settings, twitch, live); Name = "WelcomeScreen"; Ui.SetAccent(new Color("#f0b44c")); Theme = Ui.CreateTheme(); SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); Color cream = BarnWall.Cream, soft = new Color("#ecd2bd");
        var view = new WelcomeFarm(); AddChild(view); view.Setup(() => settings.Current.Look.Motion); var wall = new BarnWall(); AddChild(wall);
        var inner = new MarginContainer(); inner.AddThemeConstantOverride("margin_top", 40); inner.AddThemeConstantOverride("margin_bottom", 26); inner.AddThemeConstantOverride("margin_left", 58); inner.AddThemeConstantOverride("margin_right", 74); wall.AddChild(inner); inner.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); var col = new VBoxContainer(); col.AddThemeConstantOverride("separation", 10); inner.AddChild(col); void Gap(int h) => col.AddChild(new Control { CustomMinimumSize = new Vector2(0, h) }); void Push(float part) => col.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsStretchRatio = part });
        Push(1); var sign = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin }; var board = Flat(new Color("#ece4d4"), 28, 4, 4); board.ContentMarginTop = 20; board.SetBorderWidthAll(5); board.BorderColor = Colors.White; board.ShadowColor = new Color(BarnWall.Shade, 0.75f); board.ShadowSize = 3; board.ShadowOffset = new Vector2(3, 7); sign.AddThemeStyleboxOverride("panel", board); col.AddChild(sign);
        var title = Ui.Label("OSTRICH FARM", new Color("#7a2a20"), 64); title.AddThemeFontOverride("font", Fonts.Get("luckiest-guy")); sign.AddChild(title); Gap(18); _board = sign;
        _note = Words(17, cream); col.AddChild(_note);
        var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 14); _row = row; col.AddChild(row); var tag = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter }; _pill.SetCornerRadiusAll(5); _pill.ContentMarginLeft = _pill.ContentMarginRight = 14; _pill.ContentMarginTop = _pill.ContentMarginBottom = 3; tag.AddThemeStyleboxOverride("panel", _pill); row.AddChild(tag); _word = Ui.Label("", Colors.White, 21); _word.AddThemeFontOverride("font", Ui.BoldFont); tag.AddChild(_word);
        _state = Ui.Label("", cream, 21); _state.SizeFlagsHorizontal = SizeFlags.ExpandFill; _state.ClipText = true; row.AddChild(_state); _again = Knob("", live.Refresh, BarnWall.Shade, cream, 16, 7, "refresh"); _again.TooltipText = "Ask Twitch again"; row.AddChild(_again);
        _about = Words(18, cream, true); col.AddChild(_about); _clock = Words(15, soft); col.AddChild(_clock);
        _sign = Knob("Sign in with Twitch", () => { _device = null; twitch.Start(fresh: true, connect: false); }, BarnWall.Shade, cream, 18, 11, "chat"); col.AddChild(_sign); var code = new VBoxContainer(); code.AddThemeConstantOverride("separation", 4); _code = code; col.AddChild(code); code.AddChild(Ui.Label("Approve this code on Twitch", cream, 17)); var both = new HBoxContainer(); both.AddThemeConstantOverride("separation", 18); code.AddChild(both); _codeText = Ui.Heading("", 38); _codeText.AddThemeColorOverride("font_color", BarnWall.Sun); both.AddChild(_codeText); var stop = Knob("Cancel", () => twitch.Stop(), BarnWall.Shade, cream, 16, 7); stop.SizeFlagsVertical = SizeFlags.ShrinkCenter; both.AddChild(stop);
        Gap(8); _open = Knob("Open the Farm", open, BarnWall.Sun, new Color("#3a1410"), 26, 17); col.AddChild(_open); _hint = Words(15, soft); col.AddChild(_hint);
        Gap(6); col.AddChild(new UpdateBar(updates, settings, true)); Push(1.4f);
        var foot = new HFlowContainer(); foot.AddThemeConstantOverride("h_separation", 18); col.AddChild(foot); foot.AddChild(Ui.Label($"Version {Release.Version}, made by TooManyHooks", soft, 13)); void Link(string text, Action act) { var l = new LinkButton { Text = text, Underline = LinkButton.UnderlineMode.Always, FocusMode = FocusModeEnum.All }; l.AddThemeFontSizeOverride("font_size", 13); foreach (var k in new[] { "font_color", "font_focus_color", "font_pressed_color" }) l.AddThemeColorOverride(k, cream); l.AddThemeColorOverride("font_hover_color", BarnWall.Sun); l.Pressed += act; foot.AddChild(l); } Link("Update log", ShowLog); Link("Report a problem or suggest something", ShowFeedback);
        // The wall keeps its width while there is room; the picture gets the rest.
        void Place() { float w = Size.X < 900 ? Size.X : Math.Clamp(Size.X * 0.42f, 560, 760); wall.Position = Vector2.Zero; wall.Size = new Vector2(w, Size.Y); view.Visible = w < Size.X; view.Position = new Vector2(w, 0); view.Size = new Vector2(Math.Max(1, Size.X - w), Size.Y); } Resized += Place; Place(); Fill(); _open.GrabFocus(); Swing();
    }

    private Control _board = null!;
    /// <summary>The sign swings a little when the page appears, as if somebody had just hung it up.</summary>
    public async void Swing()
    {
        if (!_settings.Current.Look.Motion || DisplayServer.GetName() == "headless") return; for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); _board.PivotOffset = new Vector2(_board.Size.X / 2, 6); _board.RotationDegrees = -3.2f; CreateTween().SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out).TweenProperty(_board, "rotation", 0f, 1.6);
    }

    public void ShowLog() => Sheet.Show(this, "Update log", new LogView()); public void ShowFeedback() => Sheet.Show(this, "Report or suggest", new FeedbackForm(FeedbackForm.Basics));

    /// <summary>Shown while the farm is being loaded.</summary>
    public void Busy(string what) { _busy = true; _open.Disabled = true; _open.Text = what; _note.Visible = false; }
    /// <summary>Back again, with the reason.</summary>
    public void Done(string why, bool bad) { _busy = false; _open.Disabled = false; _open.Text = "Open the Farm"; _note.Text = why; _note.Visible = why != ""; _note.AddThemeColorOverride("font_color", bad ? BarnWall.Sun : BarnWall.Cream); _in = 0; }

    private static void Set(Label l, string text) { if (l.Text != text) l.Text = text; l.Visible = text != ""; }
    private void Fill()
    {
        bool id = _settings.Current.Twitch.ClientId.Trim() != "", waiting = _twitch.State == TwitchState.WaitingForApproval, inside = _live.State != LiveState.SignedOut, on = _live.State == LiveState.Live; var i = _live.Info;
        _row.Visible = inside; string word = LiveBadge.Word(_live), side = (_twitch.Account?.Login ?? "") + (on && i?.Started is { } s ? LiveBadge.Since(s) is "just now" ? ", just now" : $" for {LiveBadge.Since(s)}" : ""); if (_word.Text != word) { _word.Text = word; _word.AddThemeColorOverride("font_color", on ? new Color("#c81e1e") : BarnWall.Cream); _pill.BgColor = on ? Colors.White : BarnWall.Shade; } if (_state.Text != side) _state.Text = side; _again.Disabled = _live.Checking;
        Set(_about, on && i != null ? string.Join(". ", new[] { i.Title, i.Game == "" ? "" : "Playing " + i.Game, i.Viewers > 0 ? $"{i.Viewers} watching" : "" }.Where(x => x != "")) : ""); Set(_clock, inside ? LiveBadge.Clock(_live) : _twitch.Problem);
        _sign.Visible = id && !inside && !waiting; _code.Visible = waiting && _twitch.Code != null; if (_twitch.Code is { } c) { if (_codeText.Text != c.UserCode) _codeText.Text = c.UserCode; if (waiting && c.Device != _device) { _device = c.Device; StreamPage.OpenTwitch(c.Address); } }
        Set(_hint, _busy ? "This takes a few seconds." : !id ? "Twitch is not set up yet. Open the farm and go to \"Twitch and OBS\", where three steps explain it." : !inside ? "Without signing in, no chat arrives. You can still open the farm and use test viewers." : on ? _settings.Current.Session.CloseWhenOffline ? "Your farm follows this stream's chat. It closes by itself when the stream ends." : "Your farm follows this stream's chat." : "You can open it before you go live. Everybody from before the stream goes home when it starts.");
    }
    public override void _Process(double delta) { if ((_in -= delta) > 0) return; _in = 0.25; Fill(); }
}
