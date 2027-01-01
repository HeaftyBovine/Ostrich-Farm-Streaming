using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Systems;
using Num = System.Numerics;

namespace OstrichFarm.Game.World;

/// <summary>Draws the vehicle and whatever it knocks about. The rules are in Core's Yard.</summary>
public sealed partial class VehicleYard : Node3D
{
    public const string VehicleId = "tractor";
    private FarmScene _scene = null!; private AssetLibrary _assets = null!; private SettingsService _settings = null!; private FarmSimulation _sim = null!; private CelebrationDirector _shows = null!;
    private MeshInstance3D _vehicle = null!; private readonly Node3D _wheels = new() { Name = "Wheels" }; private readonly List<(Node3D Hub, MeshInstance3D Mesh, WheelConfig Wheel)> _hubs = new();
    private readonly TireMarks _marks = new(); private readonly Dictionary<string, Transform3D> _home = new(); private readonly CpuParticles3D _splinters = new();
    private readonly Dictionary<string, (MultiMeshInstance3D Node, int Index, Transform3D Home)> _loose = new(); private bool _navChanged; private int _still; private float _squash; private Vector3 _up = Vector3.Up;

    public Yard Yard { get; private set; } = null!;
    public bool Selected { get; private set; }
    public event Action? SelectionChanged;
    public string VehicleName => _scene.World.Ride.Name;
    public Vector3 VehiclePosition => Yard.Position.ToGodot();

    public void Setup(FarmScene scene, AssetLibrary assets, SettingsService settings, FarmSimulation sim, CelebrationDirector shows)
    {
        (_scene, _assets, _settings, _sim, _shows) = (scene, assets, settings, sim, shows); Name = "Yard"; var start = scene.Config.Props.First(p => p.Id == VehicleId); _vehicle = scene.Objects[VehicleId];
        Yard = new Yard(scene.Config.World, new Num.Vector3(start.Pos[0], 0, start.Pos[1]), Mathf.DegToRad(start.Yaw)); AddChild(_marks); settings.Changed += () => _marks.Visible = !settings.Current.Overlay.Active; _marks.Visible = !settings.Current.Overlay.Active; _vehicle.AddChild(_wheels); AddChild(_splinters);
        _splinters.Mesh = new BoxMesh { Size = new Vector3(0.09f, 0.05f, 0.42f), Material = new StandardMaterial3D { AlbedoColor = new Color("#8a6238"), Roughness = 1, VertexColorUseAsAlbedo = true } }; _splinters.Emitting = false; _splinters.OneShot = true; _splinters.Amount = 18; _splinters.Lifetime = 1.3; _splinters.Explosiveness = 1; _splinters.Direction = Vector3.Up; _splinters.Spread = 70; _splinters.InitialVelocityMin = 2f; _splinters.InitialVelocityMax = 5.5f; _splinters.AngularVelocityMin = -500; _splinters.AngularVelocityMax = 500; _splinters.ParticleFlagRotateY = false; _splinters.EmissionShape = CpuParticles3D.EmissionShapeEnum.Box; _splinters.EmissionBoxExtents = new Vector3(0.9f, 0.5f, 0.3f);
        foreach (var p in scene.Config.AllProps())
        {
            if (p.Id == VehicleId) continue; var node = scene.Objects[p.Id]; _home[p.Id] = node.Transform; var type = assets.Type(p.Type);
            var kind = p.Type switch { "fence" => YardKind.Fence, "scarecrow" or "sign" => YardKind.Topple, "barrel" or "crate" or "hay_bale" or "hay_round" => YardKind.Push, _ => YardKind.Solid };
            var flat = node.Transform.Basis.X.Normalized(); var ax = new Num.Vector2(flat.X, flat.Z);
            var boxes = type.Colliders.Select(b => { var c = node.Transform * new Vector3(b[0], 0, b[2]); return (new Num.Vector2(c.X, c.Z), new Num.Vector2((float)b[3], (float)b[5]) * p.Scale / 2, ax); }).ToList(); if (boxes.Count == 0) continue;
            var o = new YardObject { Id = p.Id, Type = p.Type, Kind = kind, Home = new(p.Pos[0], p.Y, p.Pos[1]), HomeTurn = Num.Quaternion.CreateFromAxisAngle(Num.Vector3.UnitY, Mathf.DegToRad(p.Yaw)), Boxes = boxes, Radius = p.Type == "sign" ? 0.6f : (type.Colliders[0][3] + type.Colliders[0][5]) / 4 * p.Scale, Height = (type.Colliders[0][1] + type.Colliders[0][4] / 2) * p.Scale };
            Yard.Repair(o); o.Moved = false; Yard.Objects.Add(o);
        }
        Yard.Birds = () => sim.Flock.Where(o => !o.Abducted && !o.Body.Raised).Select(o => (o.Id, o.Body.Position)); Yard.Bumped += (id, push) => sim.Bump(id, push);
        // Whoever stands on the fence, or is about to, keeps the section under their feet.
        Yard.Protected = o => shows.AnyRunning && UnderPerch(o);
        Yard.Broke += o => { if (o.Kind == YardKind.Fence) { _splinters.Position = o.Home.ToGodot() + Vector3.Up * 0.7f; _splinters.Restart(); } };
        Yard.Settled += PlanAround; scene.WorldChanged += NewWorld; NewWorld();
    }

