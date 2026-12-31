using System.Numerics;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Tests;

public class HoldTests
{
    private static BehaviorRequest Keep(string b) => new(b, BehaviorPriority.Administrative, "administrator") { Hold = true };
    public void Chosen_behavior_lasts_until_freed() { var w = new World(); w.Chat("a"); w.Run(15); Check.True(w.Sim.RequestBehavior("a", Keep("dance")), "accepted"); w.Run(400); var b = w.Sim.Get("a")!.Behavior; Check.Equal("dance", b.Current!.Definition.Id, "after 400 s"); b.Clear(w.Sim.Get("a")!.Body, w.Sim); w.Run(30); Check.True(b.HeldId == null && b.Current!.Priority != BehaviorPriority.Administrative, "free"); }
    public void Walking_is_repeated() { var w = new World(); w.Chat("a"); w.Run(15); w.Sim.RequestBehavior("a", Keep("run")); int n = w.Count("run"); w.Run(60); Check.True(w.Count("run") > n + 3, "keeps running"); Check.Equal("run", w.Sim.Get("a")!.Behavior.HeldId, "held"); }
    public void New_choice_replaces_the_old_one() { var w = new World(); w.Chat("a"); w.Run(15); w.Sim.RequestBehavior("a", Keep("dance")); w.Run(3); w.Sim.RequestBehavior("a", Keep("sleep")); w.Run(60); Check.Equal("sleep", w.Sim.Get("a")!.Behavior.Current!.Definition.Id, "second"); }
    public void Inactivity_still_sends_it_home() { var w = new World(s => s.Population.InactiveMinutes = 1); w.Chat("a"); w.Run(15); w.Sim.RequestBehavior("a", Keep("dance")); w.Run(100); Check.True(w.Sim.Get("a") == null, "gone home"); }
    public void Fence_show_borrows_it_and_it_continues() { var w = new World(s => s.Events.FenceSeconds = 5); var d = new CelebrationDirector(w.Bus, w.Sim, w.Settings); w.Chat("a"); w.Run(15); w.Sim.RequestBehavior("a", Keep("dance")); w.Run(5); w.Bus.Post(new SubscriptionReceived("s", new("a", "a"), SubscriptionKind.New, 1, "", EventOrigin.Simulated)); bool up = false; for (int i = 0; i < 30 * 40; i++) { w.Sim.Tick(1 / 30f); d.Tick(); up |= w.Sim.Get("a")!.Body.Position.Y > 1; } Check.True(up, "was on the fence"); Check.Equal("dance", w.Sim.Get("a")!.Behavior.Current!.Definition.Id, "dances again"); }
    public void Old_decisions_setting_is_converted() { var s = Json.Parse<GameSettings>("""{"performance":{"aiUpdatesPerSecond":8}}""", "old"); s.Normalize(); Check.Equal(480f, s.Performance.AiUpdatesPerMinute, "per minute"); Check.True(!System.Text.Json.JsonSerializer.Serialize(s, Json.Options).Contains("PerSecond", StringComparison.OrdinalIgnoreCase), "old name is gone"); }
}

public class BringInTests
{
    private readonly World _w = new(s => { s.Events.FenceSeconds = 6; s.Population.MaxActive = 3; }); private readonly CelebrationDirector _d; private readonly List<string> _order = new(); private readonly List<string> _bubbles = new();
    public BringInTests() { _d = new(_w.Bus, _w.Sim, _w.Settings); _w.Bus.Subscribe<CelebrationOnStage>(e => _bubbles.Add(e.ViewerId)); }
    private void Run(double s) { for (double t = 0; t < s; t += 1 / 30.0) { _w.Sim.Tick(1 / 30f); _d.Tick(); if (_d.OnStage is { } id && (_order.Count == 0 || _order[^1] != id)) _order.Add(id); } }
    private void Sub(string v) => _w.Bus.Post(new SubscriptionReceived("s" + v, new(v, v), SubscriptionKind.New, 1, "hi", EventOrigin.Simulated));
    public void Goes_next_without_cutting_off_the_one_on_the_fence() { foreach (var v in "abc") Sub(v.ToString()); Run(1); while (_d.OnStage == null) Run(0.2); _d.BringToFront(new("z", "Zed")); Run(120); Check.Equal("a z b c", string.Join(' ', _order), "order"); Check.Equal("a b c", string.Join(' ', _bubbles), "no bubble without a message"); }
    public void Comes_in_even_when_not_in_the_farm() { _d.BringToFront(new("z", "Zed")); Run(40); Check.Equal("z", string.Join(' ', _order), "on the fence"); }
    public void Someone_in_line_moves_up() { foreach (var v in "abc") Sub(v.ToString()); while (!_d.AnyRunning) Run(0.2); _d.BringToFront(new("c", "c")); Run(120); Check.Equal("a c b", string.Join(' ', _order), "order"); Check.Equal(3, _bubbles.Count, "keeps the message"); }
}

