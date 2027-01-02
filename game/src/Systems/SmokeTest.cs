using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Model;
using OstrichFarm.Game.Admin;
using OstrichFarm.Game.Ostriches;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// End-to-end acceptance run of the real application:  godot --path game -- --smoke-test=OUTPUT_DIR --database=FILE
/// Exits with 0 when every check passes. Run twice with the same database to verify persistence.
/// </summary>
public sealed partial class SmokeTest : Node
{
    private readonly List<string> _report = new();
    private Services _s = null!;
    private Main _app = null!;
    private string _dir = "";
    private int _failed;

    public void Setup(Main app, string? dir) { _app = app; ProcessPriority = 50; _dir = dir ?? Path.Combine(OS.GetUserDataDir(), "smoke-test"); Directory.CreateDirectory(_dir); _ = Run(); }

    private void Check(string name, bool ok, string detail = "") { if (!ok) _failed++; string l = $"{(ok ? "PASS" : "FAIL")}  {name}{(detail == "" ? "" : $"  [{detail}]")}"; _report.Add(l); GD.Print(l); }
    private async Task Wait(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    private void Shot(string name, Viewport v) => v.GetTexture().GetImage().SavePng(Path.Combine(_dir, name + ".png"));

    private async Task Run()
    {
        try { await Open(); if (int.TryParse(Args.Value("monkey"), out int rounds) || Args.Has("endurance")) { if (Args.Has("endurance")) await Endurance(); else await Monkey(rounds); File.WriteAllLines(Path.Combine(_dir, "report.txt"), _report); _app.Shutdown(_failed == 0 ? 0 : 1); return; } await Steps(); if (!Args.Has("pictures-only")) { await Barn(); await Again(); } }
        catch (Exception e) { Check("Run completed without an exception", false, e.ToString()); }
        File.WriteAllLines(Path.Combine(_dir, "report.txt"), _report);
        _app.Shutdown(_failed == 0 ? 0 : 1);
    }

    private async Task Open()
    {
        await Wait(0.3); Check("The welcome screen comes first and nothing else is loaded", _app.Farm == null && _app.Welcome is { Visible: true } && OS.LowProcessorUsageMode, $"{Performance.GetMonitor(Performance.Monitor.ObjectNodeCount):0} nodes, {System.Environment.WorkingSet / 1048576} MB");
        if (DisplayServer.GetName() != "headless") { await Wait(0.5); Shot("welcome", GetViewport()); if (Args.Value("pictures-only") == "pages") { var w = _app.GetNode<WelcomeScreen>("WelcomeScreen"); _app.Updates.Look(); await Wait(1.5); Shot("welcome-update", GetViewport()); w.ShowFeedback(); await Wait(0.4); Shot("welcome-feedback", GetViewport()); w.ShowLog(); await Wait(0.4); Shot("welcome-log", GetViewport()); foreach (var x in w.GetChildren().OfType<Sheet>()) x.QueueFree(); } }
        if (Args.Value("pictures-only") == "welcome-live") { for (int i = 0; i < 8; i++) { await Wait(i < 2 ? 1 : 2.5); Shot($"wl-{i}", GetViewport()); } GetWindow().Size = new Vector2I(1920, 1000); await Wait(1); Shot("wl-wide", GetViewport()); GetWindow().Size = new Vector2I(1080, 480); await Wait(1); Shot("wl-small", GetViewport()); GetTree().Quit(); await Wait(5); return; }
        _app.OpenFarm(); for (int i = 0; i < 1200 && _app.Farm == null; i++) await Wait(0.05); _s = _app.Farm ?? throw new InvalidOperationException("the farm did not open"); Check("Open the Farm starts everything", !_app.Welcome!.Visible && _app.Admin != null && !OS.LowProcessorUsageMode);
    }

    private async Task<bool> Until(Func<bool> f, double max) { for (double t = 0; t < max; t += 0.1) { if (f()) return true; await Wait(0.1); } return f(); }

    /// <summary>What came with 0.10.0: the barn, beds, chat bubbles, timeouts and rewards that go on.</summary>
    private async Task Barn()
    {
        bool pictures = DisplayServer.GetName() != "headless"; _s.Settings.Change(s => { s.Worlds.TransitionSeconds = 1; s.Events.FenceSeconds = 6; s.Population.MaxActive = 80; }); _s.Celebrations.Cancel(); await Wait(3); var sim = _s.Simulation; Core.Events.ViewerRef king = new("sim:named:king", "King"), lazy = new("sim:named:lazy", "Lazy"), dancer = new("sim:named:dancer", "Dancer"), bad = new("sim:named:bad", "Naughty");
        foreach (var v in new[] { king, lazy, dancer, bad }) _s.Audience.Say(v, "hello from " + v.DisplayName); await Wait(1); Check("Chat messages float beside the ostriches", _s.Chat.Shown.Any(l => l.ViewerId == king.UserId) && _s.Bubbles.ChatCount.All > 0, $"{_s.Chat.Shown.Count} lines, {_s.Bubbles.ChatCount.Visible} in view"); await Wait(12);
        _s.Audience.Redeem(king, "climb_barn", ""); _s.Audience.Redeem(dancer, "dance", ""); _s.Audience.Say(lazy, "!Lurk"); bool cam = false; bool up = await Until(() => { cam |= _s.Roof.InPicture && _s.Camera.Automatic; return _s.Roof.OnTop; }, 90); var body = sim.Get(king.UserId)!.Body; Check("A reward sends an ostrich up the barn, and the camera watches", up && cam && body.Position.Y > 3, $"at {body.Position}"); if (pictures) { await Wait(1.5); Shot("barn", _s.Output.Picture); }
        Check("!Lurk makes an ostrich lie down in the barn", await Until(() => sim.Get(lazy.UserId) is { } o && o.Behavior.Animation == "sleep" && o.Body.Position is { X: > -13.5f and < -5.3f, Z: < -4 }, 60), $"at {sim.Get(lazy.UserId)?.Body.Position}");
        var wrong = new List<string>(); foreach (var w in _s.Worlds.Catalog.Worlds.Skip(pictures ? 24 : 0).Append(_s.Worlds.Catalog.Worlds[0]))
        {
            _s.Worlds.Choose(w.Id); await Until(() => _s.Worlds.Current.Id == w.Id && _s.Worlds.Next == null, 40); await Wait(0.2); var p = body.Position; float h = _s.Scene.Barn()!.At(p.X, p.Z); if (!_s.Roof.OnTop || Math.Abs(h - p.Y) > 0.25f || p.Y < 2) wrong.Add($"{w.Id}: ostrich {p.Y:0.0}, roof {h:0.0}");
        }
        Check("It stands on the roof of every world", wrong.Count == 0, string.Join("; ", wrong)); Check("A redeemed dance goes on", sim.Get(dancer.UserId)?.Behavior is { HeldId: "dance", Current.Definition.Id: "dance" }); Check("A sleeper sleeps through every change", sim.Get(lazy.UserId)?.InBed == true);
        _s.Audience.Say(lazy, "back again"); await Wait(0.5); Check("The next message wakes it", sim.Get(lazy.UserId)?.InBed == false); _s.Audience.Redeem(lazy, "fence_time", "This is my fence time"); string said = ""; using var on = _s.Bus.Subscribe<Core.Events.CelebrationOnStage>(e => said = e.Message); Check("Fence Time shows what was typed", await Until(() => said != "", 60) && said == "This is my fence time", said); await Until(() => _s.Celebrations.Shows.Count == 0, 30);
        Core.Twitch.TwitchSamples.Post(_s.Bus, "timeout", bad, "", 0, _s.Settings.Current.Twitch, _s.Rewards); Check("A timeout from Twitch brings the UFO by itself", await Until(() => sim.Get(bad.UserId) == null, 30)); _s.Lurk.PutToBed(dancer.UserId, "test"); Check("Put to bed works like !lurk", await Until(() => sim.Get(dancer.UserId) is { InBed: true, Behavior.Animation: "sleep" }, 60));
        int n = sim.Flock.Count; _s.Session.Reset(); Check("Reset session sends everyone home", await Until(() => sim.Flock.Count == 0, 90), $"{n} left, {sim.Flock.Count} still there"); _s.Audience.Say(king, "me again"); await Wait(0.5); Check("Whoever chats comes back", sim.Flock.Count == 1);
    }

    /// <summary>What came with 1.0.0-rc.2: nothing opens or runs that is not wanted, clicks stay where they help, and arrivals.</summary>
    private async Task Tidy()
    {
        var admin = _app.Admin!; foreach (var x in admin.GetChildren().OfType<Sheet>()) x.QueueFree(); var sim = _s.Simulation; bool open = _s.Output.IsOpen; if (open) _s.Output.Close(); await Wait(1.3); bool noted = !_s.Settings.Current.Broadcast.WasOpen; _s.Output.Open(); await Wait(1.3); Check("The app remembers which windows were open", noted && _s.Settings.Current.Broadcast.WasOpen && !_s.Settings.Current.Alerts.WasOpen); _s.Output.Close();
        _s.Settings.Change(s => s.Layout.HidePreview = true); bool rests = await Until(() => !_s.Output.Drawing, 200); double before = sim.Time; await Wait(1); bool lives = sim.Time > before; _s.Output.Open(); bool window = await Until(() => _s.Output.Drawing, 2); _s.Output.Close(); await Until(() => !_s.Output.Drawing, 200); _s.Settings.Change(s => s.Layout.HidePreview = false); bool back = await Until(() => _s.Output.Drawing, 2); Check("Without preview, window and OBS the farm is not drawn, and carries on", rests && lives && window && back, $"rests {rests}, lives {lives}, window {window}, back {back}");
        _s.Settings.Change(s => s.Performance.Measure = false); await Wait(1.5); int none = _s.Diagnostics.Samples.Count; _s.Diagnostics.Record(true); bool refused = !_s.Diagnostics.Recording; _s.Settings.Change(s => s.Performance.Measure = true); await Wait(2.5); Check("Measuring can be switched off", none == 0 && refused && _s.Diagnostics.Samples.Count is > 0 and < 5 && _s.Diagnostics.Samples[^1].FrameMs < 500, $"{none} then {_s.Diagnostics.Samples.Count}");

        var two = sim.Flock.Where(o => !o.Leaving).Take(3).ToList(); _s.Flock.Select(null); var tools = admin.OpenPage("Developer tools"); tools.OpenPart(DeveloperPage.EventsPart); _s.Flock.Select(two[0].Id); bool stays = admin.Showing == tools && tools.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Any(l => l.IsVisibleInTree() && l.Text == two[0].Profile.DisplayName);
        admin.OpenPage("Dashboard"); _s.Flock.Select(two[1].Id); bool leads = admin.Showing == admin.Ostriches; admin.OpenPage("Developer tools").OpenPart(DeveloperPage.EventsPart); admin.ShowOstrich(two[2].Id); Check("A click on an ostrich helps the open page, or leads to Ostriches", stays && leads && admin.Showing == admin.Ostriches, $"stays {stays}, leads {leads}"); _s.Flock.Select(null);

        Check("The card of an empty farm is there at first and goes with the first ostrich", _start.First && !_start.Panel!.StartCard, $"first {_start.First}, now {_start.Panel!.StartCard}, {_s.Simulation.Flock.Count} here, same {_start.Panel == _app.Admin}");
        // Commands of the streamer, the way Twitch sends them. Nobody else has any.
        {
            var pal = _s.Simulation.Flock.First(o => !o.Leaving); void Chat(string text, string login) => _s.Bus.Post(new Core.Events.ChatCommand(Guid.NewGuid().ToString(), new("smoke:" + login, login), login, text, Core.Events.EventOrigin.Simulated)); var eye = _s.Camera.Capture("x");
            Chat($"!equip @{pal.Profile.DisplayName} look gold", "toomanyhooks"); Chat($"!equip @{pal.Profile.DisplayName} hat crown", "toomanyhooks"); Chat("!scene top down", "toomanyhooks"); Chat($"!set @{pal.Profile.DisplayName} size 140%", "somebody"); await Wait(2.5); bool right = pal.Profile.Borrowed == "gold" && _s.Flock.LookOf(pal.Profile) == _s.Flock.Styles.Get("gold") && pal.Profile.Wardrobe.Shown.Values.Contains("crown") && !pal.Profile.Wardrobe.Owns("crown") && _s.Camera.Camera.Position.Y > 30 && pal.Profile.Appearance.BodyScale < 1.4f;
            Check("Chat commands work for the streamer and for nobody else", right, $"{pal.Profile.Borrowed}, {_s.Camera.Camera.Position.Y:0} m"); pal.Profile.Borrowed = null; pal.Profile.Wardrobe.TakeOff(CosmeticSlot.Hat); _s.Camera.Apply(eye, false);
            var words = _app.Words; File.WriteAllText(words.Path, "# mine\nplatypus\n"); await Until(() => Core.Simulation.SpeechText.List.Count == 1, 10); bool mine = Core.Simulation.SpeechText.Clean("a platypus", 50, _s.Settings.Current.Events.Blocked) == "a ********"; words.Restore(); Check("The word list is a file that can be changed", mine && Core.Simulation.SpeechText.List.Count > 30, words.Path);
        }
        // Every theme with every page: readable, and everything can be reached. Settings bring the theme back after a restart.
        var pale = new List<string>(); foreach (var k in Admin.Skin.All) foreach (string accent in new[] { Admin.Skin.FromWorld, Admin.Skin.FromTheme, "#ffff00", "#101010", "rubbish" })
        {
            _s.Settings.Change(x => (x.Look.Theme, x.Look.Accent) = (k.Id, accent)); await Wait(0.05); void Need(string what, Color a, Color b, float least) { if (Admin.Skin.Contrast(a, b) < least) pale.Add($"{k.Id}, {accent}: {what} {Admin.Skin.Contrast(a, b):0.0}"); } if (Ui.Skin != k) pale.Add($"{k.Id} not shown");
            foreach (var (on, where) in new[] { (Ui.Bg, "background"), (Ui.Panel, "panel"), (Ui.Raised, "button") }) { Need("text on " + where, Ui.Text, on, 7); Need("notes on " + where, Ui.Dim, on, 4.5f); } foreach (var (c, what) in new[] { (Ui.Good, "good"), (Ui.Bad, "bad"), (Ui.Accent, "accent") }) Need(what, c, Ui.Panel, 4.5f); Need("text on the accent", Ui.Ink, Ui.Accent, 4.5f);
            if (accent != Admin.Skin.FromTheme) continue; foreach (var (page, parts) in PageParts) { admin.OpenPage(page).OpenPart(k.Name.Length % parts); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); pale.AddRange(admin.Unreachable().Select(x => $"{k.Id}, {page}: {x}")); }
        }
        _s.Settings.Change(x => (x.Look.Theme, x.Look.Accent) = ("no such theme", Admin.Skin.FromWorld)); await Wait(0.1); bool safe = Ui.Skin == Admin.Skin.All[0]; _s.Settings.Change(x => x.Look.Theme = "charcoal"); Check("All color themes can be read, with any accent color", pale.Count == 0 && safe, pale.Count == 0 ? $"{Admin.Skin.All.Length} themes" : string.Join(" | ", pale.Distinct().Take(12)));

        var cut = new List<string>(); foreach (var size in new[] { new Vector2(1440, 860), new Vector2(1260, 640), new Vector2(1080, 480) }) { admin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft); admin.Size = size; await Wait(0.3); admin.OpenPage("Dashboard"); admin.Crowd(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); admin.Crowd(); cut.AddRange(admin.Unreachable().Select(x => $"{size.X}x{size.Y} with a long status: {x}")); foreach (var (page, parts) in PageParts) for (int i = 0; i < parts; i++) { admin.OpenPage(page).OpenPart(i); if (page == "Ostriches") admin.Ostriches.ShowFor(two[0].Id, i); await Wait(0.07); cut.AddRange(admin.Unreachable().Select(x => $"{size.X}x{size.Y} {page} {i}: {x}")); } }
        // Sizes that somebody chose in a larger window. The layout has to come to rest with each of them.
        var layout = _s.Settings.Current.Layout; var chosen = (layout.Navigation, layout.Settings, layout.Preview); foreach (var size in new[] { new Vector2(1440, 860), new Vector2(1080, 480), new Vector2(2560, 1380) }) foreach (var (n, r, p) in new[] { (230f, 0f, 689f), (420f, 900f, 2000f), (150f, 432f, 120f), (0f, 0f, 400f) })
        {
            admin.Size = size; _s.Settings.Change(s => (s.Layout.Navigation, s.Layout.Settings, s.Layout.Preview) = (n, r, p)); await Wait(0.4); string Now() => string.Join(",", admin.FindChildren("*", "Container", true, false).OfType<Container>().Where(c => c.IsVisibleInTree()).Take(60).Select(c => c.Size)); string first = Now(); for (int i = 0; i < 4; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); if (Now() != first) { cut.Add($"{size} with {n}/{r}/{p} does not come to rest"); break; } } cut.AddRange(admin.Unreachable().Select(x => $"{size} with {n}/{r}/{p}: {x}"));
        }
        _s.Settings.Change(s => (s.Layout.Navigation, s.Layout.Settings, s.Layout.Preview) = chosen); admin.Size = new Vector2(1080, 480); await Wait(0.3);
        ((RewardsPage)admin.OpenPage("Redeems")).BuildLook(); await Wait(0.2); cut.AddRange(admin.Unreachable().Select(x => "Building a look: " + x)); ((OverlaysPage)admin.OpenPage("Overlays")).Show("reward", false); await Wait(0.2); cut.AddRange(admin.Unreachable().Select(x => "One alert: " + x)); ((OverlaysPage)admin.OpenPage("Overlays")).Show(null, false);
        admin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); Check("Everything can be reached in a small window", cut.Count == 0, string.Join("; ", cut.Take(6)));

        _s.Celebrations.Cancel(); _s.Settings.Change(s => { s.Events.AlwaysShowArrivals = true; s.Events.GateSeconds = 4; s.Events.FenceSeconds = 8; s.Events.FenceStay = false; s.Events.EntrySound = EntrySound.Own; s.Events.EntryOnlyPlates = false; }); await Wait(5); var star = sim.Flock.First(o => !o.Leaving); _s.Celebrations.BringToFront(new(star.Id, star.Profile.DisplayName)); await Until(() => _s.Celebrations.OnStage != null, 60); await Wait(1); float left = star.Behavior.Current!.Remaining; var guest = new Core.Events.ViewerRef("sim:named:guest", "PlainGuest"); _s.Audience.Say(guest, "hi"); await Wait(2.5);
        Check("An arrival pauses the fence and is shown at the gate", _s.Cues.AtGate && _s.Flock.Spotlight == null && left - star.Behavior.Current!.Remaining < 0.3f, $"{left:0.0} s left, then {star.Behavior.Current?.Remaining:0.0}"); await Wait(3); Check("Then the fence goes on", !_s.Cues.AtGate && _s.Flock.Spotlight == star.Id);
        string tune = Core.Alerts.Jingle.For(guest.UserId); byte[] wav; using (var web = new System.Net.Http.HttpClient()) wav = await web.GetByteArrayAsync($"{_s.Alerts.Address}jingle/{tune[7..]}.wav"); bool all = AlertHost.Sounds.All(x => _s.Alerts.PlayEntry(x.Id) == null); _s.Settings.Change(s => { s.Events.EntrySound = EntrySound.Off; s.Events.AlwaysShowArrivals = false; }); Check("Every arrival can have its own sound", _s.Entries.SoundOf(sim.Get(guest.UserId)!.Profile) == "" && wav.Length > 20000 && all, $"{wav.Length / 1024} KB"); _s.Celebrations.Cancel();

        string? bad = _s.Rewards.Save(new Reward { Id = "built", Title = "Sky giant", Kind = RewardKind.Build, Plan = new() { Colors = "own", Feather = "#4aa3d8", Shape = "own", Size = 1.4f, Height = 1.2f } }); _s.Audience.Redeem(guest, "built", ""); await Wait(0.5); var view = _s.Flock.Views[guest.UserId]; Check("A look built by the streamer can be redeemed", bad == null && Math.Abs(view.Scale.X - 1.4f) < 0.01f && Math.Abs(view.Scale.Y - 1.68f) < 0.01f && view.Bird.Profile.Appearance.Feather == "#4aa3d8", $"{bad} scale {view.Scale}"); _s.Rewards.Remove("built");
        _s.Own.Add("Hydrate"); _s.Bus.Post(new Core.Events.OtherRewardRedeemed("own-1", guest, "Hydrate", "", Core.Events.EventOrigin.Simulated)); _s.Audience.Follow(new("sim:named:follower", "NewFollower")); await Wait(0.8); var board = admin.FindChildren("*", "VBoxContainer", true, false).OfType<ActivityBoard>().First(); Check("Own redeems are counted, and Activity lists events", _s.Own.Get("hydrate") is { Count: 1 } && board.Lists(ActivityKind.Points, "PlainGuest", "redeemed Hydrate") && board.Lists(ActivityKind.Events, "NewFollower", "follows")); _s.Own.Remove("Hydrate");
    }

    /// <summary>Closing and opening must leave nothing behind.</summary>
    private async Task Again()
    {
        double mb = 0; int nodes = 0; var log = GameLog.Snapshot().Count(e => e.Level == LogLevel.Error); for (int round = 0; round < 3; round++)
        {
            _s.Settings.Change(s => s.Worlds.Start = round == 0 ? "western" : ""); _s.Audience.ReturningViewers(10); await Wait(1); _app.CloseFarm("Test"); await Wait(1.5); GC.Collect(); await Wait(0.5); bool shut = _app.Farm == null && _app.Welcome!.Visible && OS.LowProcessorUsageMode; using (var web = new System.Net.Http.HttpClient()) shut &= (await web.GetStringAsync("http://localhost:47820/farm")).Contains("farm.js"); int now = (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount), orphans = (int)Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount); double ram = System.Environment.WorkingSet / 1048576.0;
            Check($"Closing the farm returns to the welcome screen, {round + 1}", shut && now < (DisplayServer.GetName() == "headless" ? 60 : 160) && (round == 0 || now <= nodes + 20), $"{now} nodes, {orphans} orphans, {ram:0} MB"); (nodes, mb) = (now, ram); if (round < 2 && DisplayServer.GetName() != "headless")
            {
                // The moving picture: back again with the page, still when that is wanted, gone with the farm.
                var view = _app.Welcome!.GetNode<WelcomeFarm>("WelcomeFarm"); bool alive = await Until(() => view.Alive, 20); await Wait(1); string a = view.Moment; await Wait(1); string b = view.Moment; _s.Settings.Change(s => s.Look.Motion = false); await Wait(1); string c = view.Moment; await Wait(1); string d = view.Moment; _s.Settings.Change(s => s.Look.Motion = true); await Wait(0.5); Check($"The Welcome picture moves, unless movement is off, {round + 1}", alive && a != b && c == d && view.Moment != d, $"{a} / {b} / {c} / {d}"); Shot("welcome-again", GetViewport());
            }
            _app.OpenFarm(); await Until(() => _app.Farm != null, 60); _s = _app.Farm!; if (_app.Welcome!.GetNode<WelcomeFarm>("WelcomeFarm").Alive) Check("The Welcome picture is gone while the farm is open", false); _s.Audience.ReturningViewers(5); await Wait(3); Check($"And it opens again, {round + 1}", _s.Simulation.Flock.Count == 5 && _s.Flock.Views.Count == 5 && _s.Scene.Navigation.IsReady && _s.Simulation.Flock.Any(o => o.Body.Speed > 0), $"{_s.Simulation.Flock.Count} ostriches"); _s.Settings.Change(s => s.Graphics.Glow = round * 0.1f); if (round == 0) Check("The farm opens in the chosen world", _s.Worlds.Current.Id == "western", _s.Worlds.Current.Id); else if (round == 1) { Check("Or in the last one", _s.Worlds.Current.Id == "western", _s.Worlds.Current.Id); }
        }
        Check("Nothing went wrong on the way", GameLog.Snapshot().Count(e => e.Level == LogLevel.Error) == log);
    }

    private (bool First, AdminPanel? Panel) _start;
    private async Task Steps()
    {
        double limit = double.Parse(Args.Value("seconds") ?? "40", System.Globalization.CultureInfo.InvariantCulture); bool pictures = DisplayServer.GetName() != "headless";
        if (Args.Value("size")?.Split('x') is [var sw, var sh]) _s.Settings.Change(s => (s.Broadcast.Width, s.Broadcast.Height) = (int.Parse(sw), int.Parse(sh)));
        if (Args.Value("pictures-only") == "start")
        {
            var desk = _app.Admin!; await Wait(1); Shot("st-card", GetViewport()); _s.Settings.Change(s => s.Look.Theme = "daylight"); desk.ShowLog(); await Wait(0.5); Shot("st-log", GetViewport()); foreach (var x in desk.GetChildren().OfType<Sheet>()) x.QueueFree(); _s.Settings.Change(s => s.Look.Theme = "charcoal"); desk.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopLeft); desk.Size = new Vector2(1080, 480); await Wait(1); Shot("st-small", GetViewport()); desk.Size = GetWindow().Size;
            _s.Audience.AddViewers(3); await Wait(1); desk.OpenPage("Redeems").OpenPart(3); await Wait(0.5); Shot("st-commands", GetViewport()); var events = desk.OpenPage("Events"); events.OpenPart(2); await Wait(0.3); if (events.Entries.FirstOrDefault(e => e.Name.StartsWith("Blocked")) is { } hit) events.Find(hit); await Wait(0.5); Shot("st-words", GetViewport());
            var ed = ((OverlaysPage)desk.OpenPage("Overlays")).Show("sub", true); await Wait(2); Shot("st-guides", ed); return;
        }
        if (Args.Has("pictures-only")) { await Tour(); return; }
        var start = _app.Admin!; await Wait(0.5); bool first = _s.Simulation.Flock.Count > 0 || start.StartCard;
        for (int i = 0; i < 100 && !_s.Scene.Navigation.IsReady; i++) await Wait(0.1);
        Check("Navigation mesh is baked", _s.Scene.Navigation.IsReady, $"{_s.Scene.Navigation.Mesh?.GetPolygonCount()} polygons, {_s.Scene.Navigation.LastBakeMs:0} ms");
        Check("All models load", _s.Assets.Missing.Count == 0, string.Join(",", _s.Assets.Missing));
        var from = new System.Numerics.Vector3(_s.Scene.Config.Spawn[0], 0, _s.Scene.Config.Spawn[1]); var path = new List<System.Numerics.Vector3>();
        var blocked = _s.Scene.Config.Pois.SelectMany(p => p.Slots.Select(q => (p.Id, P: new System.Numerics.Vector3(q[0], 0, q[1])))).Where(x => !_s.Scene.Navigation.TryFindPath(from, x.P, path) || System.Numerics.Vector3.Distance(path[^1], x.P) > 0.3f).Select(x => x.Id).ToList();
        Check("Every point of interest can be reached from the gate", blocked.Count == 0, string.Join(",", blocked));
        var outside = new System.Numerics.Vector3(0, 0, -12.4f); Check("Fences separate inside from outside", !_s.Scene.Navigation.TryFindPath(new(0, 0, -9.8f), outside, path) || Length(path) > 20, $"path length {Length(path):0} m");

        _s.Settings.Change(s => s.Events.GateCamera = false); // arrivals would move the camera under the picture tests
        _start = (first, start);
        int known = _s.Database.ViewerCount(); var saved = known > 0 ? _s.Database.Find("sim:0003") : null; string? feather = saved?.Appearance.Feather; int visits = saved?.Stats.Visits ?? 0;
        _s.Audience.ReturningViewers(50); await Wait(1);
        Check("50 simulated viewers spawn 50 ostriches", _s.Simulation.Flock.Count == 50 && _s.Flock.Views.Count == 50, $"{_s.Simulation.Flock.Count}");
        _s.Audience.ReturningViewers(50); _s.Audience.ReturningViewers(50); await Wait(0.5);
        Check("Repeated chat creates no duplicates", _s.Simulation.Flock.Count == 50 && _s.Simulation.Flock.Select(o => o.Id).Distinct().Count() == 50);
        if (feather != null) { var p = _s.Simulation.Get("sim:0003")!.Profile; Check("Colours and statistics survive a restart", p.Appearance.Feather == feather && p.Stats.Visits == visits + 1, $"{p.Appearance.Feather}, visit {p.Stats.Visits}"); }

        var seen = new HashSet<string>(); int recovered = 0, teleported = 0; using var a = _s.Bus.Subscribe<Core.Events.BehaviorChanged>(e => seen.Add(e.BehaviorId)); using var b = _s.Bus.Subscribe<Core.Events.NavigationRecovered>(e => { recovered++; if (e.Method.StartsWith("moved")) teleported++; });
        if (pictures) { await Wait(Math.Min(6, limit / 4)); Shot("arrival", _s.Output.Picture); }
        ulong t0 = Time.GetTicksMsec(); int f0 = Engine.GetFramesDrawn(); double sim0 = _s.Simulation.Time; await Wait(limit); double secs = (Time.GetTicksMsec() - t0) / 1000.0;
        Check("Ostriches behave autonomously", seen.Count >= 10, $"{seen.Count} behaviors: {string.Join(" ", seen)}");
        float widest = _s.Simulation.Flock.Max(o => o.Body.Position.X) - _s.Simulation.Flock.Min(o => o.Body.Position.X); Check("The flock spreads out", widest > 15, $"{widest:0} m wide");
        Check("No ostrich needed to be teleported", teleported == 0, $"{recovered - teleported} journeys given up, {teleported} teleports in {_s.Simulation.Time - sim0:0} s simulated");
        var w = _s.Scene.Config.World; Check("Every ostrich is inside the world", _s.Simulation.Flock.All(o => o.Body.Position.X >= w[0] && o.Body.Position.X <= w[2] && o.Body.Position.Z >= w[1] && o.Body.Position.Z <= w[3]));
        _report.Add($"INFO  {(Engine.GetFramesDrawn() - f0) / secs:0.0} fps on {RenderingServer.GetVideoAdapterName()}; simulation {_app.SimulationMs:0.00} ms/frame; animation {_s.Flock.SyncMs:0.00} ms/frame; draw calls {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)}; triangles {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame):n0}");
        GD.Print(_report[^1]);

        if (known == 0) Check("No ostrich has any cosmetic by default", _s.Simulation.Flock.All(o => o.Profile.Wardrobe.Unlocked.Count == 0 && o.Profile.Wardrobe.Worn.Count == 0));
        Check("Every cosmetic model loads", _s.Cosmetics.Catalog.Items.All(i => _s.Assets.Cosmetic(i.ModelName) != null), $"{_s.Cosmetics.Catalog.Items.Count} items");
        var fan = new Core.Events.ViewerRef("sim:0007", _s.Simulation.Get("sim:0007")!.Profile.DisplayName); var wardrobe = _s.Simulation.Get("sim:0007")!.Profile.Wardrobe;
        if (known > 0) Check("Cosmetics survive a restart", wardrobe.In(Core.Model.CosmeticSlot.Hat) == "top_hat" && wardrobe.Owns("striped_scarf"));
        else
        {
            _s.Audience.Redeem(fan, "unlock_hat", "Top Hat"); _s.Audience.Redeem(fan, "unlock_neck", "scarf"); await Wait(0.5);
            Check("A channel point redemption unlocks and puts on an item", wardrobe.In(Core.Model.CosmeticSlot.Hat) == "top_hat" && wardrobe.In(Core.Model.CosmeticSlot.Neck) == "striped_scarf");
        }

        string? PlateOf(string id) => _s.Database.Find(id) is { } p ? _s.Nameplates.Resolve(p.Plates)?.Plate.Id : null;
        if (known == 0)
        {
            Check("First-time chatters have the first-time plate", PlateOf("sim:0012") == "first_timer");
            _s.Audience.SayAs(_s.Audience.Named(1), "hi", Core.Model.ViewerRoles.Moderator); _s.Audience.SayAs(_s.Audience.Named(2), "hi", Core.Model.ViewerRoles.Vip); _s.Audience.Redeem(_s.Audience.Named(3), "plate_neon", ""); _s.Audience.Redeem(_s.Audience.Named(4), "plate_gold", ""); await Wait(0.5);
            Check("Moderator, VIP and redeemed plates are shown", PlateOf("sim:0001") == "moderator" && PlateOf("sim:0002") == "vip" && PlateOf("sim:0003") == "neon" && PlateOf("sim:0004") == "royal_gold");
        }
        if (known == 0)
        {
            _s.Settings.Change(s => s.Population.MaxActive = 60); _s.Audience.Raid("SomeStreamer", 7); await Wait(4);
            var party = _s.Simulation.Flock.Where(o => o.Id.StartsWith("sim:raid:")).ToList(); Check("A raid party shares one raid plate", party.Count == 7 && party.All(o => _s.Nameplates.Resolve(o.Profile.Plates) is { Plate.Id: "raid_pirate", Caption: "Raided with SomeStreamer" }) && PlateOf("sim:named:somestreamer") == "raid_pirate", $"{party.Count} raiders");
        }
        else Check("Nameplates survive a restart", PlateOf("sim:0001") == "moderator" && PlateOf("sim:0004") == "royal_gold" && PlateOf("sim:0012") != "first_timer");

        {
            var own = _s.Camera.Capture("own"); string mood = "I love this farm so much, best birds on the internet. Keep it up! [b]not bold[/b]"; _s.Settings.Change(s => s.Events.FenceSeconds = 8);
            _s.Audience.Subscribe(_s.Audience.Named(20), Core.Events.SubscriptionKind.Resub, 14, mood); _s.Audience.Subscribe(_s.Audience.Named(21), Core.Events.SubscriptionKind.Gift, 5, ""); _s.Audience.Subscribe(_s.Audience.Named(22), Core.Events.SubscriptionKind.New, 1, "First time subbing, hello everyone!");
            double t = 0; float faded = 0; bool jumped = false; int most = 0; var stood = new HashSet<int>(); bool gateSeen = false; var fg = _s.Scene.Config.Cameras.First(c => c.Name == "Foreground"); bool Near(CameraPresetConfig c) => _s.Camera.Camera.Position.DistanceTo(new Vector3(c.Position[0], c.Position[1], c.Position[2])) < 0.05f;
            _s.Settings.Change(s => { s.Events.GateCamera = true; s.Population.MaxActive = 80; }); bool sent = false; int shotFor = -1;
            while (t < 120 && (_s.Celebrations.Shows.Count > 0 || t < 1))
            {
                await Wait(0.1); t += 0.1; var up = Enumerable.Range(20, 3).Where(i => _s.Simulation.Get($"sim:{i:0000}")?.Body is { Hopping: false } h && h.Position.Y > 1).ToList(); most = Math.Max(most, up.Count); faded = Math.Max(faded, _s.Flock.FadeNow); stood.UnionWith(up);
                if (up.Count == 1 && !sent) { sent = true; _s.Audience.SayAs(new("sim:named:late", "LateModerator"), "hi", Core.Model.ViewerRoles.Moderator); }
                if (sent) gateSeen |= _s.Camera.Camera.Position.DistanceTo(new Vector3(fg.Position[0], fg.Position[1], fg.Position[2])) > 0.05f && t > 12;
                if (pictures && up.Count == 1 && up[0] != shotFor && _s.Simulation.Get($"sim:{up[0]:0000}")!.Behavior.Current is { Remaining: < 5 }) { shotFor = up[0]; Shot($"fence-show-{up[0]}", _s.Output.Picture); }
                if (pictures && !jumped && _s.Simulation.Get("sim:0020")!.Body is { Hopping: true, HopProgress: > 0.4f and < 0.75f }) { jumped = true; await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); Shot("fence-jump", _s.Output.Picture); }
            }
            Check("Subscriber, resubscriber and gifter take turns on the fence, one at a time", most == 1 && stood.Count == 3, $"{t:0} s for all three"); Check("A plated arrival does not take the camera from the fence", sent && !gateSeen);
            for (t = 0; t < 20 && _s.Camera.Automatic; t += 0.5) await Wait(0.5); await Wait(1.8);
            Check("Everyone else fades while one is on the fence, and comes back", Math.Abs(faded - _s.Settings.Current.Events.SpotlightFade) < 0.01f && _s.Flock.FadeNow == 0, $"faded by {faded * 100:0}%");
            Check("They jump back and the camera returns to the streamer's view", Enumerable.Range(20, 3).All(i => _s.Simulation.Get($"sim:{i:0000}")!.Body.Position.Y == 0) && Near(own));
            _s.Settings.Change(s => { s.Events.FenceSeconds = 30; s.Events.GateCamera = true; s.Events.GateSeconds = 6; s.Population.MaxActive = 80; });
            var gate = _s.Scene.Config.Cameras.First(c => c.Name == "Gate"); bool At(CameraPresetConfig c) => _s.Camera.Camera.Position.DistanceTo(new Vector3(c.Position[0], c.Position[1], c.Position[2])) < 0.05f;
            _s.Audience.SayAs(new("sim:named:gatemod", "GateModerator"), "hi", Core.Model.ViewerRoles.Moderator); await Wait(4.2); Check("An arrival with a nameplate moves the camera to the gate", _s.Camera.Automatic && At(gate)); if (pictures) Shot("gate-arrival", _s.Output.Picture);
            await Wait(5); Check("And back again", !_s.Camera.Automatic && At(own));
            _s.Audience.SayAs(new("sim:named:gatevip", "GateVip"), "hi", Core.Model.ViewerRoles.Vip); await Wait(2.5); _s.Camera.Edit(c => c.Position += Vector3.Up); var mine = _s.Camera.Capture("mine"); await Wait(7); Check("A camera the streamer has moved is left alone", !_s.Camera.Automatic && At(mine));
            _s.Camera.Apply(own, false); _s.Settings.Change(s => { s.Events.GateCamera = false; s.Events.GateSeconds = 8; });
        }

        {
            // Worlds: every one of them by hand once, then by program.
            async Task Reach(string id, double max = 40) { for (double t = 0; t < max && (_s.Worlds.Current.Id != id || _s.Worlds.Next != null); t += 0.1) await Wait(0.1); }
            var places = _s.Simulation.Flock.ToDictionary(o => o.Id, o => o.Body.Position); _s.Settings.Change(s => { s.Worlds.TransitionSeconds = 1; s.Worlds.Delay = 1; s.Worlds.Rules.Clear(); }); var failed = new List<string>(); int changes = 0; using var c = _s.Bus.Subscribe<Core.Events.WorldChanged>(_ => changes++);
            var round = _s.Worlds.Catalog.Worlds.Skip(pictures ? 23 : 1).Append(_s.Worlds.Catalog.Worlds[0]).ToList(); // drawing all of them takes long without a graphics card
            foreach (var x in round) { _s.Worlds.Choose(x.Id); await Reach(x.Id); if (_s.Scene.World.Id != x.Id) failed.Add(x.Id); }
            Check("Every world can be shown", failed.Count == 0 && changes == round.Count, $"{changes} changes {string.Join(",", failed)}"); Check("Ostriches stay in the farm through every change", places.Keys.All(k => _s.Simulation.Get(k) != null) && teleported == 0);
            _s.Worlds.Programs.Pretend = (["obs64", "witcher3"], "witcher3"); _s.Settings.Change(s => { s.Worlds.Rules.Add(new WorldRule { Program = "Witcher3.exe", World = "kingdom" }); s.Worlds.Rules.Add(new WorldRule { Program = "sot.exe", World = "pirate" }); });
            await Reach("kingdom"); Check("A listed program brings its world", _s.Worlds.Current.Id == "kingdom");
            _s.Worlds.Programs.Pretend = (["obs64", "witcher3", "sot"], "sot"); await Reach("pirate"); bool second = _s.Worlds.Current.Id == "pirate"; _s.Worlds.Programs.Pretend = (["obs64"], "obs64"); await Reach("farm"); Check("Another program takes over, and closing it returns your own world", second && _s.Worlds.Current.Id == "farm");
            _s.Worlds.Programs.Pretend = null; _s.Settings.Change(s => { s.Worlds.Rules.Clear(); s.Worlds.TransitionSeconds = 3.5f; s.Worlds.Delay = 3; });
            try { var list = ProgramWatcher.Candidates(); _s.Worlds.Programs.Tick(9, true); for (int i = 0; i < 40 && _s.Worlds.Programs.Running.Count == 0; i++) { await Wait(0.1); _s.Worlds.Programs.Tick(0, true); } Check("Running programs can be read", list.Count > 0 && _s.Worlds.Programs.Running.Count > 0, $"{_s.Worlds.Programs.Running.Count} programs"); } catch (Exception e) { Check("Running programs can be read", false, e.Message); }
        }

        await Extras(pictures);
        var one = _s.Simulation.Flock.First(o => !o.Leaving); _s.Flock.Select(one.Id);
        Check("Administrator can trigger a behavior", _s.Simulation.RequestBehavior(one.Id, new BehaviorRequest("dance", BehaviorPriority.Administrative, "test")) && one.Behavior.Current?.Definition.Id == "dance");
        Check("Lower priority cannot interrupt", !_s.Simulation.RequestBehavior(one.Id, new BehaviorRequest("eat", BehaviorPriority.ViewerCommand, "test")));

        var before = _s.Camera.Capture("x"); _s.Camera.Edit(c => { c.Position = new Vector3(5, 6, 14); c.RotationDegrees = new Vector3(-12, 20, 0); }); _s.Camera.SavePreset("smoke test"); _s.Camera.Apply(before, false);
        var preset = _s.Camera.Presets().First(p => p.Preset.Name == "smoke test").Preset; _s.Camera.Apply(preset, false);
        Check("Camera can be moved, saved and restored", _s.Camera.Camera.Position.DistanceTo(new Vector3(5, 6, 14)) < 0.01f && Mathf.Abs(_s.Camera.Camera.RotationDegrees.Y - 20) < 0.01f);
        _s.Camera.DeletePreset("smoke test"); _s.Camera.Apply(before, false);
        _s.Output.Open(); Check("Broadcast is a separate window from the controls", _s.Output.IsOpen && GetWindow().Title != BroadcastOutput.WindowTitle);

        if (pictures)
        {
            var admin = _app.Admin!;
            foreach (var p in new[] { "Overview", "Foreground", "Barn yard", "Gate" }) { _s.Camera.Apply(_s.Scene.Config.Cameras.First(c => c.Name == p), false); await Wait(0.6); Shot("view-" + p.ToLowerInvariant().Replace(' ', '-'), _s.Output.Picture); }
            _s.Camera.Apply(_s.Scene.Config.Cameras[0], false);
            for (int part = 0; part < 4; part++) { admin.OpenPage("Ostriches"); admin.Ostriches.ShowFor(fan.UserId, part); await Wait(0.6); Shot("control-ostrich-" + part, GetViewport()); }
            int turn = 0; foreach (var o in _s.Simulation.Flock.Skip(5)) { var all = _s.Nameplates.Catalog.Plates; if (++turn % 3 != 0) { _s.Nameplates.Set(o.Profile, all[turn * 7 % all.Count].Id); if (all[turn * 7 % all.Count].Kind == PlateKind.Raid) o.Profile.Plates.Grant(all[turn * 7 % all.Count].Id, new(System.DateTimeOffset.UtcNow, "raid", "SomeStreamer")); } }
            foreach (var p in new[] { "Overview", "Foreground" }) { _s.Camera.Apply(_s.Scene.Config.Cameras.First(c => c.Name == p), false); await Wait(1.2); Shot("plates-" + p.ToLowerInvariant(), _s.Output.Picture); }
            var dress = new Core.Model.Rng(3); foreach (var o in _s.Simulation.Flock.Where(o => o.Id != fan.UserId)) foreach (var slot in System.Enum.GetValues<Core.Model.CosmeticSlot>()) { var c = _s.Cosmetics.Catalog.In(slot).ToList(); _s.Cosmetics.Set(o.Profile, slot, dress.Unit() < 0.75f ? c[dress.Int(c.Count)].Id : null); }
            foreach (var p in new[] { "Overview", "Foreground", "Barn yard" }) { _s.Camera.Apply(_s.Scene.Config.Cameras.First(c => c.Name == p), false); await Wait(0.6); Shot("dressed-" + p.ToLowerInvariant().Replace(' ', '-'), _s.Output.Picture); }
            _report.Add($"INFO  everyone dressed: draw calls {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)}; triangles {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame):n0}"); GD.Print(_report[^1]);
            _s.Camera.Apply(_s.Scene.Config.Cameras[0], false);
            for (int part = 0; part < 5; part++) { admin.OpenPage("Worlds").OpenPart(part); await Wait(0.6); Shot("control-worlds-" + part, GetViewport()); }
            foreach (var p in new[] { "Dashboard", "Redeems", "Events", "Scenes", "Twitch and OBS", "Graphics", "App and storage", "Developer tools" }) { admin.OpenPage(p); await Wait(0.6); Shot("control-" + p.ToLowerInvariant().Replace(' ', '-'), GetViewport()); }
            _s.Scene.Light.SetHour(22.5f); await Wait(0.6); Shot("view-night", _s.Output.Picture); _s.Scene.Light.SetHour(15.5f);
            _s.NavDebug.Visible = true; await Wait(0.6); Shot("view-navigation", _s.Output.Picture); _s.NavDebug.Visible = false;
            _s.Settings.Change(s => s.Broadcast.Transparent = true); await Wait(0.8); var img = _s.Output.Picture.GetTexture().GetImage(); img.SavePng(Path.Combine(_dir, "view-transparent.png")); Check("Transparent output has an empty sky", img.GetPixel(img.GetWidth() / 2, 4).A < 0.02f); _s.Settings.Change(s => s.Broadcast.Transparent = false);
        }
    }

    /// <summary>Steers towards a point until it is reached.</summary>
    private async Task DriveTo(float x, float z, double max = 8)
    {
        var y = _s.Yard.Yard; _app.Drive(true); _driving = true;
        for (double t = 0; t < max && new Vector2(x - y.Position.X, z - y.Position.Z).Length() > 1.5f; t += 0.05) { float want = MathF.IEEERemainder(MathF.Atan2(x - y.Position.X, z - y.Position.Z) - y.Yaw, MathF.Tau); _throttle = 1; _steer = Math.Clamp(want * 1.6f, -1, 1); await Wait(0.03); }
        _throttle = _steer = 0;
    }
    private bool _driving; private float _throttle, _steer;
    // Runs after the preview has read the real keyboard.
    public override void _Process(double delta) { if (_driving && _s?.Yard is { } v) (v.Yard.Throttle, v.Yard.Steer) = (_throttle, _steer); }

    /// <summary>Find Ostrich, carrying, no time limit on the fence, conversations, and the hills.</summary>
    private async Task Together()
    {
        var admin = _app.Admin!; var sim = _s.Simulation; var was = _s.Settings.Current.Chat.Background; _s.Settings.Change(s => { s.Events.FenceStay = true; s.Events.GateCamera = false; s.Chat.Background = true; s.Chat.History = true; s.Chat.Seconds = 600; }); _s.Celebrations.Cancel(); Core.Events.ViewerRef zed = new("sim:named:zedwick", "Zedwick"), yan = new("sim:named:yanni", "Yanni"); foreach (var v in new[] { zed, yan }) _s.Audience.Say(v, "hi"); await Wait(16);
        admin.OpenPage("Dashboard"); _s.Flock.Select(null); var box = admin.Finder.Box; box.Text = "zedw"; box.EmitSignal(LineEdit.SignalName.TextChanged, box.Text); bool offers = admin.Finder.Found.Count == 1; box.EmitSignal(LineEdit.SignalName.TextSubmitted, box.Text); await Wait(0.3); Check("Find Ostrich suggests and selects a chatter", offers && _s.Flock.SelectedId == zed.UserId && admin.Showing == admin.Ostriches && box.Text == "");
        _s.Celebrations.BringToFront(zed); bool up = await Until(() => _s.Celebrations.OnStage == zed.UserId, 60); await Wait(_s.Settings.Current.Events.FenceSeconds + 6); bool kept = _s.Celebrations.OnStage == zed.UserId && OstrichesPage.KeptBy(_s, zed.UserId) != null; for (int i = 1; i <= 3; i++) { _s.Audience.Say(zed, "line " + i); await Wait(0.5); } Check("Sent to the fence by you, an ostrich stays, and its messages stack up", up && kept && _s.Chat.Stack.Count == 3, $"{_s.Chat.Stack.Count} lines, {OstrichesPage.KeptBy(_s, zed.UserId)}");
        OstrichesPage.Free(_s, zed.UserId); Check("Free lets it jump down", await Until(() => sim.Get(zed.UserId) is { Body.Raised: false } && OstrichesPage.KeptBy(_s, zed.UserId) == null, 15));
        var pane = admin.Preview; pane.Test = true; pane.Grip(zed.UserId); await Wait(1); bool held = pane.Carrying == zed.UserId && sim.Get(zed.UserId) is { Carried: true, Body.Position.Y: > 0.15f }; pane.Test = false; await Wait(3); Check("The selected ostrich can be picked up and put down", held && sim.Get(zed.UserId) is { Carried: false, Body: { Raised: false, Position.Y: 0 } }, $"held {held}, at {sim.Get(zed.UserId)?.Body.Position}");
        _s.Audience.Say(zed, "@Yanni hey there"); float Gap() => System.Numerics.Vector3.Distance(sim.Get(zed.UserId)!.Body.Position, sim.Get(yan.UserId)!.Body.Position); Check("Two chatters who talk get together and become closer", await Until(() => Gap() < 4 && _s.Social.Between(zed.UserId, yan.UserId) is { Points: > 0 }, 40) && _s.Database.Relations(yan.UserId).Count == 1, $"{Gap():0.0} m apart"); _s.Settings.Change(s => { s.Chat.Background = was; s.Chat.History = false; });
        var y = _s.Yard.Yard; var wrong = new List<string>(); var rng = new Rng(5); float highest = 0; _s.Settings.Change(s => { s.Vehicle.TopSpeed = 20; s.Vehicle.Bump = 50; }); await Wait(0.2); await DriveTo(20, -6); await DriveTo(18, -40); await DriveTo(4, -62); highest = y.Position.Y; _s.Settings.Change(s => s.Vehicle.TopSpeed = 150); _app.Drive(true); _driving = true; for (int i = 0; i < 60; i++) { (_throttle, _steer) = (rng.Unit() < .85f ? 1 : -1, rng.Range(-.6f, .6f)); await Wait(0.5); var p = y.Position; var b = y.Bounds; highest = Math.Max(highest, p.Y); if (p.X < b[0] || p.X > b[2] || p.Z < b[1] || p.Z > b[3] || p.Y < _s.Scene.Surface(p.X, p.Z) - 0.05f) wrong.Add($"{p}"); }
        _throttle = _steer = 0; _driving = false; _app.Drive(false); Check("At 540 km/h the vehicle climbs the hills and never leaves the map", wrong.Count == 0 && highest > 2, $"highest {highest:0.0} m {string.Join(' ', wrong.Take(3))}"); await Wait(1);
        // An aggressive ostrich may shove somebody at any moment, which is a short stumble too. So everybody only has to be seen on their feet once.
        var down = sim.Flock.Where(o => !o.Leaving).Select(o => o.Id).ToHashSet(); await Until(() => { down.RemoveWhere(id => sim.Get(id) is not { Leaving: false, Body.Dazed: true }); return down.Count == 0; }, 12); var odd = sim.Flock.Where(o => !o.Leaving && (down.Contains(o.Id) || o.Body.Position.Z > 9.7f)).ToList(); Check("Nobody is hurt by silly bumps", odd.Count == 0, string.Join(" ", odd.Select(o => $"{o.Id} {o.Body.Position} {o.Body.Dazed} {o.Behavior.Current?.Definition.Id}"))); _s.Settings.Change(s => { s.Vehicle.TopSpeed = 8; s.Vehicle.Bump = 1; }); _s.Yard.Restore(); await Wait(1); Check("The parked vehicle sleeps", y.Asleep);
    }

    private async Task Extras(bool pictures)
    {
        await Together();
        var y = _s.Yard.Yard; int polygons = _s.Scene.Navigation.Mesh.GetPolygonCount(), birds = _s.Simulation.Flock.Count; int bumps = 0; y.Bumped += (_, _) => bumps++; _s.Settings.Change(s => s.Vehicle.TopSpeed = 10);
        await DriveTo(4, 0); await DriveTo(-6, 4); await DriveTo(-6, 13, 4); _s.Yard.Yard.Handbrake = false; await DriveTo(4, 11, 3); if (pictures) Shot("vehicle", _s.Output.Picture); int broken = y.Objects.Count(o => o.Down); Check("The vehicle breaks fences and leaves marks", broken > 0 && _s.Yard.GetChildren().OfType<World.TireMarks>().First().Count > 40, $"{broken} down, {bumps} ostriches bumped"); _driving = false; _app.Drive(false); await Wait(4);
        var e = _s.Scene.Config.World; Check("Bumped ostriches are all still here, inside their walking area", _s.Simulation.Flock.Count == birds && _s.Simulation.Flock.All(o => o.Leaving || o.Body.Position.Z < 9.4f), $"{birds}, {_s.Simulation.Flock.Count} {string.Join(" ", _s.Simulation.Flock.Where(o => !o.Leaving && o.Body.Position.Z >= 9.4f).Select(o => $"{o.Id} {o.Body.Position} {o.Body.Dazed} {o.Behavior.Current?.Definition.Id}"))}"); Check("Paths are planned around the parked vehicle", y.Moved && !_s.Scene.Navigation.TryFindPath(new(0, 0, 0), y.Position, new()) || y.Position.Z > 9.5f);
        _s.Worlds.Choose("horror"); for (int i = 0; i < 200 && (_s.Worlds.Next != null || _s.Worlds.Current.Id != "horror"); i++) await Wait(0.1); Check("A new world repairs everything", y.Objects.All(o => !o.Down) && !y.Moved && _s.Yard.GetChildren().OfType<World.TireMarks>().First().Count == 0, $"{y.Objects.Count(o => o.Id.StartsWith("loose."))} gravestones to knock over"); _s.Worlds.Choose("farm"); for (int i = 0; i < 200 && _s.Worlds.Next != null; i++) await Wait(0.1);

        var victim = _s.Simulation.Flock.First(o => !o.Leaving && !o.Body.Raised); string id = victim.Id; var who = new Core.Events.ViewerRef(id, victim.Profile.DisplayName); _s.Bus.Post(new Core.Events.ViewerBanned("ban", who, true, "", Core.Events.EventOrigin.Simulated)); float high = 0; bool shot = false; for (double t = 0; t < 14 && _s.Simulation.Get(id) != null; t += 0.05) { await Wait(0.05); high = Math.Max(high, _s.Simulation.Get(id)?.Body.Position.Y ?? 0); if (pictures && !shot && high > 2.5f) { shot = true; Shot("abduction", _s.Output.Picture); } }
        _s.Audience.Say(who, "let me in"); await Wait(0.5); Check("A banned chatter is taken by the UFO and stays away", high > 5 && _s.Simulation.Get(id) == null, $"lifted {high:0.0} m"); _s.Bus.Post(new Core.Events.ViewerUnbanned(who)); await Wait(0.2);

        var hold = _s.Simulation.Flock.First(o => !o.Leaving && o.Behavior.Current?.Definition.Id != "enter"); _s.Simulation.RequestBehavior(hold.Id, new BehaviorRequest("dance", BehaviorPriority.Administrative, "test") { Hold = true }); await Wait(20); Check("A chosen behavior is kept", hold.Behavior.Current?.Definition.Id == "dance"); hold.Behavior.Clear(hold.Body, _s.Simulation);
        string? wrong = _s.Rewards.Save(new Reward { Id = "smoke", Title = "Smoke crown", Cost = 5, Kind = RewardKind.Item, Item = "crown" }); var fan = _s.Audience.Named(30); _s.Audience.Redeem(fan, "smoke", ""); await Wait(0.3); Check("A reward made in the app works at once", wrong == null && _s.Simulation.ProfileFor(fan).Wardrobe.Owns("crown"), wrong ?? ""); _s.Rewards.Remove("smoke");
        var t0 = _s.Texts.Get("gate.name")!; _s.Texts.Save(t0 with { Text = "SMOKE" }); int n = _s.Signs.Count; _s.Texts.Restore("gate.name"); Check("Signs stand in the world and can be changed and restored", n >= 3 && _s.Texts.Get("gate.name")!.Text == t0.Text && _s.Database.GetSetting("texts") != "", $"{n} signs");
        var home = _s.Camera.Capture("x"); _s.Hotkeys.Go("Top down"); await Wait(2); Check("A camera shortcut moves the camera", _s.Camera.Camera.Position.Y > 30); _s.Camera.Apply(home, false);
        // The bottom overlay: the same ostriches on a field of their own, as wide as the picture at every size. The farm does not notice.
        {
            var low = _s.Low; _s.Sources.KeepDrawing = true; await Wait(1); bool all = true; string told = ""; var farm = _s.Simulation.Flock.ToDictionary(o => o.Id, o => o.Body.Position);
            foreach (float size in new[] { 1f, 0.15f, 2.5f, 0.5f })
            {
                _s.Settings.Change(s => s.Overlay.Size = size); float left = 0, right = 0; for (int t = 0; t < 20; t++) { await Wait(0.5); foreach (var o in low.Strip.Sim.Flock.Where(o => !o.Leaving)) { left = Math.Min(left, o.Body.Position.X); right = Math.Max(right, o.Body.Position.X); } } float half = low.Strip.Width / 2; int here = low.Strip.Sim.Flock.Count(o => !o.Leaving), there = _s.Simulation.Flock.Count(o => !o.Leaving && !o.Abducted);
                all &= Math.Abs(here - there) <= 1 && right > half * 0.45f && left < -half * 0.45f && right < half + 3 && low.Flock.Views.Count == low.Strip.Sim.Flock.Count; told += $"{size * 100:0}%: {here} of {there} ostriches from {left / half * 100:0}% to {right / half * 100:0}%; ";
            }
            Check("The bottom overlay is as wide as the picture at every size", all, told); Check("The farm stays as it is meanwhile", !_s.Output.Stage.TransparentBg && _s.Scene.Objects.Values.All(o => o.Visible) && _s.Simulation.Flock.Any(o => o.Body.Position.Z < 0), $"{low.SimulationMs:0.00} ms per frame for the second field");
            var s0 = _s.Simulation.Flock.First(o => !o.Leaving && o.Behavior.Current?.Definition.Id != "enter"); _s.Celebrations.BringToFront(new Core.Events.ViewerRef(s0.Id, s0.Profile.DisplayName)); _s.Settings.Change(s => (s.Overlay.Scenery, s.Overlay.StarSize) = (OverlayScenery.Nothing, 3)); bool up = await Until(() => _s.Celebrations.OnStage == s0.Id && low.Strip.OnStage == s0.Id, 60); await Wait(2); var big = low.Flock.Views.GetValueOrDefault(s0.Id); bool grown = big != null && big.Scale.X > s0.Profile.Appearance.BodyScale * 2.5f, fence = low.FenceVisible; _s.Celebrations.Cancel(); bool down = await Until(() => low.Strip.OnStage == null && !low.FenceVisible, 20);
            Check("A show on the fence is shown in the overlay too", up && grown && fence && down, $"up {up}, larger {grown}, fence {fence}, down {down}"); _s.Settings.Change(s => s.Overlay = new()); _s.Sources.KeepDrawing = false;
        }
        bool every = true; foreach (var (style, _) in OstrichStyles.All.Append((OstrichStyles.Mixed, ""))) { _s.Settings.Change(s => s.Graphics.OstrichStyle = style); await Wait(0.1); every &= _s.Flock.Views.Count == _s.Simulation.Flock.Count; } foreach (var item in _s.Cosmetics.Catalog.Items) if (_s.Assets.Cosmetic(item.ModelName) is { } c) every &= _s.Flock.Styles.Get("voxel").Wear(c.Mesh).GetFaces().Length > 0 && _s.Flock.Styles.Get("wire").Wear(c.Mesh).GetFaces().Length > 0; Check("Every ostrich style works, also for all cosmetics", every, $"{OstrichStyles.All.Length} styles"); _s.Settings.Change(s => s.Graphics.OstrichStyle = "normal");
        using (var web = new System.Net.Http.HttpClient())
        {
            string page = await web.GetStringAsync(_s.Alerts.Address), script = await web.GetStringAsync(_s.Alerts.Address + "events.js"); int sounds = 0; foreach (var a in _s.Alerts.Book.All.Where(a => a.Sound != "")) sounds += (await web.GetByteArrayAsync(_s.Alerts.Address + "media/" + Core.Alerts.AlertServer.Key(Release.Shared($"sounds/{a.Sound[8..]}.ogg")))).Length > 3000 ? 1 : 0; int font = (await web.GetByteArrayAsync(_s.Alerts.Address + "font/luckiest-guy")).Length;
            Check("The overlay page, its sounds and fonts are served", page.Contains("Ostrich Farm Overlays") && script.Length > 5000 && sounds == _s.Alerts.Book.All.Count(a => a.Sound != "") && font > 5000, $"{sounds} sounds");
        }
        using (var web = new System.Net.Http.HttpClient()) { bool all = true; foreach (var view in new[] { "farm", "bottom", "overlays" }) all &= (await web.GetStringAsync(_s.Alerts.AddressOf(view))).Contains(view == "overlays" ? "events.js" : "farm.js"); Check("Farm, bottom overlay and overlays have an address for OBS", all && (await web.GetStringAsync(_s.Alerts.Address + "farm.js")).Length > 3000 && (await web.GetStringAsync(_s.Alerts.Address + "farm.css")).Length > 50); }
        using (var low = new System.Net.WebSockets.ClientWebSocket())
        {
            low.Options.SetRequestHeader("Origin", _s.Alerts.Address.TrimEnd('/')); await low.ConnectAsync(new Uri(_s.Alerts.Address.Replace("http", "ws") + "live?view=bottom"), default); await Wait(1.5); bool on = _s.Low.Running && _s.Low.Strip.Sim.Flock.Count > 0 && !_s.Settings.Current.SeeThrough && _s.Sources.Watched("bottom") && !_s.Sources.Watched("farm"); low.Abort(); ulong t = Time.GetTicksMsec(); while (_s.Low.Running && Time.GetTicksMsec() - t < 20000) await Wait(0.2);
            Check("The bottom overlay source works beside the normal view, and stops when nobody watches", on && !_s.Low.Running && _s.Low.Strip.Sim.Flock.Count == 0 && _s.Low.Flock.Views.Count == 0);
        }
        {
            var admin = _app.Admin!; var scene = admin.OpenPage("Worlds"); string was = _s.Worlds.Current.Id; bool Offered() => scene.Entries.Any(e => e.Name == "Time of day"); bool plain = !_s.Scene.Light.Fixed == Offered(); _s.Settings.Change(s => s.Worlds.TransitionSeconds = 1);
            foreach (var w in new[] { "horror", "farm" }) { _s.Worlds.Choose(w); for (int i = 0; i < 150 && (_s.Worlds.Next != null || _s.Worlds.Current.Id != w); i++) await Wait(0.1); plain &= Offered() == !_s.Scene.Light.Fixed; if (w == "horror") plain &= !Offered(); } if (was != "farm") { _s.Worlds.Choose(was); for (int i = 0; i < 150 && _s.Worlds.Current.Id != was; i++) await Wait(0.1); }
            Check("Light is only offered in worlds that can change it", plain); var words = admin.OpenPage("Events").FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Where(l => l.PlaceholderText.StartsWith("word,")).ToList(); Check("Blocked words are hidden until clicked", words is [{ Secret: true }]);
        }
        {
            var d = _s.Diagnostics; await Wait(1.5); d.Every = 1; d.Record(true); await Wait(3.5); string at = d.File!; d.Record(false); var rows = System.IO.File.ReadAllLines(at); var x = d.Samples[^1]; int cols = rows[0].Split(',').Length;
            Check("Start, worlds, processor and memory are measured and recorded", Diagnostics.ReadyMs > 0 && Diagnostics.Startup.Count >= 8 && d.Worlds.Any(l => l.World == "Horror" && l.TotalMs >= l.BuildMs && l.BuildMs > 0 && l.FilesMs >= 0) && x.RamMb > 50 && d.Samples.Any(q => q.Cpu > 0) && rows.Length >= 3 && rows.All(r => r.Split(',').Length == cols) && d.Report().Contains("Horror"), $"ready after {Diagnostics.ReadyMs:0} ms, {x.RamMb:0} MB, {rows.Length} lines"); System.IO.File.Delete(at);
        }
        using (var screen = new System.Net.WebSockets.ClientWebSocket())
        {
            screen.Options.SetRequestHeader("Origin", _s.Alerts.Address.TrimEnd('/')); await screen.ConnectAsync(new Uri(_s.Alerts.Address.Replace("http", "ws") + "live"), default); _s.Settings.Change(s => s.Alerts.Enabled = true); _s.Alerts.Director.Clear(); await Wait(2); var seen = new System.Text.StringBuilder(); var read = System.Threading.Tasks.Task.Run(async () => { var b = new byte[65536]; try { while (true) { var r = await screen.ReceiveAsync(b, default); lock (seen) seen.Append(System.Text.Encoding.UTF8.GetString(b, 0, r.Count)); } } catch { } });
            _s.Bus.Post(new Core.Events.RaidReceived("alert-test", new("sim:named:big", "BigStreamer"), 1234, Core.Events.EventOrigin.Simulated)); bool head = false; for (int i = 0; i < 60; i++) { await Wait(0.05); head |= _s.Alerts.Head.Running; } string got; lock (seen) got = seen.ToString();
            Check("A raid reaches the overlay page with name, number and talking ostrich", got.Contains("BigStreamer is raiding!") && got.Contains("With 1") && got.Contains("\"part\":\"head\"") && head); _s.Alerts.Director.Clear(); screen.Abort();
        }
        {
            var o = (OverlaysPage)_app.Admin!.OpenPage("Overlays"); var b = _s.Alerts.Book; int had = b.All.Count; b.Save(b.Get("raid")! with { Id = "mine", Name = "Mine" }); bool made = b.Get("mine") != null; o.Delete("mine"); o.Delete("raid"); Check("Own alerts can be deleted, included ones cannot", made && b.Get("mine") == null && b.Get("raid") != null && b.All.Count == had);
            bool editable = true; foreach (var part in Core.Alerts.Alert.Parts.Append("sound")) { var ed = o.Show("raid", true); ed.Part = part; await Wait(0.1); if (ed.Part != part || !ed.Visible) editable = false; } o.Show("raid", true).Hide(); Check("The editor opens every part of an alert", editable);
            _s.Audience.SayAs(new("sim:named:boss", "TheBoss"), "my own farm", Core.Model.ViewerRoles.Broadcaster); await Wait(0.5); var boss = _s.Simulation.ProfileFor(new("sim:named:boss", "TheBoss")); Check("The streamer gets the Broadcaster plate", _s.Nameplates.Resolve(boss.Plates)?.Plate.Id == "broadcaster");
            _s.Settings.Change(s => s.Worlds.TransitionSeconds = 1); var got = new List<Core.Events.RewardResolved>(); _s.Bus.Subscribe<Core.Events.RewardResolved>(got.Add); _s.Audience.Redeem(new("sim:named:boss", "TheBoss"), "change_world", "western"); bool there2 = await Until(() => _s.Worlds.Current.Id == "western" && _s.Worlds.Next == null, 90); Check("Channel points change the world", there2 && got.Any(r => r.Accepted) && _s.Worlds.By == "TheBoss redeemed it", string.Join("; ", got.Select(r => r.Message)));
            _s.Rewards.Save(_s.Rewards.Get("ostrich_look")! with { Enabled = true }); _s.Audience.Redeem(new("sim:named:boss", "TheBoss"), "ostrich_look", "gold"); await Wait(0.5); Check("Channel points change one ostrich's look", boss.Appearance.Style == "gold", boss.Appearance.Style ?? "none"); _s.Worlds.Choose("farm"); await Until(() => _s.Worlds.Current.Id == "farm" && _s.Worlds.Next == null, 90);
        }
        {
            var dash = _app.Admin!.OpenPage("Dashboard"); var first = dash.Sections.ToList(); var wanted = first.AsEnumerable().Reverse().ToList(); _s.Settings.Change(s => s.Layout.Dashboard = wanted); await Wait(0.1); bool turned = dash.Sections.SequenceEqual(wanted); _s.Settings.Change(s => s.Layout.Dashboard = new() { "Nameplates", "No longer there" }); await Wait(0.1); bool some = dash.Sections[0] == first[0] && dash.Sections.Count == first.Count; _s.Settings.Change(s => s.Layout.Dashboard = new()); await Wait(0.1); Check("The dashboard keeps the order it is given", turned && some && dash.Sections.SequenceEqual(first), string.Join(", ", first));
            _s.Audience.ReturningViewers(14); await Wait(6); _s.Settings.Change(s => { s.Nameplates.Visible = true; s.Nameplates.Range = 0; }); _s.Flock.Select(null); await Wait(0.6); int none = _s.Flock.Views.Values.Count(v => v.NameplateShown && !v.Bird.Body.Raised); _s.Settings.Change(s => s.Nameplates.Range = 1); _s.Camera.Apply(_s.Scene.Config.Cameras.First(c => c.Name == "Top down"), false); await Wait(0.8); var seen = _s.Flock.Views.Values.Where(v => _s.Camera.Camera.IsPositionInFrustum(v.SpeechAnchor)).ToList(); int named = seen.Count(v => v.NameplateShown); Check("Names go from only the fence to everybody", none == 0 && seen.Count > 5 && named == seen.Count, $"{none} at the lowest setting, {named} of {seen.Count} at the highest"); _s.Settings.Change(s => { s.Nameplates.Range = 0.9f; s.Nameplates.HideCovered = false; }); await Wait(1); bool lifts = _s.Flock.Views.Values.Any(v => v.NameDrawnAbove > 0.01f); _s.Settings.Change(s => s.Nameplates.HideCovered = true); await Wait(2); int left = _s.Flock.Views.Values.Count(v => v.NameDrawnAbove > 0.01f), covered = seen.Count(v => !v.NameplateShown); Check("Covered names can stay visible, and come back down afterwards", lifts && left == 0 && covered > 0, $"lifts {lifts}, {left} left in the air, {covered} hidden"); _s.Camera.Apply(_s.Scene.Config.Cameras[0], false);
            using var log = Godot.FileAccess.Open("res://config/changelog.md", Godot.FileAccess.ModeFlags.Read); Check("The update log starts with this version", Core.App.LogVersion.Read(log?.GetAsText() ?? "").FirstOrDefault()?.Title.StartsWith(Release.Version + ",") == true, Release.Version); _app.Admin!.ShowLog(); await Wait(0.2);
        }
        await Tidy();
        Check("Every shipped font loads", Fonts.Shipped.Where(f => f.Id != "").All(f => Fonts.Get(f.Id) != ThemeDB.FallbackFont), $"{Fonts.Shipped.Length} fonts");
    }

    private async Task Worlds()
    {
        async Task Show(string w) { _s.Settings.Change(s => s.Worlds.TransitionSeconds = 1); _s.Worlds.Choose(w); for (int i = 0; i < 80 && (_s.Worlds.Next != null || _s.Worlds.Current.Id != w); i++) await Wait(0.1); await Wait(0.3); }
        foreach (var w in (Args.Value("worlds") ?? "western,cyberpunk,horror,arcade,christmas,pirate,magic,wasteland").Split(',')) { await Show(w); _s.Camera.Apply(_s.Scene.Config.Cameras.First(c => c.Name == "Gate"), false); await Wait(0.2); Shot("gate-" + w, _s.Output.Picture); _s.Camera.Apply(_s.Scene.Config.Cameras[0], false); await DriveTo(4, 0); await DriveTo(1, 11, 4); _s.Yard.Yard.Driving = false; _driving = false; await Wait(0.3); Shot("world-" + w, _s.Output.Picture); }
        await Show("farm"); _s.Camera.Apply(_s.Scene.Config.Cameras.First(c => c.Name == "Gate"), false); await Wait(0.3); Shot("gate-farm", _s.Output.Picture); _s.Signs.Select("gate.name"); await Wait(0.2); Shot("sign-selected", _s.Output.Picture); _s.Signs.Select(null); _s.Camera.Apply(_s.Scene.Config.Cameras[0], false);
    }

    /// <summary>--pictures-only=styles, filters or overlay. With --thumbs, styles and filters also write the pictures for the Graphics page.</summary>
    private async Task Looks(string what, bool thumbs)
    {
        void Save(string name, string folder, string id) { Shot(name, _s.Output.Picture); if (!thumbs) return; var img = _s.Output.Picture.GetTexture().GetImage(); if (folder == "styles") img = img.GetRegion(new Rect2I(img.GetWidth() / 60, img.GetHeight() / 7, img.GetWidth() * 57 / 100, img.GetHeight() * 57 / 100)); img.Resize(288, 192, Image.Interpolation.Lanczos); System.IO.Directory.CreateDirectory(ProjectSettings.GlobalizePath($"res://assets/ui/{folder}")); img.Convert(Image.Format.Rgb8); img.SaveJpg(ProjectSettings.GlobalizePath($"res://assets/ui/{folder}/{id}.jpg"), 0.9f); }
        var only = Args.Value("only")?.Split(','); _s.Settings.Change(s => { s.Events.GateCamera = false; s.Events.FenceSeconds = 14; s.Nameplates.Visible = what != "styles"; }); _s.Audience.ReturningViewers(what == "overlay" ? 16 : 9); await Wait(what == "overlay" ? 9 : 6);
        for (int i = 0; i < 9; i++) foreach (var (r, item) in new[] { ("unlock_hat", "wizard hat;top hat;cowboy hat;crown;pirate hat".Split(';')[i % 5]), ("unlock_neck", i % 2 == 0 ? "scarf" : "bow tie"), ("unlock_glasses", i % 3 == 0 ? "aviators" : "round glasses"), ("unlock_back", i % 3 == 1 ? "backpack" : "cape") }) if (i % 4 != 3) _s.Audience.Redeem(_s.Audience.Named(i), r, item);
        await Wait(0.5);
        if (what == "overlay") { await Overlay(); return; } if (what == "alerts") { await Alerts(); return; }
        string[] acts = ["idle", "alert", "dance", "idle", "flap", "observe", "idle", "rest", "preen"]; var flock = _s.Simulation.Flock.ToList();
        for (int i = 0; i < flock.Count; i++) { var o = flock[i]; o.Body.Teleport(new(i < 3 ? (i - 1) * 1.9f : (i - 5.5f) * 2.4f, 0, i < 3 ? 5.5f + (i == 1 ? 0.6f : 0) : 1.5f - i % 2), i < 3 ? (i - 1) * -0.5f + 0.35f : 0.5f - i * 0.12f); _s.Simulation.RequestBehavior(o.Id, new BehaviorRequest(acts[i], BehaviorPriority.Administrative, "picture") { Hold = true }); }
        var cam = new CameraPresetConfig { Name = "p", Position = what == "styles" ? [0.3f, 2.2f, 13.2f] : [0, 3.6f, 15.5f], Rotation = what == "styles" ? [-3.5f, 0, 0] : [-8, 0, 0], Fov = 32 }; _s.Camera.Apply(cam, false); await Wait(0.6);
        if (what == "styles") foreach (var (id, _) in OstrichStyles.All.Append((OstrichStyles.Mixed, ""))) { if (only != null && !only.Contains(id)) continue; _s.Settings.Change(s => s.Graphics.OstrichStyle = id); await Wait(0.4); Save("style-" + id, "styles", id); _s.Flock.Spotlight = "nobody"; }
        else if (what == "effects") foreach (var (name, set) in new (string, Action<GraphicsSettings>)[] { ("glow", g => g.Glow = 1), ("depth-blur", g => g.DepthBlur = 1), ("fog", g => g.Fog = 3), ("no-fog", g => g.Fog = 0), ("soft-shadows", g => g.ShadowSoftness = 4), ("lens", g => (g.Vignette, g.Grain, g.Fringe, g.Sharpen) = (1, 1, 1, 1)), ("cold", g => (g.Warmth, g.Saturation, g.Contrast) = (-1, 1.5f, 1.2f)), ("smoothing", g => g.Smoothing = 2) })
        {
            _s.Settings.Change(s => { s.Graphics = new GraphicsSettings(); set(s.Graphics); s.Performance.AntiAliasing = name == "smoothing" ? 3 : 1; }); await Wait(0.8); Shot("effect-" + name, _s.Output.Picture);
        }
        else foreach (var (id, _) in PictureFilter.Filters) { if (only != null && !only.Contains(id)) continue; _s.Settings.Change(s => s.Graphics.Filter = id); await Wait(0.3); Save("filter-" + id, "filters", id); }
    }

    /// <summary>Plays one alert after another for a page that is already open, then shows the pages for them.</summary>
    private async Task Alerts()
    {
        var h = _s.Alerts; for (int i = 0; i < 600 && !h.ObsConnected; i++) await Wait(0.1); var who = _s.Audience.Named(0); string clip = Args.Value("clip") ?? "";
        h.Book.Save(h.Book.Get("sub")! with { Media = clip }); h.Book.Save(h.Book.Get("cheer")! with { Media = "https://youtu.be/dQw4w9WgXcQ?t=5" }); h.Book.Save(h.Book.Get("gift")! with { Media = clip, ShowVideo = false, Picture = "https://cdn.example.com/pic?size=2" }); h.Book.Save(h.Book.Get("raid")! with { Picture = ProjectSettings.GlobalizePath("res://assets/ui/worlds/western.jpg"), Sound = "https://cdn.example.com/horn" });
        _s.Audience.Raid("StampedeKing", 42); _s.Audience.Subscribe(who, Core.Events.SubscriptionKind.New, 1, "First sub ever, hello from Berlin!"); _s.Audience.Subscribe(_s.Audience.Named(1), Core.Events.SubscriptionKind.Resub, 27, "Two years with these birds and I still can't believe how good they look in a wizard hat"); _s.Audience.Subscribe(_s.Audience.Named(2), Core.Events.SubscriptionKind.Gift, 10, ""); _s.Audience.Cheer(_s.Audience.Named(4), 500, "Take it!"); _s.Audience.Follow(new("sim:x", "A_Really_Long_Twitch_Name1"));
        await Wait(1); for (int i = 0; i < 900 && (h.Director.Current != null || h.Director.Waiting > 0); i++) await Wait(0.1);
        var page = (OverlaysPage)_app.Admin!.OpenPage("Overlays"); await Wait(0.5); Shot("ui-alerts", GetViewport()); var ed = page.Show("sub", true); await Wait(1.5); Shot("ui-alert-edit", GetViewport()); Shot("ui-layout", ed); ed.Part = "head"; await Wait(0.5); Shot("ui-layout-head", ed); await Wait(2);
    }

    private static readonly (string Page, int Parts)[] PageParts = [("Worlds", 5), ("Events", 6), ("Graphics", 3), ("Twitch and OBS", 4), ("App and storage", 1), ("Developer tools", 4), ("Scenes", 1), ("Dashboard", 1), ("Redeems", 5), ("Overlays", 1), ("Ostriches", 5), ("Feedback", 1)];
    /// <summary>--pictures-only=pages: every page and part of the control window.</summary>
    private async Task Pages()
    {
        var admin = _app.Admin!; _s.Audience.ReturningViewers(12); _s.Settings.Change(s => { s.Events.GateCamera = false; s.Events.BlockedWords = "first, second, third"; s.Worlds.Rules.Add(new WorldRule { Program = "game.exe", World = "western" }); }); await Wait(2);
        foreach (var (p, parts) in PageParts.Where(x => x.Page != "Ostriches")) for (int i = 0; i < parts; i++) { admin.OpenPage(p).OpenPart(i); await Wait(0.3); Shot($"page-{p.ToLowerInvariant().Replace(' ', '-')}-{i}", GetViewport()); }
        admin.OpenPage("Ostriches"); admin.Ostriches.ShowFor("sim:0003", 2); await Wait(0.4); Shot("page-ostrich-cosmetics", GetViewport()); admin.OpenPage("Redeems").OpenPart(0); ((RewardsPage)admin.OpenPage("Redeems")).EditFirst("change_world"); await Wait(0.4); Shot("page-reward-world", GetViewport()); _app.Updates.Look(); await Wait(1.5); var d = admin.OpenPage("Dashboard"); d.ScrollVertical = 700; await Wait(0.4); Shot("page-dashboard-names", GetViewport()); admin.ShowLog(); await Wait(0.4); Shot("page-log", GetViewport()); foreach (var x in admin.GetChildren().OfType<Sheet>()) x.QueueFree(); var o = (OverlaysPage)admin.OpenPage("Overlays"); await Wait(0.3); Shot("page-overlays-list", GetViewport()); o.ShowBottom(); await Wait(0.4); Shot("page-overlays-bottom", GetViewport()); var b = _s.Alerts.Book; b.Save(b.Get("raid")! with { Picture = ProjectSettings.GlobalizePath("res://assets/ui/worlds/western.jpg"), Sound = "https://example.com/sound.mp3" }); o.Show("raid", false); await Wait(0.3); Shot("page-overlays-edit", GetViewport()); o.ScrollVertical = 560; await Wait(0.3); Shot("page-overlays-edit-2", GetViewport()); var e = o.Show("raid", true); foreach (var part in Core.Alerts.Alert.Parts.Append("sound")) { e.Part = part; await Wait(0.4); Shot("editor-" + part, e); }
        Core.Alerts.AlertBox Put(Core.Alerts.AlertBox x, string kind, float left, float top, float w, float h, string text) { var k = Core.Alerts.Capsule.Get(kind)!; return x with { Visible = true, Capsule = kind, Back = k.Back, BackOpacity = 1, Color = k.Text, Edge = k.Edge, EdgeWidth = k.EdgeWidth, X = left, Y = top, W = w, H = h, Text = text, Outline = 0 }; }
        b.Save(b.Get("sub")! with { Headline = Put(b.Get("sub")!.Headline, "ribbon", 0.2f, 0.05f, 0.6f, 0.16f, "[i]{name}[/i] is [u]here[/u]!"), Details = Put(b.Get("sub")!.Details, "burst", 0.04f, 0.3f, 0.36f, 0.34f, "[size=90][b]Wow[/b][/size]\n2[sup]nd[/sup] tier"), Message = Put(b.Get("sub")!.Message, "bubble", 0.44f, 0.36f, 0.5f, 0.24f, "{message}") }); e = o.Show("sub", true); e.Part = "headline"; await Wait(0.6); Shot("editor-capsules", e);
        b.Save(b.Get("cheer")! with { Headline = Put(b.Get("cheer")!.Headline, "sign", 0.05f, 0.08f, 0.5f, 0.3f, "{name}\n[size=40][font=rye]brings {bits}[/font][/size]"), Message = Put(b.Get("cheer")!.Message, "cloud", 0.5f, 0.42f, 0.46f, 0.3f, "{message}") }); e = o.Show("cheer", true); e.Part = "message"; await Wait(0.6); Shot("editor-capsules-2", e); int nth = 0; foreach (var kind in new[] { "card", "board", "ticket" }) { b.Save(b.Get("raid")! with { Picture = "", Frame = Put(b.Get("raid")!.Frame, kind, 0.08f, 0.38f, 0.84f, 0.52f, ""), Headline = b.Get("raid")!.Headline with { Color = Core.Alerts.Capsule.Get(kind)!.Text, Outline = 0 }, Details = b.Get("raid")!.Details with { Color = Core.Alerts.Capsule.Get(kind)!.Text, Outline = 0 } }); e = o.Show("raid", true); e.Part = "frame"; await Wait(0.5); Shot($"editor-backdrop-{nth++}", e); } if (!Args.Has("play")) return; { var a = b.Get("raid")! with { Seconds = 6 }; e.Hide(); _s.Alerts.Director.Test(a, Core.Alerts.AlertFacts.Sample(a, AlertForms.Tester)); await Wait(7); }
        e.Hide(); foreach (var id in new[] { "sub", "cheer" }) { var a = b.Get(id)! with { Seconds = 14 }; _s.Alerts.Director.Test(a, Core.Alerts.AlertFacts.Sample(a, AlertForms.Tester)); await Wait(id == "sub" ? 15 : 16); }
    }

    /// <summary>--pictures-only=sources keeps the farm busy and reports what the browser sources get, while a browser outside watches.</summary>
    private async Task Browsers()
    {
        _s.Settings.Change(s => { s.Events.GateCamera = false; s.Events.FenceSeconds = 25; }); _s.Audience.ReturningViewers(14); int seconds = int.Parse(Args.Value("watch") ?? "60"); ulong begin = Time.GetTicksMsec(), next = 0; bool sub = false;
        while (Time.GetTicksMsec() - begin < (ulong)seconds * 1000)
        {
            await Wait(0.1); var o = _s.Sources; if (!sub && Time.GetTicksMsec() - begin > 15000) { sub = true; _s.Audience.Subscribe(_s.Audience.Named(0), Core.Events.SubscriptionKind.Resub, 14, "I love this farm!"); }
            if (Time.GetTicksMsec() < next) continue; next = Time.GetTicksMsec() + 3000; GD.Print($"SOURCES app {Engine.GetFramesPerSecond():0} fps, farm {o.Farm.FramesPerSecond} fps {o.Farm.PackMs:0.0} ms {o.Farm.MegabitsPerSecond:0.0} Mbit/s, bottom {o.Bottom.FramesPerSecond} fps {o.Bottom.PackMs:0.0} ms {o.Bottom.MegabitsPerSecond:0.0} Mbit/s, hidden {o.DrawingHidden}, overlay {_s.Low.SimulationMs:0.00} ms");
        }
    }

    private async Task Overlay()
    {
        _s.Sources.KeepDrawing = true; var pic = _s.Sources.Picture; var admin = _app.Admin!; _s.Audience.ReturningViewers(30); await Wait(8); ((OverlaysPage)admin.OpenPage("Overlays")).ShowBottom(); foreach (float z in Args.Has("star") ? new[] { 0.2f } : new[] { 1, 0.5f, 0.2f, 0.15f, 2 }) { _s.Settings.Change(s => s.Overlay.Size = z); await Wait(4); foreach (var i in new[] { 3, 9, 14 }) _s.Audience.Say(_s.Audience.Named(i), i == 3 ? "hello from down here" : "what a wide field"); await Wait(1.2); Shot($"ov-{z * 100:000}", pic); } Shot("ov-page", GetViewport()); if (Args.Has("short")) return;
        _s.Settings.Change(s => s.Overlay.Size = 0.2f); foreach (var (star, n) in new[] { (1f, 0), (4f, 1) }) { _s.Settings.Change(s => s.Overlay.StarSize = star); _s.Audience.Subscribe(_s.Audience.Named(n), Core.Events.SubscriptionKind.Resub, 14, "I love this farm!"); await Until(() => _s.Low.Strip.OnStage != null && _s.Celebrations.OnStage != null, 60); await Wait(3); Shot($"ov-star-{star}", pic); _s.Celebrations.Cancel(); await Wait(4); }
        _s.Settings.Change(s => { s.Overlay.NameSize = 0.6f; s.Overlay.FenceSize = 2; s.Overlay.BubbleSize = 0.7f; }); await Wait(1); _s.Audience.Say(_s.Audience.Named(5), "smaller bubbles, taller fence"); await Wait(1.2); Shot("ov-sizes", pic); _s.Worlds.Choose("horror"); await Wait(8); Shot("ov-world", pic); _s.Settings.Change(s => s.Overlay.Active = true); _s.Output.Open(); await Wait(1); Shot("ov-farm", _s.Output.Picture);
    }

    /// <summary>Only pictures of the control window, the vehicle, the UFO and the spotlight: --pictures-only</summary>
    private async Task Tour()
    {
        if (Args.Value("pictures-only") == "barn")
        {
            _s.Settings.Change(s => { s.Worlds.TransitionSeconds = 1; s.Events.GateCamera = false; s.Roof.CameraSeconds = 60; s.Performance.GrassDensity = 0; s.Chat.Seconds = 600; }); var top = _s.Audience.Named(1); _s.Audience.ReturningViewers(6); await Wait(2); for (int i = 2; i < 14; i++) _s.Audience.Say(_s.Audience.Named(i), "!lurk"); _s.Audience.Redeem(top, "climb_barn", "");
            bool half = false; while (!_s.Roof.OnTop) { await Wait(0.1); if (!half && _s.Simulation.Get(top.UserId)?.Body is { Climbing: true } b && b.Position.Y > 1.5f) { half = true; await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); Shot("barn-0-climb", _s.Output.Picture); } }
            _s.Audience.Say(top, "I can see my house from here!"); await Wait(1.5); foreach (var w in _s.Worlds.Catalog.Worlds) { if (Args.Value("worlds") is { } only && !only.Split(',').Contains(w.Id)) continue; if (w.Id != _s.Worlds.Current.Id) { _s.Worlds.Choose(w.Id); await Until(() => _s.Worlds.Current.Id == w.Id && _s.Worlds.Next == null, 60); } _s.Camera.ShowAutomatic("Barn yard", _s.Simulation.Roof!.Top.ToGodot() + Vector3.Up * 3.6f); await Wait(1.5); Shot("barn-" + w.Id, _s.Output.Picture); }
            _s.Camera.Apply(_s.Scene.Config.Cameras[0] with { Position = [-8.2f, 2.6f, 2], Rotation = [-9, 6, 0], Fov = 50 }, false); await Wait(1.5); Shot("barn-y-beds", _s.Output.Picture); foreach (var o in _s.Simulation.Flock) GD.Print($"INFO {o.Profile.DisplayName} {o.Behavior.Current?.Definition.Id} {o.Behavior.Current?.Phase} {o.Body.Position}");
            _s.Roof.Reset(); await Wait(0.9); Shot("barn-z-down", _s.Output.Picture); return;
        }
        if (Args.Value("pictures-only") == "themes")
        {
            var ui = _app.Admin!; _s.Settings.Change(s => { s.Events.GateCamera = false; s.Chat.Background = true; }); _s.Audience.ReturningViewers(14); await Wait(12); _s.Audience.Say(_s.Audience.Named(2), "looking good today"); string[] tour = ["Dashboard", "App and storage", "Ostriches", "Events", "Redeems", "Worlds", "Twitch and OBS"]; int n = 0;
            foreach (var k in Admin.Skin.All) { ui.OpenPage("App and storage"); _s.Settings.Change(s => { s.Look.Theme = k.Id; s.Look.Accent = k.Id == "charcoal" ? "world" : "theme"; }); await Wait(0.4); Shot("th-" + k.Id + "-app", GetViewport()); var p = ui.OpenPage(tour[n++ % tour.Length]); if (p == ui.Ostriches) ui.Ostriches.ShowFor("sim:0003", 0); await Wait(0.5); Shot("th-" + k.Id + "-page", GetViewport()); }
            return;
        }
        if (Args.Value("pictures-only") == "together")
        {
            _s.Settings.Change(s => { s.Events.GateCamera = false; s.Chat.Background = true; s.Chat.History = true; s.Chat.HistoryLines = 5; s.Chat.Seconds = 600; s.Events.SpotlightFade = 0.6f; }); _s.Audience.ReturningViewers(14); await Wait(15); var ui = _app.Admin!; var a = _s.Audience.Named(3); var b = _s.Audience.Named(5); _s.Flock.Select(a.UserId);
            _s.Audience.Say(_s.Audience.Named(7), "PogChamp"); _s.Audience.Say(_s.Audience.Named(8), "that was close Kappa Kappa I almost fell off my chair LUL"); _s.Audience.Say(a, $"@{b.DisplayName} hey, nice hat HeyGuys"); await Wait(1.2); _s.Audience.Say(b, $"@{a.DisplayName} thanks!"); await Wait(9); Shot("tg-chat", _s.Output.Picture);
            _s.Social.Set(a.UserId, b.UserId, 72); _s.Social.Set(a.UserId, "sim:0007", 8); _s.Social.Set(a.UserId, "sim:0001", 420);
            _s.Celebrations.BringToFront(a); await Until(() => _s.Celebrations.OnStage != null, 60); int n = 0; foreach (var t in new[] { "hello from up here", "I can see my house LUL", "somebody asked what this is: every chatter gets their own ostrich", "Kappa", "last one" }) { _s.Audience.Say(a, t); await Wait(1.2); Shot("tg-stack-" + n++, _s.Output.Picture); }
            ui.Ostriches.ShowFor(a.UserId, 0); await Wait(0.7); Shot("tg-now", GetViewport()); ui.Ostriches.ShowFor(a.UserId, 4); await Wait(0.5); Shot("tg-friends", GetViewport()); foreach (int p in new[] { 0, 2, 5 }) { ui.OpenPage("Events").OpenPart(p); await Wait(0.5); Shot("tg-events-" + p, GetViewport()); } ui.OpenPage("Vehicle"); await Wait(0.4); ui.Finder.Box.Text = "co"; ui.Finder.Box.EmitSignal(LineEdit.SignalName.TextChanged, "co"); await Wait(0.3); Shot("tg-vehicle-find", GetViewport()); ui.Finder.Box.Text = ""; ui.Finder.Box.EmitSignal(LineEdit.SignalName.TextChanged, "");
            _s.Settings.Change(s => s.Nameplates.HideCovered = false); ui.OpenPage("Dashboard"); await Wait(1); Shot("tg-names", GetViewport()); _s.Settings.Change(s => s.Nameplates.HideCovered = true);
            OstrichesPage.Free(_s, a.UserId); await Wait(4); _s.Camera.Apply(_s.Scene.Config.Cameras[0], false); ui.Preview.Test = true; ui.Preview.Grip(a.UserId); for (int i = 0; i < 3; i++) { await Wait(0.7); Shot("tg-held-" + i, _s.Output.Picture); } ui.Preview.Test = false; await Wait(2);
            if (Args.Has("no-drive")) return; _s.Settings.Change(s => { s.Vehicle.TopSpeed = 22; s.Chat.Background = false; }); foreach (var w in (Args.Value("worlds") ?? "farm,western,kingdom,cyberpunk,pirate").Split(','))
            {
                _s.Settings.Change(s => s.Worlds.TransitionSeconds = 1); _s.Worlds.Choose(w); for (int i = 0; i < 80 && (_s.Worlds.Next != null || _s.Worlds.Current.Id != w); i++) await Wait(0.1); await Wait(0.3); _s.Camera.Apply(_s.Scene.Config.Cameras[0], false); var y = _s.Yard.Yard; for (int k = 0; k < 4; k++) { var to = new[] { new Vector2(20, -6), new Vector2(18, -40), new Vector2(4, -62), new Vector2(-20, -90) }[k]; await DriveTo(to.X, to.Y, 9); GD.Print($"DRIVE {w} {k} at {y.Position} flying {y.Flying}"); Shot($"tg-drive-{w}-{k}", _s.Output.Picture); } _driving = false; _app.Drive(false); _s.Yard.Restore();
            } return;
        }
        if (Args.Value("pictures-only") == "chat")
        {
            _s.Settings.Change(s => { s.Events.GateCamera = false; s.Chat.Seconds = 600; s.Chat.MaxAtOnce = 12; }); _s.Audience.ReturningViewers(24); await Wait(15); string[] say = ["gg", "what is that bird doing", "Good evening everyone, how is the stream going so far tonight?", "LUL", "is that me?", "first time here, love the farm", "go go go", "that was close, I almost fell off my chair", "hello!", "?", "nice hat", "the pizza world was better"];
            for (int i = 0; i < 24; i++) _s.Audience.Say(_s.Audience.Named(i), say[i % say.Length]); await Wait(1); Shot("chat-overview", _s.Output.Picture); Shot("chat-control", GetViewport()); _s.Audience.Redeem(_s.Audience.Named(3), "fence_time", "Fence time for everybody!"); await Until(() => _s.Celebrations.OnStage != null, 60); await Wait(1.5); Shot("chat-fence-1", _s.Output.Picture); _s.Audience.Say(_s.Audience.Named(3), "and now I am chatting up here"); await Wait(1); Shot("chat-fence-2", _s.Output.Picture);
            foreach (var (page, parts) in new[] { ("Dashboard", 1), ("Events", 4), ("Redeems", 1), ("Twitch and OBS", 1), ("Ostriches", 1) }) for (int p = 0; p < parts; p++) { var x = _app.Admin!.OpenPage(page); if (page == "Ostriches") _app.Admin.Ostriches.ShowFor("sim:0003", 0); else x.OpenPart(p); await Wait(0.5); Shot($"page-{page.ToLowerInvariant().Replace(' ', '-')}-{p}", GetViewport()); } return;
        }

        if (Args.Value("pictures-only") is "styles" or "filters" or "overlay" or "effects" or "alerts") { await Looks(Args.Value("pictures-only")!, Args.Has("thumbs")); return; }
        if (Args.Value("pictures-only") == "pages") { await Pages(); return; }
        if (Args.Value("pictures-only") == "sizes")
        {
            var ui = _app.Admin!; _s.Audience.ReturningViewers(12); _s.Rewards.Save(new Reward { Id = "built", Title = "Sky giant", Kind = RewardKind.Build, Plan = new() { Style = "gold", Colors = "own", Shape = "own", Size = 1.3f, Height = 1.1f } }); _s.Own.Add("Hydrate"); _s.Settings.Change(s => { s.Events.GateCamera = false; s.Events.EntrySound = EntrySound.Same; }); await Wait(2);
            foreach (var size in (Args.Value("at") ?? "1260x640").Split(',')) { var wh = size.Split('x').Select(int.Parse).ToArray(); GetWindow().Size = new Vector2I(wh[0], wh[1]); await Wait(0.6);
                foreach (var (p, parts) in PageParts.Where(x => Args.Value("only") is not { } only || only.Split(',').Contains(x.Page))) for (int i = 0; i < parts; i++) { ui.OpenPage(p).OpenPart(i); if (p == "Ostriches") ui.Ostriches.ShowFor("sim:0003", i); await Wait(0.3); GD.Print($"SIZE {size} {p} {i} needs {((Page)ui.OpenPage(p)).GetCombinedMinimumSize().X:0}: {string.Join(" | ", ui.Unreachable())}"); if (DisplayServer.GetName() != "headless") Shot($"size-{size}-{p.ToLowerInvariant().Replace(' ', '-')}-{i}", GetViewport()); }
                async Task Down(string page, string name, int part = 0, Action? first = null) { var x = ui.OpenPage(page); if (page == "Ostriches") ui.Ostriches.ShowFor("sim:0003", part); else x.OpenPart(part); first?.Invoke(); await Wait(0.3); if (x.Entries.FirstOrDefault(e => e.Name == name) is { } at) x.Find(at); await Wait(2); if (DisplayServer.GetName() != "headless") Shot($"more-{size}-{page.ToLowerInvariant()}-{name.ToLowerInvariant().Replace(' ', '-')}", GetViewport()); }
                await Down("Overlays", "Add your own channel point redeem"); await Down("Events", "Volume", 3); await Down("Ostriches", "Sound on arrival", 2); await Down("Redeems", "Build", 0, () => ((RewardsPage)ui.OpenPage("Redeems")).EditFirst("built")); _s.Settings.Change(s => s.Layout.HidePreview = true); await Down("App and storage", "Show the farm preview"); _s.Settings.Change(s => s.Layout.HidePreview = false); }
            return;
        }
        if (Args.Value("pictures-only") == "pizza")
        {
            _s.Settings.Change(s => { s.Worlds.TransitionSeconds = 1; s.Events.GateCamera = false; }); _s.Audience.ReturningViewers(8); _s.Worlds.Choose("pizza"); while (_s.Worlds.Current.Id != "pizza" || _s.Worlds.Next != null) await Wait(0.1); await Wait(3); var ui = _app.Admin!; ui.OpenPage("Worlds").OpenPart(ScenePage.SignsPart);
            async Task Look(string tag) { foreach (var v in new[] { "Overview", "Gate", "Barn yard" }) { _s.Camera.Apply(_s.Scene.Config.Cameras.First(c => c.Name == v), false); await Wait(0.4); Shot($"pizza-{tag}-{v.Split(' ')[0].ToLowerInvariant()}", _s.Output.Picture); } } await Look("standard"); Shot("pizza-page", GetViewport());
            _s.Settings.Change(s => { var z = s.Worlds.Pizza; z.Signs["entrance"] = Pizza.Toppings.Select(t => t.Id).ToList(); z.Signs["roof"] = ["mushroom", "pepper"]; z.Signs["gate"] = ["olive", "tomato", "basil"]; z.Signs["spinning"] = ["pepperoni", "onion", "bacon"]; }); await Look("other"); return;
        }
        if (Args.Value("pictures-only") == "sources") { await Browsers(); return; }
        if (Args.Value("pictures-only") == "names") { _s.Settings.Change(s => { s.Events.GateCamera = false; s.Chat.Background = false; s.Events.FenceSeconds = 600; }); _s.Audience.ReturningViewers(30); await Wait(22); _s.Celebrations.BringToFront(_s.Audience.Named(2)); await Until(() => _s.Celebrations.OnStage != null, 60); foreach (float r in new[] { 0, 0.4f, 1 }) { _s.Settings.Change(s => s.Nameplates.Range = r); await Wait(1.5); Shot($"names-{r * 100:000}", _s.Output.Picture); } return; }
        if (Args.Value("pictures-only") == "welcome")
        {
            // Makes the layers of the Welcome page. tools/welcome.py turns them into pictures with transparency.
            _s.Settings.Change(s => { s.Events.GateCamera = false; s.Chat.Background = false; s.Broadcast.Width = 1920; s.Broadcast.Height = 1590; s.Performance.AntiAliasing = 3; s.Performance.ShadowQuality = 3; s.Performance.GrassDensity = 1; s.Performance.RenderScale = 1; }); _s.Flock.Visible = false; _s.Yard.Visible = true; _s.Scene.Objects["windmill"].Position = _s.Scene.Objects["windmill"].Position with { X = WelcomeFarm.MillX }; _s.Scene.Light.SetHour(WelcomeFarm.Hour);
            _s.Camera.Apply(new CameraPresetConfig { Name = "w", Position = WelcomeFarm.Eye, Rotation = WelcomeFarm.Look, Fov = WelcomeFarm.Fov }, false); await Wait(2); Shot("layer-full", _s.Output.Picture);
            _s.Scene.Dismantle("sky", Colors.Black); _s.Scene.Light.Apply(3, false); await Wait(1); Shot("layer-sky", _s.Output.Picture); _s.Worlds.Choose("western"); await Until(() => _s.Worlds.Next == null && _s.Worlds.Current.Id == "western", 30); _s.Worlds.Choose("farm"); await Until(() => _s.Worlds.Next == null && _s.Worlds.Current.Id == "farm", 30); _s.Scene.Light.SetHour(WelcomeFarm.Hour);
            foreach (var x in _s.Scene.GetChildren().OfType<Node3D>()) x.Visible = true; foreach (var part in new[] { "land", "front", "cloud" }) foreach (var (n, c) in new[] { ("b", Colors.Black), ("w", Colors.White) }) { _s.Signs.Visible = part == "land"; var mill = _s.Scene.Objects["windmill"]; mill.Position = mill.Position with { X = WelcomeFarm.MillX }; _s.Scene.Dismantle(part, c); if (part == "cloud") _s.Camera.Apply(new CameraPresetConfig { Name = "c", Position = [0, 24, 0], Rotation = [6, 0, 0], Fov = 30 }, false); await Wait(1.2); Shot($"layer-{part}-{n}", _s.Output.Picture); }
            return;
        }
        if (Args.Value("pictures-only") == "worlds") { _s.Audience.ReturningViewers(12); var pts = _app.Admin!; pts.OpenPage("Redeems"); await Wait(7); Shot("ui-channel-points", GetViewport()); await Worlds(); return; }
        var admin = _app.Admin!; await Wait(1.5); Shot("ui-empty", GetViewport()); _s.Settings.Change(s => { s.Events.GateCamera = false; s.Events.FenceSeconds = 6; s.Population.MaxActive = 40; s.Activity.Columns.Clear(); s.Activity.Columns.Add(new ActivityColumn { Name = "Chat", Kinds = ["Chat"] }); s.Activity.Columns.Add(new ActivityColumn { Name = "Support", Kinds = ["Subs", "Points", "Raids"] }); s.Activity.Columns.Add(new ActivityColumn { Name = "Everything", Kinds = [] }); s.Hotkeys.Cameras["Overview"] = "Ctrl+Alt+1"; });
        _s.Audience.ReturningViewers(24); _s.Audience.SayAs(_s.Audience.Named(1), "hi", Core.Model.ViewerRoles.Moderator); await Wait(9); _s.Audience.Redeem(_s.Audience.Named(7), "unlock_hat", "top hat");
        foreach (var p in new[] { "Dashboard", "Twitch and OBS", "Vehicle", "Redeems", "Scenes", "Events", "App and storage" }) { admin.OpenPage(p); await Wait(0.4); Shot("ui-" + p.ToLowerInvariant().Replace(' ', '-'), GetViewport()); }
        admin.OpenPage("Redeems").OpenPart(0); ((RewardsPage)admin.OpenPage("Redeems")).EditFirst(); await Wait(0.5); Shot("ui-reward-edit", GetViewport()); _s.Signs.Select("farm.hall"); await Wait(0.5); Shot("ui-signs", GetViewport()); admin.OpenPage("Worlds").OpenPart(ScenePage.FontsPart); await Wait(0.4); Shot("ui-fonts", GetViewport()); _s.Signs.Select(null);
        admin.Ostriches.ShowFor("sim:0007", 0); await Wait(0.4); Shot("ui-now", GetViewport()); _s.Settings.Change(s => { s.Fonts.Names = "fredoka"; s.Vehicle.TopSpeed = 9; }); _s.Flock.Select(null); _s.Camera.Apply(_s.Scene.Config.Cameras[0], false); admin.OpenPage("Vehicle");
        await DriveTo(4, 0); await DriveTo(-6, 4); await Wait(0.1); Shot("drive-1", _s.Output.Picture); await DriveTo(-5, 13, 4); await Wait(0.2); Shot("drive-2", _s.Output.Picture); await DriveTo(4, 11, 3); await Wait(0.5); Shot("drive-3", _s.Output.Picture); Shot("ui-driving", GetViewport()); _driving = false; _app.Drive(false);
        var v = _s.Simulation.Flock.First(o => o.Id == "sim:0001"); _s.Abductions.Take(new(v.Id, v.Profile.DisplayName), true); for (int i = 0; i < 200 && v.Body.Position.Y < 2.4f; i++) await Wait(0.05); Shot("abduction", _s.Output.Picture); await Wait(4);
        await Worlds();
        _s.Audience.Subscribe(_s.Audience.Named(20), Core.Events.SubscriptionKind.Resub, 14, "I love this farm so much!"); for (int i = 0; i < 300 && _s.Flock.FadeNow < 0.54f; i++) await Wait(0.1); await Wait(1); Shot("spotlight", _s.Output.Picture);
    }

    private static float Length(List<System.Numerics.Vector3> p) { float l = 0; for (int i = 1; i < p.Count; i++) l += System.Numerics.Vector3.Distance(p[i - 1], p[i]); return l; }
}