    private bool UnderPerch(YardObject o) => o.Kind == YardKind.Fence && _scene.Config.Perches.Any(p => Math.Abs(p.Top[0] - o.Home.X) < 1.9f && Math.Abs(p.Top[2] - o.Home.Z) < 0.5f);

    public void Select(bool on) { if (Selected == on) return; Selected = on; SelectionChanged?.Invoke(); }

    /// <summary>Everything back to where it was, marks wiped away.</summary>
    public void Restore()
    {
        _still = 0;         Yard.Reset(); Apply(); _marks.Clear(); LooseRocks();
        if (_navChanged) { _navChanged = false; foreach (var p in _scene.Config.AllProps()) if (p.Y < 0.5f && _home.ContainsKey(p.Id) || p.Id == VehicleId) _scene.Navigation.SetObstacle(p.Id, p.Id == VehicleId ? Home() : _home[p.Id], _assets.Type(p.Type)); _scene.Navigation.Rebake(); }
    }
    private Transform3D Home() => new(new Basis(Vector3.Up, Yard.HomeYaw), Yard.HomePosition.ToGodot());

    private void NewWorld() { Yard.Ride = _scene.World.Ride; Yard.Bounds = _scene.DriveArea; Yard.Ground = _scene.Surface; SplitWheels(); Restore(); }

    /// <summary>Stones, graves and trees scattered in the reachable part of the map. Trees fall over.</summary>
    private void LooseRocks()
    {
        _loose.Clear(); var b = _scene.DriveArea;
        foreach (var (node, config) in _scene.Scattered) if (config.Type.StartsWith("tree") && node.Multimesh is { } wood) for (int i = 0; i < wood.InstanceCount; i++)
        {
            var t = wood.GetInstanceTransform(i); var at = t.Origin; if (at.X < b[0] || at.X > b[2] || at.Z < b[1] || at.Z > b[3]) continue; string id = $"loose.{node.GetInstanceId()}.{i}"; float k = t.Basis.X.Length();
            var o = new YardObject { Id = id, Type = "tree", Kind = YardKind.Topple, Home = at.ToNumerics(), Radius = 0.35f * k, Height = 4 * k }; Yard.Repair(o); o.Moved = false; Yard.Objects.Add(o); _loose[id] = (node, i, t);
        }
        foreach (var (node, config) in _scene.Scattered) if (config.Type == "rock" && node.Multimesh is { } mm) for (int i = 0; i < mm.InstanceCount; i++)
        {
            var t = mm.GetInstanceTransform(i); var at = t.Origin; if (at.X < b[0] || at.X > b[2] || at.Z < b[1] || at.Z > b[3]) continue; string id = $"loose.{node.GetInstanceId()}.{i}"; float k = t.Basis.X.Length();
            var o = new YardObject { Id = id, Type = "rock", Kind = _scene.World.ToppleRocks ? YardKind.Topple : YardKind.Push, Home = at.ToNumerics(), Radius = 0.42f * k, Height = 0.5f * k }; Yard.Repair(o); o.Moved = false; Yard.Objects.Add(o); _loose[id] = (node, i, t);
        }
    }

