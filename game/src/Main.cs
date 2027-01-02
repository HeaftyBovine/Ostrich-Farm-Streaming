using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Persistence;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Core.Twitch;
using OstrichFarm.Game.Admin;
using OstrichFarm.Game.Ostriches;
using OstrichFarm.Game.Systems;
using OstrichFarm.Game.World;

namespace OstrichFarm.Game;

/// <summary>Everything a page or tool may need. Created once by Main.</summary>
public sealed record Services(EventBus Bus, Database Database, SettingsService Settings, BehaviorCatalog Behaviors, ProfileFactory Profiles, FarmSimulation Simulation,
    FarmScene Scene, CameraRig Camera, BroadcastOutput Output, FlockView Flock, SimulatedAudience Audience, NavigationDebugView NavDebug, AssetLibrary Assets, CosmeticsService Cosmetics, NameplateService Nameplates, CelebrationDirector Celebrations, CameraCues Cues, WorldDirector Worlds, RewardBook Rewards, TextBook Texts, TwitchConnection Twitch, Abductions Abductions, LurkCommand Lurk, VehicleYard Yard, AlertHost Alerts, SignBoard Signs, CameraHotkeys Hotkeys, FarmSources Sources, TrayIcon Tray, StreamWatch Live, StreamSession Session, RoofDirector Roof, RewardActions Actions, ChatBubbles Chat, BubbleLayer Bubbles, LookRewards Looks, EntrySounds Entries, OwnRedeems Own, SocialLife Social, OverlayFarm Low) { public Diagnostics Diagnostics { get; } = new(); }

/// <summary>Composition root: the only place that knows every subsystem. Subsystems talk through the event bus.</summary>
public sealed partial class Main : Node
{
    private Services? _s; private Base? _base; private Node? _farm; private AdminPanel? _admin; private WelcomeScreen? _welcome; private readonly List<Action> _forget = new();
    private double _autosave, _simMs, _syncIn, _look; private bool _backedUp, _opening, _quitAfter; private string? _cue;

    public double SimulationMs => _simMs;
    public AdminPanel? Admin => _admin;
    public WelcomeScreen? Welcome => _welcome;
    /// <summary>The parts of the open farm, or null on the welcome screen.</summary>
    public Services? Farm => _s;
    public static Main? Instance { get; private set; } public WordFile Words { get; private set; } = null!; public OstrichFarm.Core.App.UpdateCheck Updates { get; private set; } = null!;
    /// <summary>Starts the downloaded installer and makes room for it. Returns what went wrong.</summary>
    public string? Install(string setup) { try { using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(setup) { UseShellExecute = true }); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { return $"The installer did not start. {e.Message}"; } Shutdown(0); return null; }
    public void Drive(bool on) => _admin?.Drive(on);

