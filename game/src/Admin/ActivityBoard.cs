using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

public enum ActivityKind { Arrivals, Departures, Chat, Subs, Raids, Points, Bans, Behavior, Worlds, Problems, Events }

/// <summary>Everything that happens, in columns the streamer names, fills and removes.</summary>
public sealed partial class ActivityBoard : VBoxContainer
{
    private const int Keep = 600, MaxColumns = 6;
    public static readonly (ActivityKind Kind, string Name)[] Kinds = [(ActivityKind.Chat, "Chat messages"), (ActivityKind.Subs, "Subs, resubs and gifts"), (ActivityKind.Events, "Follows, bits and other events"), (ActivityKind.Points, "Channel points"), (ActivityKind.Raids, "Raids"), (ActivityKind.Bans, "Bans and abductions"), (ActivityKind.Arrivals, "Arrivals"), (ActivityKind.Departures, "Departures"), (ActivityKind.Behavior, "What ostriches do"), (ActivityKind.Worlds, "Worlds"), (ActivityKind.Problems, "Problems")];
    private sealed record Entry(string Time, ActivityKind Kind, string Who, string Text, int Tone);
    private sealed class Column { public required ActivityColumn Config; public required RichTextLabel Feed; public required Button Filter; public required Control Root; public int Shown; }

    private readonly List<Entry> _all = new(); private int _dropped; private readonly List<Column> _columns = new(); private readonly HBoxContainer _row = new() { SizeFlagsVertical = SizeFlags.ExpandFill }; private Services _s = null!; private string _find = ""; private Button _add = null!; private double _tick; private bool _dirty;

