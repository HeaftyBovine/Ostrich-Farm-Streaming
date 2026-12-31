using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Persistence;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Tests;

internal sealed class MemoryRaids : IRaidLog { public List<RaidRecord> R = new(); public int RaidCount() => R.Count; public bool RaidSeen(string id) => R.Any(r => r.RaidId == id); public void RecordRaid(RaidRecord r) => R.Add(r); }

public class NameplateTests
{
    private readonly World _w = new(s => s.Population.MaxActive = 300); private readonly NameplateCatalog _c = NameplateCatalog.Load(Files.Read("nameplates.json")); private readonly NameplateService _s; private readonly List<RewardResolved> _out = new(); private readonly MemoryRaids _raids = new(); private int _n;
    public NameplateTests() { _s = new(_w.Bus, _w.Sim, _w.Store, new MemoryLog(), _raids, _c, _w.Settings); _w.Bus.Subscribe<RewardResolved>(_out.Add); }
    private void Say(string id, ViewerRoles? roles = ViewerRoles.None, string text = "hi") { _w.Bus.Post(new ViewerChatted($"m{_n++}", new(id, "N" + id), text, EventOrigin.Simulated) { Roles = roles }); _w.Run(0.1); }
    private void Raid(string raider, int viewers, string? id = null) { _w.Bus.Post(new RaidReceived(id ?? $"raid{_n++}", new(raider, raider), viewers, EventOrigin.Simulated)); _w.Run(0.1); }
    private void Regular(string id, ViewerRoles roles = ViewerRoles.None) { Say(id, roles); _w.Store.P[id].Plates.FirstVisit = false; }
    private string? Plate(string id) => _s.Resolve(_w.Store.P[id].Plates)?.Plate.Id;

