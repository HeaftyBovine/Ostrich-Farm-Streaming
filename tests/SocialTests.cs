using System.Numerics;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Tests;

public sealed class FriendStore : IRelationStore
{
    public readonly Dictionary<(string, string), Relation> All = new();
    public List<Relation> Relations(string id) => All.Values.Where(r => r.A == id || r.B == id).ToList(); public void Save(Relation r) => All[(r.A, r.B)] = r; public void Forget(string a, string b) => All.Remove((a, b));
}

public class SocialTests
{
    private readonly World _w = new(); private readonly SocialLife _s; private readonly FriendStore _store = new(); private readonly RelationLevels _levels = RelationLevels.Load(Files.Read("relationships.json")); private readonly List<FriendshipGrew> _grew = new();
    public SocialTests() { _s = new(_w.Bus, _w.Sim, _w.Settings, _levels, _store); _w.Bus.Subscribe<FriendshipGrew>(_grew.Add); }
    private void Say(string id, string text, IReadOnlyList<ChatPart>? parts = null) => _w.Bus.Post(new ViewerChatted(Guid.NewGuid().ToString(), new(id, "Name" + id), text, EventOrigin.Simulated) { Parts = parts });
    private void Run(double s) { for (double t = 0; t < s; t += 1 / 30.0) { _w.Sim.Tick(1 / 30f); _s.Tick(); } }
    private string? Doing(string id) => _w.Sim.Get(id)!.Behavior.Current?.Definition.Id;
    private float Gap(string a, string b) => Vector3.Distance(_w.Sim.Get(a)!.Body.Position, _w.Sim.Get(b)!.Body.Position);