    public void Setup(Services s)
    {
        _s = s; AddThemeConstantOverride("separation", 6); var top = new HBoxContainer(); AddChild(top); var title = Ui.Heading("Activity", 18); title.SizeFlagsHorizontal = SizeFlags.ExpandFill; top.AddChild(title);
        var find = new LineEdit { PlaceholderText = "Name or word", TooltipText = "Shows only lines with this name or word", CustomMinimumSize = new Vector2(170, 0), ClearButtonEnabled = true }; Ui.Paint(() => find.RightIcon = Icons.Get("search", 15, Ui.Dim)); top.AddChild(find); find.TextChanged += t => { _find = t.Trim(); foreach (var c in _columns) Reset(c); };
        _add = Ui.Button("Add column", () => s.Settings.Change(x => x.Activity.Columns.Add(new ActivityColumn { Name = "New column" })), null, "plus"); top.AddChild(_add); var slide = new ScrollContainer { VerticalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill }; AddChild(slide); slide.AddChild(_row); _row.SizeFlagsHorizontal = SizeFlags.ExpandFill; _row.AddThemeConstantOverride("separation", 8);
        s.Settings.Changed += Sync; Sync();
        _made = [Ui.Text, Ui.Dim, Ui.Good, Ui.Bad]; var good = Ui.Good; var gold = new Color("#ffd166"); var bad = Ui.Bad; var dim = Ui.Dim; var b = s.Bus;
        b.Subscribe<ViewerChatted>(e => Log(ActivityKind.Chat, e.Viewer.DisplayName, SpeechText.Clean(e.Text, 300, s.Settings.Current.Events.Blocked), Ui.Text));
        b.Subscribe<OstrichSpawned>(e => Log(ActivityKind.Arrivals, e.DisplayName, e.IsNew ? "arrived for the first time" : "is back", good)); b.Subscribe<SpawnDeferred>(e => Log(ActivityKind.Arrivals, e.DisplayName, $"is waiting to enter ({e.Reason})", dim));
        b.Subscribe<OstrichLeft>(e => Log(ActivityKind.Departures, e.DisplayName, $"is leaving ({e.Reason})", dim)); b.Subscribe<CelebrationOnStage>(e => Log(ActivityKind.Subs, e.DisplayName, e.Title + (e.Message == "" ? "" : $" \"{e.Message}\""), gold));
        b.Subscribe<RaidStarted>(e => Log(ActivityKind.Raids, e.RaiderName, $"raids with {e.Viewers} viewers{(e.PlateName == "" ? "" : ": " + e.PlateName)}", gold)); b.Subscribe<RewardResolved>(e => Log(ActivityKind.Points, "", e.Message + (e.Accepted ? "" : " (refund)"), e.Accepted ? gold : bad));
        b.Subscribe<ViewerBanned>(e => Log(ActivityKind.Bans, e.Viewer.DisplayName, e.Permanent ? "was banned" : "was timed out", bad)); b.Subscribe<ViewerUnbanned>(e => Log(ActivityKind.Bans, e.Viewer.DisplayName, "may come back", good)); b.Subscribe<OstrichAbducted>(e => Log(ActivityKind.Bans, e.DisplayName, "is being abducted by a UFO", bad));
        b.Subscribe<WorldChanged>(e => Log(ActivityKind.Worlds, "", e.Name + (e.Reason == "" ? "" : $" ({e.Reason})"), null)); b.Subscribe<NavigationRecovered>(e => Log(ActivityKind.Problems, e.DisplayName, $"was stuck: {e.Method}", bad));
        b.Subscribe<BehaviorChanged>(e => { if (e.BehaviorId is "dance" or "chase" or "dust_bathe" or "visit" or "kick" or "sprint" or "lurk" or "fence_show" or "roof_show") Log(ActivityKind.Behavior, e.DisplayName, e.BehaviorId.Replace('_', ' '), dim); });
        b.Subscribe<CommandDone>(e => Log(ActivityKind.Points, "", $"Command. {SpeechText.Clean(e.Text, 200, "")}", e.Ok ? gold : bad));
        b.Subscribe<OstrichShoved>(e => Log(ActivityKind.Behavior, e.ByName, $"shoves {e.Name} aside", dim));
        b.Subscribe<FriendshipGrew>(e => Log(ActivityKind.Events, e.NameA, $"and {(e.NameB == "" ? "somebody" : e.NameB)} are now: {e.Level}", gold));
        b.Subscribe<RoofReached>(e => Log(ActivityKind.Points, e.DisplayName, "stands on the barn", gold)); b.Subscribe<SessionReset>(e => Log(ActivityKind.Departures, "", $"New session. {e.Left} went home.", gold)); b.Subscribe<OtherRewardRedeemed>(e => Log(ActivityKind.Points, e.Viewer.DisplayName, $"redeemed {SpeechText.Clean(e.Title, 60, "")}" + (e.Input == "" ? "" : $": {SpeechText.Clean(e.Input, 200, s.Settings.Current.Events.Blocked)}"), gold));
        string Said(string t) => t.Trim() == "" ? "" : $": {SpeechText.Clean(t, 200, s.Settings.Current.Events.Blocked)}";
        b.Subscribe<FollowReceived>(e => Log(ActivityKind.Events, e.Viewer.DisplayName, "follows", gold)); b.Subscribe<CheerReceived>(e => Log(ActivityKind.Events, e.Viewer.DisplayName, $"cheers {AlertFacts.Count(e.Bits, "bit", "bits")}{Said(e.Message)}", gold));
        // Subs with a turn on the fence are listed when they get there. This is the moment they happen.
        b.Subscribe<SubscriptionReceived>(e => { if (e.Origin != EventOrigin.Administrator) Log(ActivityKind.Events, e.Viewer.UserId == "" ? "Somebody" : e.Viewer.DisplayName, CelebrationDirector.Title(e).TrimEnd('!'), gold); }); b.Subscribe<AnonymousGift>(e => Log(ActivityKind.Events, "Somebody", $"gifts {AlertFacts.Count(e.Count, "sub", "subs")}", gold));
        b.Subscribe<StreamChanged>(e => Log(ActivityKind.Events, "", e.Live ? "Your stream has started." : "Your stream has ended.", good)); b.Subscribe<CelebrationStarted>(e => Log(ActivityKind.Events, s.Simulation.Get(e.ViewerId)?.Profile.DisplayName ?? "Somebody", "is on the way to the fence", dim)); b.Subscribe<CelebrationEnded>(e => Log(ActivityKind.Events, s.Simulation.Get(e.ViewerId)?.Profile.DisplayName ?? "Somebody", "has left the fence", dim));
        s.Alerts.Director.Started += p => { if (!p.Held) Log(ActivityKind.Events, "", $"Alert shown: {p.Alert.Name}{(p.Facts.Viewer is { } v ? $", for {v.DisplayName}" : "")}", dim); }; s.Alerts.Director.Skipped += t => Log(ActivityKind.Events, "", $"Alert not shown. {t}", bad);
        s.Yard.Yard.Broke += o => Log(ActivityKind.Behavior, "", o.Type == "fence" ? $"{s.Yard.VehicleName} broke a fence" : $"{s.Yard.VehicleName} knocked something over", dim);
        s.Yard.Yard.Bumped += (id, _) => { if (s.Simulation.Get(id) is { } o) Log(ActivityKind.Behavior, o.Profile.DisplayName, "was bumped", dim); };
        GameLog.Added += e => { if (e.Level != LogLevel.Info) _problems.Enqueue($"{e.Source}: {e.Message}"); };
        Log(ActivityKind.Worlds, "", "Arrivals, subs, raids and everything else appear here.", dim);
    }
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _problems = new();