    public void Two_redeemable_ten_raid_and_three_role_plates() { Check.True(_c.Of(PlateKind.Redeemable).Count == 2 && _c.Rewards.Count == 2 && _c.Of(PlateKind.Raid).Count == 10 && _c.Plates.Count == 16, "counts"); var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../game/assets/nameplates")); foreach (var p in _c.Plates) Check.True(File.Exists(Path.Combine(dir, p.ImageName + ".png")), p.Id); }
    public void Roles_and_first_visit_choose_the_plate() { Say("mod", ViewerRoles.Moderator); Say("vip", ViewerRoles.Vip); Say("new"); Regular("old"); Check.True(Plate("mod") == "moderator" && Plate("vip") == "vip" && Plate("new") == "first_timer" && Plate("old") == null, $"{Plate("mod")} {Plate("vip")} {Plate("new")} {Plate("old")}"); }
    public void The_streamer_has_the_broadcaster_plate_and_is_never_a_raider() { Regular("a"); Say("a", ViewerRoles.None, "!plate broadcaster"); Check.Equal(null, Plate("a"), "not for others"); Raid("S", 9); Say("me", ViewerRoles.Broadcaster | ViewerRoles.Moderator); Check.True(Plate("me") == "broadcaster" && _w.Store.P["me"].Plates.Owned.Count == 0, "broadcaster before moderator"); Say("me", ViewerRoles.Broadcaster, "!plate broadcaster"); Check.Equal("broadcaster", Plate("me"), "may be chosen"); }
    public void Losing_the_role_loses_the_plate() { Regular("a", ViewerRoles.Moderator); Say("a", null); Check.Equal("moderator", Plate("a"), "unknown badges change nothing"); Say("a", ViewerRoles.None); Check.Equal(null, Plate("a"), "no longer a moderator"); }
    public void First_timer_plate_ends_with_the_first_visit() { var log = new MemoryLog(); Say("a"); Check.Equal("first_timer", Plate("a"), "first visit"); var later = new World(); later.Store.P["a"] = _w.Store.P["a"]; later.Store.P["a"].Plates.FirstVisit = false; var s2 = new NameplateService(later.Bus, later.Sim, later.Store, log, _raids, _c, later.Settings); later.Chat("a"); later.Run(1); Check.Equal(2, later.Store.P["a"].Stats.Visits, "second visit"); Check.True(s2.Resolve(later.Store.P["a"].Plates) == null, "plain again"); }

    public void Raid_plates_can_be_switched_off() { _w.Settings.Nameplates.FirstTimePlates = false; RaidStarted? said = null; _w.Bus.Subscribe<RaidStarted>(e => said = e); Raid("S", 3); Say("r1"); Check.True(Plate("r1") != null, "on"); _w.Settings.Nameplates.RaidPlates = false; Check.Equal(null, Plate("r1"), "not shown any more"); Raid("T", 3); Say("r2"); Check.True(Plate("T") == null && Plate("r2") == null && _w.Store.P["r2"].Plates.Owned.Count == 0 && said!.PlateName == "", "none given"); _w.Settings.Nameplates.RaidPlates = true; Check.True(Plate("r1") != null, "nothing was lost"); }
    public void Raiders_share_a_plate_and_regulars_do_not_get_it() { Regular("regular"); Raid("Streamer", 3); Say("r1"); Say("r2"); Say("regular"); Check.True(Plate("Streamer") == "raid_pirate" && Plate("r1") == "raid_pirate" && Plate("r2") == "raid_pirate" && Plate("regular") == null, "raid party"); Check.Equal("Raided with Streamer", _s.Resolve(_w.Store.P["r1"].Plates)!.Value.Caption, "caption"); }
    public void Ten_raids_in_a_row_all_look_different() { for (int i = 0; i < 11; i++) Raid($"S{i}", 5); var p = Enumerable.Range(0, 11).Select(i => Plate($"S{i}")).ToList(); Check.Equal(10, p.Take(10).Distinct().Count(), "different"); Check.Equal(p[0], p[10], "then starts over"); }
    public void Never_more_raiders_than_the_raid_had() { Raid("S", 2); for (int i = 0; i < 6; i++) Say($"r{i}"); Check.Equal(2, Enumerable.Range(0, 6).Count(i => Plate($"r{i}") == "raid_pirate"), "raiders"); }
    public void Late_arrivals_are_not_raiders() { Raid("S", 50); _w.Run(11 * 60); Say("late"); Check.Equal("first_timer", Plate("late"), "after the window"); }
    public void Lurkers_already_in_chat_are_not_raiders() { _w.Bus.Post(new ViewersPresent(["lurker"])); Raid("S", 50); Say("lurker"); Check.Equal("first_timer", Plate("lurker"), "was there before"); }
    public void Own_moderators_are_not_raiders() { Raid("S", 50); Say("mod", ViewerRoles.Moderator); Check.True(Plate("mod") == "moderator" && _w.Store.P["mod"].Plates.Owned.Count == 0, "moderator"); }
    public void First_time_plate_can_be_switched_off() { _w.Settings.Nameplates.FirstTimePlates = false; Say("a"); Check.Equal(null, Plate("a"), "plain"); }
    public void Two_raids_at_once_go_to_the_latest() { Raid("A", 5); Say("a1"); Raid("B", 5); Say("b1"); Check.True(Plate("a1") == "raid_pirate" && Plate("b1") == "raid_ufo", "each its own"); }
    public void The_same_raid_twice_counts_once() { Raid("S", 5, "x"); Raid("S", 5, "x"); Check.Equal(1, _raids.R.Count, "raids"); }
    public void Raid_plate_can_be_limited_to_the_stream() { Regular("a"); _w.Store.P["a"].Plates.Grant("raid_ninja", new(DateTimeOffset.UtcNow.AddDays(-1), "raid", "Old")); Check.Equal("raid_ninja", Plate("a"), "kept"); _w.Settings.Nameplates.KeepRaidPlates = false; Check.Equal(null, Plate("a"), "only for that stream"); }

    private RewardResolved Redeem(string v, string reward) { _w.Bus.Post(new RewardRedeemed($"r{_n++}", new(v, v), reward, "", EventOrigin.Simulated)); _w.Run(0.1); return _out[^1]; }
    public void Redeemed_plate_beats_role_and_raid() { Say("mod", ViewerRoles.Moderator); Check.True(Redeem("mod", "plate_neon").Accepted && Plate("mod") == "neon", "bought"); Check.True(!Redeem("mod", "plate_neon").Accepted, "second time refunded"); Say("mod", ViewerRoles.Moderator, "!plate auto"); Check.Equal("moderator", Plate("mod"), "auto"); _w.Run(3); Say("mod", ViewerRoles.Moderator, "!plate neon"); Check.Equal("neon", Plate("mod"), "back"); }
    public void Chat_cannot_take_a_plate_it_does_not_have() { Regular("a"); foreach (var t in new[] { "!plate royal gold", "!plate moderator", "!plate vip", "!plate ninja raid" }) { Say("a", ViewerRoles.None, t); _w.Run(3); } Check.Equal(null, Plate("a"), "still plain"); }
    public void Mystery_cosmetics_never_contain_plates() => Check.True(CosmeticCatalog.Load(Files.Read("cosmetics.json")).Items.All(i => _c.Get(i.Id) == null), "separate");
    public void Administrator_can_set_any_plate() { Regular("a"); _s.Set(_w.Store.P["a"], "raid_slime"); Check.True(Plate("a") == "raid_slime" && _s.Resolve(_w.Store.P["a"].Plates)!.Value.Caption == "", "shown, without an empty raider name"); _s.Set(_w.Store.P["a"], null); _s.Revoke(_w.Store.P["a"], "raid_slime"); Check.Equal(null, Plate("a"), "taken away"); }

    public void Plates_and_the_raid_order_survive_restart()
    {
        string file = Path.Combine(Directory.CreateTempSubdirectory("ostrich-test").FullName, "farm.db");
        for (int session = 0; session < 2; session++)
        {
            using var db = new Database(file); var bus = new EventBus { OnHandlerError = (e, _) => throw new Exception("handler", e) }; var scene = SceneConfig.Load(Files.Read("scenes/farm.json"), "farm"); var set = new GameSettings();
            var sim = new FarmSimulation(bus, scene, new OpenField(scene.World), db, new(PaletteCatalog.Load(Files.Read("palettes.json"))), BehaviorCatalog.Load(Files.Read("behaviors.json")), set, 1); var s = new NameplateService(bus, sim, db, db, db, _c, set);
            void P(IGameEvent e) { bus.Post(e); sim.Tick(.03f); }
            if (session == 0) { P(new RaidReceived("A", new("s1", "StreamerOne"), 3, EventOrigin.Twitch)); P(new ViewerChatted("1", new("r1", "Ray"), "hi", EventOrigin.Twitch) { Roles = ViewerRoles.None }); P(new RewardRedeemed("x", new("g", "Gil"), "plate_gold", "", EventOrigin.Twitch)); P(new ViewerChatted("2", new("m", "Mo"), "hi", EventOrigin.Twitch) { Roles = ViewerRoles.Moderator }); }
            else
            {
                Check.Equal("Raided with StreamerOne", s.Resolve(db.Find("r1")!.Plates)?.Caption, "raid plate kept"); Check.Equal("royal_gold", s.Resolve(db.Find("g")!.Plates)?.Plate.Id, "bought plate kept"); Check.Equal("moderator", s.Resolve(db.Find("m")!.Plates)?.Plate.Id, "role kept");
                P(new RaidReceived("A", new("s1", "StreamerOne"), 3, EventOrigin.Twitch)); P(new RaidReceived("B", new("s2", "StreamerTwo"), 3, EventOrigin.Twitch)); Check.Equal("raid_ufo", s.Resolve(db.Find("s2")!.Plates)?.Plate.Id, "next raid gets the next plate"); db.Flush(); Check.Equal(2, db.RaidCount(), "raids");
            }
        }
    }
}
