using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Tests;

public class EditorTests
{
    public void Formatting_survives_saving()
    {
        var dice = new Random(4); string[] bits = ["a", "[", "]", "[b]", "[[", "[/b]", "{name}", "\n", " ", "é", "[size=30]", "😀", "=0"];
        for (int n = 0; n < 3000; n++)
        {
            var t = RichText.Parse(""); for (int i = 0; i < 6; i++) t.Insert(dice.Next(t.Length + 1), bits[dice.Next(bits.Length)], new(dice.Next(3) switch { 0 => null, 1 => true, _ => false }, dice.Next(2) == 0, dice.Next(3) == 0, (Offset)dice.Next(3), dice.Next(3) == 0 ? 40 : 0, dice.Next(4) == 0 ? "standard" : "", dice.Next(3) == 0 ? "#ff0011" : ""));
            var again = RichText.Parse(t.ToMarks()); Check.True(again.Plain == t.Plain && again.Runs().SequenceEqual(t.Runs()), $"{t.ToMarks()} became {again.ToMarks()}");
        }
        Check.Equal("plain", RichText.Parse("plain").ToMarks(), "old texts stay as they are"); var x = RichText.Parse("H[sub]2[/sub]O m[sup]2[/sup] [b]bold [i]both[/i][/b]"); Check.True(x.Plain == "H2O m2 bold both" && x.Runs()[1].Style.Script == Offset.Sub && x.Runs()[^1].Style is { Bold: true, Italic: true }, x.ToMarks());
        x.Change(0, 3, s => s with { Underline = true }); Check.True(x.StyleAt(1) is { Underline: true, Script: Offset.Sub }, "both"); Check.True(RichText.Parse(new string('x', 400)).Insert(0, new string('y', 400), LetterStyle.Plain) == 100, "limit");
    }
    public void Words_from_chat_are_never_formatting()
    {
        var a = new AlertBook().Get("sub")!.With("headline", new() { Text = "[i]{name}[/i] {tier}" }).With("message", new() { Text = "[b]{message}[/b]" }); var f = AlertFacts.Sample(a, new("1", "[size=400]Big[/size]")); f = f with { Words = new Dictionary<string, string>(f.Words) { ["message"] = "[color=#ff0000]{name}[[ x" } };
        var h = f.Rich(a.Headline.Text); Check.True(h.Plain.StartsWith("[size=400]Big[/size]") && h.Runs()[0].Style == new LetterStyle(null, true), h.Plain); var m = f.Rich(a.Message.Text); Check.True(m.Plain == "[color=#ff0000]{name}[[ x" && m.Runs().Single().Style.Bold == true, m.Plain);
        Check.True(AlertFacts.OnlyTheirWords("[b]{message}[/b]") && !AlertFacts.OnlyTheirWords("{name}: {message}") && !AlertFacts.OnlyTheirWords("Thanks!"), "the beak only moves for their own words");
    }
    public void The_page_draws_the_same_capsules()
    {
        string? node = new[] { "/opt/node22/bin/node", "/usr/bin/node", "/usr/local/bin/node" }.FirstOrDefault(File.Exists); if (node == null) { Check.Info = "no node here, not compared"; return; }
        (float W, float H, Vector2? Aim)[] sizes = [(600, 160, null), (600, 160, new(300, 400)), (300, 120, new(-200, 60)), (900, 80, new(1400, -300)), (90, 60, new(45, 200)), (700, 500, new(100, -200)), (400, 200, new(200, 100))];
        string file = Path.GetFullPath(Path.Combine(Files.Root, "alerts/capsules.js")); var ask = JsonSerializer.Serialize(sizes.Select(s => new { s.W, s.H, A = s.Aim is { } a ? new[] { a.X, a.Y } : null })); var start = new ProcessStartInfo(node) { RedirectStandardOutput = true, RedirectStandardError = true }; start.ArgumentList.Add("-e");
        start.ArgumentList.Add($"const c=require({JsonSerializer.Serialize(file)});const o=[];for(const k of ['bubble','cloud','sign','ribbon','burst','card','board','ticket'])for(const s of {ask})o.push(c.shape(k,s.W,s.H,s.A,5).map(x=>[x.tone||0,x.line||0,x.edge?1:0,x.open?1:0,...x.p.flat()]));console.log(JSON.stringify(o))"); using var p = Process.Start(start)!; string made = p.StandardOutput.ReadToEnd(), err = p.StandardError.ReadToEnd(); p.WaitForExit(); Check.True(p.ExitCode == 0, err);
        var page = JsonSerializer.Deserialize<double[][][]>(made)!; int n = 0; foreach (var k in Capsule.All) foreach (var (w, h, aim) in sizes)
        {
            var here = Capsule.Shape(k.Id, w, h, aim, 5); var there = page[n++]; Check.Equal(here.Count, there.Length, $"{k.Id} {w}x{h} pieces");
            for (int i = 0; i < here.Count; i++) { double[] flat = [here[i].Tone, here[i].Line, here[i].Edge ? 1 : 0, here[i].Closed ? 0 : 1, .. here[i].Points.SelectMany(q => new double[] { q.X, q.Y })]; Check.True(flat.Length == there[i].Length && flat.Zip(there[i]).All(q => Math.Abs(q.First - q.Second) < 0.06), $"{k.Id} {w}x{h} piece {i}"); }
        }
    }
    public void Capsules_hold_together() { foreach (var k in Capsule.All) foreach (var (w, h) in new[] { (5f, 5f), (40, 900), (1900, 30), (1900, 1000) }) foreach (var aim in new Vector2?[] { null, new(w / 2, h / 2), new(-5000, 9000), new(w, h) }) foreach (var piece in Capsule.Shape(k.Id, w, h, aim, 4)) Check.True(piece.Points.All(p => float.IsFinite(p.X) && float.IsFinite(p.Y)), $"{k.Id} {w}x{h}"); }
    public void Included_alerts_stay()
    {
        Check.True(Capsule.BackdropOrder.Order().SequenceEqual(Capsule.All.Select(k => k.Id).Order()), "every shape can be a backdrop");
        var b = new AlertBook(); int n = b.All.Count; foreach (var a in b.All.ToList()) { Check.True(a.Included, a.Name); b.Remove(a.Id); } Check.Equal(n, b.All.Count, "all still there"); Check.True(!b.DefaultsMissing, "none missing");
        b.Save(AlertBook.Blank(AlertKind.Cheer, "Mine", "x", "", "") with { Id = "" }); var own = b.All[^1]; Check.True(!own.Included, "own"); b.Remove(own.Id); Check.Equal(n, b.All.Count, "own one gone");
    }
    public void Capsule_and_formatting_are_saved()
    {
        string saved = ""; var b = new AlertBook(); b.Changed += t => saved = t; var a = b.Get("raid")!; b.Save(a with { Headline = a.Headline with { Text = "[b]Raid[/b]", Capsule = "cloud", Edge = "#112233", EdgeWidth = 7, Hug = false, Underline = true } }); var c = new AlertBook(); c.Read(saved); var x = c.Get("raid")!;
        Check.True(x.Headline is { Text: "[b]Raid[/b]", Capsule: "cloud", Edge: "#112233", EdgeWidth: 7, Hug: false, Underline: true }, x.Headline.ToString()); Check.True(!x["frame"].Visible, "no frame unless wanted");
    }
}

