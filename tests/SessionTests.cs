using System.Numerics;
using System.Text.Json;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Persistence;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Core.Twitch;

namespace OstrichFarm.Tests;

/// <summary>The whole farm without pictures.</summary>
internal sealed class Farm
{
    public readonly World W; public readonly CelebrationDirector Shows; public readonly RoofDirector Roof; public readonly LurkCommand Lurk; public readonly RewardActions Actions; public readonly Abductions Ufo; public readonly ChatBubbles Bubbles; public readonly RewardBook Book; public readonly CameraCues Cues; public readonly List<RewardResolved> Resolved = new(); public DateTimeOffset Now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
    public Farm(Action<GameSettings>? edit = null)
    {
        W = new(edit); var plates = NameplateCatalog.Load(Files.Read("nameplates.json")); Book = RewardBook.From(CosmeticCatalog.Load(Files.Read("cosmetics.json")), plates, BehaviorCatalog.Load(Files.Read("behaviors.json")), RewardFile.Load(Files.Read("rewards.json")));
        Shows = new(W.Bus, W.Sim, W.Settings); Roof = new(W.Bus, W.Sim, Shows, W.Settings); Lurk = new(W.Bus, W.Sim); Actions = new(W.Bus, W.Sim, new MemoryLog(), Book, Shows, Roof); Ufo = new(W.Bus, W.Sim, Shows, W.Settings, Roof, () => Now); Bubbles = new(W.Bus, W.Sim, Shows, W.Settings, Roof);
        Cues = new(W.Bus, W.Sim, Shows, new NameplateService(W.Bus, W.Sim, W.Store, new MemoryLog(), new MemoryRaids(), plates, W.Settings), W.Settings, Roof); W.Bus.Subscribe<RewardResolved>(Resolved.Add);
    }
    public Ostrich? this[string id] => W.Sim.Get(id);
    public string? Doing(string id) => this[id]?.Behavior.Current?.Definition.Id;
    public string? Cue;
    public void Run(double s, Action? each = null) { for (double t = 0; t < s; t += 1 / 30.0) { Now += TimeSpan.FromSeconds(1 / 30.0); W.Sim.Tick(1 / 30f); Shows.Tick(); Roof.Tick(); Actions.Tick(); Ufo.Tick(1 / 30f); Lurk.Tick(); Bubbles.Tick(); Cue = Cues.Tick(); each?.Invoke(); } }
    public void Say(string id, string text, string? key = null) => W.Bus.Post(new ViewerChatted(key ?? Guid.NewGuid().ToString(), new(id, id), text, EventOrigin.Simulated));
    public void Redeem(string id, string reward, string text = "") => W.Bus.Post(new RewardRedeemed(Guid.NewGuid().ToString(), new(id, id), reward, text, EventOrigin.Simulated));
    public void Arrive(params string[] ids) { foreach (var i in ids) Say(i, "hi"); Run(25); }
    public void Until(Func<bool> f, string what, double max = 120) { for (double t = 0; t < max; t += 0.2) { if (f()) return; Run(0.2); } Check.True(f(), $"{what}: not within {max} s"); }
}