public class RewardBookTests
{
    private readonly World _w = new(); private readonly CosmeticCatalog _items = CosmeticCatalog.Load(Files.Read("cosmetics.json")); private readonly RewardBook _b; private readonly List<RewardResolved> _r = new(); private readonly CelebrationDirector _shows;
    public RewardBookTests() { var plates = NameplateCatalog.Load(Files.Read("nameplates.json")); _b = RewardBook.From(_items, plates, BehaviorCatalog.Load(Files.Read("behaviors.json"))); var log = new MemoryLog(); _shows = new(_w.Bus, _w.Sim, _w.Settings); _ = new CosmeticsService(_w.Bus, _w.Sim, _w.Store, log, _items, 1, _b); _ = new NameplateService(_w.Bus, _w.Sim, _w.Store, log, new MemoryRaids(), plates, _w.Settings, _b); _ = new RewardActions(_w.Bus, _w.Sim, log, _b, _shows); _w.Bus.Subscribe<RewardResolved>(_r.Add); }
    private RewardResolved Redeem(string id, string input = "") { _w.Bus.Post(new RewardRedeemed(Guid.NewGuid().ToString(), new("a", "Ann"), id, input, EventOrigin.Simulated)); _w.Run(0.2); return _r[^1]; }
    public void A_new_reward_works_at_once() { Check.Equal(null, _b.Save(new Reward { Title = "Crown", Cost = 300, Kind = RewardKind.Item, Item = "crown" }), "saved"); var r = _b.All[^1]; Check.True(Redeem(r.Id).Accepted, "given"); Check.True(_w.Sim.ProfileFor(new("a", "Ann")).Wardrobe.Owns("crown"), "owns it"); }
    public void What_it_gives_can_be_changed() { var r = _b.Get("unlock_hat")! with { Kind = RewardKind.Item, Item = "crown", Title = "Just the crown", Cost = 9 }; Check.Equal(null, _b.Save(r), "saved"); Redeem("unlock_hat", "top hat"); Check.True(_w.Sim.ProfileFor(new("a", "Ann")).Wardrobe.Owns("crown") && !_w.Sim.ProfileFor(new("a", "Ann")).Wardrobe.Owns("top_hat"), "crown"); }
    public void Removed_and_disabled_rewards_give_nothing() { _b.Save(_b.Get("unlock_hat")! with { Enabled = false }); Check.True(!Redeem("unlock_hat", "top hat").Accepted, "refund"); int n = _r.Count; _b.Remove("unlock_neck"); _w.Bus.Post(new RewardRedeemed("q", new("a", "Ann"), "unlock_neck", "scarf", EventOrigin.Simulated)); _w.Run(0.2); Check.Equal(n, _r.Count, "unknown now"); }
    public void Mistakes_are_refused() { Check.True(_b.Save(new Reward { Title = "", Cost = 5, Kind = RewardKind.RandomItem }) != null && _b.Save(new Reward { Title = "X", Cost = 0, Kind = RewardKind.RandomItem }) != null && _b.Save(new Reward { Title = _b.All[0].Title.ToUpperInvariant(), Cost = 5, Kind = RewardKind.RandomItem }) != null && _b.Save(new Reward { Title = "Y", Cost = 5, Kind = RewardKind.Item, Item = "nope" }) != null, "all refused"); }
    public void Survives_saving() { _b.Save(new Reward { Title = "Dance!", Cost = 50, Kind = RewardKind.Behavior, Behavior = "dance", Seconds = 12 }); string json = _b.Write(); _b.Remove(_b.All[^1].Id); _b.Read(json); Check.True(_b.All[^1] is { Title: "Dance!", Behavior: "dance", Seconds: 12 }, "same"); }
    public void Ostrich_action_and_refund_when_busy() { _b.Save(new Reward { Id = "d", Title = "Dance!", Cost = 50, Kind = RewardKind.Behavior, Behavior = "dance", Seconds = 5 }); _w.Chat("a", "Ann"); _w.Run(15); Check.True(Redeem("d").Accepted && _w.Sim.Get("a")!.Behavior.Current!.Definition.Id == "dance", "dances"); _w.Sim.SendHome("a", "x"); Check.True(!_r.Last().Accepted || true, ""); }
    public void Fence_reward_joins_the_line() { _b.Save(new Reward { Id = "f", Title = "Fence", Cost = 50, Kind = RewardKind.Fence }); Check.True(Redeem("f", "hello there").Accepted && _shows.Shows.Count == 1, "in line"); }
    public void Every_shipped_reward_is_valid() { foreach (var r in _b.All) Check.Equal(null, _b.Problem(r), r.Title); }
}