    /// <summary>Tells the ostriches about everything that lies or stands somewhere new. Broken fences still count as fences.</summary>
    private void PlanAround()
    {
        _navChanged = true;
        foreach (var o in Yard.Objects)
        {
            if (o.Id.StartsWith("loose.") || o.Kind is YardKind.Fence or YardKind.Solid) continue;
            if (o.Kind == YardKind.Topple) { if (!o.Down) continue; var tip = o.Position + Num.Vector3.Transform(Num.Vector3.UnitY * o.Height, o.Turn); var mid = (o.Position + tip) / 2; var d = tip - o.Position; _scene.Navigation.SetObstacleBox(o.Id, mid.ToGodot(), new Vector2(o.Radius + 0.15f, new Vector2(d.X, d.Z).Length() / 2), Mathf.Atan2(d.X, d.Z)); }
            else if (o.Position.Y < 0.5f) _scene.Navigation.SetObstacle(o.Id, Pose(o, _home[o.Id]), _assets.Type(o.Type)); else _scene.Navigation.RemoveObstacle(o.Id);
        }
        if (Yard.Moved) _scene.Navigation.SetObstacleBox(VehicleId, VehiclePosition, new Vector2(Yard.Ride.HalfWidth, Yard.Ride.HalfLength), Yard.Yaw);
        _scene.Navigation.Rebake();
    }

    private static Transform3D Pose(YardObject o, Transform3D home) { var q = new Quaternion(o.Turn.X, o.Turn.Y, o.Turn.Z, o.Turn.W); return new Transform3D(new Basis(q) * home.Basis, o.Position.ToGodot()); }

    /// <summary>For signs: how the thing they hang on has moved.</summary>
    public Transform3D Delta(YardObject o) => new Transform3D(new Basis(new Quaternion(o.Turn.X, o.Turn.Y, o.Turn.Z, o.Turn.W)), o.Position.ToGodot()) * new Transform3D(Basis.Identity, -o.Home.ToGodot());
    public YardObject? Carrier(Vector3 at) => Yard.Objects.Where(o => o.Kind == YardKind.Topple && !o.Id.StartsWith("loose.")).FirstOrDefault(o => new Vector2(o.Home.X - at.X, o.Home.Z - at.Z).Length() < 1.2f && at.Y < o.Height + 0.6f);

    public void Tick(float dt)
    {
        var s = _settings.Current.Vehicle; Yard.TopSpeed = s.TopSpeed; Yard.BumpStrength = s.Bump;
        // A show cannot start on a broken section, so that one puts itself back together.
        if (_shows.AnyRunning) foreach (var o in Yard.Objects) if (o.Down && UnderPerch(o)) { Yard.Repair(o); _still = 0; }
        // A parked vehicle costs nothing: once everything has come to rest, nothing is worked out or moved.
        Yard.Tick(dt); if (!Yard.Asleep) _still = 0; else if (_still > 40) return; else _still++; Apply(); _squash = Mathf.Lerp(_squash, Yard.Jolt, Math.Min(1, dt * 14)); if (s.TireMarks) _marks.Roll(Yard, _scene.Surface); else _marks.Clear();
    }

    private void Apply()
    {
        foreach (var o in Yard.Objects)
        {
            if (!o.Moved) continue; o.Moved = o.Awake;
            if (_loose.TryGetValue(o.Id, out var l)) l.Node.Multimesh.SetInstanceTransform(l.Index, Pose(o, l.Home)); else if (_home.TryGetValue(o.Id, out var h)) _scene.Objects[o.Id].Transform = Pose(o, h);
        }
        // Leans out of the corner, nods when it hits something.
        var lean = new Basis(Vector3.Forward, Math.Clamp(Yard.SteerAngle * Yard.Speed * 0.025f, -0.1f, 0.1f)) * new Basis(Vector3.Right, -_squash * 0.05f); float k = 1 + _squash * 0.04f;
        // Follows the slope of the hills, and keeps its attitude in the air.
        float g(float dx, float dz) => _scene.Surface(Yard.Position.X + dx, Yard.Position.Z + dz); var up = Yard.Flying ? _up : new Vector3(g(-1, 0) - g(1, 0), 2, g(0, -1) - g(0, 1)).Normalized(); if (up.Y < 0.5f) up = _up; _up = Yard.Moved ? _up.Lerp(up, 0.2f).Normalized() : Vector3.Up; var tilt = _up.Y > 0.99999f ? Basis.Identity : new Basis(new Quaternion(Vector3.Up, _up));
        _vehicle.Transform = new Transform3D(tilt * new Basis(Vector3.Up, Yard.Yaw) * lean * Basis.FromScale(new Vector3(k, 2 - k, 1 / k)), VehiclePosition + Vector3.Up * _squash * 0.06f);
        foreach (var (hub, mesh, w) in _hubs) { hub.Rotation = new Vector3(0, w.Steers ? Yard.SteerAngle : 0, 0); mesh.Rotation = new Vector3(Yard.Rolled / Math.Max(0.1f, w.Radius), 0, 0); }
    }

