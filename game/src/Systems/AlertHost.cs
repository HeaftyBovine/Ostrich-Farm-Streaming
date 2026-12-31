using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Ostriches;

namespace OstrichFarm.Game.Systems;

/// <summary>Connects the alerts with the events page, the talking head and the events window.</summary>
public sealed partial class AlertHost : Node
{
    public static readonly (string Id, string Name)[] Sounds = [("builtin:chime", "Chime"), ("builtin:pling", "Pling"), ("builtin:fanfare", "Fanfare"), ("builtin:sparkle", "Sparkle"), ("builtin:drum_roll", "Drum roll"), ("builtin:stampede", "Stampede"), ("builtin:ostrich_call", "Ostrich call"), ("builtin:ufo", "UFO"), ("builtin:sad_trombone", "Sad trombone")];
    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
    private readonly ConcurrentQueue<(string Kind, int Id, string Text)> _reports = new(); private readonly Dictionary<string, string> _problems = new();
    private SettingsService _settings = null!; private FarmSimulation _sim = null!; private IProfileStore _store = null!; private ProfileFactory _profiles = null!; private FlockView _flock = null!; private PageServer _pages = null!; private AlertServer? _server, _bound; private volatile string _setup = "", _now = ""; private long _nowSince; private string _sent = "";
    public AlertBook Book { get; private set; } = null!; public AlertDirector Director { get; private set; } = null!; public TalkingHead Head { get; } = new(); public EventsWindow Window { get; private set; } = null!;
    /// <summary>Why the page is not available. Empty when all is well.</summary>
    public string Problem => _pages.Problem;
    public string Address => $"http://localhost:{_server?.Port ?? _settings.Current.Alerts.Port}/";
    public AlertServer? Server => _server;
    public string AddressOf(string view) => Address + (view == AlertServer.Overlays ? "overlays" : view);
    public bool ObsConnected => _server?.Screens.Any(s => s.Obs) == true; public bool WindowConnected => _server?.Screens.Any(s => !s.Obs) == true;
    /// <summary>What the page last reported about an alert, such as a video that may not be shown elsewhere.</summary>
    public string ProblemOf(string alert) => _problems.GetValueOrDefault(alert, "");

    public void Setup(EventBus bus, SettingsService settings, AlertBook book, FarmSimulation sim, IProfileStore store, ProfileFactory profiles, FlockView flock, AssetLibrary assets, Core.Config.CosmeticCatalog cosmetics, Func<string, string?> rewardTitle, PageServer pages)
    {
        (_settings, Book, _sim, _store, _profiles, _flock, _pages) = (settings, book, sim, store, profiles, flock, pages); Name = "Alerts"; AddChild(Head); Head.Setup(assets, cosmetics); Head.Picture += p => _server?.SendPicture(p);
        Director = new AlertDirector(bus, book, () => settings.Current, rewardTitle, System.Environment.TickCount) { HasScreen = () => _server?.Screens.Count > 0 };
        Director.Started += Show; Director.Ended += _ => { _now = ""; _server?.Send("""{"type":"stop"}"""); Head.Hide(); }; Director.Skipped += t => GameLog.Info("Alerts", "Skipped. " + t);
        Window = new EventsWindow(() => Address, m => GameLog.Warn("Alerts", m)); pages.Replaced += Bind; settings.Changed += Apply; book.Changed += _ => ShareFiles(); Apply(); Bind();
    }

    private void Report(string kind, int id, string text) => _reports.Enqueue((kind, id, text));
    /// <summary>Takes over the server that has been running since the start, or its successor on another port.</summary>
    private void Bind()
    {
        if (_bound != null) _bound.Reported -= Report; _server = _bound = _pages.Server; if (_server == null) return; _server.Reported += Report;
        _server.Greeting = () => _now == "" ? [_setup] : [_setup, _now.Replace("\"elapsed\":0", FormattableString.Invariant($"\"elapsed\":{(Time.GetTicksMsec() - (ulong)_nowSince) / 1000.0:0.0}"))]; _server.Send(_setup); ShareFiles();
    }

