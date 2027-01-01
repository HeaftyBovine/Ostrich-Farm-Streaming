using System.Numerics;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Tests;

public class TwirlTests
{
    private readonly World _w = new(s => (s.Events.FenceSeconds, s.Events.FenceStay) = (30, false)); private readonly CelebrationDirector _d; private readonly List<double> _turns = new(); private bool _was; private double _landed = -1, _t; private float _most;
    public TwirlTests() { _d = new(_w.Bus, _w.Sim, _w.Settings); }
    private void Run(double s) { for (double t = 0; t < s; t += 1 / 30.0) { _t += 1 / 30.0; _w.Sim.Tick(1 / 30f); _d.Tick(); if (_d.OnStage is not { } id) continue; if (_landed < 0) _landed = _t; var b = _w.Sim.Get(id)!.Body; if (b.Twirling && !_was) _turns.Add(_t - _landed); _was = b.Twirling; _most = Math.Max(_most, b.Twirl); } }
    private void Up(string? text, bool invited) { _w.Chat("a"); Run(15); if (invited) _d.BringToFront(new("a", "a")); else _w.Bus.Post(new SubscriptionReceived("s", new("a", "a"), SubscriptionKind.New, 1, text, EventOrigin.Simulated)); while (_landed < 0) Run(0.1); }
    public void Someone_brought_in_twirls_right_away_and_again() { Up(null, true); Run(29); Check.True(_turns.Count >= 3 && _turns[0] is > 2 and < 3, $"turns at {string.Join(", ", _turns.Select(t => $"{t:0.0}"))}"); Check.True(Math.Abs(_turns[1] - _turns[0] - 8.6) < 0.2, "a pause between turns"); Check.True(_most > 6.2f, $"a whole turn, {_most}"); }
    public void A_message_can_be_read_first() { Up(new string('x', 100), false); Run(9.5); Check.Equal(0, _turns.Count, "too early"); Run(2); Check.Equal(1, _turns.Count, "after the message"); }
    public void Never_while_jumping_down() { Up(null, true); bool bad = false; for (int i = 0; i < 1100; i++) { Run(1 / 30.0); if (_w.Sim.Get("a") is { Body: { Hopping: true, Twirling: true } }) bad = true; } Check.True(!bad && _w.Sim.Get("a")!.Body.Position.Y < 1, "no turn in the air"); }
    public void Can_be_switched_off() { _w.Settings.Events.Twirl = false; Up(null, true); Run(25); Check.Equal(0, _turns.Count, "turns"); }
    public void Not_on_the_ground() { _w.Chat("a"); _w.Run(15); Check.True(!_w.Sim.Get("a")!.Body.StartTwirl(), "standing in the grass"); }
}

public class OverlayTests
{
    private static readonly float[] Strip = [-12, 2, 12, 8];
    private static bool In(Vector3 p) => p.X > -13.1f && p.X < 13.1f && p.Z > 0.9f && p.Z < 9.1f;
    public void Everyone_comes_into_the_strip_and_stays()
    {
        var w = new World(); for (int i = 0; i < 20; i++) w.Chat($"{i}"); w.Run(60); w.Sim.WalkArea = Strip; w.Run(45); int away = 0; for (int i = 0; i < 120; i++) { w.Run(1); away = Math.Max(away, w.Sim.Flock.Count(o => !In(o.Body.Position))); }
        // Chasing and being pushed may lead somebody across the line for a moment.
        Check.True(away <= 2, $"{away} outside"); w.Sim.WalkArea = null; w.Run(120); Check.True(w.Sim.Flock.Any(o => !In(o.Body.Position)), "free to roam again");
    }
    public void Lurkers_lie_down_in_the_picture() { var w = new World(); w.Chat("a"); w.Run(20); w.Sim.RequestBehavior("a", new("lurk", BehaviorPriority.Lurking, "t")); w.Run(20); w.Sim.Get("a")!.Body.Teleport(new(-8, 0, -3)); w.Sim.WalkArea = Strip; w.Run(40); var o = w.Sim.Get("a")!; Check.True(In(o.Body.Position), $"at {o.Body.Position}"); Check.Equal("lurk", o.Behavior.Current!.Definition.Id, "still lurking"); }
    public void Held_ostriches_are_left_alone() { var w = new World(); w.Chat("a"); w.Run(15); w.Sim.RequestBehavior("a", new("dance", BehaviorPriority.Administrative, "administrator") { Hold = true }); w.Sim.WalkArea = [-13, 5, -12, 6]; w.Run(5); Check.Equal("dance", w.Sim.Get("a")!.Behavior.Current!.Definition.Id, "kept"); }
    public void Nobody_uses_places_that_are_hidden() { var w = new World(); w.Chat("a"); w.Run(15); w.Sim.WalkArea = Strip; w.Sim.RequestBehavior("a", new("eat", BehaviorPriority.ViewerCommand, "t")); w.Run(1); Check.True(w.Sim.Get("a")!.Behavior.Current?.Definition.Id != "eat", "no trough"); }
    public void The_camera_stays_put() { var w = new World(); var d = new CelebrationDirector(w.Bus, w.Sim, w.Settings); w.Settings.Overlay.Active = true; w.Chat("a"); w.Run(15); d.BringToFront(new("a", "a")); var cam = new CameraCues(w.Bus, w.Sim, d, new NameplateService(w.Bus, w.Sim, w.Store, new MemoryLog(), new MemoryRaids(), NameplateCatalog.Load(Files.Read("nameplates.json")), w.Settings), w.Settings); for (int i = 0; i < 300; i++) { w.Sim.Tick(1 / 30f); d.Tick(); Check.Equal(null, cam.Tick(), "cut"); } }
    public void See_through_is_not_saved_as_a_setting() { var s = new GameSettings(); s.Overlay.Active = true; Check.True(s.SeeThrough && !s.Broadcast.Transparent, "own switch"); Check.True(s.Clone().SeeThrough, "survives saving"); }
    public void Broken_graphics_values_are_repaired() { var s = Json.Parse<GameSettings>("""{"graphics":{"brightness":99,"fog":-3,"filter":null},"overlay":{"size":0}}""", "x"); s.Normalize(); Check.Equal(2f, s.Graphics.Brightness, "brightness"); Check.Equal(0f, s.Graphics.Fog, "fog"); Check.Equal("none", s.Graphics.Filter, "filter"); Check.Equal(0.5f, s.Overlay.Size, "size"); }
}
