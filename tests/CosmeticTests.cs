using System.Text.Json;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Persistence;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Tests;

internal sealed class MemoryLog : IRedemptionLog { public List<RedemptionRecord> R = new(); public bool Seen(string id) => R.Any(r => r.RedemptionId == id); public void Record(RedemptionRecord r) => R.Add(r); }

public class CosmeticTests
{
    private readonly World _w = new(); private readonly CosmeticCatalog _c = CosmeticCatalog.Load(Files.Read("cosmetics.json")); private readonly MemoryLog _log = new(); private readonly List<RewardResolved> _out = new(); private int _n;
    public CosmeticTests() { _ = new CosmeticsService(_w.Bus, _w.Sim, _w.Store, _log, _c, 1); _w.Bus.Subscribe<RewardResolved>(_out.Add); }
    private RewardResolved Redeem(string reward, string? input = null, string viewer = "1", string? id = null) { int before = _out.Count; _w.Bus.Post(new RewardRedeemed(id ?? $"r{_n++}", new(viewer, "V" + viewer), reward, input, EventOrigin.Simulated)); _w.Run(0.1); return _out.Count > before ? _out[^1] : new("", "", default, false, null, "ignored"); }
    private Wardrobe Of(string v = "1") => _w.Store.P[v].Wardrobe;
    private void Say(string text, string v = "1") { _w.Bus.Post(new ViewerChatted(Guid.NewGuid().ToString(), new(v, "V" + v), text, EventOrigin.Simulated)); _w.Run(2.5); }

