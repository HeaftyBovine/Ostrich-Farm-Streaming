using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Events;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

/// <summary>What appears over the stream for each kind of event. Shows either the list of alerts or one alert, never both.</summary>
public sealed partial class OverlaysPage : Page
{
    public override string Title => "Overlays"; public override string About => "Alerts with sound, video, pictures and text";
    private static readonly (AlertKind Kind, string Name, string Amount, string Icon)[] Kinds = [(AlertKind.Follow, "Somebody follows", "", "heart"), (AlertKind.Subscription, "New subscription", "", "star"), (AlertKind.Resub, "Resub", "Months", "star"), (AlertKind.Gift, "Gifted subs", "Gifts", "gift"), (AlertKind.Cheer, "Bits", "Bits", "bits"), (AlertKind.Raid, "Raid", "Viewers", "people"), (AlertKind.Reward, "Channel point reward", "", "clock"), (AlertKind.FirstVisit, "First visit to the farm", "", "door"), (AlertKind.Ban, "UFO abduction", "", "ufo")];
    private static (AlertKind Kind, string Name, string Amount, string Icon) Of(Alert a) => Kinds.First(k => k.Kind == a.Kind);
    private AlertHost H => S.Alerts; private Alert? _open; private LayoutEditor? _editor; private Label _info = null!; private Control _list = null!, _edit = null!; private Action _fill = () => { };
    private Alert A => _open ?? H.Book.All.FirstOrDefault() ?? AlertBook.Fresh(AlertKind.Raid);
    private void Edit(Func<Alert, Alert> f) { if (_open is not { } a) return; var n = f(a); if (H.Book.Save(n) == null) _open = H.Book.Get(n.Id); }

    private void Try(Alert a) { if (!H.ObsConnected && !H.WindowConnected) { _info.Text = H.OpenWindow() ?? "The overlay window is opening. The test follows."; } else _info.Text = ""; H.Director.Test(a, AlertFacts.Sample(a, AlertForms.Tester)); }

    protected override void Build()
    {
        BuildHeader(); _info = Add(Ui.Note("")); OnLive(() => { if (H.WindowConnected && _info.Text.StartsWith("The overlay window is opening")) _info.Text = ""; _info.Visible = _info.Text != ""; });
        var list = Add(new VBoxContainer()); _list = list; Block(list, List); var edit = Add(new VBoxContainer { Visible = false }); _edit = edit; Block(edit, Editor);
        H.Book.Changed += _ => { if (_open != null) _open = H.Book.Get(_open.Id); CallDeferred(MethodName.Refill); }; OnRefresh(() => { _list.Visible = _open == null; _edit.Visible = Header!.Visible = _open != null; });
    }
    private void Refill() { _fill(); Refresh(); }
    /// <summary>Opens one alert, or the list with null.</summary>
    private void Open(string? id) { GetViewport().GuiReleaseFocus(); _open = id == null ? null : H.Book.Get(id); Refill(); ScrollVertical = 0; }

