using System.Text.Json;
using System.Text.RegularExpressions;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Core.Alerts;

public enum AlertKind { Follow, Subscription, Resub, Gift, Cheer, Raid, Reward, FirstVisit, Ban }
public enum AlertLength { Seconds, UntilSoundEnds }
public enum AlertEntrance { None, Fade, Slide, Pop, Bounce }
public enum AlertAlign { Left, Center, Right }

/// <summary>One part of the picture. Places are fractions of the picture, sizes of letters are pixels on a picture 1080 high.</summary>
public sealed record AlertBox
{
    public bool Visible { get; init; } = true;
    public float X { get; init; } public float Y { get; init; } public float W { get; init; } = 0.4f; public float H { get; init; } = 0.2f;
    /// <summary>Boxes with a higher number are in front.</summary>
    public int Order { get; init; }
    public string Text { get; init; } = ""; public string Font { get; init; } = ""; public float Size { get; init; } = 60; public string Color { get; init; } = "#ffffff"; public AlertAlign Align { get; init; } = AlertAlign.Center;
    public string OutlineColor { get; init; } = "#14181a"; public float Outline { get; init; } = 6;
    /// <summary>A plate behind the part. Empty for none.</summary>
    public string Back { get; init; } = ""; public float BackOpacity { get; init; } = 0.75f;
    /// <summary>Whole text bold or not. Null: as the font was meant.</summary>
    public bool? Bold { get; init; } public bool Italic { get; init; } public bool Underline { get; init; }
    /// <summary>The shape around the part: "" for none or a plain plate, one of Capsule.All, or "own" for the streamer's own picture.</summary>
    public string Capsule { get; init; } = ""; public string CapsuleFile { get; init; } = ""; public string Edge { get; init; } = "#2a2521"; public float EdgeWidth { get; init; } = 5;
    /// <summary>The shape is only as large as its text. Otherwise it fills the box.</summary>
    public bool Hug { get; init; } = true;
}

/// <summary>What happens for one kind of event.</summary>
public sealed record Alert
{
    public string Id { get; init; } = ""; public string Name { get; init; } = ""; public AlertKind Kind { get; init; } public bool Enabled { get; init; } = true;
    /// <summary>Months, gifts, bits or viewers needed. Of several fitting alerts the one with the highest number is used.</summary>
    public int Min { get; init; }
    /// <summary>Only for this channel point reward. Empty for every reward.</summary>
    public string Reward { get; init; } = "";
    /// <summary>Only for the reward with this title, which the streamer made on Twitch. Empty when it does not matter.</summary>
    public string OwnReward { get; init; } = "";
    /// <summary>A file, or the name of an included sound such as "builtin:fanfare". Empty for silence.</summary>
    public string Sound { get; init; } = ""; public float SoundVolume { get; init; } = 0.8f;
    /// <summary>A file, a YouTube link or a direct link to a video, sound or picture.</summary>
    public string Media { get; init; } = "";
    /// <summary>A picture or GIF beside the video: a file or a link.</summary>
    public string Picture { get; init; } = ""; public bool ShowVideo { get; init; } = true; public float MediaVolume { get; init; } = 0.5f; public float MediaStart { get; init; }
    public AlertLength Length { get; init; } public float Seconds { get; init; } = 9; public float MaxSeconds { get; init; } = 60; public AlertEntrance Entrance { get; init; } = AlertEntrance.Pop;
    public AlertBox Headline { get; init; } = new(); public AlertBox Details { get; init; } = new(); public AlertBox Message { get; init; } = new(); public AlertBox Video { get; init; } = new(); public AlertBox Head { get; init; } = new();
    /// <summary>Alerts saved before pictures existed get this place.</summary>
    public AlertBox Image { get; init; } = new() { X = 0.72f, Y = 0.08f, W = 0.2f, H = 0.34f, Order = 1 };

    /// <summary>A shape behind everything else, off until wanted.</summary>
    public AlertBox Frame { get; init; } = new() { Visible = false, X = 0.08f, Y = 0.4f, W = 0.84f, H = 0.54f, Order = -1, Capsule = Alerts.Capsule.Card, Back = "#20292c", BackOpacity = 1, Edge = "#f0b44c", EdgeWidth = 8, Hug = false };
    public bool Included => AlertBook.IsDefault(Id);

