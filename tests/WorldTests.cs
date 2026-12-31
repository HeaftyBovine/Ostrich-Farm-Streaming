using OstrichFarm.Core.Config;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Tests;

public class WorldTests
{
    private readonly WorldSettings _w = new() { Delay = 3 }; private readonly WorldSelector _s; private double _t;
    public WorldTests() { _w.Rules.AddRange([new() { Program = "Cowboy.exe", World = "western" }, new() { Program = @"C:\Games\Space\ship.EXE", World = "scifi" }]); _s = new(() => _w); }
    private string After(double s, string? front, params string[] running) { string r = ""; for (double e = _t + s; _t <= e; _t += 0.5) r = _s.Decide(running.ToHashSet(), front, _t); return r; }

    public void Pizza_signs_keep_their_toppings()
    {
        var w = WorldCatalog.Load(Files.Read("worlds.json")).Get("pizza")!; var s = new PizzaSettings(); Check.True(w.Pizzas.Count == 4 && w.Pizzas.All(p => s.Of(p.Id).Contains("pineapple")), "pineapple is standard");
        s.Set("entrance", "olive", true); s.Set("entrance", "ham", false); Check.True(s.Of("entrance").SequenceEqual(["pineapple", "olive"]) && s.Of("roof").SequenceEqual(Pizza.Standard), "one sign alone"); s.Signs["roof"] = []; s.Signs["gate"] = ["poison", "ham", "ham"]; s.Amount = 99; s.Normalize(); Check.True(s.Of("roof").Count == 0 && s.Of("gate").SequenceEqual(["ham"]) && s.Amount == 2, "cleaned");
        foreach (var p in w.Pizzas) { var spots = Pizza.Spots(p, 2, 1); Check.True(spots.Count > 5 && spots.Any(q => q.Topping == 1) && spots.SequenceEqual(Pizza.Spots(p, 2, 1)), p.Id + " spots"); Check.True(spots.All(q => p.Width > 0 ? Math.Abs(q.X) < q.Y * 0.5f && q.Y < 0.95f : q.X * q.X + q.Y * q.Y < 0.8f && Math.Abs(q.Y) >= p.Free), p.Id + " stays on the pizza"); } Check.Equal(0, Pizza.Spots(w.Pizzas[0], 0, 1).Count, "plain");
        foreach (var (id, _) in Pizza.Toppings) Check.True(File.Exists(Path.Combine(Files.Root, "assets", "models", "worlds", $"pizza_top_{id}.glb")), id);
    }
    public void Catalog_has_every_requested_world_with_its_own_transition()
    {
        var c = WorldCatalog.Load(Files.Read("worlds.json")); foreach (var id in "farm western horror scifi cyberpunk magic new_year lunar_new_year valentines mardi_gras st_patricks easter eid fourth_of_july halloween day_of_the_dead diwali thanksgiving hanukkah christmas kwanzaa".Split(' ')) Check.True(c.Get(id) != null, id);
        Check.Equal(c.Worlds.Count, c.Worlds.Select(w => w.Transition).Distinct().Count(), "unique transitions"); Check.Info = $"{c.Worlds.Count} worlds";
        string shader = File.ReadAllText(Path.Combine(Files.Root, "assets", "shaders", "transitions.gdshader")); foreach (var w in c.Worlds) Check.True(shader.Contains($"vec4 world_{w.Transition}("), $"transition of {w.Id} exists");
    }
    public void Catalog_rejects_mistakes()
    {
        string ok = """{"worlds":[{"id":"farm","name":"F","transition":0},{"id":"b","name":"B","transition":1}]}"""; WorldCatalog.Load(ok);
        foreach (var bad in new[] { ok.Replace("\"transition\":1", "\"transition\":0"), ok.Replace("\"farm\"", "\"x\""), ok.Replace("\"id\":\"b\"", "\"id\":\"farm\""), ok.Replace("\"name\":\"B\"", "\"name\":\"B\",\"accent\":\"red\"") }) { bool threw = false; try { WorldCatalog.Load(bad); } catch (ConfigException) { threw = true; } Check.True(threw, bad); }
    }
    public void Program_names_are_compared_without_path_case_or_extension() { Check.Equal("witcher3", WorldSelector.Normalize("\"C:\\Games\\The Witcher\\Witcher3.EXE\""), "path"); Check.Equal("witcher3", WorldSelector.Normalize(" witcher3 "), "bare"); Check.Equal("a.b", WorldSelector.Normalize("a.b.exe"), "dots"); Check.Equal("", WorldSelector.Normalize(" "), "empty"); }
    public void Program_changes_the_world_and_closing_it_brings_yours_back() { Check.Equal("farm", After(5, "obs64", "obs64"), "nothing listed runs"); Check.Equal("western", After(5, "cowboy", "obs64", "cowboy"), "started"); Check.Equal("western", After(20, "obs64", "obs64", "cowboy"), "OBS in front changes nothing"); Check.Equal("farm", After(5, "obs64", "obs64"), "closed"); }
    public void Program_in_front_wins() { Check.Equal("western", After(5, null, "cowboy", "ship"), "first rule without a front program"); Check.Equal("scifi", After(5, "ship", "cowboy", "ship"), "front"); Check.Equal("scifi", After(5, "chrome", "cowboy", "ship", "chrome"), "keeps it"); }
    public void Short_visits_are_ignored() { After(1, null); Check.Equal("farm", After(1.5, "cowboy", "cowboy"), "launcher flash"); Check.Equal("farm", After(6, null), "gone again"); }
    public void Manual_choice_holds_until_the_program_changes() { After(5, "cowboy", "cowboy"); _s.Choose("horror"); Check.Equal("horror", After(30, "cowboy", "cowboy"), "holds"); Check.Equal("farm", _w.Current, "your own world is untouched"); Check.Equal("scifi", After(5, "ship", "ship"), "next program"); Check.Equal("farm", After(5, null), "closed"); _s.Choose("magic"); Check.Equal("magic", After(1, null), "without a program it becomes your own"); }
    public void Automatic_can_be_switched_off() { After(5, "cowboy", "cowboy"); _w.AutoSwitch = false; Check.Equal("farm", After(5, "cowboy", "cowboy"), "off"); _w.AutoSwitch = true; _w.Rules[0].Enabled = false; Check.Equal("farm", After(5, "cowboy", "cowboy"), "rule off"); }
}
