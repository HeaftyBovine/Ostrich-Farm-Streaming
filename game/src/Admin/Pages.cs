using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Game.Ostriches;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Model;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

public sealed partial class DashboardPage : Page
{
    public override string Title => "Dashboard"; public override string About => "Your farm at a glance"; protected override List<string>? Order { get => S.Settings.Current.Layout.Dashboard; set => S.Settings.Change(s => s.Layout.Dashboard = value ?? new()); }
    protected override void Build()
    {
        var grid = Add(new GridContainer { Columns = 2 }); grid.AddThemeConstantOverride("h_separation", 8); grid.AddThemeConstantOverride("v_separation", 8);
        void Tile(string icon, string label, Func<string> get)
        {
            var box = new PanelContainer { ThemeTypeVariation = "Well", SizeFlagsHorizontal = SizeFlags.ExpandFill }; var m = new MarginContainer(); foreach (var x in new[] { "left", "right", "top", "bottom" }) m.AddThemeConstantOverride("margin_" + x, 8); box.AddChild(m);
            var h = new HBoxContainer(); m.AddChild(h); var pic = new TextureRect { Texture = Icons.Get(icon, 22), StretchMode = TextureRect.StretchModeEnum.KeepCentered }; Ui.Paint(() => pic.Modulate = Ui.Accent); h.AddChild(pic);
            var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", -2); h.AddChild(v); var big = Ui.Heading("", 21); v.AddChild(big); v.AddChild(Ui.Label(label, Ui.Dim, 13)); grid.AddChild(box); OnLive(() => big.Text = get());
        }
        Tile("bird", "in the farm", () => $"{S.Simulation.Flock.Count} of {S.Settings.Current.Population.MaxActive}"); Tile("clock", "waiting to enter", () => $"{S.Simulation.WaitingCount}");
        Tile("people", "known viewers", () => $"{Math.Max(S.Database.ViewerCount(), S.Simulation.Flock.Count)}"); Tile("gauge", "frames per second", () => $"{Engine.GetFramesPerSecond():0}");
        Section("Stream"); Add(new LiveBadge(S.Live, S.Twitch)); var clock = Add(Ui.Note("")); OnLive(() => { clock.Text = LiveBadge.Clock(S.Live); clock.Visible = clock.Text != ""; });
        Buttons(("Reset session", () => { S.Actions.Reset(); S.Celebrations.Cancel(); S.Roof.Reset(); S.Lurk.Reset(); S.Chat.Clear(); S.Session.Reset(); }), ("Close the farm", () => Callable.From(() => App.CloseFarm("You closed the farm.")).CallDeferred())); Note("Reset session sends everyone home until they chat again. Close the farm also returns to the welcome screen. Nothing they own is lost.");
        Section("Ready to stream?"); var ready = Add(Ui.Note("")); OnLive(() => ready.Text = Missing()); Buttons(("Twitch", () => Panel.OpenPage("Twitch and OBS").OpenPart(StreamPage.TwitchPart)), ("Channel points", () => Panel.OpenPage("Redeems")), ("Overlays", () => Panel.OpenPage("Twitch and OBS").OpenPart(StreamPage.SourcesPart)));
        Section("Quick actions");
        Buttons(("Everyone dance", () => All("dance")), ("Everyone rest", () => All("rest")));
        Buttons(("Resume normal behavior", () => { foreach (var o in S.Simulation.Flock) o.Behavior.Clear(o.Body, S.Simulation); }));
        Section("Population");
        Number("Maximum in the farm", 1, 300, 1, () => S.Settings.Current.Population.MaxActive, v => S.Settings.Change(s => s.Population.MaxActive = (int)v));
        Core.Config.PopulationPolicy[] order = [Core.Config.PopulationPolicy.SleepersThenLeastActive, Core.Config.PopulationPolicy.SleepersThenQueue, Core.Config.PopulationPolicy.ReplaceLeastActive, Core.Config.PopulationPolicy.Queue]; Choice("When the farm is full", ["Sleepers, then least active", "Sleepers, then wait", "Replace least active", "Wait in line"], () => Math.Max(0, Array.IndexOf(order, S.Settings.Current.Population.WhenFull)), v => S.Settings.Change(s => s.Population.WhenFull = order[v])); Note("With sleepers first, one of them goes home before anyone else has to go or wait. Sleepers are those in bed in the barn, through !lurk or for being inactive. Anyone else is safe for a minute after chatting.");
        Number("Send to bed after inactivity", 0, 1440, 5, () => S.Settings.Current.Population.BedMinutes, v => S.Settings.Change(s => s.Population.BedMinutes = (float)v), "min");
        Number("Send home after inactivity", 0, 1440, 5, () => S.Settings.Current.Population.InactiveMinutes, v => S.Settings.Change(s => s.Population.InactiveMinutes = (float)v), "min"); Note("0 means never. Both count from the last message, so bed should come before home. The next message wakes a sleeper. Nothing is ever deleted when an ostrich goes home.");
        Section("Nameplates");
        Toggle("Names above the ostriches", () => S.Settings.Current.Nameplates.Visible, v => S.Settings.Change(s => s.Nameplates.Visible = v));
        Toggle("Show plates", () => S.Settings.Current.Nameplates.ShowPlates, v => S.Settings.Change(s => s.Nameplates.ShowPlates = v)); Toggle("Show line under the name", () => S.Settings.Current.Nameplates.ShowCaptions, v => S.Settings.Change(s => s.Nameplates.ShowCaptions = v));
        Slider("Text size", 16, 80, 1, () => S.Settings.Current.Nameplates.FontSize, v => S.Settings.Change(s => s.Nameplates.FontSize = (int)v));
        Slider("Show names", 0, 100, 1, () => S.Settings.Current.Nameplates.Range * 100, v => S.Settings.Change(s => s.Nameplates.Range = (float)v / 100), "", "From only the ostrich on the fence, over the front of the farm, to every single one.", text: v => v <= 0 ? "On the fence" : v >= 100 ? "Everybody" : $"{v:0}%");
        var cover = Add(new VBoxContainer()); var outside = BeginGroup(cover); Toggle("Hide names when something is in front", () => S.Settings.Current.Nameplates.HideCovered, v => S.Settings.Change(s => s.Nameplates.HideCovered = v), "On: a name disappears behind a building, and when another name is in front of it. Off: names are seen through everything, and move up when they would cover each other."); EndGroup(outside); OnRefresh(() => cover.Visible = S.Settings.Current.Nameplates.Range < 1);
        var far = Add(Ui.Note("")); OnRefresh(() => far.Text = S.Settings.Current.Nameplates.Range switch { <= 0 => "Only the ostrich on the fence has a name.", >= 1 => "Every name in the picture is shown, also through walls. Names that would cover each other move up.", _ => "The nearest ones. In a crowd, names that would cover another one are left out." });
        Toggle("Plate for first-time chatters", () => S.Settings.Current.Nameplates.FirstTimePlates, v => S.Settings.Change(s => s.Nameplates.FirstTimePlates = v)); Note("First time means first time in Ostrich Farm. On your first streams with it that is everyone, so you may want to switch this on later.");
        Section("Right now");
        Value("World", () => S.Worlds.Current.Name); Value("Chosen by", () => S.Worlds.ActiveProgram is { } p ? p : S.Worlds.By != "" ? S.Worlds.By.Replace(" redeemed it", "") : "you");
        Value("Time of day", () => { if (S.Scene.Light.Fixed) return "set by the world"; float h = S.Scene.Light.Hour; return $"{(int)h:00}:{(int)(h % 1 * 60):00}"; });
        Value("On the barn", () => S.Roof.Holder is { } h && S.Simulation.Get(h) is { } king ? king.Profile.DisplayName + (S.Roof.OnTop ? "" : ", on the way up") + (S.Roof.Line.Count > 0 ? $", {S.Roof.Line.Count} waiting" : "") : "nobody"); Value("In bed", () => $"{S.Simulation.Flock.Count(o => o.InBed)}"); Value("Resting", () => $"{S.Simulation.Flock.Count(o => o.Behavior.Current is { Phase: BehaviorPhase.Performing, Definition.Resting: true })}");
        Section("In OBS"); Value("Farm", () => Uses(Core.Alerts.AlertServer.Farm)); Value("Bottom overlay", () => Uses(Core.Alerts.AlertServer.Bottom)); Value("Overlays", () => S.Alerts.ObsConnected ? "connected" : "not connected");
    }
    /// <summary>What still stands between the streamer and a working evening, in plain words.</summary>
    private string Missing()
    {
        var t = S.Twitch; var l = new List<string>(); if (S.Settings.Current.Twitch.ClientId.Trim() == "") l.Add("Twitch is not set up."); else if (!t.Login.HasToken) l.Add("You are not signed in with Twitch."); else if (t.State != Core.Twitch.TwitchState.Live) l.Add(t.Problem != "" ? t.Problem : "Twitch is not connected."); else foreach (var p in t.Parts.Where(p => p.Problem != "")) l.Add($"{p.Name}: {p.Problem}");
        if (!S.Settings.Current.Twitch.ManageRewards) l.Add("The farm's channel point rewards are not on your channel. Switch on \"Keep these rewards on my channel\" under Redeems."); if (!S.Settings.Current.Alerts.Enabled) l.Add("Alerts are switched off."); else if (!(S.Alerts.Server?.Screens.Count > 0)) l.Add("Alerts have nowhere to appear. Open the overlay window, or add the Overlays source in OBS."); return l.Count == 0 ? "Everything is connected." : string.Join("\n", l.Select(x => "\u2022 " + x));
    }
    private string Uses(string view) => S.Sources.Watched(view) ? "connected" : "not connected";
    private void All(string id)
    {
        // A short random delay per bird keeps a group action from looking mechanical.
        foreach (var o in S.Simulation.Flock.ToList()) GetTree().CreateTimer(GD.RandRange(0, 1.2)).Timeout += () => S.Simulation.RequestBehavior(o.Id, new BehaviorRequest(id, BehaviorPriority.Administrative, "administrator"));
    }
}