    /// <summary>The models are one piece. Triangles inside a wheel's cylinder are moved to a mesh of their own, so the wheels can turn.</summary>
    private void SplitWheels()
    {
        foreach (var (hub, _, _) in _hubs) hub.QueueFree(); _hubs.Clear(); var wheels = Yard.Ride.Wheels.Where(w => w.Radius > 0.05f).ToList(); if (wheels.Count == 0 || _vehicle.Mesh is not { } source) return;
        var body = new SurfaceTool(); body.Begin(Mesh.PrimitiveType.Triangles); var parts = wheels.Select(_ => { var t = new SurfaceTool(); t.Begin(Mesh.PrimitiveType.Triangles); return t; }).ToArray(); var used = new bool[wheels.Count];
        for (int s = 0; s < source.GetSurfaceCount(); s++)
        {
            var a = source.SurfaceGetArrays(s); var v = a[(int)Mesh.ArrayType.Vertex].AsVector3Array(); var n = a[(int)Mesh.ArrayType.Normal].AsVector3Array(); var c = a[(int)Mesh.ArrayType.Color].VariantType == Variant.Type.Nil ? [] : a[(int)Mesh.ArrayType.Color].AsColorArray(); var uv = a[(int)Mesh.ArrayType.TexUV].VariantType == Variant.Type.Nil ? [] : a[(int)Mesh.ArrayType.TexUV].AsVector2Array(); var idx = a[(int)Mesh.ArrayType.Index].VariantType == Variant.Type.Nil ? Enumerable.Range(0, v.Length).ToArray() : a[(int)Mesh.ArrayType.Index].AsInt32Array();
            for (int i = 0; i + 2 < idx.Length; i += 3)
            {
                int hit = -1; for (int w = 0; w < wheels.Count && hit < 0; w++) { bool all = true; for (int k = 0; k < 3 && all; k++) { var p = v[idx[i + k]]; float dy = p.Y - wheels[w].Radius, dz = p.Z - wheels[w].Z, r = wheels[w].Radius + 0.09f; all = dy * dy + dz * dz < r * r && Math.Abs(p.X - wheels[w].X) < wheels[w].Width / 2 + 0.12f; } if (all) hit = w; }
                var t = hit < 0 ? body : parts[hit]; if (hit >= 0) used[hit] = true; var o = hit < 0 ? Vector3.Zero : new Vector3(wheels[hit].X, wheels[hit].Radius, wheels[hit].Z);
                for (int k = 0; k < 3; k++) { int q = idx[i + k]; if (c.Length > 0) t.SetColor(c[q]); if (uv.Length > 0) t.SetUV(uv[q]); t.SetNormal(n[q]); t.AddVertex(v[q] - o); }
            }
        }
        var trunk = body.Commit(); trunk.SurfaceSetMaterial(0, _assets.PropMaterial); _vehicle.Mesh = trunk;
        for (int w = 0; w < wheels.Count; w++) if (used[w]) { var hub = new Node3D { Position = new Vector3(wheels[w].X, wheels[w].Radius, wheels[w].Z) }; var m = parts[w].Commit(); m.SurfaceSetMaterial(0, _assets.PropMaterial); var node = new MeshInstance3D { Mesh = m }; hub.AddChild(node); _wheels.AddChild(hub); _hubs.Add((hub, node, wheels[w])); }
    }