    /// <summary>Always in sight: which alert is being changed, and the way back.</summary>
    private void BuildHeader()
    {
        var box = new PanelContainer { Visible = false }; box.AddThemeStyleboxOverride("panel", Ui.Box(() => new Color(Ui.Accent, .17f), 7, 8, 7)); var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 6); box.AddChild(v); var h = new HBoxContainer(); v.AddChild(h); Header = box;
        h.AddChild(Ui.Button("All alerts", () => Open(null), "Back to the list", "back", "FlatButton")); h.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill }); h.AddChild(Ui.Button("Play", () => Try(A), "Play it now with an invented event", "play", "PrimaryButton")); h.AddChild(Ui.Button("Editor", OpenEditor, "Words, capsules, picture, sound, video and places", "layout"));
        var r = new HBoxContainer(); v.AddChild(r); var pic = new TextureRect { StretchMode = TextureRect.StretchModeEnum.KeepCentered, CustomMinimumSize = new Vector2(28, 0) }; Ui.Paint(() => pic.Modulate = Ui.Accent); r.AddChild(pic); var which = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false, TooltipText = "The alert you are changing. Choose another one here." }; which.AddThemeFontOverride("font", Ui.BoldFont); which.AddThemeFontSizeOverride("font_size", 18); r.AddChild(which);
        which.ItemSelected += i => Open(H.Book.All[(int)i].Id); var on = new CheckButton { TooltipText = "On or off" }; on.Toggled += x => Edit(a => a with { Enabled = x }); r.AddChild(on);
        OnRefresh(() => { pic.Texture = Icons.Get(Of(A).Icon, 22); on.SetPressedNoSignal(A.Enabled); if (which.GetPopup().Visible) return; which.Clear(); int at = 0; foreach (var a in H.Book.All) { if (a.Id == A.Id) at = which.ItemCount; which.AddItem(a.Name); } if (which.ItemCount > 0) which.Select(at); });
    }

    // ---- The list ----------------------------------------------------------------------------------

    private static string Contents(Alert a)
    {
        var l = new List<string>(); if (a.Sound != "") l.Add("sound"); if (a.Picture != "") l.Add("picture"); if (a.Media != "") l.Add("video"); if (a.Headline.Visible || a.Details.Visible || a.Message.Visible) l.Add("text"); if (a.Head.Visible) l.Add("talking ostrich"); return l.Count == 0 ? "empty" : string.Join(", ", l);
    }

    private void List()
    {
        var state = Add(Ui.Note("")); OnLive(() => state.Text = H.Problem != "" ? H.Problem : H.Director.Current is { } c ? $"On screen: {c.Alert.Name}{(H.Director.Waiting > 0 ? $", {H.Director.Waiting} waiting" : "")}" : !H.ObsConnected && !H.WindowConnected ? "Nothing shows alerts right now. Add the browser source to OBS, or open the overlay window." : H.ObsConnected ? "Ready. OBS is connected." : "Ready. The overlay window is open.");
        Primary("Set up in OBS", () => Panel.OpenPage("Twitch and OBS").OpenPart(StreamPage.SourcesPart));
        Section("Your alerts"); Note("Click an alert to say when it appears. Everything you see and hear is changed in its editor."); var list = Add(new VBoxContainer()); string shown = "";
        _fill = () =>
        {
            string sig = string.Join('|', H.Book.All.Select(a => a.Id + a.Name + a.Kind + a.Min + a.Enabled + a.OwnReward + Contents(a))); if (sig == shown) return; shown = sig; foreach (var c in list.GetChildren()) { list.RemoveChild(c); c.QueueFree(); }
            foreach (var a in H.Book.All)
            {
                string id = a.Id; var k = Of(a); var box = new PanelContainer { ThemeTypeVariation = "Well" }; list.AddChild(box); var rows = new VBoxContainer(); rows.AddThemeConstantOverride("separation", 2); box.AddChild(rows); var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", 2); rows.AddChild(h);
                // The whole row is the button; the labels on it let the mouse through.
                var go = Ui.Button("", () => Open(id), $"Change {a.Name}", null, "FlatButton"); go.SizeFlagsHorizontal = SizeFlags.ExpandFill; go.CustomMinimumSize = new Vector2(0, 46); h.AddChild(go); var inside = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }; inside.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 0); inside.OffsetLeft = 10; inside.AddThemeConstantOverride("separation", 12); go.AddChild(inside);
                var pic = new TextureRect { Texture = Icons.Get(k.Icon, 22), StretchMode = TextureRect.StretchModeEnum.KeepCentered, MouseFilter = MouseFilterEnum.Ignore, Modulate = a.Enabled ? Ui.Accent : Ui.Dim }; inside.AddChild(pic); var t = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center }; t.AddThemeConstantOverride("separation", -2); inside.AddChild(t);
                var name = Ui.Label(a.Name, a.Enabled ? null : Ui.Dim); name.AddThemeFontOverride("font", Ui.BoldFont); name.ClipText = true; t.AddChild(name); string when = (a.Included ? "" : (a.OwnReward != "" ? a.OwnReward : k.Name) + (a.Min > 1 && k.Amount != "" ? $", from {a.Min} {k.Amount.ToLowerInvariant()}" : "") + ": ") + Contents(a); var what = Ui.Label(a.Enabled ? char.ToUpper(when[0]) + when[1..] : "Off", Ui.Dim, 13); what.ClipText = true; t.AddChild(what);
                var on = new CheckButton { ButtonPressed = a.Enabled, TooltipText = "On or off" }; h.AddChild(on); on.Toggled += v => { if (H.Book.Get(id) is { } x) H.Book.Save(x with { Enabled = v }); };
                var tools = new HBoxContainer(); tools.AddThemeConstantOverride("separation", 4); rows.AddChild(tools); tools.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
                tools.AddChild(Ui.Button("", () => { if (H.Book.Get(id) is { } x) Try(x); }, "Play it now with an invented event", "play", "FlatButton")); tools.AddChild(Ui.Button("Editor", () => { Edited(id); }, $"Open {a.Name} in the editor", "layout")); if (!a.Included) tools.AddChild(Ui.Button("", () => Ask(id), $"Delete {a.Name}", "trash", "FlatButton"));
            }
        }; OnRefresh(() => _fill());
        var add = Buttons(("Add alert", () => { var a = AlertBook.Fresh(AlertKind.Raid) with { Id = "alert_" + Guid.NewGuid().ToString("N")[..10], Name = "New alert", Min = 50 }; H.Book.Save(a); Open(a.Id); }), ("Bring back originals", () => H.Book.AddMissingDefaults())); var back = add.GetChild<Control>(1); OnRefresh(() => back.Visible = H.Book.DefaultsMissing);
        Own();
        Section("All alerts"); Toggle("Show alerts", () => S.Settings.Current.Alerts.Enabled, v => S.Settings.Change(s => s.Alerts.Enabled = v)); Slider("Volume of all alerts", 0, 100, 1, () => S.Settings.Current.Alerts.Volume * 100, v => S.Settings.Change(s => s.Alerts.Volume = (float)v / 100), "%"); Number("Pause between alerts", 0, 60, 1, () => S.Settings.Current.Alerts.Pause, v => S.Settings.Change(s => s.Alerts.Pause = (float)v), "s"); Buttons(("Skip this one", () => H.Director.Skip()), ("Stop all", () => H.Director.Clear()));
        Bottom();
    }

    // ---- Rewards the streamer made on Twitch ---------------------------------------------------------

    private List<string> _titles = new(); public const string OwnSection = "Your own channel point redeems";
    private void Own()
    {
        Section(OwnSection); Note("Rewards you made on Twitch yourself. Add one, and Ostrich Farm counts it, lists it under Activity and gives it an alert. Nothing on your channel is changed.");
        var row = Add(new HBoxContainer()); var title = new LineEdit { PlaceholderText = "Name of the reward on Twitch", MaxLength = 45, SizeFlagsHorizontal = SizeFlags.ExpandFill }; row.AddChild(title); var say = Ui.Note(""); void Say(string t) { say.Text = t; say.Visible = t != ""; }
        void Take(string t) { if (S.Own.Add(t) is { } no) { Say(no); return; } Say(""); title.Text = ""; if (!H.Book.All.Any(a => OwnRedeems.Same(a.OwnReward, t))) H.Book.Save(AlertBook.Fresh(AlertKind.Reward) with { Name = t.Trim(), OwnReward = t.Trim() }); }
        row.AddChild(Ui.Button("Add", () => Take(title.Text), null, "plus", "PrimaryButton")); title.TextSubmitted += Take; Entry("Add your own channel point redeem", title);
        var found = Add(new VBoxContainer { Visible = false }); Button ask = null!; ask = Add(Ui.Button("Choose from my Twitch rewards", async () =>
        {
            ask.Disabled = true; Say("Asking Twitch."); try
            {
                using var stop = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(15)); var all = await S.Twitch.AskOwnRewards(stop.Token); if (!IsInstanceValid(this)) return; foreach (var c in found.GetChildren()) { found.RemoveChild(c); c.QueueFree(); } var free = all.Where(t => S.Own.Get(t) == null).ToList();
                Say(all.Count == 0 ? "There are no rewards on your channel except those of Ostrich Farm." : free.Count == 0 ? "All your rewards are in the list already." : "Click the ones to add."); foreach (var t in free) { Button b = null!; b = Ui.Button(t, () => { Take(t); b.Visible = false; }, null, "plus", "FlatButton"); b.Alignment = HorizontalAlignment.Left; b.ClipText = true; found.AddChild(b); } found.Visible = free.Count > 0;
            }
            catch (Exception e) when (e is Core.Twitch.TwitchException or System.Net.Http.HttpRequestException or System.Threading.Tasks.TaskCanceledException or System.Text.Json.JsonException) { if (IsInstanceValid(this)) Say(e is Core.Twitch.TwitchException ? e.Message : "Twitch could not be reached."); }
            finally { if (IsInstanceValid(this)) ask.Disabled = false; }
        }, "Needs the Twitch sign-in", "search")); Add(say); say.Visible = false; var list = Add(new VBoxContainer()); string shown = "?";
        void Fill()
        {
            string sig = string.Join('|', S.Own.All.Select(o => o.ToString())); if (sig == shown) return; shown = sig; foreach (var c in list.GetChildren()) { list.RemoveChild(c); c.QueueFree(); }
            foreach (var o in S.Own.All)
            {
                var box = new PanelContainer { ThemeTypeVariation = "Well" }; list.AddChild(box); var h = new HBoxContainer(); box.AddChild(h); var m = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; m.AddThemeConstantOverride("margin_left", 8); h.AddChild(m); var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", -2); m.AddChild(v); var n = Ui.Label(o.Title); n.AddThemeFontOverride("font", Ui.BoldFont); n.ClipText = true; v.AddChild(n);
                var count = Ui.Label(o.Count == 0 ? "Not redeemed yet" : $"{o.Count:N0} {(o.Count == 1 ? "time" : "times")}, last by {o.LastBy}{(o.LastAt is { } at ? $", {at.LocalDateTime:d MMM HH:mm}" : "")}", Ui.Dim, 13); count.ClipText = true; v.AddChild(count);
                h.AddChild(Ui.Button("Alert", () => { var a = H.Book.All.FirstOrDefault(x => OwnRedeems.Same(x.OwnReward, o.Title)); if (a == null) { H.Book.Save(AlertBook.Fresh(AlertKind.Reward) with { Name = o.Title, OwnReward = o.Title }); a = H.Book.All.FirstOrDefault(x => OwnRedeems.Same(x.OwnReward, o.Title)); } if (a != null) Open(a.Id); }, "Change what appears when it is redeemed")); h.AddChild(Ui.Button("", () => S.Own.Remove(o.Title), "Stop counting it. Its alert stays in the list above.", "trash", "FlatButton"));
            }
        }
        S.Own.Changed += _ => CallDeferred(MethodName.Refill); OnRefresh(Fill);
    }

    // ---- One alert ---------------------------------------------------------------------------------

    private void Editor()
    {
        LineEdit Line(string name, string hint, Func<string> get, Action<string> set, int max = 500) { var e = new LineEdit { PlaceholderText = hint, MaxLength = max, CustomMinimumSize = new Vector2(230, 0) }; Row(name, null, e); e.TextChanged += t => set(t); OnRefresh(() => { if (!e.HasFocus() && e.Text != get()) e.Text = get(); }); return e; }
        Section("When"); Line("Name", "", () => A.Name, t => { if (t.Trim() != "") Edit(a => a with { Name = t }); }, 60); Choice("Happens on", Kinds.Select(k => k.Name).ToArray(), () => Array.FindIndex(Kinds, k => k.Kind == A.Kind), i => Edit(a => a with { Kind = Kinds[i].Kind }));
        var min = Number("At least", 0, 1_000_000, 1, () => A.Min, v => Edit(a => a with { Min = (int)v })); min.TooltipText = "Of several alerts for one event, the one with the highest fitting number is used. Equal ones take turns by chance."; OnRefresh(() => { string u = Of(A).Amount; min.GetParent<Control>().Visible = u != ""; min.CustomMinimumSize = new Vector2(170, 0); min.Format = u == "" ? "" : "%s " + u.ToLowerInvariant(); });
        var reward = new OptionButton { CustomMinimumSize = new Vector2(200, 0), FitToLongestItem = false }; Row("Reward", null, reward); reward.ItemSelected += i => { int n = S.Rewards.All.Count; Edit(a => i == 0 ? a with { Reward = "", OwnReward = "" } : i <= n ? a with { Reward = S.Rewards.All[(int)i - 1].Id, OwnReward = "" } : a with { Reward = "", OwnReward = _titles[(int)i - n - 1] }); }; OnRefresh(() => { reward.GetParent<Control>().Visible = A.Kind == AlertKind.Reward; reward.Clear(); reward.AddItem("Every reward"); foreach (var r in S.Rewards.All) reward.AddItem(r.Title); _titles = S.Own.All.Select(o => o.Title).ToList(); if (A.OwnReward != "" && !_titles.Any(t => OwnRedeems.Same(t, A.OwnReward))) _titles.Add(A.OwnReward); foreach (var t in _titles) reward.AddItem("On Twitch: " + t);
            reward.Select(A.OwnReward != "" ? S.Rewards.All.Count + 1 + _titles.FindIndex(t => OwnRedeems.Same(t, A.OwnReward)) : Math.Max(0, S.Rewards.All.ToList().FindIndex(r => r.Id == A.Reward) + 1)); });

        Section("What it shows"); Primary("Open the editor", OpenEditor); Note("Words and their formatting, capsules, backdrop, picture, sound, video, the talking ostrich and all places are in the editor."); foreach (var (part, name) in new[] { ("headline", "Headline"), ("details", "Details"), ("message", "Message of the viewer"), ("frame", "Backdrop") }) Toggle(name, () => A[part].Visible, v => Edit(a => a.With(part, a[part] with { Visible = v })));
        Section("Talking ostrich"); Toggle("Show the chatter's ostrich", () => A.Head.Visible, v => Edit(a => a with { Head = a.Head with { Visible = v } }), "A close view of their ostrich in its own colors and cosmetics. Its beak only moves while the viewer's own message is shown."); Note("Also works for people who are not on the farm. Anonymous gifts have no ostrich.");
        Section("Timing"); var (stay, sync) = AlertForms.Duration(() => A, n => Edit(_ => n)); stay.CustomMinimumSize = new Vector2(190, 0); Row("Stays for", null, stay); OnRefresh(sync); var secs = Number("Exactly", 1, 600, 1, () => A.Seconds, v => Edit(a => a with { Seconds = (float)v }), "s"); var most = Number("At most", 1, 3600, 1, () => A.MaxSeconds, v => Edit(a => a with { MaxSeconds = (float)v }), "s"); OnRefresh(() => { secs.GetParent<Control>().Visible = A.Length == AlertLength.Seconds; most.GetParent<Control>().Visible = !secs.GetParent<Control>().Visible; });
        Choice("Entrance", ["None", "Fade in", "Slide in", "Pop", "Bounce"], () => (int)A.Entrance, i => Edit(a => a with { Entrance = (AlertEntrance)i }));
        var gone = Add(Ui.Button("Delete this alert", () => Ask(A.Id), null, "trash")); OnRefresh(() => gone.Visible = _open is { Included: false });
    }

    // ---- Deleting and editing ----------------------------------------------------------------------

    private ConfirmationDialog? _ask; private string _asked = "";
    private void Ask(string id)
    {
        if (H.Book.Get(id) is not { Included: false } a) return; _asked = id; if (_ask == null) { _ask = new ConfirmationDialog { Title = "Delete alert", OkButtonText = "Delete", CancelButtonText = "Keep" }; AddChild(_ask); _ask.Confirmed += () => { if (_open?.Id == _asked) Open(null); H.Book.Remove(_asked); }; }
        _ask.DialogText = $"Delete \"{a.Name}\"? This cannot be undone."; _ask.Theme = Panel.Theme; _ask.PopupCentered();
    }
    /// <summary>For the acceptance test: deletes without asking.</summary>
    public void Delete(string id) { if (_open?.Id == id) Open(null); H.Book.Remove(id); }

    private void OpenEditor() { if (_open != null) Edited(_open.Id); }
    private void Edited(string id)
    {
        if (_editor == null || !IsInstanceValid(_editor)) { _editor = new LayoutEditor(); Panel.AddChild(_editor); _editor.Setup(S); _editor.Switched += x => { if (_open != null) Open(x); }; } _editor.Edit(id);
    }
    /// <summary>For pictures and the acceptance test.</summary>
    public LayoutEditor Show(string? id, bool editor) { Open(id); if (editor) OpenEditor(); return _editor!; }

    // ---- The view for the lower edge ----------------------------------------------------------------

    public const string BottomSection = "Bottom overlay"; private TextureRect? _low;
    /// <summary>The small picture on this page is only drawn while it can be seen.</summary>
    public override void _Process(double delta) { base._Process(delta); S.Sources.Preview = IsVisibleInTree() && _low != null && _low.IsVisibleInTree() && GetWindow().Mode != Window.ModeEnum.Minimized; }
    public override void _ExitTree() { base._ExitTree(); S.Sources.Preview = false; }
    private void Bottom()
    {
        Section(BottomSection); var c = S.Settings.Current; Core.Config.OverlaySettings O() => S.Settings.Current.Overlay; Note("A picture of its own for the lower edge of your stream. The same ostriches, on a field as wide as the picture. Nothing here changes the farm.");
        _low = new TextureRect { Texture = S.Low.Picture.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Material = BroadcastOutput.SeeThroughView, CustomMinimumSize = new Vector2(0, 150) }; var frame = new PanelContainer(); frame.AddChild(_low); Add(frame);
        void Size(string name, float from, float to, Func<float> get, Action<Core.Config.OverlaySettings, float> set, string? about = null) => Slider(name, from, to, 5, () => get() * 100, v => S.Settings.Change(s => set(s.Overlay, (float)v / 100)), "%", about);
        Buttons([.. new[] { ("Micro", 0.2f), ("Small", 0.5f), ("Normal", 1f), ("Large", 1.6f) }.Select(p => (p.Item1, (Action)(() => S.Settings.Change(s => s.Overlay.Size = p.Item2))))]);
        Size("Ostrich size", 15, 300, () => O().Size, (o, v) => o.Size = v, "The field always fills the whole width. The smaller the ostriches, the more room they have to run."); Size("Size on the fence", 100, 600, () => O().StarSize, (o, v) => o.StarSize = v, "Compared with the others. Makes a very small one visible while it has the fence."); Size("Fence size", 25, 300, () => O().FenceSize, (o, v) => o.FenceSize = v, "Compared with the ostriches.");
        Toggle("Show names", () => O().Names, v => S.Settings.Change(s => s.Overlay.Names = v)); Size("Name size", 30, 300, () => O().NameSize, (o, v) => o.NameSize = v, "Compared with the names in the farm."); Toggle("Show speech bubbles", () => O().Bubbles, v => S.Settings.Change(s => s.Overlay.Bubbles = v)); Size("Bubble size", 30, 300, () => O().BubbleSize, (o, v) => o.BubbleSize = v); Size("Fence message size", 30, 300, () => O().FenceTextSize, (o, v) => o.FenceTextSize = v);
        Toggle("Front fence", () => O().Scenery == Core.Config.OverlayScenery.FrontFence, v => S.Settings.Change(s => s.Overlay.Scenery = v ? Core.Config.OverlayScenery.FrontFence : Core.Config.OverlayScenery.Nothing), "It always appears while somebody is standing on it."); Toggle("Shadows on the ground", () => O().Shadows, v => S.Settings.Change(s => s.Overlay.Shadows = v));
        Toggle("Show it in the broadcast window", () => O().Active, v => S.Settings.Change(s => s.Overlay.Active = v), "Instead of the farm. A browser source does not need this."); Buttons(("Set up in OBS", () => Panel.OpenPage("Twitch and OBS").OpenPart(StreamPage.SourcesPart)));
    }
    /// <summary>Opens the list at the bottom overlay.</summary>
    public void ShowBottom() { Open(null); if (Entries.FirstOrDefault(e => e.Section == BottomSection) is { } e) Find(e); }
}