public sealed partial class OstrichesPage : Page
{
    public override string Title => "Ostriches"; public override string About => "Everybody who chats, one by one";
    private ItemList _list = null!;
    private string _signature = "", _search = "";
    private bool _everyone;
    private string? _id;
    private double _nextQuery;
    private int _wardrobeShown = -1;

    /// <summary>The ostrich while it is in the farm, and the profile whether it is or not.</summary>
    private Core.Simulation.Ostrich? Bird => _id != null ? S.Simulation.Get(_id) : null;
    private OstrichProfile? Who => Bird?.Profile ?? (_id != null ? S.Database.Find(_id) : null);

    protected override void Build()
    {
        var top = Add(new HBoxContainer()); var find = new LineEdit { PlaceholderText = "Find a chatter", SizeFlagsHorizontal = SizeFlags.ExpandFill, ClearButtonEnabled = true }; top.AddChild(find); find.TextChanged += t => { _search = t.Trim(); _nextQuery = 0; SyncList(); };
        var scope = new OptionButton(); scope.AddItem("In the farm"); scope.AddItem("Everyone"); top.AddChild(scope); scope.ItemSelected += i => { _everyone = i == 1; _nextQuery = 0; SyncList(); };
        _list = Add(new ItemList { CustomMinimumSize = new Vector2(0, 150), AllowReselect = true });
        _list.ItemSelected += i => Choose(_list.GetItemMetadata((int)i).AsString());
        S.Flock.SelectionChanged += () => { if (S.Flock.SelectedId is { } id && id != _id) { _id = id; Refresh(); } };
        OnLive(SyncList);
        var name = Add(Ui.Heading("", 19)); name.ClipText = true;
        void Name() => name.Text = Who is { } w ? w.DisplayName + (Bird == null ? "  (not in the farm)" : "") : "Choose a chatter";
        OnRefresh(Name); OnLive(Name);
        // Without a chatter only the general settings make sense.
        Parts(_ => Who != null, ("Now", BuildNow), ("Look", BuildLook), ("Cosmetics", BuildCosmetics), ("Stats", BuildStats), ("Friends", BuildFriends));
    }

    private void Choose(string id) { _id = id; S.Flock.Select(S.Simulation.Get(id) != null ? id : null); Refresh(); }

    /// <summary>What you have told an ostrich to do that does not end by itself, or null.</summary>
    public static string? KeptBy(Services s, string id)
    {
        if (s.Simulation.Get(id) is not { } b) return null; if (s.Celebrations.Shows.Any(x => x.Open && x.Event.Viewer.UserId == id)) return "on the fence";
        if (b.Behavior.HeldId is { } h) return Pretty(h).ToLowerInvariant(); if (s.Roof.Holder == id && s.Settings.Current.Roof.Stay != RoofStay.ForTime) return "on the barn"; return b.InBed && b.Behavior.Current?.Reason == PutToBed ? "in bed" : null;
    }
    private const string PutToBed = "put to bed by you";
    /// <summary>Ends whatever it was told to do, and lets it live its own life.</summary>
    public static void Free(Services s, string id) { s.Roof.Drop(id); if (s.Simulation.Get(id) is { } b) b.Behavior.Clear(b.Body, s.Simulation); s.Celebrations.Drop(id); }

    private void BuildFriends()
    {
        Section("Friends"); var box = Add(new VBoxContainer()); string sig = "?"; var none = Add(Ui.Note(""));
        void Fill()
        {
            var all = _id == null ? [] : S.Social.Of(_id).Take(12).ToList(); string now = _id + string.Join('|', all.Select(r => r.A + r.B + r.Points)); if (now == sig) return; sig = now; foreach (var c in box.GetChildren()) { box.RemoveChild(c); c.QueueFree(); }
            none.Text = all.Count == 0 ? "No friends yet. Chatters become friends by writing to each other with an @." : "Points grow each time they write to each other with an @. Answers count double. Friends look for each other's company, closer ones more often.";
            foreach (var r in all)
            {
                string other = r.Other(_id!), name = S.Simulation.Get(other)?.Profile.DisplayName ?? S.Database.Find(other)?.DisplayName ?? "Somebody"; var level = S.Social.LevelOf(r.Points); var next = S.Social.After(r.Points);
                var row = new HBoxContainer(); box.AddChild(row); var who = Ui.Button(name, () => { if (S.Simulation.Get(other) != null) S.Flock.Select(other); else { _id = other; Refresh(); } }, "Show this ostrich", null, "FlatButton"); who.Alignment = HorizontalAlignment.Left; who.ClipText = true; who.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(who);
                var bar = new ProgressBar { MinValue = level?.Points ?? 0, MaxValue = next?.Points ?? r.Points, Value = r.Points, ShowPercentage = false, CustomMinimumSize = new Vector2(44, 8), SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = next == null ? $"{r.Points} points. This is the closest they can be." : $"{r.Points} points. {next.Name} at {next.Points}." }; row.AddChild(bar);
                var l = Ui.Label(level?.Name ?? "Strangers", Ui.Dim, 14); l.CustomMinimumSize = new Vector2(96, 0); row.AddChild(l);
                row.AddChild(Ui.Button("", () => { S.Social.Set(_id!, other, next?.Points ?? r.Points); Fill(); }, next == null ? "They are as close as can be" : $"Make them {next.Name}", "plus", "FlatButton")); row.AddChild(Ui.Button("", () => { S.Social.Set(_id!, other, 0); Fill(); }, "Forget this friendship", "close", "FlatButton"));
            }
        }
        OnRefresh(Fill); OnLive(Fill); Buttons(("How often friends meet", () => Panel.OpenPage("Events").OpenPart(ShowsPage.SocialPart)));
    }

