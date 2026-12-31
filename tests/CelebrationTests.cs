using System.Numerics;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Tests;

public class CelebrationTests
{
    private readonly World _w = new(); private readonly CelebrationDirector _d; private readonly CameraCues _cam; private readonly List<IGameEvent> _log = new(); private int _n; private string? _shot; private readonly List<string?> _shots = new();
    public CelebrationTests()
    {
        var plates = new NameplateService(_w.Bus, _w.Sim, _w.Store, new MemoryLog(), new MemoryRaids(), NameplateCatalog.Load(Files.Read("nameplates.json")), _w.Settings);
        _d = new(_w.Bus, _w.Sim, _w.Settings); _cam = new(_w.Bus, _w.Sim, _d, plates, _w.Settings); _w.Settings.Nameplates.FirstTimePlates = false;
        _w.Bus.Subscribe<CelebrationStarted>(_log.Add); _w.Bus.Subscribe<CelebrationOnStage>(_log.Add); _w.Bus.Subscribe<CelebrationEnded>(_log.Add);
    }
    private void Run(double s, Action? each = null) { for (double t = 0; t < s; t += 1 / 30.0) { _w.Sim.Tick(1 / 30f); _d.Tick(); var c = _cam.Tick(); if (c != _shot) _shots.Add(c); _shot = c; each?.Invoke(); } }
    private void Sub(string v, SubscriptionKind k = SubscriptionKind.New, int count = 1, string? msg = "Hi!", string? id = null) => _w.Bus.Post(new SubscriptionReceived(id ?? $"s{_n++}", new(v, v), k, count, msg, EventOrigin.Simulated));
    private Locomotion Body(string v) => _w.Sim.Get(v)!.Body;
    private int Count<T>() => _log.OfType<T>().Count();
    private void Until(Func<bool> f, double max = 120) { double t = 0; while (!f() && t < max) { Run(0.1); t += 0.1; } Check.True(f(), $"did not happen within {max} s"); }

    public void Subscriber_jumps_on_the_fence_for_thirty_seconds_and_back()
    {
        _w.Chat("a"); Run(20); Sub("a"); Until(() => Count<CelebrationOnStage>() == 1); var b = Body("a"); Check.True(Vector3.Distance(b.Position, new(0, 1.2f, 9.42f)) < 0.01f, $"on the fence, at {b.Position}");
        double up = 0, high = 0; float biggest = 0; var last = b.Position; Run(45, () => { if (b.Position.Y >= 1.19f && !b.Hopping) up += 1 / 30.0; high = Math.Max(high, b.Position.Y); biggest = Math.Max(biggest, Vector3.Distance(last, b.Position)); last = b.Position; });
        Check.True(Math.Abs(up - 30) < 0.5, $"stood there for {up:0.0} s"); Check.True(b.Position.Y == 0 && b.Position.Z < 9 && Count<CelebrationEnded>() == 1, "back in the enclosure"); Check.True(biggest < 0.35f, $"smooth, largest step {biggest}"); Check.True(high > 1.5, "really jumps"); Check.Info = $"{up:0.0} s on the fence";
    }
    public void Time_on_the_fence_is_adjustable() { _w.Settings.Events.FenceSeconds = 5; _w.Chat("a"); Run(20); Sub("a"); Until(() => Count<CelebrationOnStage>() == 1); Run(4); Check.Equal(0, Count<CelebrationEnded>(), "still up"); Run(2); Check.Equal(1, Count<CelebrationEnded>(), "down"); }
    public void Ten_at_once_go_one_by_one()
    {
        _w.Settings.Events.FenceSeconds = 5; for (int i = 0; i < 10; i++) _w.Chat($"{i}"); Run(20); for (int i = 0; i < 10; i++) Sub($"{i}"); int most = 0; 
        Run(200, () => { var up = _w.Sim.Flock.Where(o => o.Body.Position.Y > 1.19f && !o.Body.Hopping).ToList(); most = Math.Max(most, up.Count); });
        Check.Equal(1, most, "at the same time"); Check.Equal(10, Count<CelebrationOnStage>(), "everyone had a turn"); Check.Equal(10, Count<CelebrationEnded>(), "ended"); Check.True(_w.Sim.Flock.All(o => o.Body.Position.Y == 0), "everyone is down"); Check.Equal(string.Join(",", Enumerable.Range(0, 10)), string.Join(",", _log.OfType<CelebrationStarted>().Select(e => e.ViewerId)), "in order");
    }
    public void Someone_new_arrives_and_celebrates_even_if_the_farm_is_full() { _w.Settings.Population.MaxActive = 1; _w.Chat("x"); Run(15); Sub("new"); Until(() => Count<CelebrationOnStage>() == 1); Check.True(_w.Sim.Get("new")!.Body.Position.Y > 1, "on the fence"); }
    public void Same_viewer_twice_takes_two_turns() { _w.Settings.Events.FenceSeconds = 4; _w.Chat("a"); Run(20); Sub("a"); Sub("a", SubscriptionKind.Gift, 5); int most = 0; Run(40, () => most = Math.Max(most, _d.Shows.Count(s => s.Stage != CelebrationDirector.Stage.Waiting))); Check.True(most == 1 && Count<CelebrationOnStage>() == 2, "one after the other"); }
    public void Lurker_celebrates_and_lies_down_again() { _w.Settings.Events.FenceSeconds = 4; _w.Chat("a"); Run(20); _w.Sim.RequestBehavior("a", new("lurk", BehaviorPriority.Lurking, "t")); Run(10); Sub("a"); Until(() => Count<CelebrationEnded>() == 1); Run(1); Check.Equal("lurk", _w.Sim.Get("a")!.Behavior.Current!.Definition.Id, "lurking"); }
    public void Commands_cannot_interrupt_but_the_administrator_can() { _w.Chat("a"); Run(20); Sub("a"); Until(() => Count<CelebrationOnStage>() == 1); Check.True(!_w.Sim.RequestBehavior("a", new("eat", BehaviorPriority.ViewerCommand, "t")), "command"); _w.Sim.SendHome("a", "t"); Run(3); Check.True(Body("a").Position.Y == 0 && _d.Shows.Count == 0, "jumped down and leaves"); Run(40); Check.True(_w.Sim.Get("a") == null, "gone"); }
    public void Same_event_twice_and_anonymous_gifts() { _w.Chat("a"); Run(20); Sub("a", id: "x"); Sub("a", id: "x"); Sub("", SubscriptionKind.Gift, 10); Run(1); Check.Equal(1, _d.Shows.Count, "shows"); }
    public void Titles_and_messages() { _w.Chat("a"); Run(20); Sub("a", SubscriptionKind.Resub, 14, "  love\n\nthis   farm  "); Until(() => Count<CelebrationOnStage>() == 1); var e = _log.OfType<CelebrationOnStage>().Single(); Check.True(e.Title == "resubscribed: 14 months!" && e.Message == "love this farm", $"{e.Title} / {e.Message}"); }
    public void Text_is_made_safe()
    {
        Check.Equal("", SpeechText.Clean(null, 200, ""), "none"); Check.Equal("a b", SpeechText.Clean("a\u202E\u200B\t\n b\u0007", 200, ""), "hidden characters"); Check.Equal("[b]x[/b]", SpeechText.Clean("[b]x[/b]", 200, ""), "markup stays plain text");
        Check.True(SpeechText.Clean("Z" + new string('\u0336', 50), 200, "").Length <= 3, "stacked accents"); Check.Equal("you **** bird", SpeechText.Clean("you SOGGY bird".Replace("SOGGY", "BadW"), 200, "badw, other"), "blocked words"); Check.Equal("🦩🦩…", SpeechText.Clean("🦩🦩🦩🦩", 2, ""), "never cuts an emoji in half");
    }

