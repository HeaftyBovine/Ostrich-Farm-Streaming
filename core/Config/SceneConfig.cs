using System.Numerics;

namespace OstrichFarm.Core.Config;

/// <summary>A scene as data. Every environment (farm, island, moon...) is one of these files plus its assets.</summary>
public sealed record SceneConfig
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    /// <summary>[minX, minZ, maxX, maxZ] of the walkable world.</summary>
    public float[] World { get; init; } = [];
    /// <summary>[minX, minZ, maxX, maxZ] of the enclosure that autonomous behavior stays inside.</summary>
    public float[] Enclosure { get; init; } = [];
    public float[] Spawn { get; init; } = [];
    public float[] Exit { get; init; } = [];
    public float[] Entry { get; init; } = [];
    public PresentationArea Presentation { get; init; } = new();
    /// <summary>Raised places for celebrations, in order of preference.</summary>
    public List<PerchConfig> Perches { get; init; } = new();
    public List<PoiConfig> Pois { get; init; } = new();
    /// <summary>Where the barn is climbed. The heights are measured on the building itself, because every world has another one.</summary>
    public RoofConfig? Roof { get; init; }
    public List<PropConfig> Props { get; init; } = new();
    public List<PropRun> Runs { get; init; } = new();
    public List<ScatterConfig> Scatter { get; init; } = new();
    public List<PathConfig> Paths { get; init; } = new();
    public List<CameraPresetConfig> Cameras { get; init; } = new();
    public LightingConfig Lighting { get; init; } = new();

    public static SceneConfig Load(string json, string source)
    {
        var s = Json.Parse<SceneConfig>(json, source);
        void Need(bool ok, string msg) { if (!ok) throw new ConfigException($"{source}: {msg}"); }
        Need(s.Id != "", "scene id is missing");
        Need(s.World.Length == 4 && s.World[0] < s.World[2] && s.World[1] < s.World[3], "world must be [minX, minZ, maxX, maxZ]");
        Need(s.Enclosure.Length == 4 && s.Enclosure[0] < s.Enclosure[2] && s.Enclosure[1] < s.Enclosure[3], "enclosure must be [minX, minZ, maxX, maxZ]");
        Need(s.Spawn.Length == 2 && s.Exit.Length == 2 && s.Entry.Length == 2, "spawn, entry and exit must be [x, z]");
        Need(s.Presentation.Position.Length == 2, "presentation position must be [x, z]");
        Need(s.Cameras.Count > 0, "at least one camera preset is required");
        Need(s.Pois.All(p => p.Slots.Count > 0 && p.Slots.All(q => q.Length == 2)), "every poi needs at least one [x, z] slot");
        Need(s.Props.All(p => p.Pos.Length == 2), "every prop needs a [x, z] pos");
        Need(s.Perches.All(p => p.Top.Length == 3 && p.Ground.Length == 2), "every perch needs top [x, y, z] and ground [x, z]");
        Need(s.Roof == null || s.Roof.Ground.Length == 2 && s.Roof.Area.Length == 4 && s.Roof.View.Length == 2 && s.Props.Any(p => p.Id == s.Roof.Prop), "the roof needs a prop, ground [x, z] and area [minX, minZ, maxX, maxZ]");
        var dup = s.AllProps().GroupBy(p => p.Id).FirstOrDefault(g => g.Count() > 1);
        Need(dup == null, $"object id '{dup?.Key}' is used more than once");
        return s;
    }

    /// <summary>Single props plus runs expanded into sections, each with its own stable id.</summary>
    public IEnumerable<PropConfig> AllProps()
    {
        foreach (var p in Props) yield return p;
        foreach (var r in Runs)
        {
            var a = new Vector2(r.From[0], r.From[1]); var b = new Vector2(r.To[0], r.To[1]);
            int n = Math.Max(1, (int)MathF.Round(Vector2.Distance(a, b) / r.Spacing));
            float yaw = MathF.Atan2(-(b.Y - a.Y), b.X - a.X) * 180f / MathF.PI;
            for (int i = 0; i < n; i++)
            {
                var c = Vector2.Lerp(a, b, (i + 0.5f) / n);
                yield return new PropConfig { Id = $"{r.Id}.{i + 1:00}", Type = r.Type, Pos = [c.X, c.Y], Yaw = yaw };
            }
        }
    }
}

public sealed record PropConfig
{
    public string Id { get; init; } = "";
    public string Type { get; init; } = "";
    public float[] Pos { get; init; } = [];
    public float Y { get; init; }
    public float Yaw { get; init; }
    public float Scale { get; init; } = 1;
}
public sealed record PropRun { public string Id { get; init; } = ""; public string Type { get; init; } = ""; public float[] From { get; init; } = []; public float[] To { get; init; } = []; public float Spacing { get; init; } = 2.5f; }
public sealed record ScatterConfig { public string Type { get; init; } = ""; public int Count { get; init; } public float[] Area { get; init; } = []; public float[] Scale { get; init; } = [0.8f, 1.2f]; public bool OutsideEnclosure { get; init; } public int Seed { get; init; } = 1; }
public sealed record PathConfig { public List<float[]> Points { get; init; } = new(); public float Width { get; init; } = 2; }
public sealed record PoiConfig { public string Id { get; init; } = ""; public string Type { get; init; } = ""; public float[] LookAt { get; init; } = []; public List<float[]> Slots { get; init; } = new(); }
public sealed record PerchConfig { public float[] Top { get; init; } = []; public float[] Ground { get; init; } = []; }
/// <summary>Ground: where the climb begins, [x, z]. Area: where on the building the ostrich may stand, [minX, minZ, maxX, maxZ]. Height: used until the building has been measured.</summary>
public sealed record RoofConfig { public string Prop { get; init; } = ""; public float[] Ground { get; init; } = []; public float[] Area { get; init; } = []; public float Height { get; init; } = 4; /** <summary>From where it is watched, [x, z].</summary> */ public float[] View { get; init; } = [0, 20]; }
public sealed record PresentationArea { public float[] Position { get; init; } = []; public float Radius { get; init; } = 2; }
public sealed record LightingConfig { public float TimeOfDay { get; init; } = 10; public bool Cycle { get; init; } public float CycleMinutes { get; init; } = 40; }
public sealed record CameraPresetConfig
{
    public string Name { get; init; } = "";
    public float[] Position { get; init; } = [0, 5, 20];
    public float[] Rotation { get; init; } = [-10, 0, 0];
    public float Fov { get; init; } = 45;
    public bool Orthographic { get; init; }
    public float OrthoSize { get; init; } = 14;
    public float Near { get; init; } = 0.1f;
    public float Far { get; init; } = 400;
    /// <summary>Transparent picture with the ostriches kept in a strip along the bottom.</summary>
    public bool Overlay { get; init; }
    /// <summary>Place and size are worked out from the shape of the picture instead of the numbers above.</summary>
    public bool AutoFit { get; init; }
}

/// <summary>What a kind of prop is. Colliders are boxes [cx, cy, cz, sx, sy, sz] in prop space.</summary>
public sealed record PropType { public string Model { get; init; } = ""; public List<float[]> Colliders { get; init; } = new(); }
public sealed record PropCatalog
{
    public Dictionary<string, PropType> Types { get; init; } = new();
    public static PropCatalog Load(string json, string source = "props.json")
    {
        var c = Json.Parse<PropCatalog>(json, source);
        foreach (var (k, t) in c.Types)
            if (t.Colliders.Any(b => b.Length != 6)) throw new ConfigException($"{source}: '{k}' colliders must have 6 numbers");
        return c;
    }
}