    private void Apply()
    {
        var a = _settings.Current.Alerts;
        _setup = JsonSerializer.Serialize(new { type = "settings", width = a.Width, height = a.Height, volume = a.Volume, background = a.Background }, Wire); if (_setup != _sent) { _sent = _setup; _server?.Send(_setup); }
    }

    // ---- What the page may read ------------------------------------------------------------------

    private static string? FileOf(string source) => source.StartsWith("builtin:") ? Sounds.Any(s => s.Id == source) ? Release.Shared($"sounds/{source[8..]}.ogg") : null : MediaLink.Parse(source) is { IsFile: true } m ? m.Source : null;
    private static IEnumerable<string?> Capsules(Alert a) => Alert.Parts.Where(p => a[p].Capsule == Capsule.Own).Select(p => FileOf(a[p].CapsuleFile));
    private void ShareFiles() => _server?.Share(Book.All.SelectMany(a => new[] { FileOf(a.Sound), FileOf(a.Media), FileOf(a.Picture) }.Concat(Capsules(a))).Concat(_entries).OfType<string>());
    /// <summary>Called on background threads.</summary>
    public static AlertServer.Asset? Asset(string path)
    {
        AlertServer.Asset? Read(string file, string type) => File.Exists(file) ? new(File.ReadAllBytes(file), type) : null;
        if (path is "/" or "/overlays") return Read(Release.Shared("alerts/index.html"), "text/html; charset=utf-8"); if (path is "/farm" or "/bottom") return Read(Release.Shared("alerts/farm.html"), "text/html; charset=utf-8"); if (path == "/farm.js") return Read(Release.Shared("alerts/farm.js"), "text/javascript; charset=utf-8"); if (path == "/farm.css") return Read(Release.Shared("alerts/farm.css"), "text/css; charset=utf-8"); if (path == "/capsules.js") return Read(Release.Shared("alerts/capsules.js"), "text/javascript; charset=utf-8"); if (path == "/events.js") return Read(Release.Shared("alerts/events.js"), "text/javascript; charset=utf-8"); if (path == "/events.css") return Read(Release.Shared("alerts/events.css"), "text/css; charset=utf-8");
        if (path.StartsWith("/jingle/") && path.EndsWith(".wav")) return Jingle.Read("jingle:" + path[8..^4]) is { } tune ? new(Jingle.Wav(tune), "audio/wav") : null;
        if (path == "/font/standard") return Read(Release.Shared("body.woff2"), "font/woff2"); if (!path.StartsWith("/font/")) return null; string id = path[6..];
        if (Fonts.Shipped.Any(f => f.Id == id && id != "")) return Read(Release.Shared($"fonts/{id}.woff2"), "font/woff2"); return id.StartsWith("file:") && Path.GetFileName(id[5..]) == id[5..] ? Read(Path.Combine(Fonts.Folder, id[5..]), "font/" + Path.GetExtension(id).TrimStart('.')) : null;
    }

    // ---- Showing ---------------------------------------------------------------------------------

