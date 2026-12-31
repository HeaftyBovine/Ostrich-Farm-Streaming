using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Game.Admin;

/// <summary>What ostriches do when viewers subscribe, arrive or are banned.</summary>
public sealed partial class ShowsPage : Page
{
    public override string Title => "Shows and arrivals";
    private EventSettings E() => S.Settings.Current.Events;
    protected override void Build() => Parts(_ => true, ("Fence", Fence), ("Barn", Barn), ("Bubbles", Bubbles), ("Arrivals", Arrivals), ("Bans", Bans), ("Test", Test));

    private void Preset(string label, Func<string> get, Action<EventSettings, string> set)
        {
            var o = new OptionButton { CustomMinimumSize = new Vector2(170, 0) }; Row(label, null, o); var names = new List<string>();
            void Fill() { names = S.Camera.Presets().Select(p => p.Preset.Name).ToList(); if (!names.Contains(get())) names.Add(get()); o.Clear(); foreach (var n in names) o.AddItem(n); o.Select(names.IndexOf(get())); }
            o.ItemSelected += i => S.Settings.Change(s => set(s.Events, names[(int)i])); S.Camera.PresetsChanged += Fill; OnRefresh(Fill);
        }

    private void Fence()
    {
        Section("Subscriptions, resubs and gifts");
        Toggle("Jump on the fence", () => E().FenceShow, v => S.Settings.Change(s => s.Events.FenceShow = v));
        Number("Time on the fence", 3, 600, 1, () => E().FenceSeconds, v => S.Settings.Change(s => s.Events.FenceSeconds = (float)v), "s");
        Toggle("Move the camera", () => E().FenceCamera, v => S.Settings.Change(s => s.Events.FenceCamera = v)); Preset("Camera preset", () => E().FencePreset, (e, v) => e.FencePreset = v);
        Slider("Fade everyone else", 0, 100, 5, () => E().SpotlightFade * 100, v => S.Settings.Change(s => s.Events.SpotlightFade = (float)v / 100), "%", "How far the other ostriches and their names fade while one stands on the fence. 0 leaves them as they are.");
        Toggle("Twirl with nothing to say", () => E().Twirl, v => S.Settings.Change(s => s.Events.Twirl = v), "A slow turn on the fence that shows the outfit from all sides."); Number("Pause between twirls", 3, 120, 1, () => E().TwirlEvery, v => S.Settings.Change(s => s.Events.TwirlEvery = (float)v), "s");
    }

    private RoofSettings R() => S.Settings.Current.Roof;
    private void Barn()
    {
        Section("Climbing the barn"); Note("For the reward \"Climb the barn\". The ostrich climbs up the wall, and stays on top in every world."); Choice("How long it stays", ["Until somebody else climbs up", "For a certain time", "Until the stream ends"], () => (int)R().Stay, v => S.Settings.Change(s => s.Roof.Stay = (RoofStay)v));
        var time = Add(new VBoxContainer()); var old = BeginGroup(time); Number("Time on the barn", 5, 7200, 5, () => R().Seconds, v => S.Settings.Change(s => s.Roof.Seconds = (float)v), "s"); EndGroup(old); var why = Add(Ui.Note("")); OnRefresh(() => { time.Visible = R().Stay == RoofStay.ForTime; why.Text = R().Stay switch { RoofStay.UntilNext => "The one on top comes down when the next one redeems the reward. All go home when the stream ends.", RoofStay.UntilEnd => "The first one keeps the place. Later redemptions are refunded.", _ => "Others wait in line for their turn." }; });
        Section("Camera"); Toggle("Show the climb", () => R().Camera, v => S.Settings.Change(s => s.Roof.Camera = v)); Preset("Camera preset", () => R().Preset, (_, v) => R().Preset = v); Number("Stay after reaching the top", 1, 60, 1, () => R().CameraSeconds, v => S.Settings.Change(s => s.Roof.CameraSeconds = (float)v), "s"); Note("Afterwards the camera returns to your own view. The camera looks up as far as needed to see the whole ostrich.");
        Section("Now"); Value("On the barn", () => S.Roof.Holder is { } h && S.Simulation.Get(h) is { } o ? o.Profile.DisplayName : "nobody"); Value("Waiting", () => $"{S.Roof.Line.Count}"); Buttons(("Bring them down", () => S.Roof.Reset()));
    }