    public void Catalogue_has_plenty_in_every_slot() { Check.Info = string.Join(", ", Enum.GetValues<CosmeticSlot>().Select(s => $"{s} {_c.In(s).Count()}")); Check.True(Enum.GetValues<CosmeticSlot>().All(s => _c.In(s).Count() >= 10), Check.Info); }
    public void Nobody_starts_with_a_cosmetic() { for (int i = 0; i < 50; i++) _w.Chat($"{i}"); _w.Run(600); Check.True(_w.Sim.Flock.Count == 50 && _w.Sim.Flock.All(o => o.Profile.Wardrobe is { Unlocked.Count: 0, Worn.Count: 0 }), "all bare after ten minutes"); }
    public void Redeeming_unlocks_and_wears() { var r = Redeem("unlock_hat", "Top Hat"); Check.True(r.Accepted && Of().In(CosmeticSlot.Hat) == "top_hat" && _w.Sim.Get("1") != null, r.Message); }
    public void Typing_is_forgiving() { foreach (var (t, id) in new[] { ("  top HAT!", "top_hat"), ("the wizard hat", "wizard_hat"), ("tophat", "top_hat"), ("santa", "santa_hat"), ("sombr", "sombrero") }) Check.Equal(id, _c.Find(t, CosmeticSlot.Hat)?.Id, t); }
    public void Unclear_or_unknown_names_are_refunded() { foreach (var t in new[] { "hat", "", "  ", "banana", "'; DROP TABLE", new string('x', 5000) }) Check.True(!Redeem("unlock_hat", t).Accepted, $"'{t}' refused"); Check.True(!Redeem("unlock_hat", null).Accepted, "null refused"); Check.Equal(0, Of().Unlocked.Count, "unlocked"); }
    public void A_hat_reward_cannot_buy_a_cape() => Check.True(!Redeem("unlock_hat", "cape").Accepted, "slot respected");
    public void Buying_twice_is_refunded_but_kept() { Redeem("unlock_hat", "crown"); var r = Redeem("unlock_hat", "crown"); Check.True(!r.Accepted && r.Message.Contains("already owns") && Of().Owns("crown"), r.Message); }
    public void The_same_redemption_twice_counts_once() { Redeem("unlock_hat", "crown", id: "same"); int n = _out.Count; Redeem("unlock_hat", "crown", id: "same"); Check.Equal(n, _out.Count, "second is ignored, not refunded"); }
    public void Other_rewards_are_left_alone() { Redeem("hydrate"); Check.True(_out.Count == 0 && _log.R.Count == 0, "ignored"); }
    public void Mystery_never_repeats_and_ends_with_a_refund() { for (int i = 0; i < _c.Items.Count; i++) Check.True(Redeem("mystery").Accepted, $"draw {i}"); Check.Equal(_c.Items.Count, Of().Unlocked.Count, "all different"); Check.True(!Redeem("mystery").Accepted, "nothing left"); }
    public void New_hat_replaces_the_old_one_but_keeps_it() { Redeem("unlock_hat", "crown"); Redeem("unlock_hat", "beanie"); Check.True(Of().In(CosmeticSlot.Hat) == "beanie" && Of().Owns("crown") && Of().Worn.Count == 1, "one hat worn, two owned"); }
    public void Chat_can_wear_only_what_is_owned() { Redeem("unlock_hat", "crown"); Redeem("unlock_hat", "beanie"); Say("!wear crown"); Check.Equal("crown", Of().In(CosmeticSlot.Hat), "swap"); Say("!wear sombrero"); Check.Equal("crown", Of().In(CosmeticSlot.Hat), "not owned"); Say("!takeoff hat"); Check.Equal(null, Of().In(CosmeticSlot.Hat), "off"); Say("crown"); Check.Equal(null, Of().In(CosmeticSlot.Hat), "plain chat does nothing"); }
    public void Redeeming_while_the_farm_is_full_is_not_lost() { _w.Settings.Population.MaxActive = 1; _w.Settings.Population.WhenFull = PopulationPolicy.Queue; _w.Chat("9"); _w.Run(1); Check.True(Redeem("unlock_back", "cape").Accepted && Of().In(CosmeticSlot.Back) == "hero_cape" && _w.Sim.Get("1") == null, "kept while waiting"); }
    public void Ambiguous_catalogue_is_rejected() => Check.Throws<ConfigException>(() => CosmeticCatalog.Load("""{"items":[{"id":"a","name":"Cap","slot":"hat"},{"id":"b","name":"cap!","slot":"hat"}]}"""), "two items, one name");
    public void Every_item_has_a_model_file() { var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../game/assets/models/cosmetics")); foreach (var i in _c.Items) Check.True(File.Exists(Path.Combine(dir, i.ModelName + ".glb")), i.Id); }

    public void Wardrobe_and_redemptions_survive_restart()
    {
        string file = Path.Combine(Directory.CreateTempSubdirectory("ostrich-test").FullName, "farm.db");
        for (int session = 0; session < 2; session++)
        {
            using var db = new Database(file); var bus = new EventBus(); var scene = SceneConfig.Load(Files.Read("scenes/farm.json"), "farm"); var f = new ProfileFactory(PaletteCatalog.Load(Files.Read("palettes.json")));
            var sim = new FarmSimulation(bus, scene, new OpenField(scene.World), db, f, BehaviorCatalog.Load(Files.Read("behaviors.json")), new(), 1); _ = new CosmeticsService(bus, sim, db, db, _c, 1); int resolved = 0; bus.Subscribe<RewardResolved>(_ => resolved++);
            // The second session receives the first redemption again, as Twitch may do after a reconnect.
            bus.Post(new RewardRedeemed("r1", new("1", "Bob"), "unlock_hat", "crown", EventOrigin.Simulated)); sim.Tick(.03f);
            if (session == 0) { bus.Post(new RewardRedeemed("r2", new("1", "Bob"), "unlock_neck", "scarf", EventOrigin.Simulated)); sim.Tick(.03f); sim.Get("1")!.Profile.Wardrobe.TakeOff(CosmeticSlot.Neck); db.MarkDirty(sim.Get("1")!.Profile); Check.Equal(2, resolved, "first session"); }
            else { var w = db.Find("1")!.Wardrobe; Check.Equal(0, resolved, "old redemption ignored"); Check.True(w.In(CosmeticSlot.Hat) == "crown" && w.Owns("striped_scarf") && w.In(CosmeticSlot.Neck) == null, "wardrobe"); Check.Equal(2, db.RecentRedemptions(10).Count, "history"); }
        }
    }

    public void Phase_1_database_is_upgraded_without_loss()
    {
        string dir = Directory.CreateTempSubdirectory("ostrich-test").FullName, file = Path.Combine(dir, "farm.db"); var p = new ProfileFactory(PaletteCatalog.Load(Files.Read("palettes.json"))).Create("1", "Bob", DateTimeOffset.UtcNow);
        using (var c = new SqliteConnection(file))
        {
            c.Script(Migrations.All[0]); c.Script("PRAGMA user_version=1"); var t = DateTimeOffset.UtcNow.ToString("o");
            c.Execute("INSERT INTO viewers VALUES ('1','Bob',?,?)", t, t); c.Execute("INSERT INTO ostriches VALUES ('1',?,?)", JsonSerializer.Serialize(p.Appearance, Json.Options), JsonSerializer.Serialize(p.Personality.ToMap(), Json.Options)); c.Execute("INSERT INTO statistics VALUES ('1',7,1,1,1,1,1,1)");
        }
        using var db = new Database(file); var q = db.Find("1")!; Check.True(q.Appearance == p.Appearance && q.Stats.Visits == 7 && q.Wardrobe.Unlocked.Count == 0, "profile kept, no cosmetics added"); Check.True(db.Backups().Any(b => b.Contains("before-schema-2")), "backup made first");
    }

    public void Administrator_edits_reach_the_running_ostrich()
    {
        _w.Chat("1"); _w.Run(1); var o = _w.Sim.Get("1")!; o.Profile.Personality[Trait.Energy] = 1; _w.Run(1); float fast = o.Body.SpeedMultiplier; o.Profile.Personality[Trait.Energy] = 0; _w.Run(1); Check.True(fast > o.Body.SpeedMultiplier + 0.2f, "energy changes speed at once");
    }
    public void Finding_viewers_treats_the_search_as_plain_text() { using var db = new Database(Path.Combine(Directory.CreateTempSubdirectory("ostrich-test").FullName, "f.db")); var f = new ProfileFactory(PaletteCatalog.Load(Files.Read("palettes.json"))); foreach (var n in new[] { "Anna", "Hannah", "100%_Bob" }) db.MarkDirty(f.Create(n, n, DateTimeOffset.UtcNow)); db.SaveAsync(); db.Flush(); Check.Equal(2, db.Viewers("ANNA", 10).Count, "part of a name"); Check.Equal(1, db.Viewers("%", 10).Count, "no wildcards"); Check.Equal(3, db.Viewers("", 10).Count, "everyone"); }
}