public class RoofTests
{
    public void Climbs_up_the_wall_and_stands_on_top()
    {
        var f = new Farm(); f.Arrive("a"); f.Redeem("a", "climb_barn"); f.Run(0.2); Check.True(f.Resolved.Single().Accepted, f.Resolved.Single().Message); float biggest = 0; var last = f["a"]!.Body.Position; bool camera = false;
        f.Until(() => { var p = f["a"]!.Body.Position; return f.Roof.OnTop; }, "on top"); var top = f["a"]!.Body.Position; Check.True(MathF.Abs(top.Y - 5.6f) < 0.01f && top.X is > -11.5f and < -7.3f, $"at {top}"); Check.Equal("Barn yard", f.Cue, "camera"); f.Run(8, () => camera |= f.Cue != null); Check.Equal(null, f.Cue, "the camera returns");
        f.Run(600, () => { biggest = Math.Max(biggest, Vector3.Distance(last, f["a"]!.Body.Position)); last = f["a"]!.Body.Position; }); Check.Equal(top, f["a"]!.Body.Position, "still there after ten minutes");
    }
    public void Movement_is_smooth_on_the_way_up_and_down()
    {
        var f = new Farm(); f.Arrive("a"); f.Redeem("a", "climb_barn"); float biggest = 0; var last = f["a"]!.Body.Position; void Each() { var p = f["a"]!.Body.Position; biggest = Math.Max(biggest, Vector3.Distance(last, p)); last = p; } while (!f.Roof.OnTop) f.Run(0.1, Each); f.Roof.Drop("a"); f.Run(20, Each); Check.True(f["a"]!.Body.Position.Y == 0 && biggest < 0.5f, $"down again, largest step {biggest:0.00}");
    }
    public void Next_one_takes_the_place() { var f = new Farm(); f.Arrive("a", "b"); f.Redeem("a", "climb_barn"); f.Until(() => f.Roof.OnTop, "a up"); f.Redeem("b", "climb_barn"); int most = 0; f.Until(() => { most = Math.Max(most, f.W.Sim.Flock.Count(o => o.Body.Position.Y > 4 && !o.Body.Hopping)); return f.Roof.Holder == "b" && f.Roof.OnTop; }, "b up"); Check.True(most == 1 && f["a"]!.Body.Position.Y == 0, "one king at a time"); }
    public void Comes_down_after_a_time_if_wanted() { var f = new Farm(s => { s.Roof.Stay = RoofStay.ForTime; s.Roof.Seconds = 20; }); f.Arrive("a"); f.Redeem("a", "climb_barn"); f.Until(() => f.Roof.OnTop, "up"); f.Run(15); Check.True(f.Roof.OnTop, "still up"); f.Run(12); Check.True(f.Roof.Holder == null && f["a"]!.Body.Position.Y == 0, "down"); }
    public void May_keep_it_until_the_stream_ends() { var f = new Farm(s => s.Roof.Stay = RoofStay.UntilEnd); f.Arrive("a", "b"); f.Redeem("a", "climb_barn"); f.Until(() => f.Roof.OnTop, "up"); f.Redeem("b", "climb_barn"); f.Run(60); Check.True(f.Roof.Holder == "a" && !f.Resolved[^1].Accepted, "refunded: " + f.Resolved[^1].Message); }
    public void Moves_along_when_the_building_changes()
    {
        var f = new Farm(); f.Arrive("a"); f.Redeem("a", "climb_barn"); f.Until(() => f.Roof.OnTop, "up"); f.W.Sim.Roof = f.W.Sim.Measured((x, z) => x > -13 && x < -5.4f && z < -4 && z > -10.4f ? 8 - MathF.Abs(x + 9) * 0.5f : 0); f.Run(1); Check.True(MathF.Abs(f["a"]!.Body.Position.Y - 8) < 0.15f, $"at {f["a"]!.Body.Position}"); Check.True(f.Roof.OnTop && f.Cue == "Barn yard" || f.Roof.OnTop, "still king");
        f.Redeem("b", "climb_barn"); f.Run(0.1); f.W.Sim.Roof = null; f.Run(8); Check.True(f["a"]!.Body.Position.Y == 0, "down while there is no barn"); f.W.Sim.Roof = f.W.Sim.Measured(null); f.Until(() => f.Roof.OnTop && f["a"]!.Body.Position.Y > 5 || f.Roof.Holder == "b", "back up");
    }
    public void Not_sent_home_or_to_bed_for_being_quiet() { var f = new Farm(s => { s.Population.InactiveMinutes = 2; s.Population.BedMinutes = 1; s.Population.MaxActive = 2; }); f.Arrive("a", "b"); f.Redeem("a", "climb_barn"); f.Until(() => f.Roof.OnTop, "up"); f.Run(200); Check.True(f["b"] == null && f.Roof.Holder == "a" && f.Roof.OnTop, "b went, a stayed"); }
    public void A_subscription_borrows_the_king() { var f = new Farm(s => s.Events.FenceSeconds = 5); f.Arrive("a"); f.Redeem("a", "climb_barn"); f.Until(() => f.Roof.OnTop, "up"); f.Run(10); f.W.Bus.Post(new SubscriptionReceived("s", new("a", "a"), SubscriptionKind.New, 1, "x", EventOrigin.Simulated)); f.Until(() => f.Shows.OnStage == "a", "on the fence"); bool barn = false; f.Until(() => { barn |= f.Cue == "Barn yard"; return f["a"]!.Body.Position.Y > 5 && f.Doing("a") == "roof_show"; }, "back on the barn"); f.Run(20, () => barn |= f.Cue == "Barn yard"); Check.True(!barn && f.Roof.Holder == "a", "without another cut"); }
    public void A_climb_and_a_fence_show_do_not_fight_over_the_camera() { var f = new Farm(s => s.Events.FenceSeconds = 5); f.Arrive("a", "b"); f.Redeem("a", "climb_barn"); f.Until(() => f.Roof.InPicture, "seen"); f.W.Bus.Post(new SubscriptionReceived("s", new("b", "b"), SubscriptionKind.New, 1, "x", EventOrigin.Simulated)); f.Until(() => { Check.True(!(f.Roof.InPicture && f.Shows.AnyRunning), "both at once"); return f.Shows.OnStage == "b"; }, "b afterwards"); Check.True(f.Roof.OnTop, "the climb was finished"); }
    public void Something_else_brings_it_down() { var f = new Farm(); f.Arrive("a"); f.Redeem("a", "climb_barn"); f.Until(() => f.Roof.OnTop, "up"); f.Redeem("a", "dance"); f.Run(10); Check.True(f.Roof.Holder == null && f.Doing("a") == "dance" && f["a"]!.Body.Position.Y == 0, "dances on the ground"); }
    public void Path_avoids_a_spire_and_climbs_in_front_of_the_wall()
    {
        var c = new RoofConfig { Ground = [0, 0], Area = [-6, -2, -2, 2] }; float H(float x, float z) => x > -1.5f || x < -7 ? 0 : MathF.Abs(x + 4) < 0.1f && MathF.Abs(z) < 0.1f ? 20 : 3 + (x < -3 ? 1 : 0); var r = RoofPath.Find(c, H); Check.True(r.Top.Y is > 3.9f and < 4.1f, $"top {r.Top}"); foreach (var (a, b) in r.Climb.Zip(r.Climb.Skip(1))) for (float t = 0; t <= 1; t += 0.1f) { var p = Vector3.Lerp(a, b, t); Check.True(p.Y >= H(p.X, p.Z) - 0.35f || H(p.X, p.Z) > 10, $"inside the wall at {p}, height {H(p.X, p.Z)}"); }
    }
}