    private void BuildNow()
    {
        Section("Behavior");
        Value("Doing", () => Bird?.Behavior.Current is { } c ? $"{Pretty(c.Definition.Id)} ({c.Phase.ToString().ToLowerInvariant()})" : Bird is { } x ? x.Carried ? "In your hand" : "Nothing" : "Not in the farm");
        Value("Reason", () => Bird?.Behavior.HeldId is { } h ? $"you chose: {Pretty(h)}" : Bird?.Behavior.Current?.Reason ?? "");
        var pick = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill }; var ids = S.Behaviors.Behaviors.Where(b => b.Id is not ("enter" or "leave" or "fence_show" or "roof_show" or "lurk" or "chatty" or "meet" or "with_friend")).Select(b => b.Id).ToList(); foreach (var id in ids) pick.AddItem(Pretty(id));
        var row = new HBoxContainer(); row.AddChild(pick);
        row.AddChild(Ui.Button("Do it", () => { if (Bird is { } b && !S.Simulation.RequestBehavior(b.Id, new BehaviorRequest(ids[pick.Selected], BehaviorPriority.Administrative, "administrator") { Hold = true })) GameLog.Warn("Control", $"{b.Profile.DisplayName} cannot do that right now."); })); Add(row);
        Note("It keeps doing this until you click Free or it goes home for being inactive. A turn on the fence only interrupts it.");
        var loose = new HFlowContainer(); var free = Ui.Button("Free", () => { if (Bird is { } b) { Free(S, b.Id); Refresh(); } }, "Ends what you told it to do"); loose.AddChild(free); loose.AddChild(Ui.Button("Unstick", () => With(b => S.Simulation.Unstick(b.Id)))); Add(loose); var glow = Glow.On_(free); var kept = Add(Ui.Note(""));
        void Kept() { string? k = Bird is { } b ? KeptBy(S, b.Id) : null; glow.On = k != null; kept.Visible = k != null; kept.Text = k != null ? $"Stays {(k.StartsWith("on ") || k.StartsWith("in ") ? k : $"busy ({k})")} until you click Free." : ""; } OnLive(Kept); OnRefresh(Kept);
        Buttons(("Send to Fence", () => { if (Who is { } w) S.Celebrations.BringToFront(new Core.Events.ViewerRef(w.ViewerId, w.DisplayName)); }), ("Put to bed", () => With(b => { Free(S, b.Id); S.Lurk.PutToBed(b.Id, PutToBed); })));
        Buttons(("Climb the barn", () => { if (Who is { } w && S.Roof.Enqueue(new Core.Events.ViewerRef(w.ViewerId, w.DisplayName)) is { } no) GameLog.Warn("Control", $"{w.DisplayName}: {no}."); }), ("Send home", () => With(b => S.Simulation.SendHome(b.Id, "sent home by the administrator"))));
        Note("Send to Fence puts this ostrich at the front of the line for the fence, even if it is not in the farm. Somebody you sent there makes way at once; a subscriber finishes first. It stays until you click Free, until somebody else is waiting, or for the usual time if you choose so under Events, Fence. Put to bed does the same as !lurk: it lies down in the barn until its viewer writes again.");
        Section("Needs right now");
        foreach (var n in ValueSet<Need>.All) Slider(n.ToString(), 0, 100, 1, () => (Bird?.Needs[n] ?? 0) * 100, v => With(b => b.Needs[n] = (float)v / 100), "%", live: true);
        Note("Needs change by themselves all the time and only last while the ostrich is in the farm.");
    }

    private void BuildLook()
    {
        Section("Colours");
        var palettes = S.Profiles.PaletteIds; Choice("Palette", palettes.Select(Pretty).Append("own colors").ToArray(), () => palettes.ToList().IndexOf(Who?.Appearance.PaletteId ?? "") is >= 0 and var at ? at : palettes.Count, i => { if (i < palettes.Count) Look(a => S.Profiles.WithPalette(a, palettes[i]), true); });
        void Part(string label, Func<Appearance, string> get, Func<Appearance, string, Appearance> set) => Color(label, () => new Color(Who is { } w ? get(w.Appearance) : "#808080"), c => Look(a => set(a, "#" + c.ToHtml(false))));
        Part("Feathers", a => a.Feather, (a, c) => a with { Feather = c }); Part("Plumes", a => a.Plume, (a, c) => a with { Plume = c }); Part("Neck", a => a.Neck, (a, c) => a with { Neck = c }); Part("Legs", a => a.Legs, (a, c) => a with { Legs = c }); Part("Beak", a => a.Beak, (a, c) => a with { Beak = c });
        Section("Shape");
        Slider("Size", 70, 140, 1, () => (Who?.Appearance.BodyScale ?? 1) * 100, v => Look(a => a with { BodyScale = (float)v / 100 }), "%");
        Slider("Height", 80, 120, 1, () => (Who?.Appearance.HeightScale ?? 1) * 100, v => Look(a => a with { HeightScale = (float)v / 100 }), "%");
        Slider("Feather contrast", 0, 100, 1, () => (Who?.Appearance.FeatherVariation ?? 0) * 100, v => Look(a => a with { FeatherVariation = (float)v / 100 }), "%");
        Buttons(("Random look", () => Look(a => S.Profiles.CreateAppearance(new Rng((ulong)DateTime.Now.Ticks)) with { EntrySound = a.EntrySound }, true)), ("Original look", () => Look(a => S.Profiles.Create(_id!, "", DateTimeOffset.UtcNow).Appearance with { EntrySound = a.EntrySound }, true)));
    }

    private void BuildCosmetics()
    {
        Section("Wearing");
        foreach (var slot in Enum.GetValues<CosmeticSlot>())
        {
            var items = S.Cosmetics.Catalog.In(slot).OrderBy(i => i.Name).ToList(); var h = Add(new HBoxContainer()); var l = Ui.Label(slot.ToString()); l.CustomMinimumSize = new Vector2(64, 0); h.AddChild(l);
            var pick = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false }; h.AddChild(pick);
            var take = Ui.Button("Take away", () => { if (Who is { } w && w.Wardrobe.In(slot) is { } worn) { S.Cosmetics.Revoke(w, worn); Refresh(); } }, "Removes the item from this chatter's collection. They would have to unlock it again."); h.AddChild(take);
            pick.ItemSelected += i => { if (Who is { } w) { S.Cosmetics.Set(w, slot, i == 0 ? null : items[(int)i - 1].Id); Refresh(); } };
            OnRefresh(() =>
            {
                var w = Who?.Wardrobe; pick.Clear(); pick.AddItem("Nothing"); int sel = 0;
                for (int i = 0; i < items.Count; i++) { pick.AddItem(items[i].Name + (w?.Owns(items[i].Id) == true ? "  (unlocked)" : "")); if (w?.In(slot) == items[i].Id) sel = i + 1; }
                pick.Select(sel); pick.Disabled = Who == null; take.Disabled = sel == 0;
            });
        }
        var plates = S.Nameplates.Catalog.Plates; var ph = Add(new HBoxContainer()); var pl = Ui.Label("Name"); pl.CustomMinimumSize = new Vector2(64, 0); ph.AddChild(pl);
        var plate = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false }; ph.AddChild(plate);
        var takePlate = Ui.Button("Take away", () => { if (Who is { } w && S.Nameplates.Resolve(w.Plates) is { } shown) { S.Nameplates.Revoke(w, shown.Plate.Id); Refresh(); } }, "Removes this nameplate from the chatter's collection."); ph.AddChild(takePlate);
        plate.ItemSelected += i => { if (Who is { } w) { S.Nameplates.Set(w, i == 0 ? null : plates[(int)i - 1].Id); Refresh(); } };
        OnRefresh(() =>
        {
            var p = Who?.Plates; var shown = p != null ? S.Nameplates.Resolve(p) : null; plate.Clear(); plate.AddItem("Automatic: " + (p?.Chosen == null ? shown?.Plate.Name ?? "plain" : "by role, raid or visit")); int sel = 0;
            for (int i = 0; i < plates.Count; i++) { plate.AddItem(plates[i].Name + (p != null && S.Nameplates.MayWear(p, plates[i]) ? "  (unlocked)" : "")); if (p?.Chosen == plates[i].Id) sel = i + 1; }
            plate.Select(sel); plate.Disabled = p == null; takePlate.Disabled = shown is not { } x || p?.Owned.ContainsKey(x.Plate.Id) != true;
        });
        var lh = Add(new HBoxContainer()); var ll = Ui.Label("Look"); ll.CustomMinimumSize = new Vector2(64, 0); lh.AddChild(ll); var looks = OstrichStyles.All; var look = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false }; look.AddItem("Like everybody"); foreach (var (_, n) in looks) look.AddItem(n); lh.AddChild(look);
        look.ItemSelected += i => Look(a => a with { Style = i == 0 ? null : looks[(int)i - 1].Id }, true); OnRefresh(() => { look.Disabled = Who == null; look.Select(Who?.Appearance.Style is { } s ? Array.FindIndex(looks, l => l.Id == s) + 1 : 0); });
        Note("Choosing an item also unlocks it for this chatter, for good. \"Nothing\" takes it off but keeps it unlocked.");
        Buttons(("Take everything off", () => { if (Who is { } w) { foreach (var s in Enum.GetValues<CosmeticSlot>()) S.Cosmetics.Set(w, s, null); Refresh(); } }));
        Section("Sound on arrival"); var tones = AlertHost.Sounds; string[] melody = ["Like everybody", "A melody of their own"]; const string file = "A file on this computer"; var tone = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false }; foreach (var n in melody.Concat(tones.Select(t => t.Name)).Append(file)) tone.AddItem(n); var th = Add(new HBoxContainer()); th.AddChild(tone); Entry("Sound on arrival", tone);
        var files = AlertForms.SoundFile(this, p => Look(a => a with { EntrySound = p }, true)); th.AddChild(Ui.Button("", () => { if (Who is { } w && S.Entries.SoundOf(w) is { } s) S.Alerts.PlayEntry(s == "" ? Core.Alerts.Jingle.For(w.ViewerId) : s); }, "Play it now", "play")); var from = Add(Ui.Note(""));
        tone.ItemSelected += i => { if (i == tone.ItemCount - 1) { files.PopupCentered(new Vector2I(900, 600)); Refresh(); } else Look(a => a with { EntrySound = i == 0 ? null : i == 1 ? Core.Alerts.Jingle.For(_id!) : tones[(int)i - 2].Id }, true); };
        OnRefresh(() => { string? s = Who?.Appearance.EntrySound; tone.Disabled = Who == null; int at = s == null ? 0 : Core.Alerts.Jingle.Read(s) != null ? 1 : Array.FindIndex(tones, t => t.Id == s) + 2; tone.Select(s != null && at == 1 && Core.Alerts.Jingle.Read(s) == null ? tone.ItemCount - 1 : at); from.Text = s != null && at == 1 && Core.Alerts.Jingle.Read(s) == null ? System.IO.Path.GetFileName(s) : S.Settings.Current.Events.EntrySound == EntrySound.Off ? "Sounds on arrival are off. Switch them on under Events, Arrivals." : ""; from.Visible = from.Text != ""; });
        Section("Unlocked"); var owned = Add(Ui.Note(""));
        void Owned()
        {
            if (Who?.Wardrobe is not { } w) { owned.Text = ""; return; }
            owned.Text = w.Unlocked.Count == 0 ? "Nothing yet." : $"{w.Unlocked.Count} of {S.Cosmetics.Catalog.Items.Count}: " + string.Join(", ", w.Unlocked.Keys.Select(k => S.Cosmetics.Catalog.Get(k)?.Name ?? k).Order());
            if (Who!.Plates.Owned.Count > 0) owned.Text += "\nNameplates: " + string.Join(", ", Who.Plates.Owned.Select(o => (S.Nameplates.Catalog.Get(o.Key)?.Name ?? o.Key) + (o.Value.Detail != "" ? $" ({o.Value.Detail})" : "")));
        }
        int Shown() => Who is { } w ? w.Wardrobe.Version * 1000 + w.Plates.Version : -1;
        OnRefresh(() => { Owned(); _wardrobeShown = Shown(); });
        // A redemption or chat command can change the wardrobe while this page is open.
        OnLive(() => { if (Shown() != _wardrobeShown) Refresh(); });
    }

    private void BuildStats()
    {
        Section("Personality");
        foreach (var t in ValueSet<Trait>.All) Slider(t.ToString(), 0, 100, 1, () => (Who?.Personality[t] ?? 0) * 100, v => Edit(w => w.Personality[t] = (float)v / 100), "%");
        Buttons(("Random", () => Edit(w => { var r = new Rng((ulong)DateTime.Now.Ticks); foreach (var t in ValueSet<Trait>.All) w.Personality[t] = r.Unit(); }, true)), ("Original", () => Edit(w => { var o = S.Profiles.Create(w.ViewerId, "", DateTimeOffset.UtcNow).Personality; foreach (var t in ValueSet<Trait>.All) w.Personality[t] = o[t]; }, true)));
        Section("History");
        void Stat(string label, Func<OstrichStats, double> get, Action<OstrichStats, double> set, string suffix = "", double step = 1) => Number(label, 0, 10_000_000, step, () => Who is { } w ? Math.Round(get(w.Stats), 1) : 0, v => Edit(w => set(w.Stats, v)), suffix, true);
        Stat("Visits", s => s.Visits, (s, v) => s.Visits = (int)v); Stat("Meals", s => s.Meals, (s, v) => s.Meals = (int)v); Stat("Drinks", s => s.Drinks, (s, v) => s.Drinks = (int)v); Stat("Dances", s => s.Dances, (s, v) => s.Dances = (int)v);
        Stat("Time in the farm", s => s.ActiveSeconds / 3600, (s, v) => s.ActiveSeconds = v * 3600, "h", 0.1); Stat("Time resting", s => s.RestSeconds / 3600, (s, v) => s.RestSeconds = v * 3600, "h", 0.1); Stat("Distance", s => s.DistanceMeters, (s, v) => s.DistanceMeters = v, "m");
        Value("First seen", () => Who?.FirstSeen.LocalDateTime.ToString("d MMM yyyy") ?? "");
    }


    private static string Pretty(string id) => id.Replace('_', ' ');
    private void With(Action<Core.Simulation.Ostrich> a) { if (Bird is { } b) a(b); }
    /// <summary>Every edit goes to the profile, so it is saved and also works for chatters who are not in the farm.</summary>
    private void Edit(Action<OstrichProfile> a, bool refresh = false) { if (Who is not { } w) return; a(w); S.Database.MarkDirty(w); if (refresh) Refresh(); }
    private void Look(Func<Appearance, Appearance> f, bool refresh = false) => Edit(w => w.Appearance = f(w.Appearance), refresh);

    private void SyncList()
    {
        List<(string Id, string Name)> rows;
        if (_everyone)
        {
            double now = Time.GetTicksMsec() / 1000.0; if (now < _nextQuery) return; _nextQuery = now + 3;
            rows = S.Database.Viewers(_search, 300);
        }
        else rows = S.Simulation.Flock.Where(o => o.Profile.DisplayName.Contains(_search, StringComparison.OrdinalIgnoreCase)).Select(o => (o.Id, o.Profile.DisplayName)).OrderBy(r => r.Item2, StringComparer.OrdinalIgnoreCase).ToList();
        string sig = string.Join('\n', rows.Select(r => r.Id + r.Name));
        if (sig != _signature) { _signature = sig; _list.Clear(); foreach (var (id, name) in rows) _list.SetItemMetadata(_list.AddItem(name), id); }
        for (int i = 0; i < _list.ItemCount; i++) if (_list.GetItemMetadata(i).AsString() == _id) { if (!_list.IsSelected(i)) { _list.Select(i); _list.EnsureCurrentIsVisible(); } return; }
        _list.DeselectAll();
    }

    /// <summary>For the smoke test and screenshots.</summary>
    public void ShowFor(string id, int part) { Choose(id); OpenPart(part); }
}


