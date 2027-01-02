namespace OstrichFarm.Core.Config;

public enum PopulationPolicy { ReplaceLeastActive, Queue, SleepersThenLeastActive, SleepersThenQueue }
public enum RoofStay { UntilNext, ForTime, UntilEnd }
public enum ChatStay { ForTime, UntilNext }
/// <summary>Whether a window opens with the farm. AsLeft: only if it was open last time.</summary>
public enum WindowStart { AsLeft, Always, Never }
/// <summary>Whose arrival the camera shows.</summary>
public enum GateGuests { WithPlate, Everybody }
/// <summary>What happens to arrivals while somebody is on the fence or in line for it.</summary>
public enum GateDuringShow { Skip, PauseShow }
/// <summary>Own: a melody for every chatter that is theirs alone.</summary>
public enum EntrySound { Off, Same, Own }

/// <summary>User-tunable settings. Defaults ship in settings.default.json; changes are saved in the database.</summary>
public sealed class GameSettings
{
    public BroadcastSettings Broadcast { get; set; } = new();
    public PopulationSettings Population { get; set; } = new();
    public PerformanceSettings Performance { get; set; } = new();
    public NameplateSettings Nameplates { get; set; } = new();
    public StorageSettings Storage { get; set; } = new();
    public CameraSettings Camera { get; set; } = new();

    public EventSettings Events { get; set; } = new();
    public RoofSettings Roof { get; set; } = new();
    public ChatSettings Chat { get; set; } = new();
    public SocialSettings Social { get; set; } = new();
    public SessionSettings Session { get; set; } = new();

    public WorldSettings Worlds { get; set; } = new();
    public FontSettings Fonts { get; set; } = new();
    public ActivitySettings Activity { get; set; } = new();
    public HotkeySettings Hotkeys { get; set; } = new();
    public VehicleSettings Vehicle { get; set; } = new();
    public TwitchSettings Twitch { get; set; } = new();
    public GraphicsSettings Graphics { get; set; } = new();
    public OverlaySettings Overlay { get; set; } = new();
    public CommandSettings Commands { get; set; } = new();
    public AlertSettings Alerts { get; set; } = new();
    public SourceSettings Sources { get; set; } = new();
    public LayoutSettings Layout { get; set; } = new();
    public UpdateSettings Updates { get; set; } = new();
    public LookSettings Look { get; set; } = new();

    /// <summary>True while only ostriches and objects are drawn, with nothing behind them.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool SeeThrough => Broadcast.Transparent;

    public GameSettings Clone() => Json.Parse<GameSettings>(System.Text.Json.JsonSerializer.Serialize(this, Json.Options), "settings");

    private static readonly System.Reflection.PropertyInfo[] Sections = typeof(GameSettings).GetProperties().Where(p => p.CanWrite && p.PropertyType.IsClass && p.PropertyType != typeof(string)).ToArray();
    private static readonly (System.Reflection.PropertyInfo Section, System.Reflection.PropertyInfo Value, object? Standard)[] Simple = Plain().ToArray();
    private static IEnumerable<(System.Reflection.PropertyInfo, System.Reflection.PropertyInfo, object?)> Plain()
    {
        foreach (var s in Sections) { var fresh = Activator.CreateInstance(s.PropertyType); foreach (var p in s.PropertyType.GetProperties()) if (p.CanWrite && p.GetIndexParameters().Length == 0 && (p.PropertyType.IsEnum || p.PropertyType == typeof(float) || p.PropertyType == typeof(string))) yield return (s, p, p.GetValue(fresh)); }
    }
    /// <summary>Takes over what was saved, section by section. One that cannot be read keeps its standard values, and its name is returned.</summary>
    public List<string> Restore(string json)
    {
        System.Text.Json.Nodes.JsonObject? root; try { root = System.Text.Json.Nodes.JsonNode.Parse(json) as System.Text.Json.Nodes.JsonObject; } catch (System.Text.Json.JsonException e) { throw new ConfigException($"saved settings: {e.Message}"); }
        if (root == null) throw new ConfigException("saved settings: an object was expected"); var lost = new List<string>();
        foreach (var s in Sections)
        {
            if (root[System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(s.Name)] is not { } part) continue;
            try { s.SetValue(this, Json.Saved(part.ToJsonString(), s.PropertyType, s.Name)); } catch (ConfigException) { lost.Add(s.Name); }
        }
        return lost;
    }
    /// <summary>Hands every section over to another set of settings.</summary>
    public void CopyTo(GameSettings other) { foreach (var p in typeof(GameSettings).GetProperties()) if (p.CanWrite) p.SetValue(other, p.GetValue(this)); }
    /// <summary>What no range can express: choices that do not exist, numbers that are none, and colours that are none. One such value would keep everything from being saved.</summary>
    private void Mend(List<string> fixes)
    {
        foreach (var s in Sections) if (s.GetValue(this) == null) { s.SetValue(this, Activator.CreateInstance(s.PropertyType)); fixes.Add(s.Name); }
        foreach (var (s, p, standard) in Simple)
        {
            var at = s.GetValue(this); var v = p.GetValue(at);
            bool bad = p.PropertyType.IsEnum ? !Enum.IsDefined(p.PropertyType, v!) : v is float n ? !float.IsFinite(n) : v == null ? standard != null : (standard is string { Length: 7 } c && c[0] == '#' || p.Name.EndsWith("Color")) && !Equals(v, standard) && !System.Text.RegularExpressions.Regex.IsMatch((string)v, "^#[0-9A-Fa-f]{6}$");
            if (bad) { p.SetValue(at, standard); fixes.Add($"{s.Name}.{p.Name}"); }
        }
    }