public class BedTests
{
    private static int InBarn(Farm f) => f.W.Sim.Flock.Count(o => o.InBed && o.Body.Position is { X: > -13.4f and < -5.4f, Z: < -4.3f and > -10.3f });
    public void Lurkers_lie_in_the_barn_until_they_write() { var f = new Farm(); f.Arrive("a", "b"); f.Say("a", "!Lurk"); f.Until(() => f["a"]!.Behavior.Animation == "sleep", "asleep"); Check.Equal(1, InBarn(f), "in the barn"); f.Run(900); Check.True(f["a"]!.Behavior.Animation == "sleep", "still asleep"); f.Say("a", "back"); f.Run(1); Check.True(!f["a"]!.InBed, "up"); }
    public void Command_is_understood_however_it_is_typed() { foreach (var t in new[] { "!lurk", "!LURK", " !Lurk ", "!lurk gotta work", "!lurk \U000E0000", "lurk" }) Check.True(LurkCommand.Is(t), t); foreach (var t in new[] { "!lurking", "I lurk", "" }) Check.True(!LurkCommand.Is(t), t); }
    public void First_message_may_be_the_command() { var f = new Farm(); f.Say("a", "!lurk"); f.Until(() => InBarn(f) == 1 && f["a"]!.Behavior.Animation == "sleep", "asleep"); }
    public void Many_lurkers_all_find_a_place() { var f = new Farm(); for (int i = 0; i < 40; i++) f.Say("v" + i, "!lurk"); f.Run(150); int all = f.W.Sim.Flock.Count(o => o.InBed && o.Behavior.Current!.Phase == BehaviorPhase.Performing); Check.True(all >= 38, $"{all} lie down"); Check.True(InBarn(f) >= 14, $"{InBarn(f)} in the barn"); }
    public void Bed_after_a_while_and_home_later() { var f = new Farm(s => { s.Population.BedMinutes = 1; s.Population.InactiveMinutes = 4; }); f.Arrive("a"); f.Run(100); Check.True(f["a"]!.InBed, "in bed"); f.Run(150); Check.True(f["a"] == null || f["a"]!.Leaving, "gone home"); }
    public void A_kept_dance_is_not_ended_by_bedtime() { var f = new Farm(s => s.Population.BedMinutes = 1); f.Arrive("a"); f.Redeem("a", "dance"); f.Run(150); Check.Equal("dance", f.Doing("a"), "dances"); }
    public void Put_to_bed_replaces_what_it_was_told() { var f = new Farm(); f.Arrive("a"); f.W.Sim.RequestBehavior("a", new BehaviorRequest("dance", BehaviorPriority.Administrative, "x") { Hold = true }); f.Run(2); f.Lurk.PutToBed("a", "put to bed"); f.Until(() => f["a"]!.Behavior.Animation == "sleep", "asleep"); f.Run(60); Check.True(f["a"]!.InBed && f["a"]!.Behavior.HeldId == null, "stays"); }
    public void Put_to_bed_on_the_fence_waits_for_the_end() { var f = new Farm(s => s.Events.FenceSeconds = 10); f.Arrive("a"); f.Shows.BringToFront(new("a", "a")); f.Until(() => f.Shows.OnStage == "a", "up"); f.Lurk.PutToBed("a", "x"); f.Run(3); Check.Equal("a", f.Shows.OnStage, "not cut short"); f.Until(() => f["a"]!.InBed, "in bed afterwards"); }
    public void Sleepers_make_room_first() { var f = new Farm(s => { s.Population.MaxActive = 3; s.Population.WhenFull = PopulationPolicy.SleepersThenLeastActive; }); f.Arrive("a", "b", "c"); f.Run(80); f.Say("b", "!lurk"); f.Say("c", "hi"); f.Run(10); f.Say("d", "hi"); f.Run(60); Check.True(f["b"] == null && f["a"] != null && f["d"] != null, $"the sleeper went, although a was quiet for longer: {string.Join(' ', f.W.Sim.Flock.Select(o => o.Id + (o.InBed ? "z" : "") + (o.Leaving ? "-" : "") + o.Body.Position))} waiting {f.W.Sim.WaitingCount}"); f.Say("e", "hi"); f.Run(60); Check.True(f["a"] == null && f["e"] != null, "then the least active"); }
    public void Or_wait_in_line_when_nobody_sleeps() { var f = new Farm(s => { s.Population.MaxActive = 2; s.Population.WhenFull = PopulationPolicy.SleepersThenQueue; }); f.Arrive("a", "b"); f.Run(100); f.Say("c", "hi"); f.Run(60); Check.True(f["c"] == null && f.W.Sim.WaitingCount == 1, "waits"); f.Say("a", "!lurk"); f.Run(60); Check.True(f["a"] == null && f["c"] != null, "takes the sleeper's place"); }
    public void Paid_dance_gets_a_sleeper_up() { var f = new Farm(); f.Arrive("a"); f.Say("a", "!lurk"); f.Run(20); f.Redeem("a", "dance"); f.Run(100); Check.True(f.Doing("a") == "dance" && !f["a"]!.InBed, "dances"); }
    public void The_front_strip_has_beds_too() { var f = new Farm(); f.Arrive("a"); f.Say("a", "!lurk"); f.Run(20); f.W.Sim.WalkArea = [-10, 2.2f, 10, 7.7f]; f.Run(40); Check.True(f["a"]!.InBed && f["a"]!.Body.Position.Z > 1, $"in the strip at {f["a"]!.Body.Position}"); f.W.Sim.WalkArea = null; f.Run(40); Check.Equal(1, InBarn(f), "back to the barn"); }
}