    public AlertBox this[string part] => part switch { "headline" => Headline, "details" => Details, "message" => Message, "video" => Video, "head" => Head, "image" => Image, "frame" => Frame, _ => throw new ArgumentException(part) };
    public Alert With(string part, AlertBox b) => part switch { "headline" => this with { Headline = b }, "details" => this with { Details = b }, "message" => this with { Message = b }, "video" => this with { Video = b }, "head" => this with { Head = b }, "image" => this with { Image = b }, "frame" => this with { Frame = b }, _ => throw new ArgumentException(part) };
    public static readonly string[] Parts = ["frame", "video", "image", "head", "headline", "details", "message"];
}

public enum MediaKind { None, YouTube, Video, Audio, Image }
/// <summary>A link or file, understood. Problem is empty when it can be played.</summary>
public sealed record MediaLink(MediaKind Kind, string Source, bool IsFile, float Start, string Problem)
{
    private static readonly Dictionary<string, MediaKind> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp4"] = MediaKind.Video, [".webm"] = MediaKind.Video, [".m4v"] = MediaKind.Video, [".ogv"] = MediaKind.Video, [".mov"] = MediaKind.Video, [".mp3"] = MediaKind.Audio, [".ogg"] = MediaKind.Audio, [".oga"] = MediaKind.Audio, [".opus"] = MediaKind.Audio, [".wav"] = MediaKind.Audio, [".m4a"] = MediaKind.Audio, [".aac"] = MediaKind.Audio, [".flac"] = MediaKind.Audio,
        [".gif"] = MediaKind.Image, [".png"] = MediaKind.Image, [".apng"] = MediaKind.Image, [".jpg"] = MediaKind.Image, [".jpeg"] = MediaKind.Image, [".webp"] = MediaKind.Image, [".svg"] = MediaKind.Image,
    };
    public static readonly MediaLink Nothing = new(MediaKind.None, "", false, 0, "");
    /// <summary>
    /// For a field that wants one certain kind. Links to web pictures and sounds often end in no known ending, so there the field decides.
    /// </summary>
    public static MediaLink For(MediaKind want, string text, Func<string, bool>? exists = null)
    {
        var m = Parse(text, exists); string kind = want == MediaKind.Image ? "picture" : "sound";
        if (m.Kind == MediaKind.YouTube) return m with { Kind = MediaKind.None, Problem = $"This is a YouTube video. Put it under Video; here a {kind} is needed." };
        if (m.Problem != "") return Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u) && (u.Scheme is "http" or "https") && u.Host.Contains('.') && !u.Host.Contains("youtu") && KindOf(u.AbsolutePath) == MediaKind.None && u.AbsolutePath.Length > 1 ? new(want, u.AbsoluteUri, false, 0, "") : m;
        // A video file has sound too.
        return m.Kind == MediaKind.None || m.Kind == want || want == MediaKind.Audio && m.Kind == MediaKind.Video ? m : m with { Kind = MediaKind.None, Problem = $"This is not a {kind}." };
    }
    public static IEnumerable<string> Extensions(params MediaKind[] kinds) => Types.Where(t => kinds.Contains(t.Value)).Select(t => t.Key);
    public static MediaKind KindOf(string path) => Types.GetValueOrDefault(Path.GetExtension(path));

    public static MediaLink Parse(string text, Func<string, bool>? exists = null)
    {
        text = text.Trim().Trim('"'); if (text == "") return Nothing; MediaLink Bad(string why) => new(MediaKind.None, text, false, 0, why);
        bool web = text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || text.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        // People also paste "youtu.be/..." without the beginning.
        if (!web && Regex.IsMatch(text, @"^(www\.|m\.|music\.)?(youtube\.com|youtu\.be)/", RegexOptions.IgnoreCase)) { text = "https://" + text; web = true; }
        if (web)
        {
            if (!Uri.TryCreate(text, UriKind.Absolute, out var u)) return Bad("This link is not complete."); string host = u.Host.ToLowerInvariant();
            if (host is "youtu.be" or "youtube.com" or "youtube-nocookie.com" || host.EndsWith(".youtube.com") || host.EndsWith(".youtube-nocookie.com"))
            {
                var parts = u.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries); string? id = host == "youtu.be" ? parts.FirstOrDefault() : parts is [("shorts" or "live" or "embed" or "v"), var p, ..] ? p : Query(u, "v");
                return id != null && Regex.IsMatch(id, @"^[A-Za-z0-9_-]{11}$") ? new(MediaKind.YouTube, id, false, Seconds(Query(u, "t") ?? Query(u, "start") ?? ""), "") : Bad("This YouTube link does not lead to a single video.");
            }
            return KindOf(u.AbsolutePath) is var k && k != MediaKind.None ? new(k, u.AbsoluteUri, false, 0, "") : Bad("Only YouTube links and direct links to a file work, for example one ending in .mp4, .webm, .mp3 or .gif.");
        }
        if (KindOf(text) is var f && f == MediaKind.None) return Bad("This kind of file cannot be played."); return (exists ?? File.Exists)(text) ? new(f, text, true, 0, "") : Bad("The file is no longer there.");
    }
    private static string? Query(Uri u, string name) => u.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[0] == name).Select(p => Uri.UnescapeDataString(p[1])).FirstOrDefault();
    /// <summary>90, 90s, 1m30s or 1h2m3s.</summary>
    private static float Seconds(string t) { var m = Regex.Match(t, @"^(?:(\d{1,3})h)?(?:(\d{1,4})m)?(?:(\d{1,6})s?)?$"); int N(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0; return m.Success ? N(1) * 3600 + N(2) * 60 + N(3) : 0; }
}