public sealed partial class CameraPage : Page
{
    public override string Title => "Scenes"; public override string About => "Camera positions and shortcuts";
    private Func<InputEventKey, bool> _record = _ => false;
    public override void _Input(InputEvent e) { if (IsVisibleInTree() && e is InputEventKey k && _record(k)) GetViewport().SetInputAsHandled(); }
    protected override void Build()
    {
        var cam = S.Camera.Camera;
        Section("Presets");
        var list = Add(new ItemList { CustomMinimumSize = new Vector2(0, 150) }); var items = new List<(CameraPresetConfig P, bool BuiltIn)>();
        void Fill() { items = S.Camera.Presets().ToList(); list.Clear(); foreach (var (p, b) in items) list.AddItem(p.Name + (b ? "" : "  (saved)")); }
        S.Camera.PresetsChanged += Fill; Fill(); list.ItemActivated += i => S.Camera.Apply(items[(int)i].P, true);
        CameraPresetConfig? Sel() => list.GetSelectedItems() is [var i, ..] ? items[i].P : null;
        var name = new LineEdit { PlaceholderText = "Name for this view", SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 40 };
        Buttons(("Go to", () => { if (Sel() is { } p) S.Camera.Apply(p, true); }), ("Delete saved", () => { if (Sel() is { } p) S.Camera.DeletePreset(p.Name); }), ("Reset view", () => S.Camera.ResetToDefault()));
        var h = new HBoxContainer(); h.AddChild(name); h.AddChild(Ui.Button("Save view", () => { S.Camera.SavePreset(name.Text); name.Text = ""; })); Add(h);
        Section("Shortcuts"); var keys = Add(new VBoxContainer()); string? waiting = null; string sigK = "";
        void Keys()
        {
            var presets = S.Camera.Presets().Select(p => p.Preset.Name).ToList(); var map = S.Settings.Current.Hotkeys.Cameras; string now = string.Join('|', presets.Select(p => p + map.GetValueOrDefault(p))) + waiting; if (now == sigK) return; sigK = now; foreach (var c in keys.GetChildren()) { keys.RemoveChild(c); c.QueueFree(); }
            foreach (var p in presets)
            {
                var row = new HBoxContainer(); keys.AddChild(row); var l = Ui.Label(p); l.SizeFlagsHorizontal = SizeFlags.ExpandFill; l.ClipText = true; row.AddChild(l); string? k = map.GetValueOrDefault(p);
                var b = Ui.Button(waiting == p ? "Press the keys" : k ?? "Set shortcut", () => { waiting = waiting == p ? null : p; S.Hotkeys.Paused = waiting != null; Keys(); }, "Ctrl, Alt and Shift can be combined with any key. Esc cancels.", null, waiting == p ? "PrimaryButton" : null); b.CustomMinimumSize = new Vector2(180, 0); row.AddChild(b); if (k != null) row.AddChild(Ui.Button("", () => { S.Settings.Change(s => s.Hotkeys.Cameras.Remove(p)); Keys(); }, "Remove shortcut", "close", "FlatButton"));
            }
        }
        _record = e =>
        {
            if (waiting == null || e is not { Pressed: true, Echo: false }) return false; if (e.Keycode == Key.Escape && !e.CtrlPressed && !e.AltPressed && !e.ShiftPressed) { waiting = null; S.Hotkeys.Paused = false; Keys(); return true; }
            if (CameraHotkeys.Read(e) is not { } h) return true; string target = waiting; waiting = null;
            // One shortcut, one camera: whoever had it before loses it.
            S.Settings.Change(s => { foreach (var old in s.Hotkeys.Cameras.Where(x => x.Value == h.ToString()).Select(x => x.Key).ToList()) s.Hotkeys.Cameras.Remove(old); s.Hotkeys.Cameras[target] = h.ToString(); }); GetTree().CreateTimer(0.4).Timeout += () => S.Hotkeys.Paused = false; Keys(); return true;
        };
        OnRefresh(Keys); OnLive(Keys); S.Camera.PresetsChanged += Keys; Toggle("Also while a game is in front", () => S.Settings.Current.Hotkeys.Everywhere, v => S.Settings.Change(s => s.Hotkeys.Everywhere = v), "Windows only."); Note("The game also receives the keys, so choose a combination it does not use, such as Ctrl+Alt+1.");
        Section("Position and rotation", false);
        Toggle("Lock camera", () => S.Settings.Current.Camera.Locked, v => S.Settings.Change(s => s.Camera.Locked = v), "Prevents accidental changes. Presets still work.");
        void Axis(string n, double lo, double hi, double st, Func<double> g, Action<Camera3D, float> set, string suf) => Number(n, lo, hi, st, g, v => S.Camera.Edit(c => set(c, (float)v)), suf, true);
        Axis("X", -150, 150, 0.1, () => cam.Position.X, (c, v) => c.Position = c.Position with { X = v }, "m"); Axis("Y", 0.3, 120, 0.1, () => cam.Position.Y, (c, v) => c.Position = c.Position with { Y = v }, "m"); Axis("Z", -150, 150, 0.1, () => cam.Position.Z, (c, v) => c.Position = c.Position with { Z = v }, "m");
        Axis("Pitch", -90, 90, 0.5, () => cam.RotationDegrees.X, (c, v) => c.RotationDegrees = c.RotationDegrees with { X = v }, "°"); Axis("Yaw", -360, 360, 0.5, () => cam.RotationDegrees.Y, (c, v) => c.RotationDegrees = c.RotationDegrees with { Y = v }, "°"); Axis("Roll", -180, 180, 0.5, () => cam.RotationDegrees.Z, (c, v) => c.RotationDegrees = c.RotationDegrees with { Z = v }, "°");
        Section("Lens", false);
        Choice("Projection", ["Perspective", "Orthographic"], () => (int)cam.Projection, v => S.Camera.Edit(c => c.Projection = (Camera3D.ProjectionType)v));
        Axis("Field of view", 5, 120, 1, () => cam.Fov, (c, v) => c.Fov = v, "°"); Axis("Orthographic height", 1, 200, 0.5, () => cam.Size, (c, v) => c.Size = v, "m");
        Axis("Near clipping", 0.01, 10, 0.01, () => cam.Near, (c, v) => c.Near = v, "m"); Axis("Far clipping", 20, 4000, 10, () => cam.Far, (c, v) => c.Far = v, "m");
        S.Camera.Changed += Refresh;
        Section("Controls");
        Slider("Movement speed", 1, 40, 0.5, () => S.Settings.Current.Camera.MoveSpeed, v => S.Settings.Change(s => s.Camera.MoveSpeed = (float)v), " m/s"); Slider("Look sensitivity", 0.02, 1, 0.01, () => S.Settings.Current.Camera.LookSensitivity, v => S.Settings.Change(s => s.Camera.LookSensitivity = (float)v));
        Slider("Preset transition", 0, 6, 0.1, () => S.Settings.Current.Camera.TransitionSeconds, v => S.Settings.Change(s => s.Camera.TransitionSeconds = (float)v), " s");
    }
}