public class ActionRewardTests
{
    public void Dance_and_run_go_on_until_something_else() { var f = new Farm(); f.Arrive("a", "b"); f.Redeem("a", "dance"); f.Redeem("b", "run"); f.Run(400); Check.True(f["a"]!.Behavior.HeldId == "dance" && f["b"]!.Behavior.HeldId == "run", "still at it"); f.Redeem("a", "run"); f.Run(5); Check.Equal("run", f["a"]!.Behavior.HeldId, "changes"); }
    public void Redeeming_before_the_first_message_works() { var f = new Farm(); f.Redeem("new", "dance"); f.Run(30); Check.True(f.Resolved.Single().Accepted && f.Doing("new") == "dance", "walks in and dances"); }
    public void Redeeming_on_the_fence_waits_instead_of_failing() { var f = new Farm(s => s.Events.FenceSeconds = 6); f.Arrive("a"); f.Shows.BringToFront(new("a", "a")); f.Until(() => f.Shows.OnStage == "a", "up"); f.Redeem("a", "dance"); f.Run(1); Check.True(f.Resolved.Count == 0 && f.Shows.OnStage == "a", "not yet"); f.Run(12); Check.True(f.Resolved.Single().Accepted && f.Doing("a") == "dance", "afterwards"); }
    public void Fence_Time_says_what_was_typed() { var f = new Farm(); CelebrationOnStage? on = null; f.W.Bus.Subscribe<CelebrationOnStage>(e => on = e); Check.True(f.Book.Get("fence_time")!.NeedsText, "Twitch asks for text"); f.Redeem("a", "fence_time", "Hello from the fence"); f.Until(() => on != null, "on the fence"); Check.True(on!.Message == "Hello from the fence" && on.Title == "", on.Title + on.Message); }
    public void New_rewards_are_offered_once() { var f = new Farm(); var b = new RewardBook(f.Book.All); b.Read(JsonSerializer.Serialize(f.Book.All.Where(r => RewardBook.BeforeActions.Contains(r.Id)).Skip(1), Json.Options)); var known = b.Offer(RewardBook.BeforeActions); Check.True(b.Get("climb_barn") != null && b.Get("dance") != null && b.Get("unlock_hat") == null, "added, and removed ones stay away"); b.Remove("dance"); b.Offer(known); Check.True(b.Get("dance") == null, "not again"); }
    public void Session_end_refunds_what_has_not_begun() { var f = new Farm(s => s.Events.FenceSeconds = 60); f.Arrive("a"); f.Shows.BringToFront(new("a", "a")); f.Until(() => f.Shows.OnStage == "a", "up"); f.Redeem("a", "dance"); f.Run(0.5); f.Actions.Reset(); Check.True(!f.Resolved.Single().Accepted, "refunded"); }
}