    public void Gate_view_only_for_ostriches_with_a_plate() { _w.Chat("plain"); Run(12); Check.True(_shots.Count == 0, "no plate, no cut"); _w.Bus.Post(new ViewerChatted("m", new("mod", "Mod"), "hi", EventOrigin.Simulated) { Roles = ViewerRoles.Moderator }); Run(1); Check.Equal("Gate", _shot, "cut to the gate"); Run(8); Check.Equal(null, _shot, "and back"); }
    public void Fence_view_beats_the_gate_and_returns() { _w.Settings.Events.FenceSeconds = 5; _w.Chat("a"); Run(20); Sub("a"); Run(1); Check.Equal("Foreground", _shot, "fence"); _w.Bus.Post(new ViewerChatted("m", new("mod", "Mod"), "hi", EventOrigin.Simulated) { Roles = ViewerRoles.Moderator }); Run(2); Check.Equal("Foreground", _shot, "stays"); Until(() => Count<CelebrationEnded>() == 1); Run(4); Check.Equal(null, _shot, "own view"); }
    private void Mod(string id) => _w.Bus.Post(new ViewerChatted("m" + id, new(id, id), "hi", EventOrigin.Simulated) { Roles = ViewerRoles.Moderator });
    public void Arrivals_during_a_show_are_skipped_for_good() { _w.Settings.Events.FenceSeconds = 5; _w.Chat("a"); Run(20); Sub("a"); Until(() => Count<CelebrationEnded>() == 0 && Count<CelebrationOnStage>() == 1); Run(4); Mod("m1"); Run(30); Check.Equal("Foreground,", string.Join(",", _shots), "never the gate"); Mod("m2"); Run(1); Check.Equal("Gate", _shot, "later arrivals count again"); }
    public void Camera_stays_on_the_fence_through_the_whole_line() { _w.Settings.Events.FenceSeconds = 4; for (int i = 0; i < 4; i++) _w.Chat($"{i}"); Run(20); for (int i = 0; i < 4; i++) Sub($"{i}"); int n = 0; double t = 0; Until(() => { if ((t += .1) > 5 * ++n) Mod($"mod{n}"); return Count<CelebrationEnded>() == 4; }); Run(4); Check.Equal("Foreground,", string.Join(",", _shots), "one single shot, then home"); }
    public void A_subscription_ends_a_running_gate_shot() { _w.Chat("a"); Run(20); Mod("m1"); Run(1); Check.Equal("Gate", _shot, "gate"); Sub("a"); Run(.2); Check.Equal("Foreground", _shot, "fence"); }
    public void Streamer_can_take_the_camera_back() { _w.Settings.Events.FenceSeconds = 5; _w.Chat("a"); Run(20); Sub("a"); Run(1); _cam.Dismiss(); Run(3); Check.Equal(null, _shot, "left alone"); Until(() => Count<CelebrationEnded>() == 1); Run(4); Sub("a"); Run(1); Check.Equal("Foreground", _shot, "next show cuts again"); }
    public void Camera_cues_can_be_switched_off() { _w.Settings.Events.FenceCamera = false; _w.Settings.Events.GateCamera = false; Sub("a"); Until(() => Count<CelebrationOnStage>() == 1); Check.Equal(0, _shots.Count, "cuts"); }
}