    private void Show(AlertPlay p)
    {
        var a = p.Alert; var link = MediaLink.Parse(a.Media); var image = MediaLink.For(MediaKind.Image, a.Picture); var tone = a.Sound.StartsWith("builtin:") ? new MediaLink(MediaKind.Audio, a.Sound, true, 0, "") : MediaLink.For(MediaKind.Audio, a.Sound); _problems.Remove(a.Id); if (image.Problem != "") _problems[a.Id] = image.Problem; if (tone.Problem != "") _problems[a.Id] = "Sound: " + tone.Problem; if (link.Problem != "") _problems[a.Id] = link.Problem; bool head = a.Head.Visible && p.Facts.Viewer != null; var parts = new List<object>();
        foreach (var part in Alert.Parts)
        {
            var b = a[part]; string text = part is "video" or "head" or "image" or "frame" ? "" : b.Visible ? p.Facts.Fill(b.Text) : ""; if (part == "frame" ? !b.Visible || b.Capsule == "" : part == "video" ? link.Kind == MediaKind.None : part == "image" ? image.Kind == MediaKind.None || !b.Visible : part == "head" ? !head : text == "") continue;
            // A bubble points at the ostrich only when it holds nothing but that viewer's words.
            var shape = Capsule.Get(b.Capsule); bool points = head && Capsule.CanPoint(b.Capsule) && AlertFacts.OnlyTheirWords(b.Text); var own = b.Capsule == Capsule.Own ? MediaLink.For(MediaKind.Image, b.CapsuleFile) : null; if (own != null && own.Kind == MediaKind.None) own = null;
            var capsule = shape == null && own == null || part is "video" or "head" or "image" ? null : new { kind = shape?.Id ?? "own", back = b.Back == "" ? shape?.Back ?? "#ffffff" : b.Back, opacity = b.BackOpacity, edge = b.Edge, edgeWidth = b.EdgeWidth, padX = Capsule.Pad(shape, b.W * _settings.Current.Alerts.Width, b.H * _settings.Current.Alerts.Height).X, padY = Capsule.Pad(shape, b.W * _settings.Current.Alerts.Width, b.H * _settings.Current.Alerts.Height).Y, grow = shape?.Grow ?? 0, hug = b.Hug && part != "frame", source = own == null ? null : own.IsFile ? "/media/" + AlertServer.Key(own.Source) : own.Source, aim = points ? new[] { (a.Head.X + a.Head.W * 0.62f) * _settings.Current.Alerts.Width, (a.Head.Y + a.Head.H * 0.36f) * _settings.Current.Alerts.Height } : null };
            var runs = text == "" ? null : p.Facts.Rich(b.Text).Runs().Select(r => new { r.Text, r.Style.Bold, r.Style.Italic, r.Style.Underline, r.Style.Script, r.Style.Size, r.Style.Font, r.Style.Color }).ToList();
            parts.Add(new { part, capsule, runs, b.Bold, b.Italic, b.Underline, b.X, b.Y, b.W, b.H, b.Order, text, font = b.Font.StartsWith("system:") ? b.Font[7..] : b.Font, b.Size, b.Color, b.Align, b.Outline, b.OutlineColor, source = part != "image" ? null : image.IsFile ? "/media/" + AlertServer.Key(image.Source) : image.Source, back = part is "video" or "head" or "image" ? "" : b.Back, b.BackOpacity, shown = part != "video" || a.ShowVideo && b.Visible && link.Kind != MediaKind.Audio });
        }
        string? Web(string? file) => file == null ? null : "/media/" + AlertServer.Key(file); string? file = tone.Kind != MediaKind.None && tone.IsFile ? FileOf(a.Sound) : null, sound = file != null ? Web(file) : tone.Kind != MediaKind.None && !tone.IsFile ? tone.Source : null; ShareNow(file, link.IsFile ? link.Source : null, image.IsFile ? image.Source : null);
        _nowSince = (long)Time.GetTicksMsec(); _now = JsonSerializer.Serialize(new { type = "play", p.Id, held = p.Held, key = a.Id + "|" + a.Media + "|" + a.MediaStart, elapsed = 0, entrance = a.Entrance, sound, a.SoundVolume, a.MediaVolume, media = link.Kind == MediaKind.None ? null : new { kind = link.Kind, source = link.IsFile ? Web(link.Source) : link.Source, start = a.MediaStart > 0 ? a.MediaStart : link.Start }, parts }, Wire); _server?.Send(_now);
        if (!head) { Head.Hide(); return; } var who = Who(p.Facts.Viewer!.Value); if (Head.Running && p.Held && _speaker == who.ViewerId) return; _speaker = who.ViewerId;
        // It speaks for as long as reading the viewer's own words aloud would take, and keeps its beak shut when they said nothing.
        int letters = p.Facts.Words.GetValueOrDefault("message", "").Length; Head.Show(who, _flock.LookOf(who), letters == 0 ? 0 : p.Held ? 1e6f : Math.Clamp(letters * 0.065f, 1.2f, 20));
    }
    // ---- Sounds for arrivals ---------------------------------------------------------------------