    private static float? Enter(Vector3 min, Vector3 max, Vector3 o, Vector3 d)
    {
        float near = 0, far = 300; for (int i = 0; i < 3; i++) { if (Math.Abs(d[i]) < 1e-6f) { if (o[i] < min[i] || o[i] > max[i]) return null; continue; } float a = (min[i] - o[i]) / d[i], b = (max[i] - o[i]) / d[i]; near = Math.Max(near, Math.Min(a, b)); far = Math.Min(far, Math.Max(a, b)); } return near <= far ? near : null;
    }

    /// <summary>Distance along a ray to the vehicle, or null.</summary>
    public float? HitTest(Vector3 origin, Vector3 dir)
    {
        if (!_vehicle.IsVisibleInTree()) return null;
        var inv = new Transform3D(new Basis(Vector3.Up, Yard.Yaw), VehiclePosition).AffineInverse(); var o = inv * origin; var d = inv.Basis * dir; float hw = Yard.Ride.HalfWidth, hl = Yard.Ride.HalfLength; return Enter(new Vector3(-hw, 0, -hl), new Vector3(hw, 2.2f, hl), o, d);
    }
}

/// <summary>Tracks behind the wheels: short pieces in one MultiMesh, the oldest are used again.</summary>
public sealed partial class TireMarks : MultiMeshInstance3D
{
    private const int Max = 6000; private const float Piece = 0.26f; private int _next, _used; private readonly Dictionary<int, (Vector3 At, float Along)> _last = new();

    public TireMarks()
    {
        Name = "TireMarks"; CastShadow = ShadowCastingSetting.Off; var quad = new PlaneMesh { Size = Vector2.One, Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/marks.gdshader"), RenderPriority = -8 } };
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = quad, InstanceCount = Max, VisibleInstanceCount = 0 }; CustomAabb = new Aabb(new Vector3(-110, -15, -130), new Vector3(220, 70, 220));
    }
    public int Count => _used;
    public void Clear() { if (_used == 0 && _last.Count == 0) return; _next = _used = 0; _last.Clear(); Multimesh.VisibleInstanceCount = 0; }

    public void Roll(Yard y, Func<float, float, float> ground)
    {
        if (y.Flying) { _last.Clear(); return; } if (!y.Moved || Math.Abs(y.Speed) + Math.Abs(y.Slip) < 0.02f) return; var turn = new Basis(Vector3.Up, y.Yaw); var c = new Color(y.Ride.Mark); int tread = y.Ride.Tread switch { "bars" => 0, "blocks" => 1, "line" => 2, "track" => 3, "glow" => 4, _ => 5 };
        for (int i = 0; i < y.Ride.Wheels.Count; i++)
        {
            var w = y.Ride.Wheels[i]; var at = y.Position.ToGodot() + turn * new Vector3(w.X, 0, w.Z); at.Y = ground(at.X, at.Z); if (!_last.TryGetValue(i, out var was) || was.At.DistanceTo(at) > 14) { _last[i] = (at, 0); continue; }
            float dist = was.At.DistanceTo(at); int n = 0;
            while (dist >= Piece && n++ < 56)
            {
                var dir = (at - was.At) / dist; var to = was.At + dir * Piece; var mid = (was.At + to) / 2; mid.Y = ground(mid.X, mid.Z) + 0.022f + _next % 7 * 0.0006f;
                // The mark is as wide as the wheel looks from its direction of travel: sideways slides leave broad ones.
                var axle = turn * Vector3.Right; if (w.Steers) axle = axle.Rotated(Vector3.Up, y.SteerAngle); var side = dir.Cross(Vector3.Up).Normalized(); var top = side.Cross(dir); float across = Math.Abs(axle.Dot(dir)), wide = Mathf.Lerp(w.Width, Math.Max(w.Width, w.Radius * 0.9f), across);
                Multimesh.SetInstanceTransform(_next, new Transform3D(new Basis(side * wide, top, -dir * Piece * 1.04f), mid)); Multimesh.SetInstanceColor(_next, c); Multimesh.SetInstanceCustomData(_next, new Color(tread, Math.Min(0.8f, 0.42f + Math.Abs(y.Slip) * 0.16f), was.Along % 100, wide));
                _next = (_next + 1) % Max; _used = Math.Min(Max, _used + 1); was = (to, was.Along + Piece); dist = to.DistanceTo(at);
            }
            _last[i] = was;
        }
        Multimesh.VisibleInstanceCount = _used;
    }
}