public class OwnWordsTests
{
    public void Nothing_is_said_that_was_not_written()
    {
        foreach (SubscriptionKind k in Enum.GetValues<SubscriptionKind>())
        {
            var f = new Farm(); f.Arrive("a"); CelebrationOnStage? on = null; f.W.Bus.Subscribe<CelebrationOnStage>(e => on = e); f.W.Bus.Post(new SubscriptionReceived("s" + k, new("a", "a"), k, 3, "", EventOrigin.Twitch)); f.Until(() => on != null, k.ToString()); Check.Equal("", on!.Message, $"{k}: no words");
        }
        var g = new Farm(); g.Arrive("b"); CelebrationOnStage? up = null; g.W.Bus.Subscribe<CelebrationOnStage>(e => up = e); g.Shows.BringToFront(new("b", "b")); g.Until(() => g.Shows.OnStage == "b", "up"); g.Run(3); Check.True(up is null or { Message: "", Title: "" } && g.Bubbles.Shown.Count == 0, "sent to the fence without a word");
    }
}

public class OwnAccountTests
{
    public void The_streamer_goes_to_the_front_of_the_list_once()
    {
        var t = new GameSettings().Twitch; Check.True(t.ListOwn(" TooManyHooks "), "added"); Check.True(t.IgnoredChatters.StartsWith("toomanyhooks, nightbot"), t.IgnoredChatters); Check.True(!t.ListOwn("toomanyhooks"), "once"); t.IgnoredChatters = "nightbot"; t.ListOwn("toomanyhooks"); Check.Equal("nightbot", t.IgnoredChatters, "taken out by hand stays out");
        t.IgnoredChatters = "nightbot, Other"; t.ListOwn("other"); Check.Equal("other, nightbot", t.IgnoredChatters, "moved, not doubled");
    }
}

