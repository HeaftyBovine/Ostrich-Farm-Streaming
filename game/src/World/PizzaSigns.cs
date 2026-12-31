using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Game.World;

/// <summary>Puts the chosen toppings on the pizzas of a world.</summary>
public sealed partial class PizzaSigns : Node3D
{
    private readonly List<Node> _made = new(); private readonly Dictionary<string, Mesh?> _meshes = new(); private string _shown = "";
    public int Pieces { get; private set; }

    /// <summary>Rebuilds only when the world or the choice is different.</summary>
    public void Show(WorldConfig w, PizzaSettings s, WorldModels models, Node3D turning)
    {
        string now = w.Id + "|" + s.Amount + "|" + string.Join('|', w.Pizzas.Select(p => p.Id + ":" + string.Join(',', s.Of(p.Id)))); if (now == _shown) return; _shown = now; foreach (var n in _made) n.QueueFree(); _made.Clear(); Pieces = 0; if (w.Pizzas.Count == 0) { _meshes.Clear(); return; }
        Mesh? Part(string part) => _meshes.TryGetValue(part, out var m) ? m : _meshes[part] = models.Extra(w.Id, part);
        foreach (var p in w.Pizzas)
        {
            var root = new Node3D { Position = new Vector3(p.Position[0], p.Position[1], p.Position[2]), RotationDegrees = new Vector3(0, p.Yaw, 0) }; (p.Turning ? turning : this).AddChild(root); _made.Add(root);
            if (p.Base) root.AddChild(new MeshInstance3D { Mesh = Part("base"), Scale = Vector3.One * p.Radius }); if (p.Stick > 0) root.AddChild(new MeshInstance3D { Mesh = Part("stick"), Position = new Vector3(0, -p.Radius * 0.9f - p.Stick, 0), Scale = new Vector3(1, p.Stick, 1) });
            var chosen = s.Of(p.Id); var spots = Pizza.Spots(p, chosen.Count, s.Amount); float size = (p.Width > 0 ? p.Width * 0.105f : p.Radius * 0.115f), high = p.Width > 0 ? 0.115f : p.Radius * 0.075f;
            for (int k = 0; k < chosen.Count; k++)
            {
                if (Part("top_" + chosen[k]) is not { } mesh) continue; var at = new List<Transform3D>();
                foreach (var q in spots.Where(q => q.Topping == k)) foreach (bool back in p.BothSides ? new[] { false, true } : [false])
                {
                    var t = new Transform3D(new Basis(Vector3.Back, q.Turn).Scaled(Vector3.One * size), new Vector3(q.X * (p.Width > 0 ? p.Width : p.Radius), q.Y * p.Radius, high)); at.Add(back ? new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero) * t : t);
                }
                if (at.Count == 0) continue; var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = at.Count }; for (int i = 0; i < at.Count; i++) mm.SetInstanceTransform(i, at[i]); root.AddChild(new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }); Pieces += at.Count;
            }
        }
    }
}
