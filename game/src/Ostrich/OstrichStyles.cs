using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Model;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Ostriches;

/// <summary>Everything needed to draw an ostrich in one style: models, and materials for normal and for see-through.</summary>
public sealed class OstrichLook
{
    public required string Id; public required Mesh Body; public required Skin Skin;
    public required Material Solid, Faded, WornSolid, WornFaded;
    /// <summary>A second model inside the body, for the X-ray.</summary>
    public Mesh? Inside; public Skin? InsideSkin; public Material? InsideSolid, InsideFaded;
    public bool Shadow = true;
    /// <summary>Changes a cosmetic so that it fits the style.</summary>
    public Func<Mesh, Mesh> Wear = m => m;
}

/// <summary>The styles ostriches can be drawn in. Each one is prepared the first time it is needed.</summary>
public sealed class OstrichStyles(AssetLibrary assets)
{
    public const string Mixed = "mixed";
    public static readonly (string Id, string Name)[] All =
    [
        ("normal", "Normal"), ("voxel", "Voxel"), ("wire", "Wire frame"), ("skeleton", "Skeleton"), ("xray", "X-ray"), ("cartoon", "Cartoon"), ("hologram", "Hologram"), ("gold", "Gold statue"), ("balloon", "Balloon animal"), ("paper", "Folded paper"),
    ];

    private readonly Dictionary<string, OstrichLook> _looks = new(); private readonly Dictionary<(string, Mesh), Mesh> _wear = new(); private readonly List<ShaderMaterial> _fading = new(); private readonly Dictionary<string, Shader> _shaders = new(); private float _fade;

    /// <summary>In "mixed" everyone gets a style of their own and keeps it.</summary>
    public OstrichLook For(string style, string viewerId) => Get(style == Mixed ? All[new Rng(Rng.StableHash("style:" + viewerId)).Int(All.Length)].Id : style);

    public OstrichLook Get(string id)
    {
        if (All.All(s => s.Id != id)) id = "normal"; if (_looks.TryGetValue(id, out var known)) return known;
        ulong t = Time.GetTicksMsec(); var look = Make(id); GameLog.Info("Styles", $"'{id}' was prepared in {Time.GetTicksMsec() - t} ms."); return _looks[id] = look;
    }

    /// <summary>How far everyone outside the spotlight is faded, 0 to 1.</summary>
    public void SetFade(float fade) { if (_fade == fade) return; _fade = fade; foreach (var m in _fading) m.SetShaderParameter("fade", fade); }

    private OstrichLook Make(string id)
    {
        var (mesh, skin) = Model(id switch { "wire" or "paper" or "cartoon" => "ostrich_low", "skeleton" => "ostrich_skeleton", "balloon" => "ostrich_balloon", _ => "ostrich" });
        var worn = assets.PropMaterial; var wornFaded = Pair(0, true, null, -6);
        OstrichLook Plain(Mesh m) => new() { Id = id, Body = m, Skin = skin, Solid = Opaque(0, false), Faded = Pair(0, false, null, -6), WornSolid = worn, WornFaded = wornFaded };
        switch (id)
        {
            case "voxel": var cubes = Plain(MeshForge.Voxels(mesh, 0.085f)); cubes.Wear = Remember(id, m => MeshForge.Voxels(m, 0.055f)); return cubes;
            case "wire": return new() { Id = id, Body = MeshForge.Faces(mesh, false), Skin = skin, Solid = Opaque(1, false), Faded = Pair(1, false, null, -6), WornSolid = Opaque(1, true), WornFaded = Pair(1, true, null, -6), Wear = Remember(id, m => MeshForge.Faces(m, false)) };
            case "paper": return new() { Id = id, Body = MeshForge.Faces(mesh, true), Skin = skin, Solid = Opaque(6, false), Faded = Pair(6, false, null, -6), WornSolid = Opaque(6, true), WornFaded = Pair(6, true, null, -6), Wear = Remember(id, m => MeshForge.Faces(m, true)) };
            case "cartoon": return new() { Id = id, Body = mesh, Skin = skin, Solid = Outlined(false), Faded = Pair(2, false, null, -6), WornSolid = Outlined(true), WornFaded = Pair(2, true, null, -6) };
            case "hologram": return new() { Id = id, Body = mesh, Skin = skin, Solid = Pair(3, false, 0, -2), Faded = Pair(3, false, null, -6), WornSolid = Pair(3, true, 0, -2), WornFaded = Pair(3, true, null, -6), Shadow = false };
            case "gold": return new() { Id = id, Body = mesh, Skin = skin, Solid = Opaque(4, false), Faded = Pair(4, false, null, -6), WornSolid = worn, WornFaded = wornFaded };
            case "balloon": return new() { Id = id, Body = mesh, Skin = skin, Solid = Opaque(5, false), Faded = Pair(5, false, null, -6), WornSolid = Opaque(5, true), WornFaded = Pair(5, true, null, -6) };
            case "xray": var (bones, rig) = Model("ostrich_skeleton"); return new() { Id = id, Body = mesh, Skin = skin, Solid = Pair(7, false, 0, -2), Faded = Pair(7, false, null, -4), WornSolid = worn, WornFaded = wornFaded, Inside = bones, InsideSkin = rig, InsideSolid = Opaque(0, false), InsideFaded = Pair(0, false, null, -6) };
            default: return Plain(mesh);
        }
    }