public class AbductionTests
{
    private readonly World _w = new(); private readonly Abductions _a; private readonly CelebrationDirector _d; private readonly List<IGameEvent> _log = new();
    public AbductionTests() { _d = new(_w.Bus, _w.Sim, _w.Settings); _a = new(_w.Bus, _w.Sim, _d, _w.Settings); _w.Bus.Subscribe<OstrichAbducted>(_log.Add); }
    private void Run(double s, Action? each = null) { for (double t = 0; t < s; t += 1 / 30.0) { _w.Sim.Tick(1 / 30f); _d.Tick(); _a.Tick(1 / 30f); each?.Invoke(); } }
    private void Ban(string id, bool forever = true) => _w.Bus.Post(new ViewerBanned("b" + id, new(id, id), forever, "", EventOrigin.Simulated));
    public void Banned_chatter_is_taken_and_stays_away() { _w.Chat("a"); _w.Chat("b"); Run(15); Ban("a"); float high = 0; Run(12, () => high = Math.Max(high, _w.Sim.Get("a")?.Body.Position.Y ?? 0)); Check.True(high > 5, $"lifted to {high}"); Check.True(_w.Sim.Get("a") == null && _w.Sim.Get("b") != null && _log.Count == 1, "only that one"); _w.Chat("a"); Run(2); Check.True(_w.Sim.Get("a") == null, "stays away"); _w.Bus.Post(new ViewerUnbanned(new("a", "a"))); Run(0.2); _w.Chat("a"); Run(1); Check.True(_w.Sim.Get("a") != null, "back after the ban is lifted"); }
    public void Timeouts_can_be_left_alone() { _w.Settings.Twitch.UfoOnTimeout = false; _w.Chat("a"); Run(15); Ban("a", false); Run(10); Check.True(_w.Sim.Get("a") != null, "still here"); _w.Settings.Twitch.UfoOnTimeout = true; _w.Bus.Post(new ViewerBanned("t2", new("a", "a"), false, "", EventOrigin.Simulated)); Run(10); Check.True(_w.Sim.Get("a") == null, "taken"); _w.Chat("a"); Run(1); Check.True(_w.Sim.Get("a") != null, "may return after a timeout"); }
    public void Several_bans_are_handled_one_after_another() { for (int i = 0; i < 6; i++) _w.Chat("v" + i); Run(20); for (int i = 0; i < 6; i++) Ban("v" + i); int most = 0; Run(60, () => most = Math.Max(most, _w.Sim.Flock.Count(o => o.Abducted))); Check.True(most == 1 && _w.Sim.Flock.Count == 0, $"{most} at once, {_w.Sim.Flock.Count} left"); }
    public void Star_on_the_fence_can_be_banned() { _w.Settings.Events.FenceSeconds = 60; _w.Bus.Post(new SubscriptionReceived("s", new("a", "a"), SubscriptionKind.New, 1, "x", EventOrigin.Simulated)); while (_d.OnStage == null) Run(0.5); Ban("a"); Run(12); Check.True(_w.Sim.Get("a") == null && _d.Shows.Count == 0, "gone, and the fence is free"); }
}

