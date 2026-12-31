using System.Diagnostics;
using System.Numerics;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Persistence;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Tests;

internal static class Files { public static string Root => Enumerable.Range(0, 8).Select(i => Path.Combine([AppContext.BaseDirectory, .. Enumerable.Repeat("..", i), "game"])).First(p => File.Exists(Path.Combine(p, "project.godot"))); public static string Read(string n) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "config", n)); }

/// <summary>Obstacle-free world with real scene data.</summary>
internal sealed class OpenField(float[] world) : INavigation
{
    public Func<Vector3, bool>? Unreachable; public Func<Vector3, Vector3>? Clamp;
    public bool IsReady => true;
    public bool TryFindPath(Vector3 a, Vector3 b, List<Vector3> p) { p.Clear(); if (Unreachable?.Invoke(b) == true) return false; p.Add(a); p.Add(b); return true; }
    public Vector3 ClosestPoint(Vector3 p) { p = new(Math.Clamp(p.X, world[0], world[2]), 0, Math.Clamp(p.Z, world[1], world[3])); return Clamp?.Invoke(p) ?? p; }
}

internal sealed class MemoryStore : IProfileStore { public Dictionary<string, OstrichProfile> P = new(); public OstrichProfile? Find(string id) => P.GetValueOrDefault(id); public void MarkDirty(OstrichProfile p) => P[p.ViewerId] = p; }

internal sealed class World
{
    public EventBus Bus = new(); public GameSettings Settings = Json.Parse<GameSettings>(Files.Read("settings.default.json"), "s"); public SceneConfig Scene = SceneConfig.Load(Files.Read("scenes/farm.json"), "farm");
    public OpenField Nav; public MemoryStore Store = new(); public FarmSimulation Sim; public List<IGameEvent> Log = new();
    public World(Action<GameSettings>? edit = null)
    {
        edit?.Invoke(Settings); Nav = new(Scene.World); Bus.OnHandlerError = (e, _) => throw new Exception("handler failed", e);
        Sim = new(Bus, Scene, Nav, Store, new(PaletteCatalog.Load(Files.Read("palettes.json"))), BehaviorCatalog.Load(Files.Read("behaviors.json")), Settings, 42);
        Bus.Subscribe<OstrichSpawned>(Log.Add); Bus.Subscribe<BehaviorChanged>(Log.Add); Bus.Subscribe<SpawnDeferred>(Log.Add); Bus.Subscribe<NavigationRecovered>(Log.Add); Bus.Subscribe<OstrichRemoved>(Log.Add);
    }
    public void Chat(string id, string? name = null, string? msg = null) => Bus.Post(new ViewerChatted(msg ?? Guid.NewGuid().ToString(), new(id, name ?? "Name" + id), "hi", EventOrigin.Simulated));
    public void Run(double s, float dt = 1 / 30f) { for (double t = 0; t < s; t += dt) Sim.Tick(dt); }
    public int Count(string behavior) => Log.OfType<BehaviorChanged>().Count(b => b.BehaviorId == behavior);
}