public sealed partial class DeveloperPage : Page
{
    public override string Title => "Developer tools"; public override string About => "Try things out without a live stream";
    private int _version = -1;
    private OptionButton _role = null!;
    public const int TestPart = 0, EventsPart = 1, TimingPart = 2, InsidePart = 3;
    protected override void Build() => Parts(_ => true, ("Viewers", Viewers), ("Events", Events), ("Timing", Timing), ("Inside", Inside));

    private void Viewers()
    {
        Section("Simulated viewers"); Note("These behave like real chatters from Twitch.");
        Buttons(("Add 1", () => S.Audience.AddViewers(1)), ("Add 10", () => S.Audience.AddViewers(10)), ("Add 50", () => S.Audience.AddViewers(50)));
        Slider("Random chat per minute", 0, 300, 5, () => S.Audience.ChatPerMinute, v => S.Audience.ChatPerMinute = (float)v);
        var id = _viewer = new LineEdit { PlaceholderText = "Viewer name", SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 25 }; var h = new HBoxContainer(); h.AddChild(id);
        var words = new LineEdit { PlaceholderText = "Message (empty: hello!)", MaxLength = 500, TooltipText = "@Name writes to somebody. Kappa, LUL, PogChamp and HeyGuys are emotes." }; h.AddChild(Ui.Button("Send chat", () => { var n = id.Text.Trim(); if (n != "") S.Audience.SayAs(new Core.Events.ViewerRef("sim:named:" + n.ToLowerInvariant(), n), words.Text.Trim() == "" ? "hello!" : words.Text, _role.Selected switch { 1 => ViewerRoles.Vip, 2 => ViewerRoles.Moderator, 3 => ViewerRoles.Broadcaster, _ => ViewerRoles.None }); })); Add(h); Add(words);
        var role = new OptionButton(); foreach (var r in new[] { "Viewer", "VIP", "Moderator", "Broadcaster" }) role.AddItem(r); h.AddChild(role); h.MoveChild(role, 1); _role = role;
        Buttons(("Send everyone home", () => { foreach (var o in S.Simulation.Flock.ToList()) S.Simulation.SendHome(o.Id, "sent home by the administrator"); }));
        Section("Simulated raid"); var rh = Add(new HBoxContainer()); var raider = new LineEdit { PlaceholderText = "Raiding channel", SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 25 }; rh.AddChild(raider);
        var size = new SpinBox { MinValue = 1, MaxValue = 200, Value = 12, Format = "%s viewers", CustomMinimumSize = new Vector2(125, 0) }; rh.AddChild(size); rh.AddChild(Ui.Button("Raid", () => S.Audience.Raid(raider.Text, (int)size.Value)));
        var raids = Add(Ui.Note("")); double nextRaids = 0;
        OnLive(() => { double now = Time.GetTicksMsec() / 1000.0; if (now < nextRaids) return; nextRaids = now + 1; var l = S.Database.RecentRaids(5); raids.Text = l.Count == 0 ? "No raids yet." : string.Join("\n", l.Select(r => $"{r.Raider}, {r.Viewers} viewers: {S.Nameplates.Catalog.Get(r.PlateId)?.Name ?? r.PlateId}")); });
    }

