using System.Text.RegularExpressions;

namespace OstrichFarm.Core.Config;

/// <summary>Light and sky of a world that has its own mood instead of the time of day.</summary>
public sealed record MoodConfig
{
    public string Sun { get; init; } = "#ffffff"; public float SunEnergy { get; init; } = 1; public float Elevation { get; init; } = 45; public float Azimuth { get; init; } = 30;
    public string Top { get; init; } = "#4390d8"; public string Horizon { get; init; } = "#cde6f2"; public string Ambient { get; init; } = "#ffffff"; public float AmbientEnergy { get; init; } = 0.7f;
    public string? Fog { get; init; } public float FogBegin { get; init; } = 38; public float FogEnd { get; init; } = 170; public float FogDensity { get; init; } = 0.62f;
    public float Stars { get; init; } public bool Glow { get; init; }
}
public sealed record WeatherConfig { public string Shape { get; init; } = "dot"; public int Count { get; init; } = 300; public List<string> Colors { get; init; } = ["#ffffff"]; public float Size { get; init; } = 0.1f; public float Fall { get; init; } = 1.5f; public float Wind { get; init; } = 0.5f; public float Glow { get; init; } public float Height { get; init; } = 14; public float Opacity { get; init; } = 1; }
public sealed record LampConfig { public float[] Position { get; init; } = []; public string Color { get; init; } = "#ffffff"; public float Energy { get; init; } = 2; public float Range { get; init; } = 9; }

/// <summary>A look for the farm. Objects keep their places, so ostriches, cameras and shows carry on through a change.</summary>
public sealed record WorldConfig
{
    public string Id { get; init; } = ""; public string Name { get; init; } = ""; public string Group { get; init; } = "Genres";
    /// <summary>Colour of the control window while this world is shown.</summary>
    public string Accent { get; init; } = "#f0b44c";
    /// <summary>Number of the effect in transitions.gdshader. Unique per world.</summary>
    public int Transition { get; init; }
    public string[] Ground { get; init; } = ["#6c8c40", "#99a854", "#b38c61", "#ccab7d"];
    public string[] Grass { get; init; } = ["#66853b", "#b3bf61"]; public float GrassDensity { get; init; } = 1;
    /// <summary>Changes colours of the farm's own models: from, to.</summary>
    public Dictionary<string, string> Recolor { get; init; } = new();
    public float Trees { get; init; } = 1; public float Hills { get; init; } = 1; public float Rise { get; init; } = 1; public string? Water { get; init; }
    public float Hour { get; init; } = 15.5f; public MoodConfig? Mood { get; init; } public bool Clouds { get; init; } = true; public string Cloud { get; init; } = "#ffffff";
    /// <summary>What stands where the tractor stands, and what it leaves on the ground.</summary>
    public OstrichFarm.Core.Simulation.RideConfig Ride { get; init; } = new();
    /// <summary>The scattered rocks are gravestones or the like: they fall over instead of sliding.</summary>
    public bool ToppleRocks { get; init; }
    public string SignFont { get; init; } = ""; public List<WorldText> Texts { get; init; } = new();
    public List<PizzaConfig> Pizzas { get; init; } = new();
    public WeatherConfig? Weather { get; init; } public List<LampConfig> Lamps { get; init; } = new();
}

public sealed partial record WorldCatalog
{
    public List<WorldConfig> Worlds { get; init; } = new();
    /// <summary>Texts that stand in every world.</summary>
    public List<WorldText> Texts { get; init; } = new();
    public IEnumerable<WorldText> AllTexts() => Texts.Concat(Worlds.SelectMany(w => w.Texts));
    public WorldConfig? Get(string? id) => Worlds.FirstOrDefault(w => w.Id == id);

    public static WorldCatalog Load(string json, string source = "worlds.json")
    {
        var c = Json.Parse<WorldCatalog>(json, source);
        void Need(bool ok, string m) { if (!ok) throw new ConfigException($"{source}: {m}"); }
        Need(c.Get("farm") != null, "the world 'farm' is required");
        foreach (var w in c.Worlds)
        {
            Need(w.Id != "" && w.Name != "" && c.Worlds.Count(x => x.Id == w.Id) == 1, $"world '{w.Id}' needs a unique id and a name");
            Need(c.Worlds.Count(x => x.Transition == w.Transition) == 1, $"transition {w.Transition} is used by more than one world");
            Need(w.Ground.Length == 4 && w.Grass.Length == 2, $"world '{w.Id}' needs 4 ground and 2 grass colours");
            var m = w.Mood; var colours = w.Ground.Concat(w.Grass).Concat(w.Recolor.Keys).Concat(w.Recolor.Values).Append(w.Cloud).Append(w.Accent).Concat(w.Lamps.Select(l => l.Color)).Concat(w.Weather?.Colors ?? []).Concat(m == null ? [] : [m.Sun, m.Top, m.Horizon, m.Ambient, m.Fog ?? m.Horizon]).Append(w.Water ?? "#000000");
            foreach (var h in colours) Need(Hex().IsMatch(h), $"world '{w.Id}' has the invalid colour '{h}'");
            Need(w.Pizzas.All(p => p.Id != "" && p.Name != "" && p.Position.Length == 3 && p.Radius > 0 && w.Pizzas.Count(x => x.Id == p.Id) == 1), $"world '{w.Id}' has a pizza without a unique id, a name, a position or a size");
            Need(w.Lamps.All(l => l.Position.Length == 3) && w.Lamps.Count <= 6, $"world '{w.Id}' may have at most 6 lamps, each with [x, y, z]");
        }
        foreach (var t in c.AllTexts()) Need(t.Id != "" && t.Position.Length == 3 && c.AllTexts().Count(x => x.Id == t.Id) == 1, $"text '{t.Id}' needs a unique id and a position");
        return c;
    }
    [GeneratedRegex("^#[0-9a-fA-F]{6}$")] private static partial Regex Hex();
}