    public void Chatty_ostrich_comes_to_the_fence_but_not_on_it()
    {
        _w.Chat("a"); _w.Chat("b"); Run(25); for (int i = 0; i < 3; i++) { Say("a", "so much to say"); Run(1); } Say("b", "one thing"); Run(1); Check.True(Doing("a") == "chatty" && Doing("b") != "chatty", $"{Doing("a")}, {Doing("b")}");
        bool up = false; for (int i = 0; i < 12; i++) { Run(1); up |= _w.Sim.Get("a")!.Body.Raised; } var p = _w.Sim.Get("a")!.Body.Position; Check.True(p.Z > 6 && p.Z < 9.5f && !up, $"at {p}"); Run(60); Check.True(Doing("a") != "chatty", "leaves again");
    }
    public void A_raid_does_not_fill_the_fence() { for (int i = 0; i < 40; i++) _w.Chat("v" + i); Run(3); for (int k = 0; k < 4; k++) { for (int i = 0; i < 40; i++) Say("v" + i, "raid!"); Run(1); } Run(12); int n = _w.Sim.Flock.Count(o => o.Behavior.Current?.Definition.Id == "chatty"); Check.True(n is > 0 and <= SocialLife.MostAtFence + 2, $"{n}"); Check.Info = $"{n} of 40 at the fence"; }
    public void Slow_talkers_and_commands_do_not_count() { _w.Chat("a"); Run(25); for (int i = 0; i < 6; i++) { Say("a", "!stats"); Run(0.5); } for (int i = 0; i < 4; i++) { Say("a", "hm"); Run(15); Check.True(Doing("a") != "chatty", "calm"); } }
    public void Mentioned_chatters_get_together()
    {
        _w.Chat("a"); _w.Chat("b"); Run(25); _w.Sim.Get("a")!.Body.Teleport(new(-10, 0, 5)); _w.Sim.Get("b")!.Body.Teleport(new(10, 0, -3)); float before = Gap("a", "b"); Say("a", "@nameB how are you"); Run(14); float after = Gap("a", "b"); Check.True(before > 15 && after < 4, $"{before} to {after}"); Check.Info = $"{before:0.0} m to {after:0.0} m";
    }
    public void Who_is_mentioned_comes_from_Twitch_when_it_says_so() { _w.Chat("a"); _w.Chat("b"); Run(25); Say("a", "@Somebody hey", [new("@Somebody") { UserId = "b", Login = "somebody" }, new(" hey")]); Run(1); Check.True(Doing("a") == "meet" && Doing("b") == "meet", $"{Doing("a")}, {Doing("b")}"); }
    public void Friendship_grows_with_talking_and_answers_count_double()
    {
        _w.Chat("a"); _w.Chat("b"); Run(20); Say("a", "@Nameb hi"); Run(1); Say("a", "@Nameb hi again at once"); Check.Equal(1, _s.Between("a", "b")!.Points, "only once in a short time"); Say("b", "@Namea hello"); Run(0.1); Check.Equal(3, _s.Between("b", "a")!.Points, "an answer");
        for (int i = 0; i < 5; i++) { Run(SocialLife.Apart + 1); Say(i % 2 == 0 ? "a" : "b", i % 2 == 0 ? "@Nameb x" : "@Namea y"); } Run(0.1); Check.True(_grew.Count == 1 && _grew[0].Level == _levels.Levels[0].Name, $"{_grew.Count} levels"); Check.Equal(1, _store.All.Count, "stored once");
        var again = new SocialLife(_w.Bus, _w.Sim, _w.Settings, _levels, _store); Check.Equal(_s.Between("a", "b")!.Points, again.Between("b", "a")!.Points, "after a restart");
    }
    public void Closer_friends_seek_each_other_more_often_but_never_always()
    {
        _w.Chat("a"); _w.Chat("b"); Run(20); var rates = new List<float>(); foreach (var l in _levels.Levels) { _s.Set("a", "b", l.Points); var r = new Rng(3); int n = 0; for (int i = 0; i < 4000; i++) if (_w.Sim.Company("a", r) == "b") n++; rates.Add(n / 4000f); Check.True(Math.Abs(rates[^1] - l.Seek) < 0.03f, $"{l.Name}: {rates[^1]}"); }
        Check.True(rates.Zip(rates.Skip(1), (x, y) => y > x).All(x => x) && rates[^1] < 0.6f, "rising"); _w.Settings.Social.Seek = 2; var q = new Rng(3); int m = 0; for (int i = 0; i < 4000; i++) if (_w.Sim.Company("a", q) != null) m++; Check.True(m / 4000f < 0.9f, "never always"); _w.Settings.Social.Bonds = false; Check.True(_w.Sim.Company("a", q) == null, "switched off"); Check.Info = string.Join(", ", rates.Select(x => $"{x:0%}"));
    }
    public void Best_friends_spend_more_time_together()
    {
        float Share(int points) => Enumerable.Range(0, 3).Average(n => One(points, "v" + n + "x"));
        float One(int points, string v)
        {
            var w = new World(); var s = new SocialLife(w.Bus, w.Sim, w.Settings, _levels, new FriendStore()); for (int i = 0; i < 8; i++) w.Chat(v + i); if (points > 0) s.Set(v + 0, v + 1, points); int near = 0, all = 0;
            for (int i = 0; i < 30 * 60 * 20; i++) { w.Sim.Tick(1 / 30f); s.Tick(); if (i % (30 * 240) == 0) for (int k = 0; k < 8; k++) w.Chat(v + k); if (i > 900 && w.Sim.Get(v + 0) is { } a && w.Sim.Get(v + 1) is { } b) { all++; if (Vector3.Distance(a.Body.Position, b.Body.Position) < 4) near++; } } return near / (float)all;
        }
        var all = new[] { 0, 400 }.Select(Share).ToList(); Check.Info = "near each other: " + string.Join(", ", all.Select(x => $"{x:0%}")); Check.True(all[^1] > all[0] * 1.6f && all[^1] < 0.65f, Check.Info);
    }
    public void Streamer_can_forget_a_friendship() { _s.Set("a", "b", 50); _s.Set("a", "b", 0); Check.True(_s.Between("a", "b") == null && _store.All.Count == 0, "gone"); }
}