    public override void _Ready()
    {
        if (Args.Value("pose-sheet") is { } sheet) { var p = new PoseSheet(); AddChild(p); _ = p.Run(sheet); return; }
        if (Args.Value("world-sheet") is { } looks) { var w = new WorldSheet(); AddChild(w); _ = w.Run(looks, WorldCatalog.Load(ReadConfig("worlds.json")), SceneConfig.Load(ReadConfig("scenes/farm.json"), "scenes/farm.json"), new AssetLibrary(PropCatalog.Load(ReadConfig("props.json"))), ReadConfig("settings.default.json")); return; }
        if (Args.Value("nameplate-sheet") is { } tags) { var n = new NameplateSheet(); AddChild(n); _ = n.Run(tags, NameplateCatalog.Load(ReadConfig("nameplates.json"))); return; }
        if (Args.Value("cosmetic-sheet") is { } wear) { var c = new CosmeticSheet(); AddChild(c); _ = c.Run(wear, CosmeticCatalog.Load(ReadConfig("cosmetics.json")), new AssetLibrary(PropCatalog.Load(ReadConfig("props.json")))); return; }
        Instance = this; try { Release.Load(ReadConfig("release.json")); Start(); }
        catch (Exception e)
        {
            GameLog.Error("Startup", e.ToString());
            var text = new Label { Text = $"Ostrich Farm could not start.\n\n{e.Message}\n\nDetails are in the log folder:\n{ProjectSettings.GlobalizePath("user://logs")}", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            text.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.Minsize, 40); AddChild(text);
            if (Args.Has("smoke-test")) GetTree().Quit(2);
        }
    }

    /// <summary>For tests: another Twitch on this computer, never anywhere else.</summary>
    private static TwitchEndpoints? StandIn() => int.TryParse(Args.Value("twitch-stand-in"), out int port) ? new($"http://127.0.0.1:{port}/id", $"http://127.0.0.1:{port}/api", $"ws://127.0.0.1:{port}/ws") : null;

    /// <summary>A saved list that cannot be read must not keep the app from starting.</summary>
    private static void Restore(Database db, string key, Action<string> read) { if (db.GetSetting(key) is not { } json) return; try { read(json); } catch (ConfigException e) { GameLog.Warn("Settings", $"The saved {key} could not be read, so the original ones are used. {e.Message}"); } }

    private static string ReadConfig(string name)
    {
        using var f = Godot.FileAccess.Open($"res://config/{name}", Godot.FileAccess.ModeFlags.Read) ?? throw new ConfigException($"config/{name} could not be opened");
        return f.GetAsText();
    }

    /// <summary>What the welcome screen needs, and what outlives a farm: saved data, the Twitch account and the addresses for OBS.</summary>
    private sealed record Base(EventBus Bus, Database Database, SettingsService Settings, BehaviorCatalog Behaviors, WorldCatalog Worlds, CosmeticCatalog Cosmetics, NameplateCatalog Plates, RewardBook Rewards, TextBook Texts, AlertBook Alerts, TwitchConnection Twitch, StreamWatch Live, PageServer Pages, TrayIcon Tray, OwnRedeems Own);

    private void Start()
    {
        Diagnostics.Step("Engine"); GetWindow().Title = "Ostrich Farm Control"; GetWindow().MinSize = new Vector2I(1080, 480); GetViewport().Disable3D = true; bool test = Args.Has("smoke-test");
        string dbPath = Args.Value("database") ?? Path.Combine(OS.GetUserDataDir(), "ostrich-farm.db"); if (!test && TrayIcon.AlreadyRunning(dbPath)) { GetTree().Quit(); return; }
        var behaviors = BehaviorCatalog.Load(ReadConfig("behaviors.json")); var worlds = WorldCatalog.Load(ReadConfig("worlds.json")); var items = CosmeticCatalog.Load(ReadConfig("cosmetics.json")); var plates = NameplateCatalog.Load(ReadConfig("nameplates.json")); var actions = RewardFile.Load(ReadConfig("rewards.json"));
        if (items.Rewards.Select(r => r.Id).Concat(plates.Rewards.Select(r => r.Id)).Concat(actions.Select(r => r.Id)).GroupBy(x => x).FirstOrDefault(g => g.Count() > 1) is { } twice) throw new ConfigException($"the reward id '{twice.Key}' is used more than once in cosmetics.json, nameplates.json and rewards.json");

        Diagnostics.Step("Configuration"); var db = new Database(dbPath, m => GameLog.Info("Database", m)); if (db.RecoveryNote != null) GameLog.Warn("Database", db.RecoveryNote);
        var settings = new SettingsService(db, ReadConfig("settings.default.json")); db.BackupsToKeep = settings.Current.Storage.BackupsToKeep; settings.Changed += () => db.BackupsToKeep = settings.Current.Storage.BackupsToKeep; Fonts.Use(settings.Current.Fonts); settings.Changed += () => Fonts.Use(settings.Current.Fonts);
        Words = new WordFile(db, Path.GetDirectoryName(Path.GetFullPath(dbPath))!, ReadConfig("blocked-words.txt")); var rewards = RewardBook.From(items, plates, behaviors, actions); bool had = db.GetSetting("rewards") != null; Restore(db, "rewards", rewards.Read); rewards.Changed += json => db.SetSetting("rewards", json);
        // Rewards that are new in this version join a list saved by an older one, once.
        string[] known = had ? RewardBook.BeforeActions : []; Restore(db, "rewards_known", j => known = OstrichFarm.Core.Config.Json.Parse<string[]>(j, "known rewards")); var now = rewards.Offer(known); if (now.Length != known.Length) db.SetSetting("rewards_known", System.Text.Json.JsonSerializer.Serialize(now));
        var texts = new TextBook(worlds.AllTexts()); Restore(db, "texts", texts.Read); texts.Changed += json => db.SetSetting("texts", json); var book = new AlertBook(); Restore(db, "alerts", book.Read); book.Changed += json => db.SetSetting("alerts", json);

        Diagnostics.Step("Database"); var bus = new EventBus { OnHandlerError = (e, ev) => GameLog.Error("Events", $"{ev.GetType().Name}: {e}") };
        var twitch = new TwitchConnection(bus, () => settings.Current.Twitch, rewards, WindowsVault.ForThisComputer(OS.GetUserDataDir()), m => GameLog.Info("Twitch", m), StandIn()); rewards.Changed += _ => _syncIn = 1.5; bus.Subscribe<RewardLinked>(e => { if (rewards.Get(e.RewardId) is { } r) rewards.Save(r with { TwitchId = e.TwitchId }); });
        var live = new StreamWatch(bus, twitch.AskLive, () => !test && settings.Current.Twitch.ClientId.Trim() != "" && twitch.Login.HasToken, () => settings.Current.Session.CheckMinutes);
        var own = new OwnRedeems(bus); Restore(db, "own_redeems", own.Read); own.Changed += json => db.SetSetting("own_redeems", json);
        var pages = new PageServer(settings, AlertHost.Asset); var tray = new TrayIcon(); AddChild(tray); tray.Setup(settings, () => Shutdown(0));
        _base = new Base(bus, db, settings, behaviors, worlds, items, plates, rewards, texts, book, twitch, live, pages, tray, own);
        live.WentLive += i => _s?.Session.WentLive(i); live.Ended += () => { if (_s != null && settings.Current.Session.CloseWhenOffline) CloseFarm("Your stream has ended. Everyone went home."); };
        twitch.SignedIn += a => bus.Post(new AccountKnown(a.Login)); bus.Subscribe<AccountKnown>(e => { if (!settings.Current.Twitch.OwnListed.Equals(e.Login, StringComparison.OrdinalIgnoreCase)) settings.Change(s => s.Twitch.ListOwn(e.Login)); });
        Updates = new OstrichFarm.Core.App.UpdateCheck(OstrichFarm.Core.App.AppVersion.Parse(Release.Version) ?? throw new ConfigException("the version in project.godot cannot be read"), Release.Info.Repository, Path.Combine(OS.GetUserDataDir(), "updates"), () => !test && settings.Current.Updates.Check, () => settings.Current.Updates.Skip, m => GameLog.Info("Updates", m), null, int.TryParse(Args.Value("update-stand-in"), out int near) ? $"http://127.0.0.1:{near}" : null);
        // The welcome screen only draws when something on it changes.
        Ui.Use(settings.Current.Look.Theme, settings.Current.Look.Accent); _welcome = new WelcomeScreen(); AddChild(_welcome); _welcome.Setup(settings, twitch, live, Updates, OpenFarm); Rest(true); Diagnostics.Step("Welcome screen");
        GameLog.Info("Startup", $"Ostrich Farm {ProjectSettings.GetSetting("application/config/version")} on Godot {Engine.GetVersionInfo()["string"]}, {RenderingServer.GetVideoAdapterName()}");
        if (test) { var t = new SmokeTest(); AddChild(t); t.Setup(this, Args.Value("smoke-test")); }
    }

    private static void Rest(bool on) { OS.LowProcessorUsageMode = on; OS.LowProcessorUsageModeSleepUsec = on ? 40000 : 6900; if (on) Engine.MaxFps = 25; }

    // ---- Opening and closing the farm --------------------------------------------------------------

    /// <summary>Loads everything else. Between the steps the welcome screen says what is going on.</summary>
    public async void OpenFarm()
    {
        if (_opening || _s != null || _base is not { } k) return; _opening = true; Rest(false); Diagnostics.Begin();
        try
        {
            var (bus, db, settings, rewards) = (k.Bus, k.Database, k.Settings, k.Rewards); async System.Threading.Tasks.Task Say(string text) { _welcome!.Busy(text); for (int i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            _forget.Clear(); _forget.AddRange([settings.Scope(), rewards.Scope(), k.Texts.Scope(), k.Alerts.Scope(), k.Own.Scope(), k.Pages.Scope(), Fonts.Scope(), GameLog.Scope(), Ui.Scope(), bus.Scope().Dispose]);
            if (settings.Current.Worlds.Start is { Length: > 0 } first && k.Worlds.Get(first) != null) settings.Change(s => s.Worlds.Current = first);
            await Say("Building the world"); var root = _farm = new Node { Name = "Farm" }; AddChild(root);
            var palettes = PaletteCatalog.Load(ReadConfig("palettes.json")); var props = PropCatalog.Load(ReadConfig("props.json")); var config = SceneConfig.Load(ReadConfig("scenes/farm.json"), "scenes/farm.json"); Diagnostics.Step("Scene file");
            var output = new BroadcastOutput(); root.AddChild(output); output.Setup(settings); output.Stage.OwnWorld3D = true; var assets = new AssetLibrary(props);
            var scene = new FarmScene(); output.Stage.AddChild(scene); scene.Setup(config, assets, settings, k.Worlds.Get(settings.Current.Worlds.Current) ?? k.Worlds.Get("farm")!);
            var camera = new CameraRig(); output.Stage.AddChild(camera); camera.Setup(db, settings, config); Diagnostics.Step("World");

            await Say("Waking the ostriches"); var profiles = new ProfileFactory(palettes);
            var sim = new FarmSimulation(bus, config, scene.Navigation, db, profiles, k.Behaviors, settings.Current, (ulong)DateTime.Now.Ticks);
            var cosmetics = new CosmeticsService(bus, sim, db, db, k.Cosmetics, (ulong)DateTime.Now.Ticks + 1, rewards); var nameplates = new NameplateService(bus, sim, db, db, db, k.Plates, settings.Current, rewards);
            var shows = new CelebrationDirector(bus, sim, settings.Current); var roof = new RoofDirector(bus, sim, shows, settings.Current); var cues = new CameraCues(bus, sim, shows, nameplates, settings.Current, roof); camera.TakenOver += cues.Dismiss;
            var flock = new FlockView(); output.Stage.AddChild(flock); flock.Setup(sim, bus, settings, camera.Camera, assets, k.Cosmetics, nameplates); var debug = new NavigationDebugView(); output.Stage.AddChild(debug); debug.Setup(scene.Navigation, sim);
            var audience = new SimulatedAudience(); root.AddChild(audience); audience.Setup(bus); var director = new WorldDirector(); output.Picture.AddChild(director); director.Setup(k.Worlds, bus, scene, settings, shows);
            var yard = new VehicleYard(); output.Stage.AddChild(yard); yard.Setup(scene, assets, settings, sim, shows); var signs = new SignBoard(); output.Stage.AddChild(signs); signs.Setup(k.Texts, scene, yard);
            var abductions = new Abductions(bus, sim, shows, settings.Current, roof); var ufo = new UfoView(); output.Stage.AddChild(ufo); ufo.Setup(abductions, assets);
            var looks = new LookRewards(bus, sim, db, db, rewards, shows, new(k.Worlds.Worlds.Select(w => new Choosable(w.Id, w.Name)).ToList(), OstrichStyles.All.Select(l => new Choosable(l.Id, l.Name)).ToList(), () => director.Current.Id, () => director.Next != null, director.Choose, profiles)); var actions = new RewardActions(bus, sim, db, rewards, shows, roof); var lurk = new LurkCommand(bus, sim); var chat = new ChatBubbles(bus, sim, shows, settings.Current, roof); var hotkeys = new CameraHotkeys(); root.AddChild(hotkeys); hotkeys.Setup(settings, camera); output.KeyInput += e => hotkeys.Handle(e);
            var session = new StreamSession(bus, sim, () => db.GetSetting("session"), json => db.SetSetting("session", json), since => db.PresentSince(since, settings.Current.Population.MaxActive)); Diagnostics.Step("Ostriches and vehicle");

            var alerts = new AlertHost(); root.AddChild(alerts); alerts.Setup(bus, settings, k.Alerts, sim, db, profiles, flock, assets, k.Cosmetics, id => rewards.Get(id)?.Title, k.Pages);
            _ = new OwnerCommands(bus, sim, db, cosmetics, nameplates, settings.Current, new(OstrichStyles.All.Select(l => new Choosable(l.Id, l.Name)).ToList(), () => camera.Presets().Select(p => p.Preset.Name).ToList(), name => { if (camera.Presets().Select(p => p.Preset).FirstOrDefault(p => p.Name == name) is { } p) camera.Apply(p, true); }, profiles), () => k.Twitch.Account?.UserId,
                name => db.Viewers(name, 50).Where(v => v.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(v => (ViewerRef?)new ViewerRef(v.Id, v.Name)).FirstOrDefault());
            var social = new SocialLife(bus, sim, settings.Current, RelationLevels.Load(ReadConfig("relationships.json")), db);
            var entries = new EntrySounds(bus, sim, nameplates, settings.Current); entries.Play += x => { if (alerts.PlayEntry(x) is { } no) GameLog.Warn("Sounds", no); };
            var sources = new FarmSources(); root.AddChild(sources); var low = new OverlayFarm(); root.AddChild(low); low.Setup(bus, settings, output, scene, new StripFlock(sim, shows, k.Behaviors, profiles, settings.Current, (ulong)DateTime.Now.Ticks + 2), assets, k.Cosmetics, nameplates, chat); output.Overlay = low.Picture; sources.Setup(settings, output, alerts, low);
            var filter = new PictureFilter(); output.Picture.AddChild(filter); output.Picture.MoveChild(filter, 0); filter.Setup(settings, output.Stage); var bubbles = new BubbleLayer(); output.Picture.AddChild(bubbles); bubbles.Setup(bus, flock, camera.Camera, settings, chat);
            var s = new Services(bus, db, settings, k.Behaviors, profiles, sim, scene, camera, output, flock, audience, debug, assets, cosmetics, nameplates, shows, cues, director, rewards, k.Texts, k.Twitch, abductions, lurk, yard, alerts, signs, hotkeys, sources, k.Tray, k.Live, session, roof, actions, chat, bubbles, looks, entries, k.Own, social, low);

            bus.Subscribe<OstrichSpawned>(e => db.AddHistory(e.IsNew ? "first_arrival" : "arrival", e.ViewerId, config.Id, $"{e.DisplayName} arrived")); bus.Subscribe<OstrichLeft>(e => db.AddHistory("departure", e.ViewerId, config.Id, $"{e.DisplayName} left: {e.Reason}"));
            bus.Subscribe<CelebrationOnStage>(e => db.AddHistory("subscription", e.ViewerId, config.Id, $"{e.DisplayName} {(e.Title == "" ? "went on the fence" : e.Title)}")); bus.Subscribe<RaidStarted>(e => db.AddHistory("raid", null, config.Id, $"{e.RaiderName} raided with {e.Viewers} viewers{(e.PlateName == "" ? "" : $" ({e.PlateName})")}"));
            bus.Subscribe<OstrichAbducted>(e => db.AddHistory("abducted", e.ViewerId, config.Id, $"{e.DisplayName} was abducted by a UFO")); bus.Subscribe<RewardResolved>(e => { if (e.Accepted) db.AddHistory("cosmetic", e.Viewer.UserId, config.Id, e.Message); });
            bus.Subscribe<WorldChanged>(e => db.AddHistory("world", null, config.Id, e.Name + (e.Reason == "" ? "" : $" ({e.Reason})"))); bus.Subscribe<FriendshipGrew>(e => db.AddHistory("friendship", e.A, config.Id, $"{e.NameA} and {e.NameB}: {e.Level}")); bus.Subscribe<RoofReached>(e => db.AddHistory("roof", e.ViewerId, config.Id, $"{e.DisplayName} climbed the barn"));
            // The barn is measured once per world.
            void Barn() => sim.Roof = scene.Barn() is { } h ? sim.Measured(h.At) : null; scene.WorldChanged += Barn; Barn(); Diagnostics.Step("Overlays and browser sources");

            await Say("Setting up the controls"); root.AddChild(s.Diagnostics); s.Diagnostics.Setup(s, () => _simMs); var admin = new AdminPanel(); root.AddChild(admin); admin.Setup(s, this); Diagnostics.Step("Control window");
            session.Open(k.Live.Info is { Live: true } live && k.Live.State == LiveState.Live ? live : null); _admin = admin; _cue = null; _autosave = 0; _s = s; _welcome!.Hide(); _welcome.ProcessMode = ProcessModeEnum.Disabled;
            if (session.Returned > 0) GameLog.Info("Session", $"{session.Returned} viewers of this stream came back.");
            if (!Args.Has("smoke-test")) { if (settings.Current.Twitch is { ConnectOnStart: true, ClientId.Length: > 0 } && k.Twitch.Login.HasToken) k.Twitch.Start(); if (settings.Current.Alerts.OpensNow) alerts.OpenWindow(); }
        }
        catch (Exception e)
        {
            GameLog.Error("Startup", e.ToString()); _s = null; Unload(); _welcome!.Done($"The farm could not be opened. {e.Message}", true); Rest(true); if (Args.Has("smoke-test")) { GD.PrintErr(e); GetTree().Quit(2); }
        }
        finally { _opening = false; }
        if (_quitAfter) Shutdown(0);
    }

    /// <summary>Everybody goes home, everything is saved and unloaded, and the welcome screen returns.</summary>
    public void CloseFarm(string why)
    {
        if (_s is not { } s) return; GameLog.Info("Session", why);
        // Unfinished rewards are refunded while there is still somebody to answer.
        s.Actions.Reset(); s.Celebrations.Cancel(); s.Roof.Reset(); s.Lurk.Reset(); s.Abductions.Reset(); s.Chat.Clear(); s.Entries.Clear(); s.Social.Clear(); s.Simulation.Clear(); s.Alerts.Director.Clear();
        s.Diagnostics.Close(); s.Alerts.Shutdown(); s.Camera.SaveCurrent(); s.Settings.Save(); s.Database.SaveAsync(); s.Twitch.Stop(); _s = null; Unload(); _base!.Pages.Rest();
        _welcome!.ProcessMode = ProcessModeEnum.Inherit; _welcome.Show(); _welcome.Done(why, false); _welcome.Swing(); Rest(true); _base.Live.Refresh();
        // The memory of a whole world is worth an extra round.
        GC.Collect(); GC.WaitForPendingFinalizers();
    }

    private void Unload()
    {
        foreach (var f in _forget) f(); _forget.Clear(); _admin = null; GetWindow().Theme = null; if (_farm is not { } farm) return; _farm = null; RemoveChild(farm); farm.QueueFree();
    }

    public override void _Process(double delta)
    {
        if (_base is not { } k) return; k.Live.Tick(delta); Updates.Tick(delta); Words.Tick(delta); if (_syncIn > 0 && (_syncIn -= delta) <= 0) k.Twitch.RequestSync();
        if (_s == null) { if (!_opening) { k.Bus.Drain(); k.Settings.Tick(delta); } return; }
        ulong t = Time.GetTicksUsec(); float dt = (float)delta;
        _s.Simulation.CameraPosition = _s.Camera.Camera.GlobalPosition.ToNumerics(); _s.Simulation.IsNight = _s.Scene.Light.IsNight;
        _s.Simulation.Tick(dt); if (_s == null) return; // the stream may have ended with one of the events
        _s.Celebrations.Tick(); _s.Roof.Tick(); _s.Actions.Tick(); _s.Looks.Tick(); _s.Abductions.Tick(dt); _s.Lurk.Tick(); _s.Chat.Tick(); _s.Social.Tick(); _s.Entries.Tick(); _s.Yard.Tick(dt);
        // Nothing takes the camera away from a hand that is holding an ostrich.
        if (_s.Cues.Tick() is var cue && cue != _cue && !_s.Simulation.Flock.Any(o => o.Carried)) { _cue = cue; _s.Camera.ShowAutomatic(cue, _s.Roof.InPicture && !_s.Celebrations.AnyRunning && _s.Simulation.Roof is { } way ? way.Top.ToGodot() + Vector3.Up * 3.6f : null); }
        bool gate = _s.Cues.AtGate; _s.Flock.Spotlight = gate ? null : _s.Celebrations.OnStage; string? star = gate ? null : _s.Celebrations.OnStage ?? (_s.Roof.InPicture ? _s.Roof.Holder : null); _s.Camera.FocusOn = star != null && _s.Simulation.Get(star) is { } up ? up.Body.Position.ToGodot() : null; _s.Worlds.Tick(delta);
        _simMs = _simMs * 0.95 + (Time.GetTicksUsec() - t) / 1000.0 * 0.05;
        _s.Flock.Sync(dt); _s.Low.Tick(dt);
        _s.Settings.Tick(delta); if ((_look += delta) >= 1) { _look = 0; RememberWindows(); }
        if ((_autosave += delta) >= _s.Settings.Current.Storage.AutosaveSeconds)
        {
            _autosave = 0; _s.Database.SaveAsync();
            // One backup per start of the program, taken once a farm is running normally.
            if (!_backedUp) { _backedUp = true; _s.Database.BackupAsync("session"); }
        }
    }

    /// <summary>Which windows are open is noted while the farm runs, so that closing the farm does not count as closing them.</summary>
    private void RememberWindows()
    {
        if (_s is not { } s) return; bool farm = s.Output.IsOpen, alerts = s.Alerts.Window.Running; var c = s.Settings.Current; if (c.Broadcast.WasOpen == farm && c.Alerts.WasOpen == alerts) return; s.Settings.Change(x => (x.Broadcast.WasOpen, x.Alerts.WasOpen) = (farm, alerts));
    }

    public override void _Notification(int what) { if (what != NotificationWMCloseRequest) return; if (_base?.Settings.Current.Layout.CloseToTray == true && _base.Tray.Hide()) return; Shutdown(0); }

    public void Shutdown(int code)
    {
        if (_opening) { _quitAfter = true; return; }
        // Rewards that have not begun stay open on Twitch and are delivered again next time.
        if (_s != null) { _s.Diagnostics.Close(); _s.Alerts.Shutdown(); _s.Camera.SaveCurrent(); _s = null; }
        if (_base != null) { _base.Live.Dispose(); _base.Twitch.Dispose(); _base.Pages.Dispose(); _base.Settings.Save(); _base.Database.Dispose(); _base = null; }
        GetTree().Quit(code);
    }
}

/// <summary>Command-line options after "--", in the form --name or --name=value.</summary>
public static class Args
{
    private static readonly string[] All = OS.GetCmdlineUserArgs();
    public static bool Has(string n) => All.Any(a => a == "--" + n || a.StartsWith($"--{n}="));
    public static string? Value(string n) => All.FirstOrDefault(a => a.StartsWith($"--{n}="))?[(n.Length + 3)..];
}