    private LineEdit? _viewer, _fan;
    /// <summary>A click on an ostrich fills in its name instead of leaving the page.</summary>
    public override bool Takes(string viewerId, string name) { if ((Part == TestPart ? _viewer : Part == EventsPart ? _fan : null) is not { } box) return false; box.Text = name; return true; }

    private void Events()
    {
        Section("Subscriptions"); var who = _fan = Add(new LineEdit { PlaceholderText = "Chatter (empty: the selected ostrich)", MaxLength = 25 });
        var row = Add(new HBoxContainer()); var kind = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill }; foreach (var k in new[] { "Subscribes", "Resubscribes", "Gifts subs" }) kind.AddItem(k); row.AddChild(kind); var count = new SpinBox { MinValue = 1, MaxValue = 500, Value = 5, TooltipText = "Months or number of gifts" }; row.AddChild(count);
        var text = Add(new LineEdit { PlaceholderText = "Message", MaxLength = 500 }); var info = Ui.Note("");
        Buttons(("Send", () =>
        {
            var name = who.Text.Trim(); Core.Events.ViewerRef v; var known = name == "" ? (S.Flock.SelectedId is { } id ? S.Simulation.Get(id) : null) : S.Simulation.Flock.FirstOrDefault(o => o.Profile.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (known != null) v = new(known.Id, known.Profile.DisplayName); else if (name != "") v = new("sim:named:" + name.ToLowerInvariant(), name); else { info.Text = "Enter a name or select an ostrich first."; return; }
            info.Text = ""; S.Audience.Subscribe(v, (Core.Events.SubscriptionKind)kind.Selected, (int)count.Value, v.UserId.StartsWith("sim:") ? text.Text : ""); if (!v.UserId.StartsWith("sim:") && text.Text.Trim() != "") info.Text = "Sent without the message. A real chatter's ostrich only says what they wrote themselves.";
        }), ("Five at once", () => { for (int i = 0; i < 5; i++) S.Audience.Subscribe(S.Audience.Named(i), (Core.Events.SubscriptionKind)(i % 3), 2 + i * 3, i == 3 ? "" : "Test message " + (i + 1)); }));
        Add(info); Section("Everything else from Twitch"); Buttons(("Follows, bits, raids and more", () => Panel.OpenPage("Twitch and OBS").OpenPart(StreamPage.TwitchPart)), ("Rewards", () => Panel.OpenPage("Redeems").OpenPart(RewardsPage.TestPart))); Section("On the fence"); var list = Add(Ui.Note(""));
        OnLive(() => list.Text = S.Celebrations.Shows.Count == 0 ? "Nothing right now." : string.Join("\n", S.Celebrations.Shows.Take(15).Select(x => $"{x.Event.Viewer.DisplayName}: {x.Stage switch { Core.Simulation.CelebrationDirector.Stage.Waiting => "waiting", Core.Simulation.CelebrationDirector.Stage.OnTheWay => "on the way", _ => "on the fence" }}")));
        Buttons(("Stop all", () => S.Celebrations.Cancel()));
    }