public class ChatBubbleTests
{
    public void Message_floats_for_the_chosen_time() { var f = new Farm(s => s.Chat.Seconds = 10); f.Arrive("a"); f.Run(12); f.Say("a", "hello there"); f.Run(5); Check.Equal("hello there", f.Bubbles.Shown.Single().Text, "text"); f.Run(6); Check.Equal(0, f.Bubbles.Shown.Count, "gone"); }
    public void Or_until_the_next_one() { var f = new Farm(s => s.Chat.Stay = ChatStay.UntilNext); f.Arrive("a"); f.Say("a", "one"); f.Run(500); Check.Equal("one", f.Bubbles.Shown.Single().Text, "stays"); f.Say("a", "two"); f.Run(1); Check.Equal("two", f.Bubbles.Shown.Single().Text, "replaced"); }
    public void Commands_and_blocked_words_do_not_show() { var f = new Farm(s => s.Events.BlockedWords = "darn"); f.Arrive("a", "b"); f.Run(12); f.Say("a", "!wear top hat"); f.Say("b", "darn it"); f.Run(0.5); Check.Equal("**** it", f.Bubbles.Shown.Single().Text, "only one, cleaned"); }
    public void Background_can_be_off_and_the_fence_still_talks() { var f = new Farm(s => { s.Chat.Background = false; s.Events.FenceSeconds = 20; }); f.Arrive("a", "b"); f.Shows.BringToFront(new("a", "a")); f.Until(() => f.Shows.OnStage == "a", "up"); f.Say("a", "up here"); f.Say("b", "down here"); f.Run(0.5); Check.True(f.Bubbles.Shown.Single().ViewerId == "a" && f.Bubbles.OnFence?.Text == "up here", "only the one on the fence"); f.W.Settings.Chat.Fence = false; f.Run(0.5); Check.Equal(0, f.Bubbles.Shown.Count, "off"); }
    public void A_subscribers_message_is_not_replaced() { var f = new Farm(); f.Arrive("a"); f.W.Bus.Post(new SubscriptionReceived("s", new("a", "a"), SubscriptionKind.Resub, 3, "my message", EventOrigin.Simulated)); f.Until(() => f.Shows.OnStage == "a", "up"); f.Say("a", "chatting"); f.Run(0.5); Check.True(f.Bubbles.OnFence == null && f.Bubbles.Shown.Count == 0, "keeps its place"); }
    public void What_a_moderator_removes_disappears() { var f = new Farm(); f.Arrive("a", "b", "c"); f.Run(10); f.Say("a", "bad", "m1"); f.Say("b", "bad", "m2"); f.Say("c", "ok", "m3"); f.Run(0.2); f.W.Bus.Post(new ChatRemoved("m1", null)); f.W.Bus.Post(new ChatRemoved(null, "b")); f.Run(0.2); Check.Equal("ok", f.Bubbles.Shown.Single().Text, "left"); f.W.Bus.Post(new ChatRemoved(null, null)); f.Run(0.2); Check.Equal(0, f.Bubbles.Shown.Count, "all"); }
    public void Only_the_newest_show_in_a_busy_chat() { var f = new Farm(s => s.Chat.MaxAtOnce = 3); f.Arrive("a", "b", "c", "d", "e"); f.Run(10); foreach (var v in "abcde") { f.Say(v.ToString(), "m" + v); f.Run(0.2); } Check.Equal("me md mc", string.Join(' ', f.Bubbles.Shown.Select(l => l.Text)), "newest"); }
}

