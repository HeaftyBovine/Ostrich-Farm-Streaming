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
    private readonly World _w = new(s => s.Events.FenceStay = false); private readonly CelebrationDirector _d; private readonly StripFlock _strip;
    public OverlayTests() { _d = new(_w.Bus, _w.Sim, _w.Settings); _strip = new(_w.Sim, _d, BehaviorCatalog.Load(Files.Read("behaviors.json")), new(PaletteCatalog.Load(Files.Read("palettes.json"))), _w.Settings, 7); _strip.Bus.OnHandlerError = (e, _) => throw new Exception("handler failed", e); }
    private void Run(double s, Action? each = null) { for (double t = 0; t < s; t += 1 / 30.0) { _w.Sim.Tick(1 / 30f); _d.Tick(); _strip.Tick(1 / 30f); each?.Invoke(); } }
    private Ostrich Low(string id) => _strip.Sim.Get(id) ?? throw new Exception($"{id} is not in the overlay");

    public void The_whole_width_is_used_at_every_size()
    {
        for (int i = 0; i < 40; i++) _w.Chat($"{i}"); _w.Run(40);
        foreach (float size in new[] { 1, 0.5f, 0.15f, 3 })
        {
            _w.Settings.Overlay.Size = size; float left = 0, right = 0; Run(40, () => { foreach (var o in _strip.Sim.Flock) { left = Math.Min(left, o.Body.Position.X); right = Math.Max(right, o.Body.Position.X); } }); float half = _strip.Width / 2;
            Check.True(Math.Abs(half * size - 14) < 0.01f, $"{half} m at {size}"); Check.True(left < -half * 0.7f && right > half * 0.7f && left > -half - 1 && right < half + 1, $"at {size} from {left} to {right} of {half}");
        }
    }
    public void The_farm_does_not_notice() { for (int i = 0; i < 20; i++) _w.Chat($"{i}"); _w.Run(30); var visits = _w.Sim.Flock.Sum(o => o.Profile.Stats.Visits); double metres = _w.Sim.Flock.Sum(o => o.Profile.Stats.DistanceMeters); int log = _w.Log.Count; for (int i = 0; i < 900; i++) _strip.Tick(1 / 30f); Check.Equal(log, _w.Log.Count, "events"); Check.Equal(visits, _w.Sim.Flock.Sum(o => o.Profile.Stats.Visits), "visits"); Check.Equal(metres, _w.Sim.Flock.Sum(o => o.Profile.Stats.DistanceMeters), "metres"); Check.Equal(20, _strip.Sim.Flock.Count, "in the overlay"); _strip.Clear(); Check.Equal(20, _w.Sim.Flock.Count, "still in the farm"); }
    public void Who_comes_and_goes_does_so_in_both() { _w.Chat("a"); Run(5); Check.True(_strip.Sim.Get("a") != null, "came"); _w.Sim.SendHome("a", "t"); Run(1); Check.True(Low("a").Leaving, "going"); _w.Chat("a"); Run(1); Check.True(!Low("a").Leaving, "back again"); _w.Sim.SendHome("a", "t"); Run(60); Check.True(_strip.Sim.Get("a") == null, "gone"); }
    public void Commands_are_repeated_and_freed() { _w.Chat("a"); _w.Run(20); Run(1); _w.Sim.RequestBehavior("a", new("dance", BehaviorPriority.Administrative, "t") { Hold = true }); Run(2); Check.Equal("dance", Low("a").Behavior.HeldId, "kept"); Run(30); Check.Equal("dance", Low("a").Behavior.Current?.Definition.Id, "still"); var o = _w.Sim.Get("a")!; o.Behavior.Clear(o.Body, _w.Sim); Run(1); Check.True(Low("a").Behavior.HeldId == null, "free"); }
    public void Beds_are_made_in_the_open() { _w.Chat("a"); _w.Run(20); Run(1); _w.Sim.PutToBed("a", "t"); Run(40); Check.True(Low("a").InBed && !Low("a").Body.Moving, "asleep"); _w.Sim.Wake("a"); Run(1); Check.True(!Low("a").InBed, "awake"); }
    public void The_fence_is_shared_and_near()
    {
        _w.Settings.Overlay.Size = 0.15f; for (int i = 0; i < 10; i++) _w.Chat($"{i}"); _w.Run(25); Run(3); _d.BringToFront(new("3", "3")); double at = -1, t = 0; Run(40, () => { t += 1 / 30.0; if (at < 0 && _strip.OnStage == "3") at = t; }); Check.True(at is > 0 and < 30, $"up after {at:0.0} s");
        Check.True(!Low("3").Body.Raised && _strip.OnStage == null || _d.OnStage == "3", "together"); _d.Cancel(); Run(6); Check.True(!Low("3").Body.Raised && !_strip.FenceInUse, "down again");
    }
    public void Sizes_change_while_somebody_is_up_there() { _w.Chat("a"); _w.Run(20); _d.BringToFront(new("a", "a")); Run(15); Check.Equal("a", _strip.OnStage, "up"); foreach (float s in new[] { 0.3f, 2, 0.15f, 1 }) { _w.Settings.Overlay.Size = s; _w.Settings.Overlay.FenceSize = 1 / s > 3 ? 3 : 1 / s; Run(0.5); Check.True(float.IsFinite(Low("a").Body.Position.X) && Math.Abs(Low("a").Body.Position.X) <= _strip.Width / 2 + 3, "in the picture"); } }
    public void Broken_graphics_values_are_repaired() { var s = Json.Parse<GameSettings>("""{"graphics":{"brightness":99,"fog":-3,"filter":null},"overlay":{"size":0,"starSize":99,"scenery":"everything"}}""", "x"); s.Normalize(); Check.Equal(2f, s.Graphics.Brightness, "brightness"); Check.Equal(0f, s.Graphics.Fog, "fog"); Check.Equal("none", s.Graphics.Filter, "filter"); Check.Equal(0.15f, s.Overlay.Size, "size"); Check.Equal(6f, s.Overlay.StarSize, "star"); Check.Equal(OverlayScenery.FrontFence, s.Overlay.Scenery, "fence"); }
}
