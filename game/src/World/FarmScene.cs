using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Model;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.World;

/// <summary>
/// What each camera sees. The normal view shows everything on the first layer. The camera of the bottom overlay source shows
/// only what is also on the second, and has a third for things that nobody else may see.
/// </summary>
public static class Layers
{
    public const uint Both = 3, OnlyBottom = 4, NormalCamera = 0xFFFFF & ~OnlyBottom, BottomCamera = 2 | OnlyBottom;
    public static void Set(Node n, uint layers) { if (n is VisualInstance3D v) v.Layers = v is Light3D ? 7 : layers; foreach (var c in n.GetChildren()) Set(c, layers); }
}

/// <summary>Builds the environment described by a SceneConfig. Contains nothing specific to the farm except props that move.</summary>
public sealed partial class FarmScene : Node3D
{
    private AssetLibrary _assets = null!;
    private SettingsService _settings = null!;
    private MeshInstance3D _rotor = null!;
    private WorldModels _models = null!;
    private readonly Weather _weather = new();
    private readonly List<(MultiMeshInstance3D Node, ScatterConfig Config)> _scatter = new();
    private readonly MeshInstance3D _arch = new(), _deco = new(), _back = new(), _water = new();
    private readonly List<OmniLight3D> _lamps = new();
    private MeshInstance3D _ground = null!;
    private ShaderMaterial _groundLook = null!, _grassLook = null!;
    private float _weatherAmount = -1;
    public WorldConfig World { get; private set; } = new() { Id = "farm", Name = "The Farm" };
    private readonly List<MeshInstance3D> _clouds = new();
    private readonly List<Node3D> _groundOnly = new();
    private MultiMeshInstance3D? _grass;
    private int _grassTotal;

    public SceneConfig Config { get; private set; } = null!;
    public GodotNavigation Navigation { get; } = new();
    public DayLight Light { get; } = new();
    public Dictionary<string, MeshInstance3D> Objects { get; } = new();

    public void Setup(SceneConfig config, AssetLibrary assets, SettingsService settings, WorldConfig world)
    {
        (Config, _assets, _settings, World) = (config, assets, settings, world); _models = new WorldModels(assets); _models.Begin(world.Id);
        Name = "Scene";
        AddChild(Navigation);
        AddChild(Light);
        Light.Setup(config.Lighting);
        Navigation.SetWorld(config.World);
        BuildTerrain();
        foreach (var p in config.AllProps()) AddProp(p);
        foreach (var s in config.Scatter) AddScatter(s);
        AddClouds(); AddChild(_weather); AddChild(_shadows); AddChild(_lowShadows); AddChild(Pizzas); foreach (var n in new[] { _arch, _deco, _back, _water }) AddChild(n);
        _water.Mesh = new PlaneMesh { Size = new Vector2(400, 400) }; _water.CastShadow = _back.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        SetWorld(world);
        settings.Changed += Apply;
        Apply();
        Navigation.Rebake();
    }

    private void AddProp(PropConfig p)
    {
        var at = new Transform3D(Basis.FromEuler(new Vector3(0, Mathf.DegToRad(p.Yaw), 0)).Scaled(Vector3.One * p.Scale), new Vector3(p.Pos[0], p.Y, p.Pos[1]));
        var m = new MeshInstance3D { Name = p.Id.Replace('.', '_'), Mesh = _assets.MeshFor(p.Type), Transform = at };
        AddChild(m);
        Objects[p.Id] = m;
        if (p.Y < 0.5f) Navigation.SetObstacle(p.Id, at, _assets.Type(p.Type));
        _types[p.Id] = p.Type;
        if (p.Type == "windmill")
        {
            _rotor = new MeshInstance3D { Mesh = _assets.MeshFor("windmill_rotor"), Position = new Vector3(0, 8.1f, 0.55f) };
            m.AddChild(_rotor);
        }
    }