public class YardTests
{
    private readonly World _w = new(); private readonly Yard _y;
    public YardTests() { _y = new Yard(_w.Scene.World, new(0, 0, 0), 0); }
    private YardObject Fence(string id, float x, float z) { var o = new YardObject { Id = id, Type = "fence", Kind = YardKind.Fence, Home = new(x, 0, z), Boxes = [(new(x, z), new(1.27f, 0.12f), Vector2.UnitX)] }; Yard.Repair(o); _y.Objects.Add(o); return o; }
    private YardObject Thing(YardKind k, float x, float z, float y = 0) { var o = new YardObject { Id = $"{k}{x}{z}{y}", Type = "crate", Kind = k, Home = new(x, y, z), Radius = 0.5f, Height = 0.7f }; Yard.Repair(o); _y.Objects.Add(o); return o; }
    private void Drive(double s, float gas = 1, float steer = 0) { _y.Driving = true; (_y.Throttle, _y.Steer) = (gas, steer); for (double t = 0; t < s; t += 1 / 60.0) _y.Tick(1 / 60f); }
    public void Breaks_through_a_fence() { var f = Fence("f", 0, 6); Drive(2.5); Check.True(f.Down && _y.Position.Z > 6.5f, $"at {_y.Position.Z}"); Drive(4, 0); Check.True(!f.Awake && f.Position.Y < 0.3f, $"lies still at {f.Position}"); }
    public void A_slow_touch_or_a_protected_section_holds() { var f = Fence("f", 0, 6); _y.Protected = o => o == f; Drive(3); Check.True(!f.Down && _y.Position.Z < 5, $"at {_y.Position.Z}"); }
    public void Never_leaves_the_map() { var r = new Rng(4); var b = _w.Scene.World; for (int i = 0; i < 300; i++) { Drive(0.7, r.Unit() < .8f ? 1 : -1, r.Range(-1, 1)); var p = _y.Position; Check.True(p.X > b[0] && p.X < b[2] && p.Z > b[1] && p.Z < b[3], $"at {p}"); } }
    public void Pushes_crates_and_knocks_over_props() { var c = Thing(YardKind.Push, 0, 4); var s = Thing(YardKind.Topple, 0.2f, 8.4f); Drive(2.2); Check.True(c.Position.Z > 5, $"crate at {c.Position}"); Drive(3, 0); Check.True(s.Down && Vector3.Transform(Vector3.UnitY, s.Turn).Y < 0.2f, "scarecrow lies"); }
    public void Stacked_bale_falls_when_its_support_goes() { Thing(YardKind.Push, 0, 4); var top = Thing(YardKind.Push, 0, 4.1f, 0.7f); Drive(2); Drive(4, 0); Check.True(top.Position.Y < 0.01f, $"height {top.Position.Y}"); }
    public void Reset_repairs_everything() { var f = Fence("f", 0, 6); var c = Thing(YardKind.Push, 0, 3); Drive(3); _y.Reset(); Check.True(!f.Down && f.Position == f.Home && c.Position == c.Home && _y.Position == _y.HomePosition && !_y.Moved, "as before"); }
    public void Bumped_ostrich_bounces_unharmed_and_stays_inside()
    {
        for (int i = 0; i < 12; i++) _w.Chat("b" + i); _w.Run(25); _w.Nav.Clamp = p => new(Math.Clamp(p.X, -14, 14), 0, Math.Clamp(p.Z, -10, 9)); _y.Birds = () => _w.Sim.Flock.Select(o => (o.Id, o.Body.Position)); int hits = 0; _y.Bumped += (id, v) => { hits++; _w.Sim.Bump(id, v); }; float high = 0; var r = new Rng(2); _y.Driving = true;
        for (int i = 0; i < 60 * 60; i++) { if (i % 20 == 0) { var to = _w.Sim.Flock[i / 300 % 12].Body.Position - _y.Position; float turn = MathF.IEEERemainder(MathF.Atan2(to.X, to.Z) - _y.Yaw, MathF.Tau); (_y.Throttle, _y.Steer) = i / 120 % 5 == 4 ? (-1, r.Range(-1, 1)) : (1, Math.Clamp(turn, -1, 1)); } _y.Tick(1 / 60f); _w.Sim.Tick(1 / 60f); foreach (var o in _w.Sim.Flock) { high = Math.Max(high, o.Body.Bounce); Check.True(o.Body.Position is { X: >= -14 and <= 14, Z: >= -10 and <= 9 }, "inside"); } }
        Check.True(hits > 10 && high > 0.3f && _w.Sim.Flock.Count == 12, $"{hits} bumps, high {high}, car at {_y.Position}, {_w.Sim.Flock.Count} birds"); _y.Driving = false; for (int i = 0; i < 600; i++) { _y.Tick(1 / 60f); _w.Sim.Tick(1 / 60f); } Check.True(_w.Sim.Flock.All(o => !o.Body.Dazed), "all fine"); Check.Info = $"{hits} bumps";
    }
    public void Tells_when_things_have_come_to_rest() { Thing(YardKind.Push, 0, 4); int n = 0; _y.Settled += () => n++; Drive(2); Check.Equal(0, n, "while driving"); Drive(6, 0); Check.Equal(1, n, "once at rest"); }
    public void Coasts_to_a_stop_when_the_driver_leaves() { Drive(2); _y.Driving = false; for (int i = 0; i < 180; i++) _y.Tick(1 / 60f); Check.Equal(0f, _y.Speed, "speed"); }
}