public class SaidTests
{
    private static readonly IReadOnlyList<ChatPart> Parts = [new("hi "), new("Kappa") { Emote = "25" }, new(" you badword"), new("\uE000 x")];
    public void Emotes_keep_their_place() { var s = Said.From(Parts, null, 100, "badword", true); Check.True(s.Emotes.Count == 1 && s.Text.Count(c => s.At(c) != null) == 1 && s.Plain.StartsWith("hi Kappa you") && !s.Plain.Contains("badword"), s.Plain); }
    public void Without_pictures_they_are_words() { var s = Said.From(Parts, "hi Kappa you", 100, "", false); Check.True(s.Emotes.Count == 0 && s.Text.Contains("Kappa"), s.Text); }
    public void Strange_emote_ids_are_refused() { foreach (var x in new[] { "../x", "a/b", "", "25?x", new string('a', 200) }) Check.True(!Said.IsId(x), x); Check.True(Said.IsId("25") && Said.IsId("emotesv2_ab12"), "real ones"); var s = Said.From([new("X") { Emote = "../../evil" }], null, 50, "", true); Check.Equal(0, s.Emotes.Count, "emotes"); }
    public void Length_counts_an_emote_as_one() { var s = Said.From([.. Enumerable.Range(0, 30).Select(_ => new ChatPart("LUL") { Emote = "425618" })], null, 10, "", true); Check.True(s.Text.Length <= 11, $"{s.Text.Length}"); }
}

public class BubbleTests
{
    private readonly World _w = new(); private readonly CelebrationDirector _d; private readonly ChatBubbles _b; public BubbleTests() { _d = new(_w.Bus, _w.Sim, _w.Settings); _b = new(_w.Bus, _w.Sim, _d, _w.Settings); _w.Settings.Chat.Background = true; }
    private void Say(string id, string text, string? key = null) => _w.Bus.Post(new ViewerChatted(key ?? Guid.NewGuid().ToString(), new(id, "Name" + id), text, EventOrigin.Simulated));
    private void Run(double s) { for (double t = 0; t < s; t += 1 / 30.0) { _w.Sim.Tick(1 / 30f); _d.Tick(); _b.Tick(); } }
    private void Up(string id) { _d.BringToFront(new(id, "Name" + id)); for (int i = 0; i < 60 && _d.OnStage != id; i++) Run(1); Check.Equal(id, _d.OnStage, "on stage"); }

    public void Only_messages_to_the_streamer() { _w.Settings.Twitch.OwnListed = "toomanyhooks"; _w.Settings.Chat.OnlyToMe = true; _w.Chat("a"); _w.Chat("b"); Run(15); Say("a", "@TooManyHooks Hi"); Say("b", "hello all"); Run(0.2); Check.True(_b.Shown.Count == 1 && _b.Shown[0].Text == "@TooManyHooks Hi", $"{_b.Shown.Count}"); _w.Settings.Chat.OnlyToMe = false; Say("b", "hello again"); Run(0.2); Check.Equal(2, _b.Shown.Count, "all"); }
    public void History_stacks_up_on_the_fence() { _w.Settings.Chat.History = true; _w.Settings.Chat.HistoryLines = 3; _w.Chat("a"); Run(20); Up("a"); for (int i = 1; i <= 5; i++) { Say("a", "line " + i, "m" + i); Run(0.3); } Check.Equal("line 3|line 4|line 5", string.Join('|', _b.Stack.Select(x => x.Text)), "stack"); _d.Drop("a"); Run(3); Check.Equal(0, _b.Stack.Count, "afterwards"); }
    public void Sent_by_the_streamer_stays_until_freed() { _w.Settings.Events.FenceSeconds = 10; _w.Chat("a"); Run(20); Up("a"); for (int i = 0; i < 10; i++) { Run(60); _w.Chat("a"); } Check.Equal("a", _d.OnStage, "ten minutes later"); var o = _w.Sim.Get("a")!; o.Behavior.Clear(o.Body, _w.Sim); _d.Drop("a"); Run(4); Check.True(_d.OnStage == null && !o.Body.Raised, "down"); }
    public void It_makes_way_for_a_subscriber() { _w.Settings.Events.FenceSeconds = 10; _w.Chat("a"); _w.Chat("b"); Run(20); Up("a"); Run(30); _w.Bus.Post(new SubscriptionReceived("s", new("b", "Nameb"), SubscriptionKind.New, 1, "x", EventOrigin.Simulated)); for (int i = 0; i < 40 && _d.OnStage != "b"; i++) Run(1); Check.Equal("b", _d.OnStage, "next"); }
    public void With_the_setting_off_time_counts() { _w.Settings.Events.FenceStay = false; _w.Settings.Events.FenceSeconds = 5; _w.Chat("a"); Run(20); Up("a"); Run(12); Check.True(_d.OnStage == null, "over"); }
}