    private void Inside()
    {
        Section("Walking area"); Toggle("Navigation area and paths", () => S.NavDebug.Visible, v => S.NavDebug.Visible = v); Note("The drawing is visible in the broadcast.");
        Section("Objects"); Value("Placed objects", () => $"{S.Scene.Objects.Count}"); Value("Missing models", () => S.Assets.Missing.Count == 0 ? "None" : string.Join(", ", S.Assets.Missing));
        Value("Walkable polygons", () => $"{S.Scene.Navigation.Mesh?.GetPolygonCount() ?? 0}"); Value("Last rebuild", () => $"{S.Scene.Navigation.LastBakeMs:0} ms"); Buttons(("Rebuild navigation", () => S.Scene.Navigation.Rebake()));
        Section("What the flock is doing"); var mix = Add(Ui.Note(""));
        OnLive(() => mix.Text = string.Join(", ", S.Simulation.Flock.GroupBy(o => o.Behavior.Current?.Definition.Id ?? "deciding").OrderByDescending(g => g.Count()).Select(g => $"{g.Key.Replace('_', ' ')} {g.Count()}")));
        Section("Log"); Buttons(("Open log folder", () => Ui.ShowFolder(ProjectSettings.GlobalizePath("user://logs")))); var log = Add(new RichTextLabel { CustomMinimumSize = new Vector2(0, 260), ScrollFollowing = true, SelectionEnabled = true }); log.AddThemeFontSizeOverride("normal_font_size", 12);
        OnLive(() => { if (_version == GameLog.Version) return; _version = GameLog.Version; log.Text = string.Join("\n", GameLog.Snapshot().TakeLast(150).Select(e => $"{e.At:HH:mm:ss} {(e.Level == LogLevel.Info ? "" : e.Level + " ")}{e.Source}: {e.Message}")); });
    }

    private void Timing()
    {
        var m = S.Diagnostics; bool Measures() => S.Settings.Current.Performance.Measure; Section("Measuring"); Toggle("Measure time and load", Measures, v => S.Settings.Change(s => s.Performance.Measure = v)); var rests = Add(Ui.Note("Off. Nothing is measured and no history is kept.")); OnRefresh(() => rests.Visible = !Measures());
        var all = Add(new VBoxContainer()); OnRefresh(() => all.Visible = Measures()); Block(all, Measured); StartTimes();
    }
    private void Measured()
    {
        var m = S.Diagnostics; OnLive(m.Watch); Section("Load"); int minutes = 1; Choice("Show the last", ["1 minute", "5 minutes", "10 minutes"], () => minutes == 1 ? 0 : minutes == 5 ? 1 : 2, i => minutes = new[] { 1, 5, 10 }[i]);
        List<PerfSample> Recent() => m.Samples.TakeLast(minutes * 60).ToList(); foreach (var (title, unit, of) in new (string, string, Func<PerfSample, double>)[] { ("Processor", "%", x => x.Cpu), ("RAM", " MB", x => x.RamMb), ("Frame time", " ms", x => x.FrameMs) }) { var g = Add(new Sparkline(title, unit, () => Recent().Select(of).ToList())); Entry(title, g); OnLive(g.QueueRedraw); }
        var grid = Add(new GridContainer { Columns = 4 }); grid.AddThemeConstantOverride("h_separation", 14); grid.AddThemeConstantOverride("v_separation", 5); Label Cell(string t, bool dim, bool first = false) { var l = Ui.Label(t, dim ? Ui.Dim : null, 14); if (first) l.SizeFlagsHorizontal = SizeFlags.ExpandFill; else l.HorizontalAlignment = HorizontalAlignment.Right; grid.AddChild(l); return l; }
        Cell("", true, true); foreach (var h in new[] { "now", "average", "peak" }) Cell(h, true); var cells = Diagnostics.Rows.Select(r => { Cell(r.Name + (r.Unit == "" ? "" : $", {r.Unit}"), false, true); return new[] { Cell("", false), Cell("", false), Cell("", false) }; }).ToArray(); Entry("CPU, RAM, graphics card", grid);
        double next = 0; OnLive(() => { double now = Time.GetTicksMsec() / 1000.0; if (now < next) return; next = now + 1; var r = Recent(); if (r.Count == 0) return; for (int i = 0; i < cells.Length; i++) { var v = r.Select(Diagnostics.Rows[i].Of).ToList(); string f = v.Max() >= 100 ? "0" : v.Max() >= 10 ? "0.0" : "0.00"; cells[i][0].Text = v[^1].ToString(f); cells[i][1].Text = v.Average().ToString(f); cells[i][2].Text = v.Max().ToString(f); } });
        Note("The processor value is for Ostrich Farm alone, out of all cores, as in Task Manager. The graphics card is measured while this page is open or a recording runs, and covers drawing the farm.");
        Section("Record to a file"); Toggle("Record", () => m.Recording, v => { m.Record(v); Refresh(); }, "Runs until you switch it off or close Ostrich Farm."); int[] steps = [1, 5, 10, 30, 60]; Choice("One line every", ["second", "5 seconds", "10 seconds", "30 seconds", "minute"], () => Array.IndexOf(steps, m.Every), i => m.Every = steps[i]); var file = Add(Ui.Note("")); OnLive(() => { file.Text = m.Problem != "" ? m.Problem : m.File is { } f ? $"{(m.Recording ? "Recording to" : "Recorded in")} {System.IO.Path.GetFileName(f)}" : ""; file.Visible = file.Text != ""; });
        Buttons(("Open folder", () => Ui.ShowFolder(m.File ?? Diagnostics.Folder)), ("Copy report", () => DisplayServer.ClipboardSet(m.Report()))); Note("The file opens in Excel and also lists every change of world. The report is a short text about this computer, the start and the last minute. Neither holds anything about viewers.");
        Section("World changes"); var worlds = Add(Ui.Note("")); void Worlds() => worlds.Text = m.Worlds.Count == 0 ? "None since the start." : string.Join("\n\n", m.Worlds.Reverse().Take(8).Select(l => $"{l.At:HH:mm:ss}  {l.World}: ready after {l.WorkMs:0} ms\nfiles {l.FilesMs:0}, building {l.BuildMs:0}, first pictures {l.FirstFramesMs:0} ms. With transition {l.TotalMs / 1000:0.0} s")); m.WorldsChanged += Worlds; Worlds();
        bool testing = false; string back = ""; var queue = new Queue<string>(); Button all = null!; all = Primary("Measure every world", () => { if (testing) { queue.Clear(); return; } testing = true; back = S.Worlds.Current.Id; foreach (var w in S.Worlds.Catalog.Worlds) if (w.Id != back) queue.Enqueue(w.Id); });
        OnLive(() => { all.Text = testing ? $"Stop, {queue.Count} left" : "Measure every world"; if (!testing || S.Worlds.Next != null) return; if (queue.Count > 0) S.Worlds.Choose(queue.Dequeue()); else { testing = false; if (S.Worlds.Current.Id != back) S.Worlds.Choose(back); } }); Note("Shows all worlds one after another, also in the broadcast, and then returns to yours. Keep this page open meanwhile. A world is slower the first time, because its files are read from the disk.");
    }
    private void StartTimes()
    {
        Section("Start of the program"); Value("Welcome screen after", () => $"{Diagnostics.WelcomeMs / 1000:0.00} s"); Value("Farm ready after", () => Diagnostics.ReadyMs > 0 ? $"{Diagnostics.ReadyMs / 1000:0.00} s" : "not yet"); var start = Add(Ui.Note("")); int known = -1; OnLive(() => { if (known == Diagnostics.Startup.Count) return; known = Diagnostics.Startup.Count; start.Text = string.Join("\n", Diagnostics.Startup.Select(x => $"{x.Name}: {x.Ms:0} ms")); });
        Value("Walking area, last time", () => $"{S.Scene.Navigation.LastBakeMs:0} ms");
    }
}