    private readonly HashSet<string> _entries = new(); private AudioStreamPlayer? _own;
    /// <summary>What was played last and where: "overlays" or "app". For the page and the acceptance test.</summary>
    public (string Source, string Where)? LastEntry { get; private set; }
    /// <summary>Plays beside the alerts and never makes them wait. Without OBS and overlay window the app plays it itself.</summary>
    public string? PlayEntry(string source)
    {
        var a = _settings.Current; float volume = a.Events.EntryVolume; if (source == "" || volume <= 0) return null; bool page = _server?.Screens.Count > 0; string? file = null, web = null;
        if (Jingle.Read(source) is not null) web = $"/jingle/{source[7..]}.wav"; else { var m = source.StartsWith("builtin:") ? new MediaLink(MediaKind.Audio, source, true, 0, "") : MediaLink.For(MediaKind.Audio, source); if (m.Problem != "") return m.Problem; if (m.IsFile) file = FileOf(source); else web = m.Source; }
        LastEntry = (source, page ? "overlays" : "app");
        if (page) { if (file != null) { if (_entries.Count > 200) _entries.Clear(); _entries.Add(file); ShareNow(); web = "/media/" + AlertServer.Key(file); } _server!.Send(JsonSerializer.Serialize(new { type = "entry", source = web, volume }, Wire)); return null; }
        AudioStream? sound = null; try { sound = Jingle.Read(source) is { } tune ? AudioStreamWav.LoadFromBuffer(Jingle.Wav(tune)) : Path.GetExtension(file ?? "").ToLowerInvariant() switch { ".ogg" => AudioStreamOggVorbis.LoadFromFile(file!), ".mp3" => AudioStreamMP3.LoadFromFile(file!), ".wav" => AudioStreamWav.LoadFromFile(file!), _ => null }; } catch (Exception e) when (e is IOException or InvalidOperationException) { return e.Message; }
        if (sound == null) return "This sound only plays through the overlay window or OBS."; if (_own == null) AddChild(_own = new AudioStreamPlayer { MaxPolyphony = 3 }); _own.Stream = sound; _own.VolumeLinear = volume * a.Alerts.Volume; _own.Play(); return null;
    }

    /// <summary>For the layout editor.</summary>
    public void ShowHeadFor(ViewerRef v) { var who = Who(v); if (Head.Running && _speaker == who.ViewerId) return; _speaker = who.ViewerId; Head.Show(who, _flock.LookOf(who), 0); }
    private string _speaker = "";
    /// <summary>A test may use an alert that was changed a moment ago.</summary>
    private void ShareNow(params string?[] extra) => _server?.Share(Book.All.SelectMany(a => new[] { FileOf(a.Sound), FileOf(a.Media), FileOf(a.Picture) }.Concat(Capsules(a))).Concat(_entries).Concat(extra).OfType<string>());

    /// <summary>The viewer's own ostrich, also when it is not on the farm. Somebody new gets the looks they will have when they first chat.</summary>
    public OstrichProfile Who(ViewerRef v) => _sim.Get(v.UserId)?.Profile ?? _store.Find(v.UserId) ?? _profiles.Create(v.UserId, v.DisplayName, DateTimeOffset.UtcNow);

    public override void _Process(double delta)
    {
        while (_reports.TryDequeue(out var r))
        {
            if (r.Id < 0) { GameLog.Warn("Sounds", $"The sound for arrivals could not be played. {r.Text}"); continue; }
            if (r.Kind == "ended") Director.MediaEnded(r.Id); else if (Director.Current is { } c && c.Id == r.Id) { _problems[c.Alert.Id] = r.Text; GameLog.Warn("Alerts", $"{c.Alert.Name}: {r.Text}"); }
        }
        Director.Tick(delta);
    }

    public string? OpenWindow()
    {
        if (_server == null) return Problem;
        // A window left over from a crash still shows the page, but this run knows nothing of it.
        if (!Window.Running) _server.Send("{\"type\":\"close\"}"); var a = _settings.Current.Alerts; return Window.Open(a.Width, a.Height);
    }
    public void Shutdown() { Window.Close(); if (_bound != null) _bound.Reported -= Report; _bound = _server = null; }
}
