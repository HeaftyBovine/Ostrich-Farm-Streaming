using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.World;

/// <summary>Finds the model of every object for a world: its own, or the farm's model in the world's colours.</summary>
public sealed class WorldModels(AssetLibrary assets)
{
    private static readonly Dictionary<string, string> Parts = new()
    {
        ["barn"] = "hall", ["silo"] = "tower", ["windmill"] = "mark", ["windmill_rotor"] = "rotor", ["fence"] = "fence", ["gatepost"] = "post", ["tractor"] = "ride", ["scarecrow"] = "figure",
        ["tree_broad"] = "tree1", ["tree_tall"] = "tree2", ["hay_bale"] = "bale", ["bush"] = "bush", ["rock"] = "rock", ["flowers"] = "flowers", ["cloud"] = "cloud",
    };
    private readonly Dictionary<string, Mesh> _cache = new();
    private string _world = "";

    private static string File(string world, string part) => $"res://assets/models/worlds/{world}_{part}.glb";
    public static bool Has(string world, string part) => ResourceLoader.Exists(File(world, part));
    public static bool Replaces(string world, string type) => Parts.TryGetValue(type, out var p) && Has(world, p);
    /// <summary>All files of a world, so they can be loaded ahead of the change.</summary>
    public static IEnumerable<string> Files(string world) => Parts.Values.Concat(["arch", "deco", "back", "base", "stick"]).Concat(Pizza.Toppings.Select(t => "top_" + t.Id)).Select(p => File(world, p)).Where(f => ResourceLoader.Exists(f));

    /// <summary>Forgets the models of the previous world, which frees their graphics memory.</summary>
    public void Begin(string world) { if (_world != world) _cache.Clear(); _world = world; }

    public Mesh? Extra(string world, string part) => Has(world, part) ? Load(File(world, part)) : null;

    public Mesh For(WorldConfig w, string type)
    {
        if (_cache.TryGetValue(type, out var m)) return m;
        m = (Parts.TryGetValue(type, out var part) && Has(w.Id, part) ? Load(File(w.Id, part)) : null) ?? Recolor(assets.MeshFor(type), w.Recolor);
        return _cache[type] = m;
    }

    private Mesh? Load(string path)
    {
        if (GD.Load<PackedScene>(path) is not { } scene) return null;
        var root = scene.Instantiate(); var mesh = AssetLibrary.Find<MeshInstance3D>(root)?.Mesh; root.Free();
        for (int i = 0; i < (mesh?.GetSurfaceCount() ?? 0); i++) mesh!.SurfaceSetMaterial(i, assets.PropMaterial);
        return mesh;
    }

    /// <summary>Replaces colours, keeping the light and dark variation of each surface.</summary>
    private Mesh Recolor(Mesh source, Dictionary<string, string> map)
    {
        if (map.Count == 0) return source;
        var pairs = map.Select(p => (From: Linear(p.Key), To: Linear(p.Value))).ToArray(); var mesh = new ArrayMesh();
        for (int s = 0; s < source.GetSurfaceCount(); s++)
        {
            var a = source.SurfaceGetArrays(s); var raw = a[(int)Mesh.ArrayType.Color]; if (raw.VariantType == Variant.Type.Nil) return source;
            var c = raw.AsColorArray();
            for (int i = 0; i < c.Length; i++)
            {
                var v = new Vector3(c[i].R, c[i].G, c[i].B); float best = 0.0022f; Vector3 to = default; bool hit = false;
                foreach (var (f, t) in pairs)
                {
                    float k = v.Dot(f) / f.LengthSquared(); if (k is < 0.72f or > 1.35f) continue;
                    float e = (v - f * k).LengthSquared() / Math.Max(0.02f, f.LengthSquared()); if (e < best) { best = e; to = t * k; hit = true; }
                }
                if (hit) c[i] = new Color(Math.Min(1, to.X), Math.Min(1, to.Y), Math.Min(1, to.Z));
            }
            a[(int)Mesh.ArrayType.Color] = c; mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a); mesh.SurfaceSetMaterial(s, assets.PropMaterial);
        }
        return mesh;
    }
    private static Vector3 Linear(string hex) { var c = new Color(hex).SrgbToLinear(); return new Vector3(c.R, c.G, c.B); }
}

/// <summary>Snow, petals, rain, sparks: one emitter over the farm.</summary>
public sealed partial class Weather : GpuParticles3D
{
    private readonly ShaderMaterial _look = new() { Shader = GD.Load<Shader>("res://assets/shaders/weather.gdshader") };
    private WeatherConfig? _config;

    public Weather() { Name = "Weather"; CastShadow = ShadowCastingSetting.Off; LocalCoords = false; DrawPass1 = new QuadMesh { Size = Vector2.One * 2, Material = _look }; VisibilityAabb = new Aabb(new Vector3(-40, -20, -40), new Vector3(80, 50, 80)); }

    public void Set(WeatherConfig? w, float amount)
    {
        _config = w; int n = w == null ? 0 : (int)(w.Count * amount); Emitting = Visible = n > 0; if (w == null || n == 0) return;
        bool rising = w.Fall < 0; float speed = Math.Max(0.05f, Math.Abs(w.Fall)); Position = new Vector3(0, rising ? 0.2f : w.Height, 0);
        var ramp = new Gradient(); ramp.Offsets = w.Colors.Select((_, i) => i / (float)w.Colors.Count).ToArray(); ramp.Colors = w.Colors.Select(c => new Color(c)).ToArray(); ramp.InterpolationMode = Gradient.InterpolationModeEnum.Constant;
        var fade = new Gradient(); fade.Offsets = [0, 0.08f, 0.9f, 1]; fade.Colors = [new(1, 1, 1, 0), Colors.White, Colors.White, new(1, 1, 1, 0)];
        bool drifting = speed < 0.6f;
        ProcessMaterial = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(24, drifting ? w.Height * 0.5f : 0.5f, 18), EmissionShapeOffset = new Vector3(0, drifting ? (rising ? 1 : -1) * w.Height * 0.45f : 0, -3), Direction = new Vector3(w.Wind, rising ? speed : -speed, w.Wind * 0.25f).Normalized(), Spread = w.Shape == "streak" ? 1 : 12,
            InitialVelocityMin = new Vector2(w.Wind, speed).Length() * 0.8f, InitialVelocityMax = new Vector2(w.Wind, speed).Length() * 1.2f, Gravity = Vector3.Zero, ScaleMin = w.Size * 0.6f, ScaleMax = w.Size * 1.2f, AngleMin = 0, AngleMax = 360,
            ColorInitialRamp = new GradientTexture1D { Gradient = ramp }, ColorRamp = new GradientTexture1D { Gradient = fade }, TurbulenceEnabled = w.Shape != "streak", TurbulenceNoiseStrength = 0.4f, TurbulenceNoiseScale = 6, TurbulenceInfluenceMin = 0.02f, TurbulenceInfluenceMax = 0.08f,
        };
        Lifetime = Math.Clamp(drifting ? 8 : w.Height / speed, 0.6f, 16); Preprocess = Lifetime; Amount = Math.Max(1, n);
        _look.SetShaderParameter("shape", w.Shape switch { "petal" => 1, "square" => 2, "streak" => 3, "leaf" => 4, _ => 0 }); _look.SetShaderParameter("glow", w.Glow); _look.SetShaderParameter("opacity", w.Opacity);
        Restart();
    }
    public void Amounts(float amount) { if (_config != null) Set(_config, amount); }
}