    private ChatSettings C() => S.Settings.Current.Chat;
    private void Bubbles()
    {
        Section("Chat messages"); Toggle("In the background", () => C().Background, v => S.Settings.Change(s => s.Chat.Background = v), "Every ostrich says what its viewer writes."); Toggle("On the fence and the barn", () => C().Fence, v => S.Settings.Change(s => s.Chat.Fence = v), "While somebody is up there through Send to Fence or a reward, their chat messages appear too. A subscriber's own message is never replaced.");
        Choice("Keep the latest message", ["For a certain time", "Until their next message"], () => (int)C().Stay, v => S.Settings.Change(s => s.Chat.Stay = (ChatStay)v)); var time = Add(new VBoxContainer()); var old = BeginGroup(time); Number("Time", 2, 600, 1, () => C().Seconds, v => S.Settings.Change(s => s.Chat.Seconds = (float)v), "s"); EndGroup(old); OnRefresh(() => time.Visible = C().Stay == ChatStay.ForTime);
        Slider("Chat text size", 40, 250, 5, () => C().TextSize * 100, v => S.Settings.Change(s => s.Chat.TextSize = (float)v / 100), "%"); Number("Most bubbles at once", 1, 40, 1, () => C().MaxAtOnce, v => S.Settings.Change(s => s.Chat.MaxAtOnce = (int)v)); Number("Longest chat message", 10, 500, 10, () => C().Length, v => S.Settings.Change(s => s.Chat.Length = (int)v)); Note("Commands that start with ! are never shown. Messages that a moderator deletes disappear at once.");
        Section("Subscriptions and rewards on the fence");
        Slider("Text size", 50, 250, 5, () => E().BubbleTextSize * 100, v => S.Settings.Change(s => s.Events.BubbleTextSize = (float)v / 100), "%"); Number("Longest message in characters", 0, 500, 10, () => E().MessageLength, v => S.Settings.Change(s => s.Events.MessageLength = (int)v));
        Section("Blocked words"); var count = Add(Ui.Note("")); var words = Add(new LineEdit { PlaceholderText = "word, another word", MaxLength = 2000, Secret = true, SecretCharacter = "•", TooltipText = "Click to show and edit the words" }); Entry("Blocked words", words); words.TextChanged += t => S.Settings.Change(s => s.Events.BlockedWords = t);
        // The list is only readable while it is being edited, so it can be open on stream.
        words.FocusEntered += () => { words.Secret = false; count.Text = "Separate words with commas. They disappear again when you click elsewhere."; }; words.FocusExited += () => { words.Secret = true; Refresh(); };
        OnRefresh(() => { if (words.HasFocus()) return; words.Text = E().BlockedWords; int n = E().BlockedWords.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length; count.Text = n == 0 ? "None yet. Click the field to add words." : $"{n} {(n == 1 ? "word is" : "words are")} blocked. Click the field to see or change them."; });
        Note("They are replaced with stars in bubbles, alerts and the activity list.");
    }

    private void Arrivals()
    {
        Section("Arrivals with a nameplate");
        Toggle("Move the camera", () => E().GateCamera, v => S.Settings.Change(s => s.Events.GateCamera = v)); Preset("Camera preset", () => E().GatePreset, (e, v) => e.GatePreset = v);
        Number("Stay for", 1, 120, 1, () => E().GateSeconds, v => S.Settings.Change(s => s.Events.GateSeconds = (float)v), "s"); Number("Then leave the camera alone for", 0, 600, 5, () => E().GatePause, v => S.Settings.Change(s => s.Events.GatePause = (float)v), "s");
        Note("Arrivals are skipped while an ostrich is on the fence or waiting for it. Afterwards the camera returns to your own view. If you move it yourself during a shot, it stays with you.");
    }

    private void Bans()
    {
        Section("Bans and timeouts"); Note("When you or a moderator bans a chatter on Twitch, a UFO picks up their ostrich by itself. It stays away until the ban is lifted."); Toggle("Timeouts too", () => S.Settings.Current.Twitch.UfoOnTimeout, v => S.Settings.Change(s => s.Twitch.UfoOnTimeout = v), "The ostrich may return when the timeout is over."); Buttons(("Test on the selected ostrich", () => { if (S.Flock.SelectedId is { } id && S.Simulation.Get(id) is { } o) S.Abductions.Take(new Core.Events.ViewerRef(id, o.Profile.DisplayName), false); }));
    }