public class ConfigurationTests
{
    public void Shipped_files_are_valid() { PaletteCatalog.Load(Files.Read("palettes.json")); BehaviorCatalog.Load(Files.Read("behaviors.json")); PropCatalog.Load(Files.Read("props.json")); SceneConfig.Load(Files.Read("scenes/farm.json"), "farm"); }
    public void Shipped_settings_need_no_correction() => Check.Equal(0, Json.Parse<GameSettings>(Files.Read("settings.default.json"), "s").Normalize().Count, "corrections");
    public void Every_scene_object_has_a_known_type()
    {
        var types = PropCatalog.Load(Files.Read("props.json")).Types; var s = SceneConfig.Load(Files.Read("scenes/farm.json"), "farm");
        foreach (var t in s.AllProps().Select(p => p.Type).Concat(s.Scatter.Select(x => x.Type))) Check.True(types.ContainsKey(t), $"type '{t}' is not in props.json");
    }
    public void Every_poi_behavior_has_places_in_the_farm() { var s = SceneConfig.Load(Files.Read("scenes/farm.json"), "farm"); foreach (var b in BehaviorCatalog.Load(Files.Read("behaviors.json")).Behaviors.Where(b => b.Poi != null)) Check.True(s.Pois.Any(p => p.Type == b.Poi), $"no '{b.Poi}'"); }
    public void Misspelled_key_is_rejected() => Check.True(Check.Throws<ConfigException>(() => BehaviorCatalog.Load("""{"behaviors":[{"id":"x","wieght":1}]}"""), "typo").Message.Contains("wieght"), "message names the key");
    public void Unknown_trait_is_rejected() => Check.Throws<ConfigException>(() => BehaviorCatalog.Load("""{"behaviors":[{"id":"x","traits":{"charm":1}}]}"""), "trait");
    public void Reversed_range_is_rejected() => Check.Throws<ConfigException>(() => BehaviorCatalog.Load("""{"behaviors":[{"id":"x","duration":[5,1]}]}"""), "range");
    public void Bad_colour_is_rejected() => Check.Throws<ConfigException>(() => PaletteCatalog.Load("""{"palettes":[{"id":"x","feather":"red"}]}"""), "colour");
    public void Broken_json_is_reported_with_its_file() => Check.True(Check.Throws<ConfigException>(() => SceneConfig.Load("{", "scenes/x.json"), "json").Message.StartsWith("scenes/x.json"), "file name");
    public void Out_of_range_settings_are_corrected() { var s = new GameSettings(); s.Broadcast.Width = 99999; s.Performance.RenderScale = float.NaN; Check.Equal(2, s.Normalize().Count, "corrections"); Check.Equal(3840, s.Broadcast.Width, "width"); }
    public void Duplicate_object_id_is_rejected() => Check.Throws<ConfigException>(() => SceneConfig.Load(Files.Read("scenes/farm.json").Replace("\"id\": \"crate.2\"", "\"id\": \"crate.1\""), "farm"), "duplicate");
}

public class EventTests
{
    public void Posted_events_wait_for_drain() { var b = new EventBus(); int n = 0; b.Subscribe<OstrichRemoved>(_ => n++); b.Post(new OstrichRemoved("a")); Check.Equal(0, n, "before"); b.Drain(); Check.Equal(1, n, "after"); }
    public void Drain_is_bounded() { var b = new EventBus(); for (int i = 0; i < 500; i++) b.Post(new OstrichRemoved("a")); Check.Equal(200, b.Drain(), "delivered"); Check.Equal(300, b.PendingCount, "left"); }
    public void One_failing_handler_does_not_stop_others() { int n = 0, errors = 0; var b = new EventBus { OnHandlerError = (_, _) => errors++ }; b.Subscribe<OstrichRemoved>(_ => throw new Exception()); b.Subscribe<OstrichRemoved>(_ => n++); b.Publish(new OstrichRemoved("a")); Check.True(n == 1 && errors == 1, "isolation"); }
    public void Unsubscribe_works() { int n = 0; var b = new EventBus(); b.Subscribe<OstrichRemoved>(_ => n++).Dispose(); b.Publish(new OstrichRemoved("a")); Check.Equal(0, n, "calls"); }
    public void Posting_from_many_threads_loses_nothing() { int n = 0; var b = new EventBus(); b.Subscribe<OstrichRemoved>(_ => n++); Parallel.For(0, 5000, _ => b.Post(new OstrichRemoved("a"))); while (b.PendingCount > 0) b.Drain(); Check.Equal(5000, n, "events"); }
    public void Deduplicator_forgets_only_old_ids() { var d = new EventDeduplicator(3); Check.True(d.Accept("1") && !d.Accept("1") && d.Accept("2") && d.Accept("3") && d.Accept("4") && !d.Accept("4") && d.Accept("1"), "sequence"); }
}