public class CrowdTests
{
    public void Waiting_viewer_who_finds_a_place_gets_one_ostrich() { var w = new World(s => { s.Population.MaxActive = 2; s.Population.WhenFull = PopulationPolicy.Queue; }); w.Chat("a"); w.Chat("b"); w.Run(1); w.Chat("c"); w.Run(1); Check.Equal(1, w.Sim.WaitingCount, "waits"); w.Sim.Remove("a"); w.Sim.Remove("b"); w.Chat("c"); w.Run(2); Check.True(w.Sim.Flock.Count == 1 && w.Sim.WaitingCount == 0, $"{w.Sim.Flock.Count} ostriches"); }
    public void Nobody_walks_through_anybody()
    {
        var w = new World(); int shoves = 0; w.Bus.Subscribe<OstrichShoved>(_ => shoves++); for (int i = 0; i < 40; i++) w.Chat($"{i}"); w.Run(90); w.Log.Clear(); long pairs = 0, deep = 0, touching = 0; float worst = 9; for (int i = 0; i < 20 * 60 * 30; i++)
        {
            w.Sim.Tick(1 / 30f); if (i % 3 != 0) continue; var f = w.Sim.Flock.Where(o => !o.Body.Raised && !o.InBed && !o.Body.Dazed).ToList();
            for (int a = 0; a < f.Count; a++) for (int b = 0; b < a; b++) { float d = Vector3.Distance(f[a].Body.Position, f[b].Body.Position); pairs++; worst = Math.Min(worst, d); if (d < 0.95f) touching++; if (d < 0.6f) deep++; }
        }
        double perBird = deep / (20 * 60 * 10.0) / 40 * 60; int stuck = w.Log.OfType<NavigationRecovered>().Count(); Check.Info = $"{perBird:0.00} s inside another one per ostrich and minute, closest {worst:0.00} m, {shoves / 20.0:0.0} shoves a minute, {stuck} gave up in 20 minutes"; Check.True(perBird < 0.1 && stuck < 25, Check.Info);
    }
    public void Two_meeting_head_on_pass_each_other()
    {
        var w = new World(); w.Chat("a"); w.Chat("b"); w.Run(25); var (a, b) = (w.Sim.Get("a")!, w.Sim.Get("b")!); foreach (var o in new[] { a, b }) { o.Behavior.Clear(o.Body, w.Sim); o.NextThink = w.Sim.Time + 60; o.Profile.Personality[Trait.Aggression] = 0; } a.Body.Teleport(new(-5, 0, 2)); b.Body.Teleport(new(5, 0, 2)); a.Body.MoveTo(new(5, 0, 2), Gait.Walk); b.Body.MoveTo(new(-5, 0, 2), Gait.Walk);
        float near = 9; for (int i = 0; i < 12 * 30; i++) { w.Run(1 / 30.0); near = Math.Min(near, Vector3.Distance(a.Body.Position, b.Body.Position)); } Check.True(near > 0.8f && a.Body.Position.X > 4 && b.Body.Position.X < -4, $"{near:0.00} m, {a.Body.Position} {b.Body.Position}"); Check.Info = $"passed at {near:0.00} m";
    }
    public void Aggressive_ones_shove()
    {
        var w = new World(); w.Chat("a"); w.Chat("b"); w.Run(25); var (a, b) = (w.Sim.Get("a")!, w.Sim.Get("b")!); a.Profile.Personality[Trait.Aggression] = 1; b.Profile.Personality[Trait.Aggression] = 0; b.Behavior.Request(new BehaviorRequest("dance", BehaviorPriority.ViewerCommand, "x") { Hold = true }, b.Body, w.Sim); a.Behavior.Clear(a.Body, w.Sim); a.NextThink = w.Sim.Time + 60; a.Body.Teleport(new(-4, 0, 2)); b.Body.Teleport(new(0, 0, 2)); a.Body.MoveTo(new(5, 0, 2), Gait.Run); int n = 0; w.Bus.Subscribe<OstrichShoved>(e => { if (e.By == "a") n++; }); w.Run(6); Check.Info = $"{n} shoves, other now at {b.Body.Position}"; Check.True(n == 1 && a.Body.Position.X > 4, Check.Info);
    }
}