    private void Test()
    {
        Section("Test"); var who = Add(new LineEdit { PlaceholderText = "Chatter (empty: the selected ostrich)", MaxLength = 25 });
        var row = Add(new HBoxContainer()); var kind = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill }; foreach (var k in new[] { "Subscribes", "Resubscribes", "Gifts subs" }) kind.AddItem(k); row.AddChild(kind); var count = new SpinBox { MinValue = 1, MaxValue = 500, Value = 5, TooltipText = "Months or number of gifts" }; row.AddChild(count);
        var text = Add(new LineEdit { PlaceholderText = "Message", MaxLength = 500 }); var info = Ui.Note("");
        Buttons(("Send", () =>
        {
            var name = who.Text.Trim(); Core.Events.ViewerRef v; var known = name == "" ? (S.Flock.SelectedId is { } id ? S.Simulation.Get(id) : null) : S.Simulation.Flock.FirstOrDefault(o => o.Profile.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (known != null) v = new(known.Id, known.Profile.DisplayName); else if (name != "") v = new("sim:named:" + name.ToLowerInvariant(), name); else { info.Text = "Enter a name or select an ostrich first."; return; }
            info.Text = ""; S.Audience.Subscribe(v, (Core.Events.SubscriptionKind)kind.Selected, (int)count.Value, v.UserId.StartsWith("sim:") ? text.Text : ""); if (!v.UserId.StartsWith("sim:") && text.Text.Trim() != "") info.Text = "Sent without the message. A real chatter's ostrich only says what they wrote themselves.";
        }), ("Five at once", () => { for (int i = 0; i < 5; i++) S.Audience.Subscribe(S.Audience.Named(i), (Core.Events.SubscriptionKind)(i % 3), 2 + i * 3, i == 3 ? "" : "Test message " + (i + 1)); }));
        Add(info); Section("In progress"); var list = Add(Ui.Note(""));
        OnLive(() => list.Text = S.Celebrations.Shows.Count == 0 ? "Nothing right now." : string.Join("\n", S.Celebrations.Shows.Take(15).Select(x => $"{x.Event.Viewer.DisplayName}: {x.Stage switch { Core.Simulation.CelebrationDirector.Stage.Waiting => "waiting", Core.Simulation.CelebrationDirector.Stage.OnTheWay => "on the way", _ => "on the fence" }}")));
        Buttons(("Stop all", () => S.Celebrations.Cancel()));
    }
}

/// <summary>What floats above their heads, and who counts as a raider.</summary>
public sealed partial class CrowdPage : Page
{
    public override string Title => "Names and raids";
    protected override void Build()
    {
        Section("Nameplates");
        Toggle("Show names", () => S.Settings.Current.Nameplates.Visible, v => S.Settings.Change(s => s.Nameplates.Visible = v));
        Toggle("Show plates", () => S.Settings.Current.Nameplates.ShowPlates, v => S.Settings.Change(s => s.Nameplates.ShowPlates = v)); Toggle("Show line under the name", () => S.Settings.Current.Nameplates.ShowCaptions, v => S.Settings.Change(s => s.Nameplates.ShowCaptions = v));
        Slider("Text size", 16, 80, 1, () => S.Settings.Current.Nameplates.FontSize, v => S.Settings.Change(s => s.Nameplates.FontSize = (int)v));
        Slider("Visible up to", 5, 100, 1, () => S.Settings.Current.Nameplates.MaxDistance, v => S.Settings.Change(s => s.Nameplates.MaxDistance = (float)v), " m");
        Toggle("Plate for first-time chatters", () => S.Settings.Current.Nameplates.FirstTimePlates, v => S.Settings.Change(s => s.Nameplates.FirstTimePlates = v)); Note("First time means first time in Ostrich Farm. On your first streams with it that is everyone, so you may want to switch this on later.");
        Section("Raids");
        Number("New chatters count as raiders for", 0, 120, 1, () => S.Settings.Current.Nameplates.RaidWindowMinutes, v => S.Settings.Change(s => s.Nameplates.RaidWindowMinutes = (float)v), "min");
        Toggle("Keep raid plates on later streams", () => S.Settings.Current.Nameplates.KeepRaidPlates, v => S.Settings.Change(s => s.Nameplates.KeepRaidPlates = v));
        Note("Twitch does not say who came with a raid, only how many. Chatters who are new to the stream after a raid get its plate, up to that number.");
    }
}