public class LookRewardTests
{
    private readonly Farm _f = new(); private readonly LookRewards _l; private string _world = "ranch"; private bool _busy; private readonly List<string> _why = new();
    public LookRewardTests() { _l = new(_f.W.Bus, _f.W.Sim, _f.W.Store, new MemoryLog(), _f.Book, _f.Shows, new([new("ranch", "The Ranch"), new("candy", "Candy Land"), new("space", "Outer Space")], [new("plush", "Plush toy"), new("ink", "Ink drawing")], () => _world, () => _busy, (id, why) => { _world = id; _why.Add(why); }, new(PaletteCatalog.Load(Files.Read("palettes.json")))), new Random(1)); }
    private RewardResolved Redeem(string who, string id, string text = "") { _f.Redeem(who, id, text); _f.Run(0.1); _l.Tick(); return _f.Resolved[^1]; }

    public void A_viewer_changes_the_world()
    {
        Check.True(_f.Book.Get("change_world") is { Enabled: true, NeedsText: true }, "Twitch asks which"); Check.True(!Redeem("a", "change_world", "Moon base").Accepted && _world == "ranch", "unknown is refunded"); Check.True(!Redeem("a", "change_world", "ranch").Accepted, "already here");
        var r = Redeem("a", "change_world", "candy"); Check.True(r.Accepted && _world == "candy" && _why.Single() == "a redeemed it", r.Message); Check.True(!Redeem("b", "change_world", "space").Accepted && _world == "candy", "resting"); for (int i = 0; i < 125; i++) _f.Run(1); Check.True(Redeem("b", "change_world", "Outer space!").Accepted && _world == "space", "again after the rest");
    }
    public void It_waits_for_the_show_on_the_fence() { _f.Arrive("a"); _f.Shows.BringToFront(new("a", "a")); _f.Until(() => _f.Shows.OnStage == "a", "up"); Check.True(Redeem("b", "change_world", "candy").Accepted, "accepted"); Check.Equal("ranch", _world, "waits"); for (int i = 0; i < 70; i++) { _f.Run(1); _l.Tick(); } Check.Equal("candy", _world, "then changes"); }
    public void Colors_and_sizes_can_be_redeemed()
    {
        Check.True(_f.Book.Get("ostrich_color") is { Enabled: false, NeedsText: true } && _f.Book.Get("ostrich_size") is { Enabled: false, NeedsText: true }, "there, but off"); foreach (var id in new[] { "ostrich_color", "ostrich_size" }) _f.Book.Save(_f.Book.Get(id)! with { Enabled = true }); OstrichFarm.Core.Model.Appearance A() => _f.W.Store.P["a"].Appearance;
        Check.True(!Redeem("a", "ostrich_color", "nonsense").Accepted, "refund"); var r = Redeem("a", "ostrich_color", "turquoise"); Check.True(r.Accepted && A().Feather == "#3dbfb8" && _f["a"] != null, r.Message); Check.True(!Redeem("a", "ostrich_color", "turquoise").Accepted, "the same again is refunded"); Check.True(Redeem("a", "ostrich_size", "giant").Accepted && A().BodyScale == 1.4f, "giant");
        Check.Equal("choose what it changes", _f.Book.Save(new Reward { Title = "Empty", Kind = RewardKind.Build, Plan = new() }), "an empty one"); Check.Equal(null, _f.Book.Save(new Reward { Id = "built", Title = "Sky giant", Kind = RewardKind.Build, Plan = new() { Colors = "own", Feather = "#4aa3d8", Shape = "own", Size = 1.3f, Height = 1.2f } }), "built"); Check.True(!_f.Book.Get("built")!.NeedsText, "nothing to type");
        r = Redeem("a", "built"); Check.True(r.Accepted && A() is { Feather: "#4aa3d8", BodyScale: 1.3f, HeightScale: 1.2f }, r.Message); Check.True(!Redeem("a", "built").Accepted, "twice is refunded"); string saved = _f.Book.Write(); var again = RewardBook.From(null, null); again.Read(saved); Check.Equal(_f.Book.Get("built"), again.Get("built"), "survives a restart");
        Check.Equal(null, _f.Book.Save(new Reward { Id = "up", Title = "Grow", Kind = RewardKind.Size, Size = "bigger" }), "a step"); Check.True(Redeem("a", "up").Accepted && !Redeem("a", "up").Accepted && A().BodyScale == 1.4f, "until it cannot grow");
    }
    public void A_viewer_changes_their_own_look()
    {
        Check.True(!Redeem("a", "ostrich_look", "plush").Accepted, "off at first"); _f.Book.Save(_f.Book.Get("ostrich_look")! with { Enabled = true }); Check.True(Redeem("a", "ostrich_look", "plush").Accepted, "on"); Check.Equal("plush", _f.W.Store.P["a"].Appearance.Style, "kept"); Check.True(!Redeem("a", "ostrich_look", "plush toy").Accepted, "not twice"); Check.True(!Redeem("a", "ostrich_look", "[b]").Accepted, "nonsense");
    }
}