    /// <summary>For the acceptance test.</summary>
    public bool Lists(ActivityKind kind, string who, string text) => _all.Any(e => e.Kind == kind && e.Who == who && e.Text.Contains(text));
    public void Log(ActivityKind kind, string who, string text, Color? color)
    {
        _all.Add(new Entry(DateTime.Now.ToString("HH:mm"), kind, who, text, Tone(color))); if (_all.Count > Keep) { _all.RemoveAt(0); _dropped++; } _dirty = true;
    }

    /// <summary>Rebuilds only when columns were added or removed. Renaming one must not take the cursor away.</summary>
    private void Sync()
    {
        var want = _s.Settings.Current.Activity.Columns; if (want.Count == 0) { want.Add(new ActivityColumn()); }
        if (want.Count == _columns.Count && want.Zip(_columns, (a, c) => ReferenceEquals(a, c.Config)).All(x => x)) return;
        foreach (var c in _columns) { _row.RemoveChild(c.Root); c.Root.QueueFree(); } _columns.Clear(); foreach (var a in want) _columns.Add(Make(a)); _add.Disabled = want.Count >= MaxColumns; _dirty = true;
    }

    private Column Make(ActivityColumn a)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(165, 0) }; box.AddThemeConstantOverride("separation", 3); _row.AddChild(box); var head = new HBoxContainer(); head.AddThemeConstantOverride("separation", 2); box.AddChild(head);
        var grip = new TextureRect { Texture = Icons.Get("grip", 20), StretchMode = TextureRect.StretchModeEnum.KeepCentered, CustomMinimumSize = new Vector2(20, 0), MouseFilter = MouseFilterEnum.Stop, MouseDefaultCursorShape = CursorShape.Drag, TooltipText = "Drag to move this column", Modulate = Ui.Dim }; head.AddChild(grip); grip.GuiInput += e => Drag(e, box, grip);
        var name = new LineEdit { Text = a.Name, MaxLength = 30, SizeFlagsHorizontal = SizeFlags.ExpandFill, Flat = true, TooltipText = "Click to rename", CustomMinimumSize = new Vector2(50, 0) }; name.AddThemeFontOverride("font", Ui.BoldFont); head.AddChild(name); name.TextChanged += t => _s.Settings.Change(_ => a.Name = t);
        var filter = Ui.Button("", () => { }, "Choose what this column shows", "filter", "FlatButton"); head.AddChild(filter);
        var close = Ui.Button("", () => { if (_s.Settings.Current.Activity.Columns.Count > 1) _s.Settings.Change(x => x.Activity.Columns.Remove(a)); }, "Delete this column", "close", "FlatButton"); head.AddChild(close); close.Visible = _s.Settings.Current.Activity.Columns.Count > 1;
        var feed = new RichTextLabel { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, ScrollFollowing = true, SelectionEnabled = true, CustomMinimumSize = new Vector2(80, 80) }; feed.AddThemeFontSizeOverride("normal_font_size", 14); feed.AddThemeConstantOverride("line_separation", 3); box.AddChild(feed);
        var c = new Column { Config = a, Feed = feed, Filter = filter, Root = box };
        var menu = new PopupMenu { HideOnCheckableItemSelection = false }; filter.AddChild(menu); menu.AddCheckItem("Everything", 0); for (int i = 0; i < Kinds.Length; i++) menu.AddCheckItem(Kinds[i].Name, i + 1);
        void Marks() { menu.SetItemChecked(0, a.Kinds.Count == 0); for (int i = 0; i < Kinds.Length; i++) menu.SetItemChecked(i + 1, a.Kinds.Count == 0 || a.Kinds.Contains(Kinds[i].Kind.ToString())); filter.ThemeTypeVariation = a.Kinds.Count == 0 ? "FlatButton" : "NavButtonOn"; }
        filter.Pressed += () => { Marks(); menu.Popup(new Rect2I((Vector2I)(filter.GetScreenPosition() + new Vector2(0, filter.Size.Y)), Vector2I.Zero)); };
        menu.IdPressed += id =>
        {
            _s.Settings.Change(_ =>
            {
                if (id == 0) a.Kinds.Clear();
                else { string k = Kinds[id - 1].Kind.ToString(); if (a.Kinds.Count == 0) a.Kinds.Add(k); else if (!a.Kinds.Remove(k)) a.Kinds.Add(k); if (a.Kinds.Count == Kinds.Length) a.Kinds.Clear(); }
                // A new column takes the name of the first thing it shows.
                if (a.Name is "New column" or "" && id > 0) { a.Name = Kinds[id - 1].Name; name.Text = a.Name; }
            }); Marks(); Reset(c);
        };
        Marks(); return c;
    }

    /// <summary>The column follows the pointer: as soon as it passes the middle of a neighbour, the two change places. The order is saved on release.</summary>
    private void Drag(InputEvent e, Control box, Control grip)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b)
        {
            if (_columns.Count < 2) return; _dragged = b.Pressed ? box : null; foreach (var c in _columns) c.Root.Modulate = b.Pressed && c.Root != box ? new Color(1, 1, 1, .45f) : Colors.White; grip.Modulate = b.Pressed ? Ui.Accent : Ui.Dim; grip.AcceptEvent();
            if (!b.Pressed) { var order = _columns.Select(c => c.Config).ToList(); if (!order.SequenceEqual(_s.Settings.Current.Activity.Columns)) _s.Settings.Change(s => s.Activity.Columns = order); }
        }
        else if (e is InputEventMouseMotion m && _dragged == box)
        {
            // Positions come from equal shares of the row, so a column that has just been moved does not jump back while the row is laid out anew.
            int at = _columns.FindIndex(c => c.Root == box), to = Math.Clamp((int)((m.GlobalPosition.X - _row.GlobalPosition.X) / Math.Max(1, _row.Size.X) * _columns.Count), 0, _columns.Count - 1); if (to == at) return;
            var moved = _columns[at]; _columns.RemoveAt(at); _columns.Insert(to, moved); _row.MoveChild(box, to); grip.AcceptEvent();
        }
    }
    private Control? _dragged;

    // Which role a colour has, so that the list follows a change of theme. The colours from Setup are still those of the theme at that time.
    private Color[] _made = []; private int Tone(Color? c) { if (c is not { } x) return 5; int i = Array.IndexOf(_made, x); return i >= 0 ? i : x == Ui.Text ? 0 : x == Ui.Dim ? 1 : x == Ui.Good ? 2 : x == Ui.Bad ? 3 : 4; }
    /// <summary>Writes everything again in the colours of the theme.</summary>
    public void Repaint() { foreach (var c in _columns) Reset(c); _dirty = true; }
    private static void Reset(Column c) { c.Feed.Clear(); c.Shown = 0; }
    private bool Fits(Entry e, ActivityColumn a) => (a.Kinds.Count == 0 || a.Kinds.Contains(e.Kind.ToString())) && (_find == "" || e.Who.Contains(_find, StringComparison.OrdinalIgnoreCase) || e.Text.Contains(_find, StringComparison.OrdinalIgnoreCase));

    public override void _Process(double delta)
    {
        if ((_tick -= delta) > 0) return; _tick = 0.2; while (_problems.TryDequeue(out var p)) Log(ActivityKind.Problems, "", p, Ui.Bad);
        if (GetWindow().Mode == Window.ModeEnum.Minimized) return; if (!_dirty && _columns.All(c => c.Shown >= _all.Count + _dropped)) return; _dirty = false;
        foreach (var c in _columns)
        {
            // Far behind, or too long: write it again instead of letting it grow.
            if (c.Feed.GetParagraphCount() > Keep * 2) Reset(c);
            for (int i = Math.Max(0, c.Shown - _dropped); i < _all.Count; i++)
            {
                var e = _all[i]; if (!Fits(e, c.Config)) continue; var f = c.Feed; var col = e.Tone switch { 0 => Ui.Text, 1 => Ui.Dim, 2 => Ui.Good, 3 => Ui.Bad, 4 => Ui.Skin.Fit(new Color("#ffd166")), _ => Ui.Accent };
                // Names and messages are untrusted text: AddText shows them literally and never reads them as markup.
                f.PushColor(new Color(Ui.Dim, .7f)); f.AddText(e.Time + "  "); f.Pop(); if (e.Who != "") { f.PushColor(e.Kind == ActivityKind.Chat ? Ui.Accent : col); f.PushFont(Ui.BoldFont); f.AddText(e.Who + (e.Kind == ActivityKind.Chat ? ": " : " ")); f.Pop(); f.Pop(); } f.PushColor(col); f.AddText(e.Text); f.Pop(); f.Newline();
            }
            c.Shown = _all.Count + _dropped;
        }
    }
}