/// <summary>A small curve of measurements with its highest value.</summary>
public sealed partial class Sparkline(string title, string unit, Func<List<double>> values) : Control
{
    public override void _Ready() { CustomMinimumSize = new Vector2(0, 66); }
    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Ui.Bg); var v = values(); var font = Ui.BodyFont; DrawString(font, new Vector2(10, 19), title, HorizontalAlignment.Left, -1, 14, Ui.Dim); if (v.Count < 2) return;
        double max = Math.Max(v.Max(), 0.001) * 1.08; string f = max >= 100 ? "0" : "0.0"; DrawString(font, new Vector2(0, 19), v[^1].ToString(f) + unit, HorizontalAlignment.Right, Size.X - 10, 14, Ui.Text); float top = 26, h = Size.Y - top - 5;
        var line = v.Select((y, i) => new Vector2(i * Size.X / (v.Count - 1), top + h * (1 - (float)(y / max)))).ToArray(); DrawColoredPolygon([.. line, new Vector2(Size.X, Size.Y), new Vector2(0, Size.Y)], new Color(Ui.Accent, .16f)); DrawPolyline(line, Ui.Accent, 1.6f, true);
    }
}

/// <summary>The control window itself, and everything that is stored.</summary>
public sealed partial class AppPage : Page
{
    public override string Title => "App and storage"; public override string About => "Colors, updates, windows and your data";
    private Label _check = null!;
    /// <summary>The same choice here and beside the settings of each window.</summary>
    internal static void StartChoice(Page page, string name, Func<WindowStart> get, Action<GameSettings, WindowStart> set) => page.Pick(name, ["If open last time", "Always open", "Never open"], () => (int)get(), v => page.Settings.Change(s => set(s, (WindowStart)v)));
    protected override void Build()
    {
        Section("Colors"); var skins = Add(new GridContainer { Columns = 2 }); skins.AddThemeConstantOverride("h_separation", 9); skins.AddThemeConstantOverride("v_separation", 9); foreach (var k in Skin.All) { var t = new SkinTile(k, S, () => S.Settings.Change(s => { s.Look.Theme = k.Id; if (s.Look.Accent is Skin.FromWorld or Skin.FromTheme) s.Look.Accent = k.Id == "charcoal" ? Skin.FromWorld : Skin.FromTheme; })); skins.AddChild(t); OnRefresh(t.Sync); Entry("Color theme: " + k.Name, t); }
        LookSettings Look() => S.Settings.Current.Look; Choice("Accent color", ["From the world on screen", "From the theme", "My own"], () => Look().Accent switch { Skin.FromWorld => 0, Skin.FromTheme => 1, _ => 2 }, v => S.Settings.Change(s => s.Look.Accent = v switch { 0 => Skin.FromWorld, 1 => Skin.FromTheme, _ => "#" + Ui.Accent.ToHtml(false) }));
        var mine = Add(new VBoxContainer()); var outer = BeginGroup(mine); Color("My accent", () => Godot.Color.HtmlIsValid(Look().Accent) ? new Color(Look().Accent) : Ui.Accent, c => S.Settings.Change(s => s.Look.Accent = "#" + c.ToHtml(false))); Note("It is made a little lighter or darker where it could not be read otherwise."); EndGroup(outer); OnRefresh(() => mine.Visible = Look().Accent is not (Skin.FromWorld or Skin.FromTheme));
        Toggle("Small movements", () => Look().Motion, v => S.Settings.Change(s => s.Look.Motion = v), "The fade between pages, and the life on the Welcome page."); Note("Only for this window. Your stream looks the same with every theme.");
        Section("Updates"); Value("This version", () => Release.Version); var news = Add(new UpdateBar(App.Updates, S.Settings, true)); Entry("Update available", news); var said = Add(Ui.Note("")); OnLive(() => said.Text = UpdateBar.Says(App.Updates)); Toggle("Look for updates once a day", () => S.Settings.Current.Updates.Check, v => S.Settings.Change(s => s.Updates.Check = v), "Asks GitHub for the newest version number. Nothing is downloaded until you say so."); Buttons(("Check now", () => { S.Settings.Change(s => s.Updates.Skip = ""); App.Updates.Look(); }), ("Update log", () => Panel.ShowLog()));
        Section("When the farm opens"); StartChoice(this, "Broadcast window", () => S.Settings.Current.Broadcast.Start, (s, v) => s.Broadcast.Start = v); StartChoice(this, "Overlay window", () => S.Settings.Current.Alerts.Start, (s, v) => s.Alerts.Start = v); Note("Browser sources in OBS need neither of the two windows.");
        Section("Performance"); Toggle("Show the farm preview", () => !S.Settings.Current.Layout.HidePreview, v => S.Settings.Change(s => s.Layout.HidePreview = !v), "The picture of the farm in this window."); var draws = Add(Ui.Note("")); OnLive(() => draws.Text = S.Output.Drawing ? !S.Settings.Current.Layout.HidePreview ? "The farm is being drawn. Without the preview, that stops whenever neither the broadcast window nor the Farm source in OBS is in use." : "The farm is being drawn for the broadcast window or OBS." : "The farm is not being drawn at all right now. The ostriches carry on.");
        Toggle("Measure time and load", () => S.Settings.Current.Performance.Measure, v => S.Settings.Change(s => s.Performance.Measure = v), "The history under Developer tools, Timing and load."); Note("More that saves work: Graphics, Performance.");
        Section("Window"); Toggle(TrayIcon.Supported ? "Close to system tray" : "Close button minimizes", () => S.Settings.Current.Layout.CloseToTray, v => S.Settings.Change(s => s.Layout.CloseToTray = v), "The farm, Twitch and the browser sources keep running.");
        Note(TrayIcon.Supported ? "The close button then puts Ostrich Farm next to the clock. Click the ostrich there to open it again, or right-click it to quit. If you cannot find the icon, start Ostrich Farm once more: the running one comes back." : "The system tray is only used on Windows.");
        Buttons((TrayIcon.Supported ? "Hide to tray now" : "Minimize now", () => S.Tray.Hide()), ("Reset panel sizes", () => S.Settings.Change(s => s.Layout.Navigation = s.Layout.Settings = s.Layout.Preview = 0))); Note("Drag the gaps between the panels to resize them. Double-click a gap for the normal size.");
        Section("Saving"); Value("Last saved", () => S.Database.LastSave?.ToString("HH:mm:ss") ?? "Not yet"); Value("Status", () => S.Database.LastError is { } e ? $"Failed: {e}" : "OK"); Value("Known viewers", () => $"{S.Database.ViewerCount()}");
        Number("Save every", 5, 3600, 5, () => S.Settings.Current.Storage.AutosaveSeconds, v => S.Settings.Change(s => s.Storage.AutosaveSeconds = (float)v), "s"); Buttons(("Save now", () => S.Database.SaveAsync()));
        Section("Backups"); Value("Stored backups", () => $"{S.Database.Backups().Count()}"); Number("Keep", 1, 100, 1, () => S.Settings.Current.Storage.BackupsToKeep, v => S.Settings.Change(s => s.Storage.BackupsToKeep = (int)v)); Buttons(("Back up now", () => { S.Database.SaveAsync(); S.Database.BackupAsync("manual"); }), ("Open backups folder", () => Ui.ShowFolder(S.Database.BackupDirectory))); Note("A backup is made once per session and before every database upgrade. If the database is damaged, the newest usable backup is restored automatically.");
        Section("Database"); Place("", () => S.Database.FilePath); _check = Ui.Label("", Ui.Dim); Buttons(("Check integrity", () => _check.Text = $"Result: {S.Database.Check()}")); Add(_check);
        Section("Other files"); Place("Log", () => ProjectSettings.GlobalizePath("user://logs")); Place("Your own fonts", () => Fonts.Folder);
        Section("Settings"); Buttons(("Restore default settings", () => S.Settings.Reset())); Note("Linked games, blocked words, shortcuts and the Twitch sign-in are kept.");
    }
}