    private Func<Mesh, Mesh> Remember(string id, Func<Mesh, Mesh> make) => m => _wear.TryGetValue((id, m), out var known) ? known : _wear[(id, m)] = make(m);

    private static (Mesh, Skin) Model(string name)
    {
        var root = (GD.Load<PackedScene>($"res://assets/models/{name}.glb") ?? throw new InvalidOperationException($"assets/models/{name}.glb is missing. Run tools/build_assets.py.")).Instantiate(); var m = AssetLibrary.Find<MeshInstance3D>(root)!; var found = (m.Mesh, m.Skin); root.Free(); return found;
    }

    private Shader Code(int style, bool worn, bool faded, bool outline = false)
    {
        string key = $"{style}{worn}{faded}{outline}"; if (_shaders.TryGetValue(key, out var s)) return s;
        string mode = faded ? "blend_mix, depth_draw_always, shadows_disabled, " : "";
        if (outline) mode += "cull_front, unshaded"; else mode += style == 1 && !faded ? "cull_disabled, specular_disabled" : style == 2 ? "cull_back, specular_disabled" : "cull_back, diffuse_lambert_wrap, specular_disabled";
        if (style == 3) mode += ", fog_disabled"; if (style == 5 || style == 4) mode = mode.Replace(", diffuse_lambert_wrap", "");
        return _shaders[key] = new Shader { Code = $"shader_type spatial;\nrender_mode {mode};\n#define STYLE {style}\n{(worn ? "#define WORN\n" : "")}{(faded ? "#define FADED\n" : "")}{(outline ? "#define OUTLINE\n" : "")}#include \"res://assets/shaders/ostrich_looks.gdshaderinc\"\n" };
    }

    private ShaderMaterial Opaque(int style, bool worn) => new() { Shader = Code(style, worn, false) };
    private ShaderMaterial Outlined(bool worn) { var m = Opaque(2, worn); m.NextPass = new ShaderMaterial { Shader = Code(2, worn, false, true) }; return m; }

    /// <summary>See-through in two steps: the first only marks the front surface. Without a fixed fade it follows SetFade.</summary>
    private ShaderMaterial Pair(int style, bool worn, float? fixedFade, int priority)
    {
        var shader = Code(style, worn, true); var depth = new ShaderMaterial { Shader = shader, RenderPriority = priority }; depth.SetShaderParameter("depth_only", true); var colour = new ShaderMaterial { Shader = shader, RenderPriority = priority + 1 }; colour.SetShaderParameter("fade", fixedFade ?? _fade);
        if (fixedFade == null) _fading.Add(colour); depth.NextPass = colour; return depth;
    }
}