    private readonly Dictionary<string, string> _types = new();
    /// <summary>The shape of the building that can be climbed.</summary>
    public HeightMap? Barn() => Config.Roof is { } r && Objects.GetValueOrDefault(r.Prop) is { } m ? new HeightMap(m.Mesh, m.Transform) : null;
    /// <summary>Raised when all objects have their new look.</summary>
    public event Action? WorldChanged;
    public IEnumerable<(MultiMeshInstance3D Node, ScatterConfig Config)> Scattered => _scatter;

    /// <summary>Changes the look of everything at once. Places, paths and obstacles stay the same, so nobody in the farm is interrupted.</summary>
    public void SetWorld(WorldConfig w)
    {
        World = w; _models.Begin(w.Id);
        foreach (var (id, m) in Objects) m.Mesh = _models.For(w, _types[id]);
        _rotor.Mesh = _models.For(w, "windmill_rotor"); _rotor.Visible = !WorldModels.Replaces(w.Id, "windmill") || WorldModels.Replaces(w.Id, "windmill_rotor");
        void Extra(MeshInstance3D n, string part, Vector3 at, float yaw) { n.Mesh = _models.Extra(w.Id, part); n.Visible = n.Mesh != null; n.Position = at; n.RotationDegrees = new Vector3(0, yaw, 0); }
        Extra(_arch, "arch", new Vector3(15, 0, 2), -90); var barn = Config.Props.First(p => p.Type == "barn"); Extra(_deco, "deco", new Vector3(barn.Pos[0], 0, barn.Pos[1]), 0);
        _groundOnly.Remove(_back); _groundOnly.Add(_back); Extra(_back, "back", new Vector3(0, Math.Max(0, Height(0, -64)) - 1.2f, -64), 0);
        _ground.Mesh = GroundMesh(); _far = _back.Mesh is { } far ? new HeightMap(far, _back.Transform, 0.5f, true) : null; for (int i = 0; i < 4; i++) _groundLook.SetShaderParameter(new[] { "grass_a", "grass_b", "dirt_a", "dirt_b" }[i], new Color(w.Ground[i]));
        _grassLook.SetShaderParameter("base_color", new Color(w.Grass[0])); _grassLook.SetShaderParameter("tip_color", new Color(w.Grass[1]));
        _water.Visible = w.Water != null; if (w.Water != null) _water.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(w.Water), Roughness = 0.15f, MetallicSpecular = 0.5f }; _water.Position = new Vector3(0, -0.55f, -20);
        foreach (var (n, c) in _scatter) Scatter(n, c);
        foreach (var c in _clouds) { c.Mesh = _models.For(w, "cloud"); c.SetInstanceShaderParameter("tint", new Color(w.Cloud)); }
        foreach (var l in _lamps) l.QueueFree(); _lamps.Clear();
        foreach (var l in w.Lamps) { var o = new OmniLight3D { Position = new Vector3(l.Position[0], l.Position[1], l.Position[2]), LightColor = new Color(l.Color), LightEnergy = l.Energy, OmniRange = l.Range, ShadowEnabled = false }; AddChild(o); _lamps.Add(o); }
        Light.SetWorld(w); _weatherAmount = -1; Apply(); WorldChanged?.Invoke();
    }

    private void AddScatter(ScatterConfig s)
    {
        var node = new MultiMeshInstance3D(); AddChild(node); _groundOnly.Add(node); _scatter.Add((node, s));
    }

    private void Scatter(MultiMeshInstance3D node, ScatterConfig s)
    {
        bool tree = s.Type.StartsWith("tree"); int count = tree ? (int)(s.Count * World.Trees) : s.Count;
        var rng = new Rng((ulong)s.Seed); var e = Config.Enclosure; var spots = new List<Transform3D>();
        for (int tries = 0; spots.Count < count && tries < count * 20; tries++)
        {
            float x = rng.Range(s.Area[0], s.Area[2]), z = rng.Range(s.Area[1], s.Area[3]);
            if (s.OutsideEnclosure && x > e[0] - 3 && x < e[2] + 3 && z > e[1] - 3 && z < e[3] + 2.5f) continue;
            if (PathDistance(x, z) < 2.2f || Height(x, z) < -0.35f) continue;
            if (Config.Props.Any(p => new Vector2(p.Pos[0] - x, p.Pos[1] - z).Length() < (p.Type is "barn" or "silo" or "windmill" ? 5 : 2))) continue;
            float k = rng.Range(s.Scale[0], s.Scale[1]);
            spots.Add(new Transform3D(Basis.FromEuler(new Vector3(0, rng.Range(0, Mathf.Tau), 0)).Scaled(new Vector3(k, k * rng.Range(0.88f, 1.15f), k)), new Vector3(x, Height(x, z) - 0.05f, z)));
        }
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = _models.For(World, s.Type), InstanceCount = spots.Count };
        for (int i = 0; i < spots.Count; i++) mm.SetInstanceTransform(i, spots[i]);
        node.Multimesh = mm;
    }

    // ---- Ground ----------------------------------------------------------------------------------

    /// <summary>Flat where ostriches walk, rolling hills beyond.</summary>
    private float Height(float x, float z)
    {
        var w = Config.World;
        float d = new Vector2(Math.Max(Math.Max(w[0] - x, x - w[2]), 0), Math.Max(Math.Max(w[1] - z, z - w[3]), 0)).Length();
        float k = Mathf.SmoothStep(4, 45, d);
        float hills = 2.2f * Mathf.Sin(x * 0.055f + 1.3f) + 2.6f * Mathf.Sin(z * 0.06f + x * 0.02f) + 1.2f * Mathf.Sin(x * 0.13f - z * 0.09f);
        // Rising towards the back frames the farm and hides the edge of the world.
        if (World.Hills < 0) return k * (World.Hills * 5f + 0.4f * hills * 0.3f); // falls away under the sea
        return k * ((hills + 1.5f) * World.Hills + Math.Max(0, -z - 25) * 0.13f * World.Rise);
    }

    private const int Cells = 100; private const float Wide = 220, Middle = -20;
    /// <summary>Height of the land as it is drawn: the corners of each triangle joined by a flat surface.</summary>
    private float Land(float x, float z)
    {
        var w = Config.World; if (x > w[0] && x < w[2] && z > w[1] && z < w[3]) return 0;
        const float q = Wide / Cells; float u = (x + Wide / 2) / q, v = (z - Middle + Wide / 2) / q; int i = Math.Clamp((int)MathF.Floor(u), 0, Cells - 1), j = Math.Clamp((int)MathF.Floor(v), 0, Cells - 1); float a = Math.Clamp(u - i, 0, 1), b = Math.Clamp(v - j, 0, 1);
        float H(int ii, int jj) => _land[jj * (Cells + 1) + ii];
        return a + b <= 1 ? H(i, j) * (1 - a - b) + H(i + 1, j) * a + H(i, j + 1) * b : H(i + 1, j + 1) * (a + b - 1) + H(i, j + 1) * (1 - a) + H(i + 1, j) * (1 - b);
    }
    private readonly float[] _land = new float[(Cells + 1) * (Cells + 1)]; private HeightMap? _far;
    /// <summary>What the vehicle drives on: the land, and the mountains and buildings in the distance.</summary>
    public float Surface(float x, float z) { float y = Land(x, z); return _far?.On(x, z, y) ?? y; }
    /// <summary>Where the vehicle may go: all over the hills, always well inside the land that exists. In a world surrounded by water, to the beach.</summary>
    public float[] DriveArea { get { var w = Config.World; return World.Water != null ? [w[0] - 12, w[1] - 12, w[2] + 12, w[3] + 12] : [-98, -118, 98, 76]; } }

    private float PathDistance(float x, float z)
    {
        var p = new Vector2(x, z); float best = 1e9f;
        foreach (var path in Config.Paths)
            for (int i = 0; i + 1 < path.Points.Count; i++)
            {
                Vector2 a = new(path.Points[i][0], path.Points[i][1]), b = new(path.Points[i + 1][0], path.Points[i + 1][1]);
                best = Math.Min(best, Geometry2D.GetClosestPointToSegment(p, a, b).DistanceTo(p) - path.Width / 2);
            }
        return best;
    }

    private ArrayMesh GroundMesh()
    {
        const int n = Cells; const float size = Wide;
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        for (int j = 0; j <= n; j++)
            for (int i = 0; i <= n; i++)
            {
                float x = (i / (float)n - 0.5f) * size, z = (j / (float)n - 0.5f) * size + Middle;
                float y = _land[j * (n + 1) + i] = Height(x, z); st.AddVertex(new Vector3(x, y, z));
            }
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i, b = a + n + 1;
                foreach (int k in new[] { a, a + 1, b, a + 1, b + 1, b }) st.AddIndex(k);
            }
        st.GenerateNormals();
        return st.Commit();
    }

    private void BuildTerrain()
    {
        const int res = 384; var w = Config.World; var area = new Rect2(w[0] - 6, w[1] - 6, w[2] - w[0] + 34, w[3] - w[1] + 14);
        var mask = Image.CreateEmpty(res, res, false, Image.Format.L8);
        for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float d = PathDistance(area.Position.X + (x + 0.5f) / res * area.Size.X, area.Position.Y + (y + 0.5f) / res * area.Size.Y);
                float v = Math.Clamp(0.5f - d * 0.8f, 0, 1);
                mask.SetPixel(x, y, new Color(v, v, v));
            }
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/terrain.gdshader") };
        mat.SetShaderParameter("dirt_mask", ImageTexture.CreateFromImage(mask));
        mat.SetShaderParameter("mask_area", new Vector4(area.Position.X, area.Position.Y, area.Size.X, area.Size.Y));
        mat.SetShaderParameter("noise", ImageTexture.CreateFromImage(Noise(256)));
        _groundLook = mat; var ground = _ground = new MeshInstance3D { Name = "Ground", MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(ground); _groundOnly.Add(ground);
        BuildGrass();
    }

    private static Image Noise(int size)
    {
        var img = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.02f, FractalOctaves = 4, Seed = 3 }.GetSeamlessImage(size, size);
        img.GenerateMipmaps();
        return img;
    }

    private void BuildGrass()
    {
        // One tuft of five bent blades.
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        var rng = new Rng(5);
        for (int i = 0; i < 5; i++)
        {
            float a = i * 1.257f + rng.Range(-0.3f, 0.3f), h = rng.Range(0.13f, 0.27f), lean = rng.Range(0.03f, 0.10f);
            var side = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.022f; var outw = new Vector3(-side.Z, 0, side.X).Normalized();
            var root = outw * rng.Range(0.01f, 0.07f);
            void P(Vector3 v, float t) { st.SetNormal(Vector3.Up); st.SetColor(Colors.White); st.SetUV(new Vector2(0, t)); st.AddVertex(v); }
            var mid = root + outw * lean * 0.35f + Vector3.Up * h * 0.55f; var tip = root + outw * lean + Vector3.Up * h;
            P(root - side, 0); P(root + side, 0); P(mid + side * 0.8f, 0.55f);
            P(root - side, 0); P(mid + side * 0.8f, 0.55f); P(mid - side * 0.8f, 0.55f);
            P(mid - side * 0.8f, 0.55f); P(mid + side * 0.8f, 0.55f); P(tip, 1);
        }
        var mesh = st.Commit(); _grassLook = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/grass.gdshader") }; mesh.SurfaceSetMaterial(0, _grassLook);

        var spots = new List<Transform3D>(); var blocked = Config.AllProps().Where(p => p.Type is not "fence").ToList();
        for (int i = 0; i < 26000; i++)
        {
            float x = rng.Range(-34, 40), z = rng.Range(-26, 17);
            if (PathDistance(x, z) < 0.25f || blocked.Any(p => p.Type == "barn" ? Math.Abs(p.Pos[0] - x) < 4.2f && Math.Abs(p.Pos[1] - z) < 3.3f : new Vector2(p.Pos[0] - x, p.Pos[1] - z).LengthSquared() < 0.35f)) continue;
            // Grazed short inside the enclosure, taller along fences and outside.
            var e = Config.Enclosure; bool inside = x > e[0] && x < e[2] && z > e[1] && z < e[3];
            if (inside && rng.Unit() < 0.45f) continue;
            float k = rng.Range(0.7f, 1.3f) * (inside ? 0.75f : 1.25f);
            spots.Add(new Transform3D(Basis.FromEuler(new Vector3(0, rng.Range(0, Mathf.Tau), 0)).Scaled(Vector3.One * k), new Vector3(x, Height(x, z), z)));
        }
        _grassTotal = spots.Count;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh, InstanceCount = spots.Count };
        for (int i = 0; i < spots.Count; i++) { mm.SetInstanceTransform(i, spots[i]); mm.SetInstanceCustomData(i, new Color(rng.Unit(), 0, 0)); }
        _grass = new MultiMeshInstance3D { Name = "Grass", Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_grass);
    }

    private void AddClouds()
    {
        var rng = new Rng(9);
        for (int i = 0; i < 9; i++)
        {
            var c = new MeshInstance3D
            {
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3(rng.Range(-110, 110), rng.Range(26, 44), rng.Range(-125, -75)), Scale = Vector3.One * rng.Range(1.8f, 4f),
            };
            AddChild(c); _clouds.Add(c); _groundOnly.Add(c);
        }
    }

    // Only the strip where ostriches walk. Further back, shadows of trees and buildings would float above it.
    private readonly MeshInstance3D _lowShadows = new() { Name = "BottomShadowGround", Visible = false, Layers = Layers.OnlyBottom, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(0, 0.005f, 5.7f), Mesh = new PlaneMesh { Size = new Vector2(60, 7.5f) } };
    public PizzaSigns Pizzas { get; } = new() { Name = "Pizzas" };
    private bool _low; /// <summary>True while the bottom overlay source is being watched.</summary>
    public bool BottomView { get => _low; set { if (_low == value) return; _low = value; _lowShadows.MaterialOverride ??= _shadows.MaterialOverride; Apply(); } }
    private bool _stageInUse;
    /// <summary>Set by Main while somebody is on the front fence or on the way there.</summary>
    public bool StageInUse { set { if (_stageInUse == value) return; _stageInUse = value; if (Bare || _low) Apply(); } }
    /// <summary>True while buildings and other objects are hidden.</summary>
    public bool Bare { get; private set; }
    /// <summary>Invisible ground that only shows the shadows falling on it, for a transparent picture.</summary>
    private readonly MeshInstance3D _shadows = new() { Name = "ShadowGround", Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(0, 0.005f, 0), Mesh = new PlaneMesh { Size = new Vector2(60, 40) }, MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/shadow_ground.gdshader"), RenderPriority = -10 } };

    private void Apply()
    {
        var all = _settings.Current; var p = all.Performance; bool transparent = all.SeeThrough, strip = all.Overlay.Active, bare = strip && all.Overlay.Scenery != OverlayScenery.Everything;
        // The overlay view keeps the front fence, or brings it back for as long as somebody needs it to stand on.
        bool front = all.Overlay.Scenery == OverlayScenery.FrontFence || _stageInUse; Bare = bare;
        foreach (var (id, m) in Objects) { bool own = front && id.StartsWith("fence.front"); m.Visible = !bare || own; m.Layers = own || all.Overlay.Scenery == OverlayScenery.Everything ? Layers.Both : 1; }
        Pizzas.Show(World, all.Worlds.Pizza, _models, _rotor); Pizzas.Visible = !bare;
        _arch.Layers = _deco.Layers = all.Overlay.Scenery == OverlayScenery.Everything ? Layers.Both : 1; _lowShadows.Visible = _low && all.Overlay.Shadows;
        foreach (var l in _lamps) l.Visible = !bare; _arch.Visible = !bare && _arch.Mesh != null; _deco.Visible = !bare && _deco.Mesh != null; _weather.Visible = !strip;
        // In the overlay view the fence's own shadow would only be a dotted line along the bottom edge.
        _shadows.Position = new Vector3(0, 0.005f, strip ? -10.55f : 0); _shadows.Visible = transparent && (!strip || all.Overlay.Shadows);
        // In transparent mode only the ostriches and the farm objects stay visible.
        foreach (var n in _groundOnly) n.Visible = !transparent; foreach (var c in _clouds) c.Visible = !transparent && World.Clouds; _back.Visible = !transparent && _back.Mesh != null; _water.Visible = !transparent && World.Water != null;
        if (_weatherAmount != p.WeatherAmount) { _weatherAmount = p.WeatherAmount; _weather.Set(World.Weather, p.WeatherAmount); }
        if (_grass != null)
        {
            _grass.Multimesh.VisibleInstanceCount = (int)(_grassTotal * p.GrassDensity * World.GrassDensity);
            _grass.Visible = !transparent && p.GrassDensity * World.GrassDensity > 0;
        }
        Light.Apply(p.ShadowQuality, transparent, all.Graphics);
    }

    /// <summary>For making the pictures of the Welcome page: only one layer of the scene is left. Meant for a farm that is thrown away afterwards.</summary>
    public void Dismantle(string part, Color behind)
    {
        Light.Backdrop(behind); bool Near(Vector3 p) => p.Z > 9.35f; foreach (var x in GetChildren().OfType<Node3D>()) if (x is not DayLight) x.Visible = part == "land" && x.Visible && x != _water && x != _weather; foreach (var c in _clouds) c.Visible = false; _rotor.Visible = false;
        if (part == "cloud") { _clouds[0].Visible = true; _clouds[0].Position = new Vector3(0, 30, -60); _clouds[0].Scale = Vector3.One * 3.2f; }
        if (part != "front") return; foreach (var (id, m) in Objects) m.Visible = id.StartsWith("fence.front");
        foreach (var g in _scatter.Select(s => s.Node).Append(_grass)) { if (g == null) continue; g.Visible = true; var mm = g.Multimesh; for (int i = 0; i < mm.InstanceCount; i++) { var t = mm.GetInstanceTransform(i); if (!Near(t.Origin)) mm.SetInstanceTransform(i, t.Scaled(Vector3.One * 0.0001f)); } }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _rotor.RotateZ(-0.7f * dt);
        foreach (var c in _clouds) { var q = c.Position; q.X += 0.5f * dt; if (q.X > 120) q.X = -120; c.Position = q; }
    }
}