public class ViewerTests
{
    public void Same_viewer_never_gets_two_ostriches() { var w = new World(); for (int i = 0; i < 30; i++) w.Chat("7"); w.Run(1); w.Chat("7"); w.Run(1); Check.Equal(1, w.Sim.Flock.Count, "flock"); }
    public void Renamed_viewer_keeps_the_ostrich() { var w = new World(); w.Chat("7", "Old"); w.Run(1); var o = w.Sim.Get("7"); w.Chat("7", "New"); w.Run(1); Check.True(w.Sim.Get("7") == o && o!.Profile.DisplayName == "New", "rename"); }
    public void Duplicate_message_is_ignored() { var w = new World(); w.Chat("1", msg: "m"); w.Chat("2", msg: "m"); w.Run(1); Check.Equal(1, w.Sim.Flock.Count, "flock"); }
    public void Characteristics_are_stable_and_varied()
    {
        var f = new ProfileFactory(PaletteCatalog.Load(Files.Read("palettes.json"))); var t = DateTimeOffset.UtcNow;
        Check.Equal(f.Create("5", "a", t).Appearance, f.Create("5", "b", t).Appearance, "same id");
        var many = Enumerable.Range(0, 400).Select(i => f.Create($"{i}", "x", t)).ToList(); Check.Equal(9, many.Select(p => p.Appearance.PaletteId).Distinct().Count(), "palettes used"); Check.True(many.Select(p => p.Appearance.Feather).Distinct().Count() > 300, "individual shades");
    }
    public void Full_farm_replaces_the_least_active()
    {
        var w = new World(s => s.Population.MaxActive = 5); for (int i = 0; i < 5; i++) w.Chat($"{i}"); w.Run(50); for (int i = 1; i < 5; i++) w.Chat($"{i}"); w.Run(30); w.Chat("new"); w.Run(0.1);
        Check.True(w.Sim.WaitingCount == 1 && w.Sim.Flock.Count == 5, "waits first"); w.Run(40); Check.True(w.Sim.Get("new") != null && w.Sim.Get("0") == null && w.Sim.Flock.Count == 5, "viewer 0 replaced");
    }
    public void Queue_policy_evicts_nobody() { var w = new World(s => { s.Population.MaxActive = 3; s.Population.WhenFull = PopulationPolicy.Queue; }); for (int i = 0; i < 6; i++) w.Chat($"{i}"); w.Run(200); Check.True(w.Sim.Flock.Count == 3 && w.Sim.WaitingCount == 3 && w.Sim.Get("0") != null, "queue"); }
    public void Limit_is_never_exceeded() { var w = new World(s => s.Population.MaxActive = 10); int max = 0; for (int i = 0; i < 300; i++) { w.Chat($"{i}"); w.Run(1); max = Math.Max(max, w.Sim.Flock.Count); } Check.Equal(10, max, "largest flock"); }
    public void Inactive_viewers_go_home_and_can_return() { var w = new World(s => s.Population.InactiveMinutes = 1); w.Chat("1"); w.Run(130); Check.Equal(0, w.Sim.Flock.Count, "left"); w.Chat("1"); w.Run(1); Check.Equal(1, w.Sim.Get("1")!.Profile.Stats.Visits, "still one visit this session"); }
    public void Chatting_while_leaving_cancels_the_departure() { var w = new World(); w.Chat("1"); w.Run(20); w.Sim.SendHome("1", "x"); w.Run(1); w.Chat("1"); w.Run(60); Check.True(w.Sim.Get("1") is { Leaving: false }, "stays"); }
}

public class BehaviorTests
{
    private static World One() { var w = new World(); w.Chat("1"); w.Run(25); return w; }
    private static bool Ask(World w, string b, BehaviorPriority p, float? d = null) => w.Sim.RequestBehavior("1", new BehaviorRequest(b, p, "test", null, d));
    private static string Now(World w) => w.Sim.Get("1")!.Behavior.Current?.Definition.Id ?? "none";