/// <summary>The streamer's alerts. Used on the main thread only.</summary>
public sealed class AlertBook
{
    public const int Limit = 100;
    private List<Alert> _all = Defaults();
    public IReadOnlyList<Alert> All => _all;
    /// <summary>Raised after every change. The text is what to save.</summary>
    public event Action<string>? Changed;
    /// <summary>Remembers who listens now. The result removes everybody who came later.</summary>
    public Action Scope() { var c = Changed; return () => Changed = c; }
    public Alert? Get(string? id) => _all.Find(a => a.Id == id);

    /// <summary>The arrangement new alerts start with: video in the middle, the ostrich on the left, text below.</summary>
    public static Alert Blank(AlertKind kind, string name, string headline, string details, string sound) => new()
    {
        Kind = kind, Name = name, Sound = sound, Video = new() { X = 0.31f, Y = 0.06f, W = 0.38f, H = 0.38f, Order = 0 }, Head = new() { X = 0.12f, Y = 0.42f, W = 0.27f, H = 0.48f, Order = 1 },
        Headline = new() { X = 0.37f, Y = 0.47f, W = 0.5f, H = 0.13f, Order = 2, Text = headline, Size = 76, Font = "luckiest-guy", Align = AlertAlign.Left, Color = "#ffd257" }, Details = new() { X = 0.37f, Y = 0.61f, W = 0.5f, H = 0.11f, Order = 3, Text = details, Size = 42, Align = AlertAlign.Left, Outline = 5 }, Message = new() { X = 0.37f, Y = 0.73f, W = 0.5f, H = 0.16f, Order = 4, Text = "{message}", Size = 38, Align = AlertAlign.Left, Outline = 0, Back = "#14181a" },
    };
    public static Alert Fresh(AlertKind kind) => Defaults().First(a => a.Kind == kind) with { Id = "", Enabled = true };
    public static List<Alert> Defaults() =>
    [
        Blank(AlertKind.Follow, "Follow", "{name} follows!", "Welcome to the farm", "builtin:chime") with { Id = "follow", Seconds = 6 },
        Blank(AlertKind.Subscription, "New subscription", "{name} subscribed!", "{tier}", "builtin:fanfare") with { Id = "sub" },
        Blank(AlertKind.Resub, "Resub", "{name} is back!", "Subscribed for {length}\n{streak} in a row", "builtin:fanfare") with { Id = "resub", Seconds = 11 },
        Blank(AlertKind.Gift, "Gifted subs", "{name} gifts {gifts}!", "For {recipient}\n{total} given so far", "builtin:sparkle") with { Id = "gift" },
        Blank(AlertKind.Cheer, "Bits", "{name} cheers {bits}!", "", "builtin:pling") with { Id = "cheer", Min = 1 },
        Blank(AlertKind.Raid, "Raid", "{name} is raiding!", "With {viewers}", "builtin:stampede") with { Id = "raid", Seconds = 12, Entrance = AlertEntrance.Bounce },
        Blank(AlertKind.Reward, "Channel points", "{name}: {reward}", "", "builtin:pling") with { Id = "reward", Enabled = false, Seconds = 6 },
        Blank(AlertKind.FirstVisit, "First visit", "Welcome, {name}!", "First time on the farm", "builtin:chime") with { Id = "first", Enabled = false, Seconds = 6 },
        Blank(AlertKind.Ban, "Abducted by a UFO", "{name} has left the planet", "", "builtin:ufo") with { Id = "ban", Enabled = false, Seconds = 6 },
    ];

