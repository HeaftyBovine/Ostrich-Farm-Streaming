using System.Text.Json;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Tests;

/// <summary>Who is shown at the gate, and what the fence does meanwhile.</summary>
public class GateTests
{
    private static Farm Make(Action<EventSettings>? e = null) => new(s => { s.Nameplates.FirstTimePlates = false; s.Events.GateSeconds = 4; s.Events.FenceSeconds = 10; s.Events.FenceStay = false; e?.Invoke(s.Events); });
    /// <summary>Puts a on the fence.</summary>
    private static void Up(Farm f) { f.Arrive("a"); f.Shows.BringToFront(new("a", "a")); f.Until(() => f.Shows.OnStage == "a", "up"); f.Run(1); }

    public void Everybody_or_only_those_with_a_plate()
    {
        var f = Make(); f.Say("a", "hi"); f.Run(1); Check.Equal(null, f.Cue, "no plate, no camera"); f = Make(e => e.GateFor = GateGuests.Everybody); f.Say("a", "hi"); f.Run(1); Check.True(f.Cue == "Gate" && f.Cues.AtGate, "everybody"); f.Run(4); Check.True(f.Cue == null && !f.Cues.AtGate, "and back");
    }
    public void Arrivals_can_be_ignored_during_a_show()
    {
        var f = Make(e => e.GateFor = GateGuests.Everybody); Up(f); float left = f["a"]!.Behavior.Current!.Remaining; f.Say("b", "hi"); f.Run(1); Check.Equal("Foreground", f.Cue, "stays on the fence"); Check.True(left - f["a"]!.Behavior.Current!.Remaining > 0.8f, $"the time runs: {left} to {f["a"]!.Behavior.Current!.Remaining}, waits {f.Shows.Paused}"); f.Run(20); Check.True(f.Cue == null, "not shown later either");
    }
    public void The_fence_can_wait_for_arrivals()
    {
        var f = Make(e => e.AlwaysShowArrivals = true); Up(f); float left = f["a"]!.Behavior.Current!.Remaining; f.Say("b", "hi"); f.Run(3); Check.Equal("Gate", f.Cue, "camera at the gate"); Check.True(left - f["a"]!.Behavior.Current!.Remaining < 0.2f, "the time stands still"); Check.True(!f["a"]!.Body.Twirling, "saves its turn");
        f.Run(1.6); Check.Equal("Foreground", f.Cue, "back on the fence"); double t = 0; while (f.Shows.OnStage != null) { f.Run(0.1); t += 0.1; } Check.True(Math.Abs(t - left) < 1.2, $"gets the rest of its time: {t:0.0} of {left:0.0} s");
    }
    public void A_crowd_cannot_hold_the_fence_for_ever()
    {
        var f = Make(e => e.AlwaysShowArrivals = true); Up(f); int n = 0; double t = 0, fence = 0; while (f.Shows.OnStage == "a" && t < 200) { if (t % 2 < 0.1) f.Say("x" + n++, "hi"); f.Run(0.1); t += 0.1; if (f.Cue == "Foreground") fence += 0.1; } Check.True(t is > 55 and < 80, $"ended after {t:0} s"); Check.True(fence > 5, $"seen for {fence:0} s at the end");
    }
    public void One_switch_sets_all_of_it() { var e = new EventSettings { GateCamera = false, GatePause = 30 }; Check.True(!e.AlwaysShowArrivals, "off"); e.AlwaysShowArrivals = true; Check.True(e is { GateCamera: true, GatePause: 0, GateFor: GateGuests.Everybody, GateDuring: GateDuringShow.PauseShow, AlwaysShowArrivals: true }, "on"); e.AlwaysShowArrivals = false; Check.True(e is { GateCamera: true, GateFor: GateGuests.WithPlate, GateDuring: GateDuringShow.Skip }, "as before"); }
    public void Taking_the_camera_ends_the_pause() { var f = Make(e => e.AlwaysShowArrivals = true); Up(f); f.Say("b", "hi"); f.Run(1); Check.True(f.Shows.Paused, "waits"); f.Cues.Dismiss(); f.Run(0.2); Check.True(!f.Shows.Paused && f.Cue == null, "goes on"); }
}