    /// <summary>Forces every value into a usable range. Returns the names of the values that were corrected.</summary>
    public List<string> Normalize()
    {
        var fixes = new List<string>(); Mend(fixes);
        int I(string n, int v, int lo, int hi) { int c = Math.Clamp(v, lo, hi); if (c != v) fixes.Add(n); return c; }
        float F(string n, float v, float lo, float hi) { float c = float.IsFinite(v) ? Math.Clamp(v, lo, hi) : lo; if (c != v) fixes.Add(n); return c; }
        var b = Broadcast; var p = Population; var q = Performance; var s = Storage;
        // The broadcast window used to open by itself for everybody, so only an "off" there was a choice. For the overlay window it was the other way round.
        if (b.OpenOnStart is { } bo) { if (!bo) b.Start = WindowStart.Never; b.OpenOnStart = null; } if (Alerts.OpenOnStart is { } ao) { if (ao) Alerts.Start = WindowStart.Always; Alerts.OpenOnStart = null; }
        b.Width = I("broadcast.width", b.Width, 320, 3840); b.Height = I("broadcast.height", b.Height, 180, 2160);
        b.FrameRate = I("broadcast.frameRate", b.FrameRate, 10, 240);
        p.MaxActive = I("population.maxActive", p.MaxActive, 1, 300);
        p.InactiveMinutes = F("population.inactiveMinutes", p.InactiveMinutes, 0, 1440);
        p.BedMinutes = F("population.bedMinutes", p.BedMinutes, 0, 1440);
        Roof.Seconds = F("roof.seconds", Roof.Seconds, 5, 7200); Roof.CameraSeconds = F("roof.cameraSeconds", Roof.CameraSeconds, 1, 60); Roof.Preset ??= "Barn yard";
        Vehicle.TopSpeed = F("vehicle.topSpeed", Vehicle.TopSpeed, 1, 200); Vehicle.Bump = F("vehicle.bump", Vehicle.Bump, 0, 100);
        Chat.HistoryLines = I("chat.historyLines", Chat.HistoryLines, 2, 10); Social.ChattyMessages = I("social.chattyMessages", Social.ChattyMessages, 2, 20); Social.ChattySeconds = F("social.chattySeconds", Social.ChattySeconds, 3, 300); Social.Seek = F("social.seek", Social.Seek, 0, 2);
        Chat.Seconds = F("chat.seconds", Chat.Seconds, 2, 600); Chat.MaxAtOnce = I("chat.maxAtOnce", Chat.MaxAtOnce, 1, 40); Chat.Length = I("chat.length", Chat.Length, 10, 500); Chat.TextSize = F("chat.textSize", Chat.TextSize, 0.4f, 2.5f);
        Session.CheckMinutes = I("session.checkMinutes", Session.CheckMinutes, 1, 10);
        // Up to 0.9.2 timeouts were ignored unless switched on, and nobody expected that.
        Twitch.AbductTimeouts = null;
        q.RenderScale = F("performance.renderScale", q.RenderScale, 0.25f, 1.5f);
        q.ShadowQuality = I("performance.shadowQuality", q.ShadowQuality, 0, 3); q.AntiAliasing = I("performance.antiAliasing", q.AntiAliasing, 0, 3);
        q.GrassDensity = F("performance.grassDensity", q.GrassDensity, 0, 1);
        if (q.AiUpdatesPerSecond is { } old) { q.AiUpdatesPerMinute = old * 60; q.AiUpdatesPerSecond = null; }
        q.AiUpdatesPerMinute = F("performance.aiUpdatesPerMinute", q.AiUpdatesPerMinute, 10, 1800);
        q.PathRequestsPerFrame = I("performance.pathRequestsPerFrame", q.PathRequestsPerFrame, 1, 32);
        q.FullAnimationDistance = F("performance.fullAnimationDistance", q.FullAnimationDistance, 0, 200);
        Nameplates.FontSize = I("nameplates.fontSize", Nameplates.FontSize, 12, 96);
        if (Nameplates.MaxDistance is { } metres) { Nameplates.Range = Math.Clamp((metres - 12) / 32, 0, 0.9f); Nameplates.MaxDistance = null; } Nameplates.Range = F("nameplates.range", Nameplates.Range, 0, 1);
        Layout.Dashboard ??= new(); Updates.Skip ??= "";
        Nameplates.RaidWindowMinutes = F("nameplates.raidWindowMinutes", Nameplates.RaidWindowMinutes, 0, 120);
        var e = Events;
        e.GateSeconds = F("events.gateSeconds", e.GateSeconds, 1, 120); e.GatePause = F("events.gatePause", e.GatePause, 0, 600);
        e.EntryVolume = F("events.entryVolume", e.EntryVolume, 0, 1); e.EntryFile ??= ""; Worlds.Start ??= "";
        e.FenceSeconds = F("events.fenceSeconds", e.FenceSeconds, 3, 600);
        e.MessageLength = I("events.messageLength", e.MessageLength, 0, 500); e.BubbleTextSize = F("events.bubbleTextSize", e.BubbleTextSize, 0.5f, 2.5f);
        Worlds.TransitionSeconds = F("worlds.transitionSeconds", Worlds.TransitionSeconds, 1, 15); Worlds.Delay = F("worlds.delay", Worlds.Delay, 0, 60); Worlds.Rules ??= new(); (Worlds.Pizza ??= new()).Normalize(); Activity.Columns ??= new(); foreach (var col in Activity.Columns) for (int i = 0; i < col.Kinds.Count; i++) if (col.Kinds[i] == "Vehicle") col.Kinds[i] = "Behavior"; if (Activity.Columns.Count > 6) { Activity.Columns.RemoveRange(6, Activity.Columns.Count - 6); fixes.Add("activity.columns"); } Hotkeys.Cameras ??= new(); Vehicle.TopSpeed = F("vehicle.topSpeed", Vehicle.TopSpeed, 2, 20); Vehicle.Bump = F("vehicle.bump", Vehicle.Bump, 0, 2); e.SpotlightFade = F("events.spotlightFade", e.SpotlightFade, 0, 1); q.WeatherAmount = F("performance.weatherAmount", q.WeatherAmount, 0, 2);
        s.AutosaveSeconds = F("storage.autosaveSeconds", s.AutosaveSeconds, 5, 3600); s.BackupsToKeep = I("storage.backupsToKeep", s.BackupsToKeep, 1, 100);
        Camera.MoveSpeed = F("camera.moveSpeed", Camera.MoveSpeed, 0.1f, 100); Camera.LookSensitivity = F("camera.lookSensitivity", Camera.LookSensitivity, 0.02f, 2);
        e.TwirlEvery = F("events.twirlEvery", e.TwirlEvery, 3, 120); e.SpotlightFade = F("events.spotlightFade", e.SpotlightFade, 0, 1); var o = Overlay; o.Size = F("overlay.size", o.Size, 0.15f, 3); o.NameSize = F("overlay.nameSize", o.NameSize, 0.3f, 3); o.BubbleSize = F("overlay.bubbleSize", o.BubbleSize, 0.3f, 3); o.FenceTextSize = F("overlay.fenceTextSize", o.FenceTextSize, 0.3f, 3); o.FenceSize = F("overlay.fenceSize", o.FenceSize, 0.25f, 3); o.StarSize = F("overlay.starSize", o.StarSize, 1, 6);
        if (o.Scenery == OverlayScenery.Everything) o.Scenery = OverlayScenery.FrontFence; // up to 1.0.0
        var g = Graphics; g.Filter ??= "none"; g.OstrichStyle ??= "normal"; g.FilterStrength = F("graphics.filterStrength", g.FilterStrength, 0, 1); g.Brightness = F("graphics.brightness", g.Brightness, 0.3f, 2); g.Contrast = F("graphics.contrast", g.Contrast, 0.3f, 2);
        g.Saturation = F("graphics.saturation", g.Saturation, 0, 2); g.Warmth = F("graphics.warmth", g.Warmth, -1, 1); g.Vignette = F("graphics.vignette", g.Vignette, 0, 1); g.Grain = F("graphics.grain", g.Grain, 0, 1); g.Sharpen = F("graphics.sharpen", g.Sharpen, 0, 1);
        g.Fringe = F("graphics.fringe", g.Fringe, 0, 1); g.Glow = F("graphics.glow", g.Glow, 0, 1); g.DepthBlur = F("graphics.depthBlur", g.DepthBlur, 0, 1); g.Fog = F("graphics.fog", g.Fog, 0, 3); g.ShadowSoftness = F("graphics.shadowSoftness", g.ShadowSoftness, 0, 4); g.Smoothing = I("graphics.smoothing", g.Smoothing, 0, 2);
        Sources.FrameRate = I("sources.frameRate", Sources.FrameRate, 5, 60); Sources.Quality = I("sources.quality", Sources.Quality, 40, 100); Sources.Scale = F("sources.scale", Sources.Scale, 0.25f, 1); Sources.BottomWidth = I("sources.bottomWidth", Sources.BottomWidth, 320, 3840); Sources.BottomHeight = I("sources.bottomHeight", Sources.BottomHeight, 120, 2160);
        Layout.Navigation = F("layout.navigation", Layout.Navigation, 0, 4000); Layout.Settings = F("layout.settings", Layout.Settings, 0, 4000); Layout.Preview = F("layout.preview", Layout.Preview, 0, 4000); Layout.Closed ??= new();
        var al = Alerts; al.Port = I("alerts.port", al.Port, 1024, 65535); al.Width = I("alerts.width", al.Width, 320, 3840); al.Height = I("alerts.height", al.Height, 180, 2160); al.Volume = F("alerts.volume", al.Volume, 0, 1); al.Pause = F("alerts.pause", al.Pause, 0, 60); al.Background ??= "";
        Camera.TransitionSeconds = F("camera.transitionSeconds", Camera.TransitionSeconds, 0, 10);
        return fixes;
    }
}

