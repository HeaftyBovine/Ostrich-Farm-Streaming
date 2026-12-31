using System;
using Godot;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.World;

/// <summary>The visitor that collects banned chatters.</summary>
public sealed partial class UfoView : Node3D
{
    private Abductions _a = null!; private readonly Node3D _ship = new(); private readonly MeshInstance3D _beam = new() { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }; private readonly ShaderMaterial _look = new() { Shader = GD.Load<Shader>("res://assets/shaders/beam.gdshader"), RenderPriority = 3 };
    private readonly OmniLight3D _light = new() { LightColor = new Color("#7dffb0"), OmniRange = 9, ShadowEnabled = false }; private Vector3 _was; private float _time;

    public void Setup(Abductions a, AssetLibrary assets)
    {
        _a = a; Name = "Ufo"; AddChild(_ship); var root = GD.Load<PackedScene>("res://assets/models/worlds/common_ufo.glb").Instantiate(); var mesh = AssetLibrary.Find<MeshInstance3D>(root)!.Mesh; root.Free(); for (int i = 0; i < mesh.GetSurfaceCount(); i++) mesh.SurfaceSetMaterial(i, assets.PropMaterial);
        _ship.AddChild(new MeshInstance3D { Mesh = mesh }); float h = Abductions.HoverHeight - 0.5f; _beam.Mesh = new CylinderMesh { TopRadius = 0.7f, BottomRadius = 1.9f, Height = h, CapTop = false, CapBottom = false, RadialSegments = 32, Rings = 1, Material = _look }; AddChild(_beam); AddChild(_light); Layers.Set(this, Layers.Both); Visible = false;
    }
    public override void _Process(double delta)
    {
        Visible = _a.Now != Abductions.Step.Idle; if (!Visible) return; _time += (float)delta;
        var at = _a.Ship.ToGodot(); var v = (at - _was) / Math.Max(0.001f, (float)delta); _was = at; if (v.Length() > 80) v = Vector3.Zero;
        // Tilts into the direction it flies.
        var tilt = new Vector3(v.Z, 0, -v.X) * 0.012f; float m = Math.Min(0.45f, tilt.Length()); _ship.Position = at; _ship.Basis = (m > 0.001f ? new Basis(tilt.Normalized(), m) : Basis.Identity) * new Basis(Vector3.Up, _time * 1.4f);
        _look.SetShaderParameter("strength", _a.Beam); _beam.Visible = _a.Beam > 0.01f; _beam.Position = at - new Vector3(0, Abductions.HoverHeight / 2 + 0.25f, 0); _light.Position = at - new Vector3(0, 4, 0); _light.LightEnergy = 1 + 5 * _a.Beam;
    }
}