    public string? Problem(Alert a) => a.Name.Trim() == "" ? "give it a name" : a.Min < 0 ? "the number cannot be below 0" : null;
    public string? Save(Alert a)
    {
        if (a.Id == "") a = a with { Id = "alert_" + Guid.NewGuid().ToString("N")[..10] }; a = Tidy(a); if (Problem(a) is { } p) return p;
        int i = _all.FindIndex(x => x.Id == a.Id); if (i < 0 && _all.Count >= Limit) return $"there can be {Limit} alerts at most"; if (i < 0) _all.Add(a); else if (_all[i] != a) _all[i] = a; else return null; Tell(); return null;
    }
    private static readonly HashSet<string> Originals = Defaults().Select(a => a.Id).ToHashSet();
    /// <summary>The alerts that came with the app can be switched off, but not deleted.</summary>
    public static bool IsDefault(string id) => Originals.Contains(id);
    public bool DefaultsMissing => Originals.Any(d => Get(d) == null);
    public void Remove(string id) { if (!IsDefault(id) && _all.RemoveAll(a => a.Id == id) > 0) Tell(); }
    /// <summary>Gives every other alert the arrangement and lettering of this one. Their texts stay.</summary>
    public void CopyLayout(Alert from) { _all = _all.Select(a => a.Id == from.Id ? a : Alert.Parts.Aggregate(a, (x, p) => x.With(p, from[p] with { Text = x[p].Text }))).ToList(); Tell(); }
    public void AddMissingDefaults() { var add = Defaults().Where(d => Get(d.Id) == null).ToList(); if (add.Count == 0) return; _all.AddRange(add); Tell(); }
    private void Tell() => Changed?.Invoke(JsonSerializer.Serialize(_all, Json.Options));
    public void Read(string json) => _all = Json.Parse<List<Alert>>(json, "alerts").Where(a => a.Id != "").DistinctBy(a => a.Id).Take(Limit).Select(Tidy).ToList();

    private static float C(float v, float lo, float hi, float or) => float.IsFinite(v) ? Math.Clamp(v, lo, hi) : or;
    private static string Hex(string? c, string or) => c != null && Regex.IsMatch(c, "^#[0-9a-fA-F]{6}$") ? c : or;
    /// <summary>500 letters, not counting marks.</summary>
    private static string Shorten(string t) { if (t.Length <= RichText.Limit) return t; var r = RichText.Parse(t); if (r.Length <= RichText.Limit) return t; r.Remove(RichText.Limit, r.Length); return r.ToMarks(); }
    private static AlertBox Tidy(AlertBox? b)
    {
        b ??= new(); float w = C(b.W, 0.03f, 1.5f, 0.4f), h = C(b.H, 0.03f, 1.5f, 0.2f);
        return b with { W = w, H = h, X = C(b.X, -w + 0.02f, 0.98f, 0), Y = C(b.Y, -h + 0.02f, 0.98f, 0), Size = C(b.Size, 8, 400, 60), Outline = C(b.Outline, 0, 40, 0), BackOpacity = C(b.BackOpacity, 0, 1, 0.75f), Color = Hex(b.Color, "#ffffff"), OutlineColor = Hex(b.OutlineColor, "#14181a"), Back = Hex(b.Back, ""), Text = Shorten(b.Text ?? ""), Font = b.Font ?? "", Edge = Hex(b.Edge, "#2a2521"), EdgeWidth = C(b.EdgeWidth, 0, 30, 5), CapsuleFile = (b.CapsuleFile ?? "").Trim(), Capsule = b.Capsule == Capsule.Own || Capsule.Get(b.Capsule ?? "") != null ? b.Capsule! : "" };
    }
    private static Alert Tidy(Alert a) => Alert.Parts.Aggregate(a with { Name = (a.Name ?? "").Trim(), Sound = a.Sound ?? "", Media = (a.Media ?? "").Trim(), Picture = (a.Picture ?? "").Trim(), Reward = a.OwnReward is { Length: > 0 } ? "" : a.Reward ?? "", OwnReward = (a.OwnReward ?? "").Trim(), SoundVolume = C(a.SoundVolume, 0, 1, 0.8f), MediaVolume = C(a.MediaVolume, 0, 1, 0.5f), MediaStart = C(a.MediaStart, 0, 86400, 0), Seconds = C(a.Seconds, 1, 600, 9), MaxSeconds = C(a.MaxSeconds, 1, 3600, 60) }, (x, p) => x.With(p, Tidy(x[p])));
}