/// <summary>Sun, sky and ambient light for any time of day.</summary>
public sealed partial class DayLight : Node3D
{
    private readonly DirectionalLight3D _sun = new() { ShadowEnabled = true, LightAngularDistance = 0.6f, Layers = 7 }; // all layers: cameras skip lights outside theirs
    private readonly ProceduralSkyMaterial _sky = new() { SunAngleMax = 18, SunCurve = 0.12f, GroundCurve = 0.05f };
    private readonly Godot.Environment _env = new();
    /// <summary>The same light without sky, fog and glow, for the bottom overlay source.</summary>
    public Godot.Environment Clear { get; } = new() { BackgroundMode = Godot.Environment.BGMode.ClearColor, AmbientLightSource = Godot.Environment.AmbientSource.Color, TonemapMode = Godot.Environment.ToneMapper.Filmic, TonemapWhite = 3.2f };
    private bool _transparent;
    private MoodConfig? _mood; private (float Begin, float End, float Density) _fog = (38, 170, 0.62f);
    private static ImageTexture? _stars;

    public float Hour { get; private set; }
    public bool Cycle { get; set; }
    public float CycleMinutes { get; set; } = 40;
    public bool IsNight => _mood == null && (Hour < 5.5f || Hour > 20f);
    /// <summary>True when the world brings its own light and the time of day has no effect.</summary>
    public bool Fixed => _mood != null;