    public void Higher_priority_interrupts_lower_is_refused() { var w = One(); Check.True(Ask(w, "dance", BehaviorPriority.MajorEvent), "event"); Check.True(!Ask(w, "eat", BehaviorPriority.ViewerCommand), "command refused"); Check.Equal("dance", Now(w), "still dancing"); Check.True(Ask(w, "rest", BehaviorPriority.Administrative), "admin"); Check.Equal("rest", Now(w), "admin wins"); }
    public void Newer_command_replaces_older() { var w = One(); w.Sim.Get("1")!.Behavior.Clear(w.Sim.Get("1")!.Body, w.Sim); Ask(w, "dance", BehaviorPriority.ViewerCommand); Check.True(Ask(w, "peck", BehaviorPriority.ViewerCommand) && Now(w) == "peck", "replaced"); }
    public void Lurking_resumes_after_an_event() { var w = One(); Ask(w, "lurk", BehaviorPriority.Lurking); w.Run(20); Check.Equal("lurk", Now(w), "lurking"); Ask(w, "dance", BehaviorPriority.MajorEvent, 3); w.Run(1); Check.Equal("dance", Now(w), "event"); w.Run(8); Check.Equal("lurk", Now(w), "resumed"); }
    public void Lurking_ignores_autonomous_reactions() { var w = One(); Ask(w, "lurk", BehaviorPriority.Lurking); Check.True(!Ask(w, "flee", BehaviorPriority.Environmental), "flee refused"); }
    public void Hungry_ostriches_prefer_food()
    {
        var c = BehaviorCatalog.Load(Files.Read("behaviors.json")); var t = ValueSet<Trait>.FromMap(null); int Eat(float h) { var n = ValueSet<Need>.FromMap(null, 0.3f); n[Need.Hunger] = h; var r = new Rng(1); return Enumerable.Range(0, 5000).Count(_ => BehaviorSelector.Pick(c, t, n, false, _ => true, null, r).Id == "eat"); }
        int full = Eat(0), hungry = Eat(1); Check.Info = $"{full / 50.0:0.0}% when full, {hungry / 50.0:0.0}% when hungry"; Check.True(hungry > full * 8 && hungry > 500, Check.Info);
    }
    public void Personality_changes_the_odds()
    {
        var c = BehaviorCatalog.Load(Files.Read("behaviors.json")); var n = ValueSet<Need>.FromMap(null); var calm = ValueSet<Trait>.FromMap(null); var wild = ValueSet<Trait>.FromMap(null); calm[Trait.Destructiveness] = 0; wild[Trait.Destructiveness] = 1;
        Check.True(BehaviorSelector.Score(c["kick"], wild, n, false) > 10 * BehaviorSelector.Score(c["kick"], calm, n, false), "destructive birds kick more");
    }
    public void Unreachable_target_does_not_freeze_the_ostrich() { var w = One(); w.Nav.Unreachable = _ => true; w.Run(60); int before = w.Log.OfType<BehaviorChanged>().Count(); w.Run(60); Check.True(w.Log.OfType<BehaviorChanged>().Count() > before + 5, "keeps choosing"); }
    public void Stuck_ostrich_recovers() { var w = One(); Ask(w, "run", BehaviorPriority.Administrative); var at = w.Sim.Get("1")!.Body.Position; w.Nav.Clamp = p => Vector3.Distance(p, at) < 1.0f ? at : p; w.Run(20); w.Nav.Clamp = null; Check.True(w.Log.OfType<NavigationRecovered>().Any(), "recovery reported"); w.Run(30); Check.True(Vector3.Distance(at, w.Sim.Get("1")!.Body.Position) > 0.5f, "moved on"); }
    public void One_ostrich_per_feeding_place() { var s = new SpotRegistry([new PoiConfig { Id = "f", Type = "feed", LookAt = [0, 0], Slots = [[1, 0], [2, 0]] }]); Check.True(s.TryReserve("feed", "a", default, out var p, out _) && s.TryReserve("feed", "b", default, out var q, out _) && p != q && !s.TryReserve("feed", "c", default, out _, out _), "exclusive"); s.Release("a"); Check.True(s.TryReserve("feed", "c", default, out _, out _), "released"); }
}