public class CarryTests
{
    public void Picked_up_carried_and_dropped()
    {
        var w = new World(); w.Chat("a"); w.Run(25); w.Sim.RequestBehavior("a", new BehaviorRequest("dance", BehaviorPriority.Administrative, "x") { Hold = true }); w.Run(1); Check.True(w.Sim.PickUp("a"), "up"); for (int i = 0; i < 30; i++) { w.Sim.CarryTo("a", new(i * 0.1f, 1.1f, 2)); w.Run(1 / 30.0); } var o = w.Sim.Get("a")!; Check.True(o.Body.Position.Y > 1 && o.Behavior.Current == null, $"{o.Body.Position}, {o.Behavior.Current?.Definition.Id}");
        w.Sim.CarryTo("a", new(500, 1, -500)); var e = w.Scene.World; Check.True(o.Body.Position.X <= e[2] && o.Body.Position.Z >= e[1], "inside"); w.Sim.PutDown("a"); w.Run(5); Check.True(!o.Carried && o.Body.Position.Y == 0 && !o.Body.Raised && o.Behavior.Current != null, $"{o.Body.Position}");
    }
    public void Leaving_or_banned_ones_slip_out_of_the_hand() { var w = new World(); w.Chat("a"); w.Run(25); w.Sim.PickUp("a"); w.Sim.SendHome("a", "x"); Check.True(!w.Sim.Get("a")!.Carried, "let go"); w.Run(60); Check.True(w.Sim.Get("a") == null, "home"); }
}

public class DriveTests
{
    private static Yard Make(Func<float, float, float>? ground = null) { var y = new Yard([-98, -118, 98, 76], default, 0) { Driving = true, Throttle = 1 }; if (ground != null) y.Ground = ground; return y; }
    private static float Hills(float x, float z) => Math.Max(0, MathF.Abs(z) - 20) * 0.35f + 2 * MathF.Sin(x * 0.1f);
    public void Silly_speed_never_leaves_the_map() { var r = new Rng(9); foreach (float top in new[] { 20f, 150f, 200f }) { var y = Make(Hills); y.TopSpeed = top; float fast = 0; for (int i = 0; i < 60 * 120; i++) { if (i % 40 == 0) (y.Throttle, y.Steer) = (r.Unit() < .9f ? 1 : -1, r.Range(-1, 1)); y.Tick(1 / 60f); fast = Math.Max(fast, MathF.Abs(y.Speed)); var p = y.Position; Check.True(p.X > -98 && p.X < 98 && p.Z > -118 && p.Z < 76 && p.Y >= Hills(p.X, p.Z) - 0.01f && p.Y < 80, $"{top}: {p}"); } Check.True(fast > top * 0.35f, $"only {fast}"); } }
    public void Silly_speed_does_not_jump_through_a_wall() { var y = Make(); y.TopSpeed = 200; var o = new YardObject { Id = "w", Type = "barn", Kind = YardKind.Solid, Home = new(0, 0, 60), Height = 5, Boxes = [(new(0, 60), new(90, 0.3f), Vector2.UnitX)] }; Yard.Repair(o); y.Objects.Add(o); for (int i = 0; i < 600; i++) { y.Tick(1 / 60f); Check.True(y.Position.Z < 60, $"{y.Position}"); } }
    public void Drives_up_hills_and_flies_over_the_top() { var y = Make((_, z) => z < 10 ? 0 : z < 30 ? (z - 10) * 0.4f : 0); y.TopSpeed = 25; bool flew = false; float high = 0; for (int i = 0; i < 300; i++) { y.Tick(1 / 60f); flew |= y.Flying; high = Math.Max(high, y.Position.Y); } Check.True(flew && high > 8, $"high {high}"); y.Driving = false; for (int i = 0; i < 600; i++) y.Tick(1 / 60f); Check.True(!y.Flying && y.Asleep, "lands and sleeps"); }
    public void Cliffs_are_walls() { var y = Make((_, z) => z > 20 ? 15 : 0); y.TopSpeed = 30; for (int i = 0; i < 600; i++) { y.Tick(1 / 60f); Check.True(y.Position.Z < 20.5f && y.Position.Y == 0, $"{y.Position}"); } }
    public void Silly_bumps_keep_everybody_in_the_farm() { var w = new World(); w.Chat("a"); w.Run(25); var o = w.Sim.Get("a")!; w.Nav.Clamp = p => new(Math.Clamp(p.X, -14, 14), 0, Math.Clamp(p.Z, -10, 9)); float high = 0; w.Sim.Bump("a", new(4000, 0, 900)); for (int i = 0; i < 300; i++) { w.Run(1 / 30.0); high = Math.Max(high, o.Body.Bounce); Check.True(Math.Abs(o.Body.Position.X) <= 14.01f, "inside"); } Check.True(high > 8 && !o.Body.Dazed && o.Body.Bounce == 0, $"high {high}"); Check.Info = $"{high:0} m high"; }
    public void Parked_vehicle_costs_nothing()
    {
        var y = Make(Hills); for (int i = 0; i < 300; i++) { var o = new YardObject { Id = "o" + i, Type = "crate", Kind = YardKind.Push, Home = new(40 + i % 20, 0, i / 20) }; Yard.Repair(o); y.Objects.Add(o); } y.Steer = 1; for (int i = 0; i < 60; i++) y.Tick(1 / 60f); y.Driving = false; for (int i = 0; i < 900; i++) y.Tick(1 / 60f); Check.True(y.Asleep, "asleep");
        var c = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 100000; i++) y.Tick(1 / 60f); double park = c.Elapsed.TotalMicroseconds / 100000; y.Driving = true; y.Throttle = 1; c.Restart(); for (int i = 0; i < 2000; i++) y.Tick(1 / 60f); Check.Info = $"{park:0.000} microseconds per picture parked, {c.Elapsed.TotalMicroseconds / 2000:0} driving"; Check.True(park < 1, Check.Info);
    }
}