    // hour, sun colour, energy, sky top, horizon, ambient energy
    private static readonly (float H, string Sun, float E, string Top, string Hor, float A)[] Keys =
    [
        (0f, "#8ea6d8", 0.35f, "#0d1730", "#26365a", 0.50f), (5f, "#8ea6d8", 0.35f, "#16223f", "#4a4a6b", 0.50f),
        (6.3f, "#ffb98a", 0.75f, "#5c7fb0", "#f3bd96", 0.60f), (8.5f, "#ffe9c9", 1.15f, "#4f94d2", "#cfe4ee", 0.72f),
        (13f, "#fff6e4", 1.3f, "#4390d8", "#cde6f2", 0.78f), (17f, "#ffe2b0", 1.2f, "#5595cf", "#e6e0cf", 0.72f),
        (19f, "#ff9f63", 0.85f, "#5b6fa8", "#f5ac80", 0.60f), (20.5f, "#8ea6d8", 0.35f, "#1c2747", "#594f70", 0.50f), (24f, "#8ea6d8", 0.35f, "#0d1730", "#26365a", 0.50f),
    ];

    public void Setup(LightingConfig c)
    {
        Name = "DayLight"; Cycle = c.Cycle; CycleMinutes = c.CycleMinutes;
        AddChild(_sun);
        _sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits; _sun.DirectionalShadowSplit1 = 0.35f;
        _sun.DirectionalShadowMaxDistance = 65; _sun.ShadowBlur = 1.4f; _sun.ShadowNormalBias = 1.2f; _sun.ShadowOpacity = 0.9f;
        _env.Sky = new Sky { SkyMaterial = _sky, ProcessMode = Sky.ProcessModeEnum.Incremental, RadianceSize = Sky.RadianceSizeEnum.Size64 };
        _env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
        _env.TonemapMode = Godot.Environment.ToneMapper.Filmic; _env.TonemapWhite = 3.2f;
        _env.FogEnabled = true; _env.FogMode = Godot.Environment.FogModeEnum.Depth; _env.FogDepthBegin = 38; _env.FogDepthEnd = 170; _env.FogDepthCurve = 1.2f; _env.FogDensity = 0.62f; _env.FogSkyAffect = 0;
        AddChild(new WorldEnvironment { Environment = _env });
        SetHour(c.TimeOfDay);
    }