public class EntrySoundTests
{
    private static (Farm, EntrySounds, List<string>) Make(Action<EventSettings> e) { var f = new Farm(s => { s.Nameplates.FirstTimePlates = false; e(s.Events); }); var s = new EntrySounds(f.W.Bus, f.W.Sim, new NameplateService(f.W.Bus, f.W.Sim, f.W.Store, new MemoryLog(), new MemoryRaids(), NameplateCatalog.Load(Files.Read("nameplates.json")), f.W.Settings), f.W.Settings); var l = new List<string>(); s.Play += l.Add; return (f, s, l); }
    public void Off_same_and_own()
    {
        var (f, s, l) = Make(_ => { }); f.Say("a", "hi"); f.Run(2, s.Tick); Check.Equal(0, l.Count, "off at first");
        (f, s, l) = Make(e => { e.EntrySound = EntrySound.Same; e.EntryFile = "builtin:pling"; }); f.Say("a", "hi"); f.Say("b", "hi"); f.Say("a", "again"); f.Run(4, s.Tick); Check.Equal("builtin:pling,builtin:pling", string.Join(",", l), "once each");
        (f, s, l) = Make(e => e.EntrySound = EntrySound.Own); f.Say("a", "hi"); f.Say("b", "hi"); f.Run(4, s.Tick); Check.True(l.Count == 2 && l[0] == Jingle.For("a") && l[1] == Jingle.For("b") && l[0] != l[1], string.Join(",", l));
    }
    public void An_ostrich_can_have_a_sound_of_its_own() { var (f, s, l) = Make(e => e.EntrySound = EntrySound.Same); var p = f.W.Sim.ProfileFor(new("a", "a")); p.Appearance = p.Appearance with { EntrySound = "/x/horn.mp3" }; f.Say("a", "hi"); f.Run(1, s.Tick); Check.Equal("/x/horn.mp3", l.Single(), "its own"); }
    public void Only_with_a_nameplate() { var (f, s, l) = Make(e => { e.EntrySound = EntrySound.Own; e.EntryOnlyPlates = true; }); f.Say("a", "hi"); f.W.Bus.Post(new ViewerChatted("m", new("m", "Mod"), "hi", EventOrigin.Simulated) { Roles = ViewerRoles.Moderator }); f.Run(3, s.Tick); Check.Equal(Jingle.For("m"), l.Single(), "the moderator"); }
    public void A_crowd_stays_bearable() { var (f, s, l) = Make(e => e.EntrySound = EntrySound.Own); for (int i = 0; i < 30; i++) f.Say("v" + i, "hi"); f.Run(1.5, s.Tick); Check.Equal(2, l.Count, "one after the other"); f.Run(20, s.Tick); Check.True(l.Count <= EntrySounds.MostWaiting + 1, $"{l.Count} played"); }
    public void Melodies_are_sound_files_and_all_different()
    {
        var tunes = Enumerable.Range(0, 300).Select(i => Jingle.Read(Jingle.For("user" + i))!.Value).ToList(); Check.Equal(300, tunes.Distinct().Count(), "numbers"); Check.True(tunes.Select(t => string.Join(",", Jingle.Notes(t).Select(n => $"{n.Pitch:0}/{n.Length:0.000}"))).Distinct().Count() == 300, "melodies");
        foreach (var t in tunes.Take(25)) { var w = Jingle.Wav(t); Check.True(System.Text.Encoding.ASCII.GetString(w, 0, 4) == "RIFF" && BitConverter.ToInt32(w, 40) == w.Length - 44, "header"); double s = (w.Length - 44) / 2.0 / Jingle.Rate; Check.True(s is > 0.6 and < 3, $"{s:0.0} s"); int peak = 0; for (int i = 44; i < w.Length; i += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(w, i))); Check.True(peak is > 20000 and < 30000, $"loudness {peak}"); Check.True(Math.Abs((int)BitConverter.ToInt16(w, w.Length - 2)) < 300, "fades out"); }
        Check.True(Jingle.Read("jingle:xyz") == null && Jingle.Read("jingle:../../../etc/pas") == null && Jingle.Read("builtin:pling") == null, "nothing else");
    }
}