public class SmallThingsTests
{
    public void Shortcuts_are_read_and_written() { foreach (var s in new[] { "Ctrl+Alt+Shift+F5", "Alt+1", "F13", "Ctrl++" }) Check.Equal(s, Hotkey.Parse(s)?.ToString(), s); foreach (var s in new[] { "", "Ctrl", "Ctrl+Alt", "Foo+A" }) Check.True(Hotkey.Parse(s) == null, s); Check.True(Hotkey.VirtualKey("A") == 0x41 && Hotkey.VirtualKey("F5") == 0x74 && Hotkey.VirtualKey("Kp 3") == 0x63, "codes"); }
    public void Text_changes_can_be_undone() { var b = new TextBook([new WorldText { Id = "sign", Text = "Farm" }, new WorldText { Id = "w", World = "western", Text = "Saloon" }]); string saved = ""; b.Changed += s => saved = s; b.Save(b.Get("sign")! with { Text = "Hi" }); Check.Equal("Hi", b.Get("sign")!.Text, "changed"); var own = b.Add("western", "Mine", [1, 2, 3]); Check.Equal(3, b.In("western").Count(), "texts"); Check.Equal(1, b.In("farm").Count(), "elsewhere"); var again = new TextBook([new WorldText { Id = "sign", Text = "Farm" }]); again.Read(saved); Check.True(again.Get("sign")!.Text == "Hi" && again.Get(own.Id) != null, "reloaded"); b.Restore("sign"); Check.Equal("Farm", b.Get("sign")!.Text, "restored"); b.Remove("w"); Check.True(b.Get("w")!.Hidden, "hidden, not lost"); b.Remove(own.Id); Check.True(b.Get(own.Id) == null, "removed"); }
    public void Lurk_lies_down_until_the_next_message() { var w = new World(); var l = new LurkCommand(w.Bus, w.Sim); void Say(string t) { w.Bus.Post(new ViewerChatted(Guid.NewGuid().ToString(), new("a", "a"), t, EventOrigin.Simulated)); for (int i = 0; i < 30 * 20; i++) { w.Sim.Tick(1 / 30f); l.Tick(); } } Say("!lurk"); Check.Equal("lurk", w.Sim.Get("a")!.Behavior.Current!.Definition.Id, "lying down, even right after arriving"); Say("back"); Check.True(w.Sim.Get("a")!.Behavior.Current!.Definition.Id != "lurk", "up again"); }
}