public class TimeoutTests
{
    public void A_timeout_brings_the_UFO_by_itself() { var f = new Farm(); f.Arrive("a", "b"); f.W.Bus.Post(new ViewerBanned("t", new("a", "a"), false, "", EventOrigin.Twitch) { Until = f.Now.AddSeconds(60) }); f.Run(12); Check.True(f["a"] == null && f["b"] != null, "taken"); f.Redeem("a", "dance"); f.Run(1); Check.True(f["a"] == null && !f.Resolved[^1].Accepted, "kept out"); f.Run(60); f.Say("a", "sorry"); f.Run(1); Check.True(f["a"] != null, "back after the timeout"); }
    public void Lifting_it_early_lets_them_in() { var f = new Farm(); f.Arrive("a"); f.W.Bus.Post(new ViewerBanned("t", new("a", "a"), false, "", EventOrigin.Twitch) { Until = f.Now.AddHours(2) }); f.Run(12); f.W.Bus.Post(new ViewerUnbanned(new("a", "a"))); f.Say("a", "hi"); f.Run(1); Check.True(f["a"] != null, "in"); }
    public void A_ban_is_not_ended_by_an_old_timeout() { var f = new Farm(); f.Arrive("a"); f.W.Bus.Post(new ViewerBanned("t", new("a", "a"), false, "", EventOrigin.Twitch) { Until = f.Now.AddSeconds(20) }); f.W.Bus.Post(new ViewerBanned("b", new("a", "a"), true, "", EventOrigin.Twitch)); f.Run(40); f.Say("a", "hi"); f.Run(1); Check.True(f["a"] == null, "still out"); }
    public void The_king_of_the_barn_can_be_taken() { var f = new Farm(); f.Arrive("a"); f.Redeem("a", "climb_barn"); f.Until(() => f.Roof.OnTop, "up"); f.W.Bus.Post(new ViewerBanned("b", new("a", "a"), true, "", EventOrigin.Twitch)); f.Run(15); Check.True(f["a"] == null && f.Roof.Holder == null, "gone"); }
    public void Old_setting_is_converted() { var s = Json.Parse<GameSettings>("""{"twitch":{"abductTimeouts":false}}""", "old"); s.Normalize(); Check.True(s.Twitch.UfoOnTimeout && !JsonSerializer.Serialize(s, Json.Options).Contains("abductTimeouts"), "on"); }
}