    public void SetWorld(WorldConfig w)
    {
        _mood = w.Mood; _sky.SkyCover = null;
        if (w.Mood is not { } m) { _fog = (38, 170, 0.62f); SetHour(w.Hour); return; }
        _sun.LightColor = new Color(m.Sun); _sun.LightEnergy = m.SunEnergy; _sun.RotationDegrees = new Vector3(-m.Elevation, m.Azimuth, 0);
        _sky.SkyTopColor = new Color(m.Top); _sky.SkyHorizonColor = _sky.GroundHorizonColor = new Color(m.Horizon); _sky.GroundBottomColor = new Color(m.Horizon).Darkened(0.3f);
        _env.AmbientLightColor = new Color(m.Ambient); _env.AmbientLightEnergy = m.AmbientEnergy; _env.FogLightColor = new Color(m.Fog ?? m.Horizon); _fog = (m.FogBegin, m.FogEnd, m.FogDensity);
        if (m.Stars > 0) { _sky.SkyCover = _stars ??= Stars(); _sky.SkyCoverModulate = new Color(m.Stars, m.Stars, m.Stars); }
    }

    private static ImageTexture Stars()
    {
        var img = Image.CreateEmpty(2048, 1024, false, Image.Format.Rgba8); img.Fill(new Color(0, 0, 0, 0)); var rng = new Rng(21);
        for (int i = 0; i < 1500; i++) { int x = rng.Int(2046), y = rng.Int(500); float b = 0.35f + 0.65f * rng.Unit(); var c = new Color(b, b, Math.Min(1, b * 1.1f)); img.SetPixel(x, y, c); if (rng.Unit() < 0.25f) { img.SetPixel(x + 1, y, c); img.SetPixel(x, y + 1, c); img.SetPixel(x + 1, y + 1, c); } }
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>A plain colour instead of the sky.</summary>
    public void Backdrop(Color c) { _env.BackgroundMode = Godot.Environment.BGMode.Color; _env.BackgroundColor = c; _env.BackgroundEnergyMultiplier = 1; }

    public void SetHour(float hour)
    {
        Hour = Mathf.PosMod(hour, 24); if (_mood != null) return;
        int i = 0; while (i < Keys.Length - 2 && Keys[i + 1].H <= Hour) i++;
        var (a, b) = (Keys[i], Keys[i + 1]); float t = (Hour - a.H) / (b.H - a.H);
        Color L(string x, string y) => new Color(x).Lerp(new Color(y), t);
        _sun.LightColor = L(a.Sun, b.Sun); _sun.LightEnergy = Mathf.Lerp(a.E, b.E, t);
        var top = L(a.Top, b.Top); var hor = L(a.Hor, b.Hor);
        _sky.SkyTopColor = top; _sky.SkyHorizonColor = hor; _sky.GroundHorizonColor = hor; _sky.GroundBottomColor = hor.Darkened(0.3f);
        _env.FogLightColor = hor; _env.AmbientLightColor = top.Lerp(hor, 0.6f).Lerp(Colors.White, 0.35f); _env.AmbientLightEnergy = Mathf.Lerp(a.A, b.A, t);
        // The sun crosses behind the camera so that faces and fronts stay lit. At night it doubles as the moon.
        float day = IsNight ? 0.42f : Mathf.InverseLerp(5.5f, 20f, Hour);
        float elev = IsNight ? 48 : 16 + 46 * Mathf.Sin(day * Mathf.Pi);
        _sun.RotationDegrees = new Vector3(-elev, Mathf.Lerp(75, -65, day), 0);
    }

    public void Apply(int shadowQuality, bool transparent, GraphicsSettings? look = null)
    {
        look ??= new GraphicsSettings();
        _transparent = transparent;
        _sun.ShadowEnabled = shadowQuality > 0;
        // A second shadow split draws every ostrich once more, so it is reserved for the high setting.
        _sun.DirectionalShadowMode = shadowQuality >= 3 ? DirectionalLight3D.ShadowMode.Parallel2Splits : DirectionalLight3D.ShadowMode.Orthogonal;
        _sun.DirectionalShadowMaxDistance = shadowQuality >= 3 ? 65 : 46;
        RenderingServer.DirectionalShadowAtlasSetSize(shadowQuality switch { 1 => 1536, 2 => 3072, _ => 4096 }, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(shadowQuality switch { 1 => RenderingServer.ShadowQuality.Hard, 2 => RenderingServer.ShadowQuality.SoftLow, _ => RenderingServer.ShadowQuality.SoftMedium });
        _env.BackgroundMode = transparent ? Godot.Environment.BGMode.ClearColor : Godot.Environment.BGMode.Sky;
        // Fog and glow start from what the world itself wants.
        _env.FogEnabled = !_transparent && look.Fog > 0; float thick = Math.Max(1, look.Fog); _env.FogDepthBegin = _fog.Begin / (thick * thick); _env.FogDepthEnd = _fog.End / thick; _env.FogDensity = Math.Min(0.97f, _fog.Density * look.Fog);
        _sun.ShadowBlur = 1.4f * look.ShadowSoftness; bool own = _mood?.Glow == true; _env.GlowEnabled = own || look.Glow > 0;
        _env.GlowIntensity = (own ? 0.55f : 0) + 1.1f * look.Glow; _env.GlowStrength = 0.9f + 0.2f * look.Glow; _env.GlowBloom = 0.10f * look.Glow; _env.GlowHdrThreshold = Mathf.Lerp(1.05f, 0.72f, look.Glow); _env.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive;
    }

    public override void _Process(double delta) { Clear.AmbientLightColor = _env.AmbientLightColor; Clear.AmbientLightEnergy = _env.AmbientLightEnergy; if (Cycle) SetHour(Hour + (float)delta * 24f / (CycleMinutes * 60f)); }
}
