using System.Collections.Generic;
using Godot;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Game.Systems;

/// <summary>Loads models by prop type. A missing or broken model becomes a visible placeholder, never a crash.</summary>
public sealed class AssetLibrary
{
    private readonly PropCatalog _props;
    private readonly Dictionary<string, Mesh> _meshes = new();
    public Material PropMaterial { get; }
    public HashSet<string> Missing { get; } = new();

    public AssetLibrary(PropCatalog props)
    {
        _props = props;
        PropMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/prop.gdshader") };
    }

    public PropType Type(string type) => _props.Types.TryGetValue(type, out var t) ? t : new PropType { Model = type };

    public Mesh MeshFor(string type)
    {
        string model = Type(type).Model;
        if (_meshes.TryGetValue(model, out var m)) return m;
        m = Load(model) ?? Placeholder(type);
        return _meshes[model] = m;
    }

    private readonly Dictionary<string, (Mesh, Skin)?> _cosmetics = new();

    /// <summary>A wearable item with its bone binding. Null when the model is missing: the ostrich simply goes without.</summary>
    public (Mesh Mesh, Skin Skin)? Cosmetic(string model)
    {
        if (_cosmetics.TryGetValue(model, out var known)) return known;
        string path = $"res://assets/models/cosmetics/{model}.glb"; (Mesh, Skin)? found = null;
        if (ResourceLoader.Exists(path) && GD.Load<PackedScene>(path) is { } scene)
        {
            var root = scene.Instantiate();
            if (Find<MeshInstance3D>(root) is { Mesh: { } mesh, Skin: { } skin }) found = (mesh, skin);
            root.Free();
        }
        if (found == null) GameLog.Warn("Assets", $"The cosmetic model '{model}' is missing or not bound to the ostrich skeleton. It will not be shown.");
        return _cosmetics[model] = found;
    }

    private Mesh? Load(string model)
    {
        string path = $"res://assets/models/{model}.glb";
        if (!ResourceLoader.Exists(path) || GD.Load<PackedScene>(path) is not { } scene) return null;
        var root = scene.Instantiate();
        var mi = Find<MeshInstance3D>(root);
        var mesh = mi?.Mesh;
        root.Free();
        if (mesh == null) return null;
        for (int i = 0; i < mesh.GetSurfaceCount(); i++) mesh.SurfaceSetMaterial(i, PropMaterial);
        return mesh;
    }

    private Mesh Placeholder(string type)
    {
        Missing.Add(type);
        GameLog.Warn("Assets", $"No usable model for '{type}'. A placeholder box is shown instead.");
        return new BoxMesh { Size = Vector3.One, Material = new StandardMaterial3D { AlbedoColor = new Color(1, 0, 0.8f) } };
    }

    public static T? Find<T>(Node n) where T : Node
    {
        if (n is T t) return t;
        foreach (var c in n.GetChildren()) if (Find<T>(c) is { } r) return r;
        return null;
    }
}