public class SimulationTests
{
    public void Fifty_ostriches_for_one_hour()
    {
        var w = new World(); for (int i = 0; i < 50; i++) w.Chat($"{i}"); w.Run(60); w.Log.Clear();
        var sw = Stopwatch.StartNew(); double pairs = 0, close = 0; int samples = 0; var last = w.Sim.Flock.ToDictionary(o => o.Id, o => o.Body.Position); float jump = 0;
        for (int i = 0; i < 3600 * 30; i++)
        {
            w.Sim.Tick(1 / 30f);
            foreach (var o in w.Sim.Flock) { jump = Math.Max(jump, Vector3.Distance(o.Body.Position, last[o.Id])); last[o.Id] = o.Body.Position; }
            if (i % 900 == 0) { samples++; var f = w.Sim.Flock; for (int a = 0; a < f.Count; a++) for (int b = 0; b < a; b++) { pairs++; if (Vector3.Distance(f[a].Body.Position, f[b].Body.Position) < 0.45f) close++; } }
        }
        double ms = sw.Elapsed.TotalMilliseconds / (3600 * 30); var kinds = w.Log.OfType<BehaviorChanged>().GroupBy(b => b.BehaviorId).ToDictionary(g => g.Key, g => g.Count());
        Check.Equal(50, w.Sim.Flock.Count, "flock"); Check.True(kinds.Count >= 22, $"only {kinds.Count} kinds of behavior"); Check.True(jump < 0.6f, $"jumped {jump} m in one step"); Check.True(close / pairs < 0.01, $"overlap {close / pairs:P1}");
        Check.True(w.Sim.Flock.All(o => o.Needs[Need.Hunger] < 1 || o.Profile.Stats.Meals > 0), "somebody starved"); Check.True(kinds.Values.Max() < kinds.Values.Sum() * 0.35, "one behavior dominates");
        var starts = w.Log.OfType<BehaviorChanged>().ToList(); Check.True(starts.Count > 5000, "too few decisions");
        Check.Info = $"{ms:0.000} ms per tick, {starts.Count} behaviors of {kinds.Count} kinds, overlap {close / pairs:P2}, busiest: {string.Join(", ", kinds.OrderByDescending(k => k.Value).Take(5).Select(k => $"{k.Key} {100 * k.Value / starts.Count}%"))}";
    }
    public void Decisions_are_staggered() { var w = new World(); for (int i = 0; i < 50; i++) w.Chat($"{i}"); w.Run(60); w.Log.Clear(); int max = 0; for (int i = 0; i < 3000; i++) { int b = w.Log.Count; w.Sim.Tick(1 / 30f); max = Math.Max(max, w.Log.Count - b); } Check.Info = $"at most {max} of 50 changed behavior in one tick"; Check.True(max <= 8, Check.Info); }
    public void A_long_stall_does_not_break_anything() { var w = new World(); w.Chat("1"); w.Run(10); var p = w.Sim.Get("1")!.Body.Position; w.Sim.Tick(30); Check.True(Vector3.Distance(p, w.Sim.Get("1")!.Body.Position) < 1.5f, "no leap"); }
    public void Scales_to_200() { var w = new World(s => s.Population.MaxActive = 200); for (int i = 0; i < 200; i++) w.Chat($"{i}"); w.Run(60); var sw = Stopwatch.StartNew(); w.Run(60); double ms = sw.Elapsed.TotalMilliseconds / 1800; Check.Info = $"{ms:0.000} ms per tick"; Check.True(ms < 4, Check.Info); }
}

public class PersistenceTests
{
    private readonly string _dir = Directory.CreateTempSubdirectory("ostrich-test").FullName; private string File1 => Path.Combine(_dir, "farm.db");
    private static OstrichProfile New(string id, string name = "Bob") => new ProfileFactory(PaletteCatalog.Load(Files.Read("palettes.json"))).Create(id, name, DateTimeOffset.UtcNow);