public class StreamWatchTests
{
    private readonly EventBus _bus = new(); private DateTimeOffset _now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero); private Func<LiveInfo> _twitch = () => new LiveInfo(false); private int _asked, _live, _ended; private bool _signed = true; private double _minutes = 1; private readonly StreamWatch _w;
    public StreamWatchTests() { _w = new(_bus, _ => { _asked++; try { return Task.FromResult(_twitch()); } catch (Exception e) { return Task.FromException<LiveInfo>(e); } }, () => _signed, () => _minutes, () => _now); _w.WentLive += _ => _live++; _w.Ended += () => _ended++; }
    private void Run(double s) { for (double t = 0; t < s; t += 0.5) { _now += TimeSpan.FromSeconds(0.5); _w.Tick(0.5); for (int i = 0; i < 200 && _w.Checking && t % 1 == 0; i++) Thread.Sleep(1); } }
    private LiveInfo On() => new(true, new DateTimeOffset(2026, 12, 31, 19, 0, 0, TimeSpan.Zero), "Title", "Game", 5);
    public void Asks_every_minute_and_notices_the_start_and_end() { Run(5); Check.True(_w.State == LiveState.Offline && _asked == 1, $"{_w.State} {_asked}"); _twitch = On; Run(62); Check.True(_w.State == LiveState.Live && _live == 1 && _w.Info!.Title == "Title", "live"); _twitch = () => new(false); Run(62); Check.True(_ended == 0 && _w.Confirming, "looks twice"); Run(25); Check.True(_ended == 1 && _w.State == LiveState.Offline, "ended"); Run(300); Check.Equal(1, _ended, "once"); }
    public void The_interval_can_be_chosen() { _minutes = 10; Run(590); Check.Equal(1, _asked, "one question"); Run(20); Check.Equal(2, _asked, "after ten minutes"); }
    public void Refresh_asks_at_once() { Run(5); _w.Refresh(); Run(2); Check.Equal(2, _asked, "asked"); }
    public void No_answer_is_not_the_end() { _twitch = On; Run(5); _twitch = () => throw new TwitchException("no"); Run(600); Check.True(_ended == 0 && _w.State == LiveState.Live && _w.Problem == "no", _w.Problem); _twitch = On; Run(40); Check.Equal("", _w.Problem, "recovers"); }
    public void One_hiccup_is_not_the_end() { _twitch = On; Run(5); _twitch = () => new(false); _w.Refresh(); Run(3); _twitch = On; Run(30); Check.True(_ended == 0 && !_w.Confirming && _w.State == LiveState.Live, "still live"); }
    public void The_live_connection_is_faster_than_the_list() { _twitch = On; Run(5); _bus.Publish(new StreamChanged(false, null)); Run(30); Check.True(_ended == 1, "ended although the list still shows the stream"); Run(120); Check.Equal(LiveState.Offline, _w.State, "and does not come back to life"); _twitch = () => new(true, _now); _bus.Publish(new StreamChanged(true, _now)); Run(2); Check.True(_w.State == LiveState.Live && _live == 2, "a new stream"); }
    public void Signed_out_is_told_apart_from_offline() { _signed = false; Run(5); Check.True(_w.State == LiveState.SignedOut && _asked == 0, "nothing is asked"); _signed = true; Run(3); Check.Equal(LiveState.Offline, _w.State, "then asked"); }
}