public class PaintTests
{
    private readonly ProfileFactory _f = new(PaletteCatalog.Load(Files.Read("palettes.json"))); private readonly OstrichProfile _p; private readonly Random _r = new(3); public PaintTests() => _p = _f.Create("a", "a", DateTimeOffset.UtcNow);
    public void Colors_are_understood()
    {
        Check.Equal("chocolate", Paint.Colored(_f, _p, "Chocolate", _r)!.Value.Look.PaletteId, "palette"); Check.Equal("classic_black", Paint.Colored(_f, _p, "classic black", _r)!.Value.Look.PaletteId, "two words"); Check.Equal("#7d4fb0", Paint.Colored(_f, _p, "#7D4FB0", _r)!.Value.Look.Feather, "code"); Check.Equal("red", Paint.Colored(_f, _p, "make it red please", _r)!.Value.Name, "in a sentence");
        foreach (var bad in new[] { "", "red and blue", "xyz", "#12", "scared", "<b>" }) Check.True(Paint.Colored(_f, _p, bad, _r) == null, $"'{bad}'"); var born = _p.Appearance; _p.Appearance = Paint.Colored(_f, _p, "pink", _r)!.Value.Look; Check.True(_p.Appearance.Feather != born.Feather && Paint.IsColor(_p.Appearance.Plume), "changed"); Check.Equal(born, Paint.Colored(_f, _p, "Normal", _r)!.Value.Look, "back to the first ones");
    }
    public void Sizes_are_understood_and_stay_in_bounds()
    {
        float S(string t) => Paint.Sized(_f, _p, t, _r)!.Value.Look.BodyScale; float H(string t) => Paint.Sized(_f, _p, t, _r)!.Value.Look.HeightScale; Check.True(S("giant") == Paint.Largest && S("tiny") == Paint.Smallest && S("500%") == Paint.Largest && S("110") == 1.1f && H("tall") == Paint.Highest && H("big and short") == Paint.Lowest && S("big and short") == 1.2f, "words");
        foreach (var bad in new[] { "", "wide", "abc" }) Check.True(Paint.Sized(_f, _p, bad, _r) == null, bad); for (int i = 0; i < 12; i++) _p.Appearance = Paint.Sized(_f, _p, "bigger", _r)!.Value.Look; Check.Equal(Paint.Largest, _p.Appearance.BodyScale, "stops at the largest"); for (int i = 0; i < 50; i++) Check.True(S("random") is >= Paint.Smallest and <= Paint.Largest, "random");
    }
    public void A_built_look_changes_only_what_it_says()
    {
        var a = _p.Appearance; Check.True(new LookPlan().Empty, "nothing at first"); var s = Paint.Apply(_f, _p, new LookPlan { Shape = "own", Size = 1.3f, Height = 1.1f }, _r); Check.Equal(a with { BodyScale = 1.3f, HeightScale = 1.1f }, s, "size only"); var c = Paint.Apply(_f, _p, new LookPlan { Colors = "own", Feather = "#112233", Style = "gold" }, _r); Check.True(c.Feather == "#112233" && c.Style == "gold" && c.BodyScale == a.BodyScale, "colors and look");
        _p.Appearance = c with { BodyScale = 1.4f }; Check.Equal(a, Paint.Apply(_f, _p, new LookPlan { Style = "everybody", Colors = "original", Shape = "original" }, _r), "everything back");
    }
}