public class SavedSettingsTests
{
    private static string Write(GameSettings s) => System.Text.Json.JsonSerializer.Serialize(s, Json.Options);
    public void Every_section_survives_a_restart()
    {
        var a = new GameSettings(); var b = new GameSettings(); int n = 0;
        foreach (var s in typeof(GameSettings).GetProperties().Where(p => p.CanWrite)) foreach (var p in s.PropertyType.GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(bool))) { p.SetValue(s.GetValue(a), !(bool)p.GetValue(s.GetValue(a))!); n++; }
        a.Normalize(); Check.Equal(0, b.Restore(Write(a)).Count, "lost"); Check.Equal(Write(a), Write(b), "the same"); var c = new GameSettings(); a.CopyTo(c); Check.True(typeof(GameSettings).GetProperties().Where(p => p.CanWrite).All(p => ReferenceEquals(p.GetValue(a), p.GetValue(c))), "every section is handed over"); Check.Info = $"{n} switches";
    }
    public void One_unreadable_section_does_not_cost_the_others() { var s = new GameSettings(); var lost = s.Restore("""{"chat":{"stay":"forTomorrow"},"vehicle":{"topSpeed":33,"wings":true},"later":{"x":1}}"""); Check.True(lost.SequenceEqual(["Chat"]) && s.Vehicle.TopSpeed == 33 && s.Chat.Seconds == 8, string.Join(",", lost)); Check.Throws<ConfigException>(() => s.Restore("[1]"), "not settings"); }
    public void Impossible_values_are_mended() { var s = new GameSettings(); s.Chat.Stay = (ChatStay)9; s.Graphics.Fog = float.NaN; s.Fonts.Names = null!; s.Alerts.Background = "puce"; s.Social = null!; var f = s.Normalize(); Check.True(f.Count >= 5 && s.Chat.Stay == ChatStay.ForTime && s.Fonts.Names == "" && s.Alerts.Background == new AlertSettings().Background && s.Social != null, string.Join(", ", f)); Write(s); }
    public void One_bad_reward_or_alert_does_not_cost_the_others() { var l = Json.SavedList<OstrichFarm.Core.Alerts.OwnRedeem>("""[{"title":"Hydrate"},{"title":5},{"title":"Stretch","new":1}]""", "x"); Check.Equal(2, l.Count, "kept"); }
    public void Broken_names_never_get_in() { foreach (var n in new[] { "a\uD83D", "\uDC00b", "\u202Eevil", "\0", "  " }) { var v = new ViewerRef("7", n); Check.True(v.DisplayName.Length > 0 && v.DisplayName.EnumerateRunes().All(r => r.Value >= 32) && !v.DisplayName.Any(char.IsSurrogate), n); } Check.Equal("日本語 Name_1", new ViewerRef("7", "日本語 Name_1").DisplayName, "ordinary"); }
}