public class StreamSessionTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
    public void A_restart_during_the_stream_brings_them_back()
    {
        string file = Path.Combine(Directory.CreateTempSubdirectory("ostrich").FullName, "t.db"); using var db = new Database(file); var began = DateTimeOffset.UtcNow.AddMinutes(-5); var bus = new EventBus(); StreamSession Make(FarmSimulation s, EventBus b) => new(b, s, () => db.GetSetting("session"), j => db.SetSetting("session", j), t => db.PresentSince(t, 50));
        FarmSimulation Sim(EventBus b) { var scene = SceneConfig.Load(Files.Read("scenes/farm.json"), "farm"); var s = new FarmSimulation(b, scene, new OpenField(scene.World), db, new(PaletteCatalog.Load(Files.Read("palettes.json"))), BehaviorCatalog.Load(Files.Read("behaviors.json")), new(), 1); b.Subscribe<OstrichSpawned>(e => db.AddHistory("arrival", e.ViewerId, "farm", "")); b.Subscribe<OstrichLeft>(e => db.AddHistory("departure", e.ViewerId, "farm", "")); return s; }
        var sim = Sim(bus); var session = Make(sim, bus); session.Open(new LiveInfo(true, began)); foreach (var v in new[] { "1", "2", "3", "sim:9" }) sim.EnsureOstrich(new(v, "N" + v)); sim.SendHome("2", "x"); db.SaveAsync(); db.Flush();
        var bus2 = new EventBus(); var sim2 = Sim(bus2); var again = Make(sim2, bus2); again.Open(new LiveInfo(true, began)); Check.Equal("1 3", string.Join(' ', sim2.Flock.Select(o => o.Id).Order()), "those who were there"); again.Reset(); db.Flush();
        Thread.Sleep(5); var bus3 = new EventBus(); var sim3 = Sim(bus3); Make(sim3, bus3).Open(new LiveInfo(true, began)); Check.Equal(0, sim3.Flock.Count, "nobody after a reset"); var sim4 = Sim(new EventBus()); Make(sim4, new EventBus()).Open(new LiveInfo(true, DateTimeOffset.UtcNow.AddMinutes(1))); Check.Equal(0, sim4.Flock.Count, "nobody in the next stream"); var sim5 = Sim(new EventBus()); Make(sim5, new EventBus()).Open(null); Check.Equal(0, sim5.Flock.Count, "nobody without a stream");
    }
    public void Going_live_later_sends_the_early_ones_home() { var now = Start; var w = new World(); var s = new StreamSession(w.Bus, w.Sim, () => null, _ => { }, _ => [], () => now); s.Open(new LiveInfo(false)); w.Chat("early"); w.Run(30); now += TimeSpan.FromSeconds(100); w.Run(70); w.Chat("fan"); w.Run(1); s.WentLive(new LiveInfo(true, now.AddSeconds(-20))); w.Run(60); Check.True(w.Sim.Get("early") == null && w.Sim.Get("fan") != null, "only this stream's viewers"); }
    public void Reset_sends_everyone_home_until_they_chat() { var w = new World(); var s = new StreamSession(w.Bus, w.Sim, () => null, _ => { }, _ => []); int left = 0; w.Bus.Subscribe<SessionReset>(e => left = e.Left); for (int i = 0; i < 12; i++) w.Chat("v" + i); w.Run(20); s.Reset(); w.Run(60); Check.True(w.Sim.Flock.Count == 0 && left == 12, $"{w.Sim.Flock.Count} left behind"); w.Chat("v3"); w.Run(1); Check.Equal(1, w.Sim.Flock.Count, "back"); }
}

public class SampleTests
{
    /// <summary>Every kind of event, written the way Twitch writes it, through translation, farm and alerts.</summary>
    public void Every_kind_of_event_reaches_farm_and_alerts()
    {
        var f = new Farm(s => { s.Events.FenceSeconds = 3; s.Twitch.IgnoredChatters = ""; }); var alerts = new AlertBook(); foreach (var a in alerts.All.ToList()) alerts.Save(a with { Enabled = true }); var shown = new List<AlertKind>(); var d = new AlertDirector(f.W.Bus, alerts, () => f.W.Settings, id => f.Book.Get(id)?.Title); d.Started += p => shown.Add(p.Alert.Kind); f.Run(1);
        int i = 0; foreach (var (id, name) in TwitchSamples.All.Where(x => x.Id != "unban")) { var v = new ViewerRef("sim:s" + i++, "Tester" + i); Check.True(TwitchSamples.Post(f.W.Bus, id, v, id == "redeem" ? "" : "hello", 5, f.W.Settings.Twitch, f.Book, f.Book.Get("dance")), name); f.Run(0.5); if (id is "timeout" or "ban") { f.W.Bus.Post(new ViewerChatted("c" + i, v, "x", EventOrigin.Simulated)); } }
        var victim = new ViewerRef("sim:victim", "Victim"); f.Say(victim.UserId, "hi"); f.Run(20); TwitchSamples.Post(f.W.Bus, "timeout", victim, "", 0, f.W.Settings.Twitch, f.Book); f.Run(12); Check.True(f[victim.UserId] == null, "timed out and taken"); f.Run(60, () => d.Tick(1));
        foreach (var k in new[] { AlertKind.Follow, AlertKind.Subscription, AlertKind.Resub, AlertKind.Gift, AlertKind.Cheer, AlertKind.Raid, AlertKind.Reward, AlertKind.Ban }.Where(k => alerts.All.Any(a => a.Kind == k))) Check.True(shown.Contains(k), $"{k} has an alert; shown: {string.Join(",", shown)}");
    }
}