public class OwnRedeemTests
{
    private readonly EventBus _bus = new(); private void Redeem(string title, string who = "Fan", string text = "") { _bus.Post(new OtherRewardRedeemed(Guid.NewGuid().ToString(), new(who, who), title, text, EventOrigin.Twitch)); _bus.Drain(); }
    public void They_are_counted_and_kept()
    {
        var o = new OwnRedeems(_bus); string saved = ""; o.Changed += j => saved = j; Check.True(o.Add("  Hydrate ") == null && o.Add("hydrate") != null && o.Add("") != null, "adding"); Redeem("HYDRATE"); Redeem("Hydrate", "Bob"); Redeem("Stretch"); Check.True(o.All.Single() is { Title: "Hydrate", Count: 2, LastBy: "Bob" }, "counted"); var again = new OwnRedeems(new EventBus()); again.Read(saved); Check.Equal(2, again.All.Single().Count, "after a restart"); o.Remove("hydrate"); Check.Equal(0, o.All.Count, "removed");
    }
    public void Each_can_have_an_alert()
    {
        var book = new AlertBook(); var set = new GameSettings(); var d = new AlertDirector(_bus, book, () => set, _ => null); var shown = new List<string>(); d.Started += p => shown.Add(p.Alert.Id + ":" + p.Facts.Fill(p.Alert.Headline.Text)); book.Save(AlertBook.Fresh(AlertKind.Reward) with { Id = "h", Name = "Hydrate", OwnReward = "Hydrate" });
        void Run() { for (int i = 0; i < 200; i++) d.Tick(0.1); } Redeem("Stretch"); Run(); Check.Equal(0, shown.Count, "not for others"); Redeem("hydrate"); Run(); Check.Equal("h:Fan: hydrate", shown.Single(), "its own"); book.Save(book.Get("reward")! with { Enabled = true }); Redeem("Hydrate"); Run(); Redeem("Stretch"); Run(); Check.Equal("h,reward", string.Join(",", shown.Skip(1).Select(x => x.Split(':')[0])), "the special one comes first");
    }
    public void Alerts_saved_earlier_still_load() { var b = new AlertBook(); string saved = ""; b.Changed += j => saved = j; b.Save(b.Get("raid")! with { Min = 3 }); saved = System.Text.RegularExpressions.Regex.Replace(saved, "\"ownReward\":\\s*\"\",", ""); Check.True(!saved.Contains("ownReward"), "as before"); new AlertBook().Read(saved); }
}

public class StartTests
{
    private static GameSettings Read(string json) { var s = Json.Parse<GameSettings>(json, "s"); s.Normalize(); return s; }
    public void No_window_opens_by_itself() { var s = Read(Files.Read("settings.default.json")); Check.True(!s.Broadcast.OpensNow && !s.Alerts.OpensNow, "first start"); s.Broadcast.WasOpen = true; Check.True(s.Broadcast.OpensNow, "open last time"); s.Broadcast.Start = WindowStart.Never; Check.True(!s.Broadcast.OpensNow, "never"); (s.Broadcast.Start, s.Broadcast.WasOpen) = (WindowStart.Always, false); Check.True(s.Broadcast.OpensNow, "always"); }
    public void Earlier_settings_are_understood()
    {
        var s = Read("""{"broadcast":{"openOnStart":true},"alerts":{"openOnStart":false}}"""); Check.True(!s.Broadcast.OpensNow && !s.Alerts.OpensNow, "the old standard was nobody's choice"); s = Read("""{"broadcast":{"openOnStart":false},"alerts":{"openOnStart":true}}"""); Check.True(s.Broadcast.Start == WindowStart.Never && s.Alerts.Start == WindowStart.Always, "real choices are kept"); Check.True(!JsonSerializer.Serialize(s, Json.Options).Contains("openOnStart"), "and not written again");
    }
}