/// <summary>The control window. Accent: "world" for the colour of the world on screen, "theme" for that of the theme, or a colour such as "#7fb2ff".</summary>
public sealed class LookSettings { public string Theme { get; set; } = "charcoal"; public string Accent { get; set; } = "world"; public bool Motion { get; set; } = true; }
public sealed class BroadcastSettings { /** <summary>A plain color behind the transparent picture for programs that cannot use transparency, such as "#00ff00". Empty for none.</summary> */ public string KeyColor { get; set; } = ""; public int Width { get; set; } = 1920; public int Height { get; set; } = 1080; public int FrameRate { get; set; } = 60; public bool Borderless { get; set; } public bool Fullscreen { get; set; } public bool Transparent { get; set; } public WindowStart Start { get; set; } public bool WasOpen { get; set; }
    /// <summary>Up to 1.0.0-rc.1, where it was on without anybody choosing it. Converted by Normalize.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public bool? OpenOnStart { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool OpensNow => Start == WindowStart.Always || Start == WindowStart.AsLeft && WasOpen; }
public sealed class PopulationSettings { public int MaxActive { get; set; } = 50; public PopulationPolicy WhenFull { get; set; } = PopulationPolicy.SleepersThenLeastActive; public float InactiveMinutes { get; set; } = 0; /** <summary>Lies down in the barn after this long without a message. 0: never.</summary> */ public float BedMinutes { get; set; } = 0; }
/// <summary>The show on top of the barn.</summary>
public sealed class RoofSettings { public RoofStay Stay { get; set; } = RoofStay.UntilNext; public float Seconds { get; set; } = 120; public bool Camera { get; set; } = true; public string Preset { get; set; } = "Barn yard"; public float CameraSeconds { get; set; } = 6; }
/// <summary>Chat messages as speech bubbles.</summary>
public sealed class ChatSettings { public bool Background { get; set; } = true; public bool Fence { get; set; } = true; public ChatStay Stay { get; set; } = ChatStay.ForTime; public float Seconds { get; set; } = 8; public int MaxAtOnce { get; set; } = 8; public int Length { get; set; } = 120; public float TextSize { get; set; } = 0.8f;
    /// <summary>Of those not on the fence, only messages that mention the signed-in account are shown.</summary>
    public bool OnlyToMe { get; set; }
    public bool Emotes { get; set; } = true;
    /// <summary>Messages from the fence stay and stack up, the newest at the bottom.</summary>
    public bool History { get; set; } public int HistoryLines { get; set; } = 4; }
/// <summary>What ostriches do because their chatters talk.</summary>
public sealed class SocialSettings { public bool Chatty { get; set; } = true; public int ChattyMessages { get; set; } = 3; public float ChattySeconds { get; set; } = 20; public bool Meet { get; set; } = true; public bool Bonds { get; set; } = true; /** <summary>Multiplies how often friends look for each other.</summary> */ public float Seek { get; set; } = 1; }
/// <summary>One stream from start to end.</summary>
public sealed class SessionSettings { public int CheckMinutes { get; set; } = 1; public bool CloseWhenOffline { get; set; } = true; }
public sealed class PerformanceSettings { public float RenderScale { get; set; } = 1; public int ShadowQuality { get; set; } = 2; public int AntiAliasing { get; set; } = 1; public float GrassDensity { get; set; } = 1; public float AiUpdatesPerMinute { get; set; } = 300;
    /// <summary>Settings saved before 0.6.0. Converted by Normalize.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public float? AiUpdatesPerSecond { get; set; }
    public int PathRequestsPerFrame { get; set; } = 4; public float FullAnimationDistance { get; set; } = 30; /** <summary>Keeps the history for the page Timing and load.</summary> */ public bool Measure { get; set; } = true; public float WeatherAmount { get; set; } = 1; }
public sealed class NameplateSettings { /** <summary>The same for another picture.</summary> */ public NameplateSettings For(bool visible, float size) { var n = (NameplateSettings)MemberwiseClone(); n.Visible &= visible; n.FontSize = Math.Clamp((int)MathF.Round(FontSize * size), 6, 200); return n; }
    public bool Visible { get; set; } = true; public int FontSize { get; set; } = 36; /** <summary>How deep into the farm names are shown: 0 only on the fence, 1 everybody, even in a crowd.</summary> */ public float Range { get; set; } = 0.9f;
    /// <summary>Names disappear behind buildings and behind other names. Off: they are seen through everything, and move up instead.</summary>
    public bool HideCovered { get; set; } = true;
    /// <summary>Metres, in settings saved before 1.0. Converted by Normalize.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public float? MaxDistance { get; set; }
    public bool ShowPlates { get; set; } = true; public bool ShowCaptions { get; set; } = true; public bool FirstTimePlates { get; set; } = true; /** <summary>Whoever arrives with a raid gets its plate.</summary> */ public bool RaidPlates { get; set; } = true; public bool KeepRaidPlates { get; set; } = true; public float RaidWindowMinutes { get; set; } = 10; }
public sealed class WorldRule { /** <summary>Where the program is, if it was chosen as a file.</summary> */ public string Path { get; set; } = ""; public string Program { get; set; } = ""; public string World { get; set; } = "farm"; public bool Enabled { get; set; } = true; }
public sealed class WorldSettings { /** <summary>The world every farm opens in. Empty: the last one used.</summary> */ public string Start { get; set; } = ""; public string Current { get; set; } = "farm"; public bool AutoSwitch { get; set; } = true; public List<WorldRule> Rules { get; set; } = new(); public float Delay { get; set; } = 3; public float TransitionSeconds { get; set; } = 3.5f; public PizzaSettings Pizza { get; set; } = new(); }
public sealed class EventSettings
{
    public bool GateCamera { get; set; } = true; public string GatePreset { get; set; } = "Gate"; public float GateSeconds { get; set; } = 8; public float GatePause { get; set; } public GateGuests GateFor { get; set; } public GateDuringShow GateDuring { get; set; }
    /// <summary>The camera shows everybody who comes in, whatever else is going on.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool AlwaysShowArrivals { get => GateCamera && GateFor == GateGuests.Everybody && GateDuring == GateDuringShow.PauseShow && GatePause == 0; set { if (value) (GateCamera, GateFor, GateDuring, GatePause) = (true, GateGuests.Everybody, GateDuringShow.PauseShow, 0); else (GateFor, GateDuring) = (GateGuests.WithPlate, GateDuringShow.Skip); } }
    public EntrySound EntrySound { get; set; } public string EntryFile { get; set; } = "builtin:chime"; public float EntryVolume { get; set; } = 0.6f; public bool EntryOnlyPlates { get; set; }
    public bool FenceShow { get; set; } = true; public bool FenceCamera { get; set; } = true; public string FencePreset { get; set; } = "Foreground"; /** <summary>Whoever the streamer sends up stays until they are freed or somebody else is waiting.</summary> */ public bool FenceStay { get; set; } = true; public float FenceSeconds { get; set; } = 30;
    public int MessageLength { get; set; } = 200; public float BubbleTextSize { get; set; } = 1; public string BlockedWords { get; set; } = ""; /** <summary>The words from the file count as well.</summary> */ public bool WordList { get; set; } = true; [System.Text.Json.Serialization.JsonIgnore] public string Blocked => (WordList ? Simulation.SpeechText.WithList.ToString() : "") + BlockedWords; public float SpotlightFade { get; set; } = 0.55f;
    /// <summary>A turn to show the outfit whenever the ostrich on the fence has nothing to say.</summary>
    public bool Twirl { get; set; } = true; public float TwirlEvery { get; set; } = 6;
}
/// <summary>Font ids: "" for the standard font, "name" for one that ships with the app, "system:Name" or "file:name.ttf".</summary>
public sealed class FontSettings { public string Names { get; set; } = ""; public string Bubbles { get; set; } = ""; public string Signs { get; set; } = "auto"; }
/// <summary>Kinds is a list of ActivityKind names. An empty list shows everything.</summary>
public sealed class ActivityColumn { public string Name { get; set; } = "Everything"; public List<string> Kinds { get; set; } = new(); }
public sealed class ActivitySettings { public List<ActivityColumn> Columns { get; set; } = [new()]; }
/// <summary>Camera preset name to shortcut, see Hotkey.</summary>
public sealed class HotkeySettings { public Dictionary<string, string> Cameras { get; set; } = new(); public bool Everywhere { get; set; } = true; }
public sealed class VehicleSettings { public float TopSpeed { get; set; } = 8; public float Bump { get; set; } = 1; public bool TireMarks { get; set; } = true; }
public sealed class TwitchSettings
{
    /// <summary>Puts the streamer's own account in front of the accounts without an ostrich, once per account. Returns false when there was nothing to do.</summary>
    public bool ListOwn(string login)
    {
        login = login.Trim().ToLowerInvariant(); if (login == "" || OwnListed == login) return false; OwnListed = login; var l = IgnoredChatters.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(x => !x.Equals(login, StringComparison.OrdinalIgnoreCase)); IgnoredChatters = string.Join(", ", l.Prepend(login)); return true;
    }
    /// <summary>Public identifier of the streamer's own Twitch application. Not a secret.</summary>
    public string ClientId { get; set; } = ""; public bool ConnectOnStart { get; set; } = true;
    /// <summary>Off until the streamer decides that Ostrich Farm may change the rewards on the channel.</summary>
    public bool ManageRewards { get; set; } public bool SharedChat { get; set; }
    /// <summary>A timeout also brings the UFO.</summary>
    public bool UfoOnTimeout { get; set; } = true;
    /// <summary>The same setting up to 0.9.2, when it was off unless switched on. Dropped by Normalize.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public bool? AbductTimeouts { get; set; }
    /// <summary>The account that was put into the list below by itself. Once only, so it can be taken out again.</summary>
    public string OwnListed { get; set; } = "";
    public string IgnoredChatters { get; set; } = "nightbot, streamelements, streamlabs, moobot, fossabot, wizebot, soundalerts";
}
/// <summary>How the finished picture and the ostriches look. Filter and OstrichStyle are ids; an unknown one counts as the normal look.</summary>
public sealed class GraphicsSettings
{
    public string Filter { get; set; } = "none"; public float FilterStrength { get; set; } = 1;
    public float Brightness { get; set; } = 1; public float Contrast { get; set; } = 1; public float Saturation { get; set; } = 1; public float Warmth { get; set; }
    public float Vignette { get; set; } public float Grain { get; set; } public float Sharpen { get; set; } public float Fringe { get; set; }
    public float Glow { get; set; } public float DepthBlur { get; set; } public float Fog { get; set; } = 1; public float ShadowSoftness { get; set; } = 1;
    /// <summary>Smoothing of the finished picture: 0 off, 1 fast, 2 fine.</summary>
    public int Smoothing { get; set; }
    public string OstrichStyle { get; set; } = "normal";
}
/// <summary>Pictures of the farm for browser sources in OBS. Scale and Quality trade sharpness for work.</summary>
public sealed class SourceSettings
{
    public int FrameRate { get; set; } = 30; public int Quality { get; set; } = 88; public float Scale { get; set; } = 1;
    public int BottomWidth { get; set; } = 1920; public int BottomHeight { get; set; } = 540;
}
/// <summary>Sizes of the parts of the control window in pixels. 0 means automatic.</summary>
/// <summary>Skip: a version the streamer does not want to be asked about again.</summary>
public sealed class UpdateSettings { public bool Check { get; set; } = true; public string Skip { get; set; } = ""; }
public sealed class LayoutSettings { /** <summary>Order of the parts of the dashboard, by title. Those not listed keep their place at the end.</summary> */ public List<string> Dashboard { get; set; } = new(); public float Navigation { get; set; } public float Settings { get; set; } public float Preview { get; set; } public List<string> Closed { get; set; } = new(); /** <summary>No picture of the farm in the control window. It is then only drawn for the broadcast window and OBS.</summary> */ public bool HidePreview { get; set; } /** <summary>Lines to align with in the overlay editor.</summary> */ public bool Guides { get; set; } = true; public bool CloseToTray { get; set; } }
public enum OverlayScenery { FrontFence, Nothing, Everything }
/// <summary>Chat commands for the streamer. Developer: TooManyHooks, who made the app, may use them too.</summary>
public sealed class CommandSettings { public bool Enabled { get; set; } = true; public bool Developer { get; set; } = true; }
/// <summary>The bottom overlay. All sizes are factors. Active: the broadcast window shows it instead of the farm.</summary>
public sealed class OverlaySettings
{
    public bool Active { get; set; }
    /// <summary>1 is a field as wide as the farm. Half of that makes the ostriches half as large and the field twice as wide.</summary>
    public float Size { get; set; } = 1;
    /// <summary>How much larger the one on the fence is than the others.</summary>
    public float StarSize { get; set; } = 1;
    /// <summary>Compared with the ostriches.</summary>
    public float FenceSize { get; set; } = 1;
    public bool Names { get; set; } = true; public float NameSize { get; set; } = 1; public bool Bubbles { get; set; } = true; public float BubbleSize { get; set; } = 1; public float FenceTextSize { get; set; } = 1;
    public OverlayScenery Scenery { get; set; } public bool Shadows { get; set; } = true;
}
/// <summary>The events page. Background is only for its own window; in OBS the page is always transparent.</summary>
public sealed class AlertSettings
{
    public bool Enabled { get; set; } = true; public int Port { get; set; } = 47820; public int Width { get; set; } = 1920; public int Height { get; set; } = 1080; public float Volume { get; set; } = 1; public float Pause { get; set; } = 1;
    public string Background { get; set; } = "#101314"; public WindowStart Start { get; set; } public bool WasOpen { get; set; }
    /// <summary>Up to 1.0.0-rc.1. Converted by Normalize.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public bool? OpenOnStart { get; set; }
    [System.Text.Json.Serialization.JsonIgnore] public bool OpensNow => Start == WindowStart.Always || Start == WindowStart.AsLeft && WasOpen;
}
public sealed class StorageSettings { public float AutosaveSeconds { get; set; } = 30; public int BackupsToKeep { get; set; } = 7; }
public sealed class CameraSettings { public bool Locked { get; set; } public float MoveSpeed { get; set; } = 8; public float LookSensitivity { get; set; } = 0.2f; public float TransitionSeconds { get; set; } = 1.2f; }