    public void Profile_survives_restart()
    {
        var p = New("1", "Zoë 🦩 '); DROP TABLE viewers;--"); p.Stats.Dances = 3; p.Stats.DistanceMeters = 12.5; using (var db = new Database(File1)) db.MarkDirty(p);
        using var again = new Database(File1); var q = again.Find("1")!; Check.Equal(p.DisplayName, q.DisplayName, "name"); Check.Equal(p.Appearance, q.Appearance, "appearance"); Check.Equal(p.FirstSeen, q.FirstSeen, "first seen"); Check.True(q.Stats.Dances == 3 && q.Stats.DistanceMeters == 12.5, "stats");
        foreach (var t in ValueSet<Trait>.All) Check.Equal(p.Personality[t], q.Personality[t], t.ToString());
    }
    public void Settings_and_camera_presets_survive_restart() { using (var db = new Database(File1)) { db.SetSetting("app", "{\"a\":1}"); db.SaveCameraPreset("farm", new() { Name = "Mine", Fov = 33 }); db.SaveCameraPreset("farm", new() { Name = "Mine", Fov = 44 }); } using var d = new Database(File1); Check.Equal("{\"a\":1}", d.GetSetting("app"), "setting"); var c = d.CameraPresets("farm"); Check.True(c.Count == 1 && c[0].Fov == 44, "preset"); d.DeleteCameraPreset("farm", "Mine"); d.Flush(); Check.Equal(0, d.CameraPresets("farm").Count, "deleted"); }
    public void Failed_transaction_leaves_nothing_behind() { using var c = new SqliteConnection(Path.Combine(_dir, "t.db")); c.Script("CREATE TABLE t(x)"); Check.Throws<InvalidOperationException>(() => c.Transaction(() => { c.Execute("INSERT INTO t VALUES (1)"); throw new InvalidOperationException(); }), "tx"); Check.Equal(0L, c.Query("SELECT count(*) FROM t", r => r.Long(0))[0], "rows"); }
    public void Damaged_database_is_restored_from_backup()
    {
        using (var db = new Database(File1)) { db.MarkDirty(New("1")); db.SaveAsync(); db.BackupAsync("test"); db.Flush(); }
        File.WriteAllText(File1, new string('x', 9000)); using var again = new Database(File1);
        Check.True(again.Find("1") != null && again.RecoveryNote != null, "restored"); Check.Equal(1, Directory.GetFiles(_dir, "*.damaged-*").Length, "damaged file kept");
    }
    public void Damaged_database_without_backup_starts_fresh() { File.WriteAllText(File1, new string('x', 9000)); using var db = new Database(File1); Check.True(db.ViewerCount() == 0 && db.RecoveryNote != null, "fresh"); }
    public void Newer_schema_is_refused_not_damaged() { using (var c = new SqliteConnection(File1)) c.Script("PRAGMA user_version=999"); Check.Throws<InvalidOperationException>(() => new Database(File1).Dispose(), "newer"); using var d = new SqliteConnection(File1); Check.Equal(999L, d.Query("PRAGMA user_version", r => r.Long(0))[0], "untouched"); }
    public void Old_backups_are_rotated_out() { using var db = new Database(File1) { BackupsToKeep = 3 }; for (int i = 0; i < 6; i++) { db.BackupAsync("t"); db.Flush(); Thread.Sleep(15); } Check.Equal(3, db.Backups().Count(), "backups"); }
    public void Saving_a_thousand_viewers_is_quick() { using var db = new Database(File1); for (int i = 0; i < 1000; i++) db.MarkDirty(New($"{i}")); var sw = Stopwatch.StartNew(); db.SaveAsync(); double main = sw.Elapsed.TotalMilliseconds; db.Flush(); Check.Info = $"simulation thread {main:0} ms, background {sw.ElapsedMilliseconds} ms"; Check.Equal(1000, db.ViewerCount(), "rows"); }
    public void Statistics_accumulate_across_sessions()
    {
        for (int session = 1; session <= 2; session++)
        {
            using var db = new Database(File1); var bus = new EventBus(); var scene = SceneConfig.Load(Files.Read("scenes/farm.json"), "farm"); var sim = new FarmSimulation(bus, scene, new OpenField(scene.World), db, new(PaletteCatalog.Load(Files.Read("palettes.json"))), BehaviorCatalog.Load(Files.Read("behaviors.json")), new(), 1);
            bus.Post(new ViewerChatted("m" + session, new("1", "Bob"), "hi", EventOrigin.Simulated)); for (int i = 0; i < 900; i++) sim.Tick(1 / 30f); Check.Equal(session, sim.Get("1")!.Profile.Stats.Visits, "visits"); Check.True(Math.Abs(sim.Get("1")!.Profile.Stats.ActiveSeconds - 30 * session) < 1, "time");
        }
    }
}
