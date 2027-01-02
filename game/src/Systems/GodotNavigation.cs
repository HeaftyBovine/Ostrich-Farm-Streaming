using System;
using System.Collections.Generic;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Simulation;
using NVec = System.Numerics.Vector3;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// Runtime navigation mesh. Obstacles are registered by object id, so destroying a fence in Phase 4 is
/// RemoveObstacle + Rebake and ostriches can walk through the gap.
/// </summary>
public sealed partial class GodotNavigation : Node3D, INavigation
{
    private readonly Dictionary<string, List<Vector3[]>> _obstacles = new();
    private readonly NavigationRegion3D _region = new();
    private Rect2 _world;
    private bool _baking, _again;
    private NavigationMesh _mesh = null!;
    private Rid _map;

    public bool IsReady { get; private set; }
    public double LastBakeMs { get; private set; }
    public int PathQueries { get; private set; }
    public NavigationMesh Mesh => _mesh;
    public event Action? Baked;

    public override void _Ready()
    {
        Name = "Navigation";
        AddChild(_region);
        _map = GetWorld3D().NavigationMap;
        NavigationServer3D.MapSetCellSize(_map, 0.2f);
        NavigationServer3D.MapSetCellHeight(_map, 0.2f);
        // In Godot 4.8 an asynchronous sync can miss a mesh that is assigned while it runs, which leaves the
        // map empty. This map is small and rarely changes, so synchronising in place is cheap and reliable.
        NavigationServer3D.MapSetUseAsyncIterations(_map, false);
        NavigationServer3D.RegionSetUseAsyncIterations(_region.GetRid(), false);
    }

    public void SetWorld(float[] r) => _world = new Rect2(r[0], r[1], r[2] - r[0], r[3] - r[1]);

    public void SetObstacle(string id, Transform3D at, PropType type)
    {
        var shapes = new List<Vector3[]>();
        foreach (var b in type.Colliders)
        {
            var c = new Vector3(b[0], 0, b[2]); float x = b[3] / 2, z = b[5] / 2;
            shapes.Add([at * (c + new Vector3(-x, 0, -z)), at * (c + new Vector3(x, 0, -z)), at * (c + new Vector3(x, 0, z)), at * (c + new Vector3(-x, 0, z))]);
        }
        if (shapes.Count > 0) _obstacles[id] = shapes;
    }

    /// <summary>One box on the ground, turned around its centre.</summary>
    public void SetObstacleBox(string id, Vector3 centre, Vector2 half, float yaw) { var t = new Transform3D(new Basis(Vector3.Up, yaw), new Vector3(centre.X, 0, centre.Z)); _obstacles[id] = [[t * new Vector3(-half.X, 0, -half.Y), t * new Vector3(half.X, 0, -half.Y), t * new Vector3(half.X, 0, half.Y), t * new Vector3(-half.X, 0, half.Y)]]; }

    public void RemoveObstacle(string id) => _obstacles.Remove(id);

    /// <summary>Bakes on a worker thread. The previous mesh stays in use until the new one is ready.</summary>
    public void Rebake()
    {
        if (_baking) { _again = true; return; }
        _baking = true;
        var mesh = new NavigationMesh { CellSize = 0.2f, CellHeight = 0.2f, AgentRadius = 0.4f, AgentHeight = 2.0f, AgentMaxClimb = 0.2f };
        var src = new NavigationMeshSourceGeometryData3D();
        var (a, b) = (_world.Position, _world.End);
        src.AddFaces([new(a.X, 0, a.Y), new(b.X, 0, a.Y), new(b.X, 0, b.Y), new(a.X, 0, a.Y), new(b.X, 0, b.Y), new(a.X, 0, b.Y)], Transform3D.Identity);
        foreach (var shapes in _obstacles.Values)
            foreach (var s in shapes) src.AddProjectedObstruction(s, -0.5f, 3f, false);
        ulong t0 = Time.GetTicksUsec();
        NavigationServer3D.BakeFromSourceGeometryDataAsync(mesh, src, Callable.From(() =>
        {
            if (_gone || !IsInstanceValid(_region)) return; // the farm was closed in the meantime
            _baking = false;
            LastBakeMs = (Time.GetTicksUsec() - t0) / 1000.0;
            if (mesh.GetPolygonCount() == 0) GameLog.Error("Navigation", "Baking produced an empty navigation mesh. The previous one is kept.");
            else { Rasterize(mesh); _mesh = mesh; _region.NavigationMesh = mesh; GameLog.Info("Navigation", $"Navigation mesh ready: {mesh.GetPolygonCount()} polygons."); }
            if (_again) { _again = false; Rebake(); }
            Baked?.Invoke();
        }));
    }

    private bool _gone; public override void _ExitTree() => _gone = true;
    public override void _PhysicsProcess(double delta)
    {
        // The server publishes a new region on its next sync, which is later than the bake callback.
        if (!IsReady && _mesh != null && NavigationServer3D.MapGetIterationId(_map) > 0
            && NavigationServer3D.MapGetClosestPointOwner(_map, Vector3.Zero).IsValid) IsReady = true;
    }

    public bool TryFindPath(NVec from, NVec to, List<NVec> path)
    {
        PathQueries++;
        path.Clear();
        foreach (var p in NavigationServer3D.MapGetPath(_map, from.ToGodot(), to.ToGodot(), true)) path.Add(new NVec(p.X, 0, p.Z));
        // An unreachable target yields a path to the nearest reachable point: report that as a failure.
        return path.Count > 0 && NVec.Distance(path[^1], to) < 1.2f;
    }

    // Most questions come from ostriches in the middle of open ground. A map of small squares that lie completely inside the walking area answers
    // those at once; only the rest asks the navigation server, which goes through every polygon.
    private const float Square = 0.25f; private bool[] _open = []; private int _wide, _deep; private Vector2 _corner;
    private void Rasterize(NavigationMesh mesh)
    {
        int w = (int)(_world.Size.X / Square) + 1, d = (int)(_world.Size.Y / Square) + 1; var corner = new byte[(w + 1) * (d + 1)]; var v = mesh.GetVertices(); int polygons = mesh.GetPolygonCount();
        for (int i = 0; i < polygons; i++)
        {
            var at = mesh.GetPolygon(i); var p = new Vector2[at.Length]; Vector2 lo = new(1e9f, 1e9f), hi = -lo; for (int k = 0; k < p.Length; k++) { var q = v[at[k]]; p[k] = new Vector2(q.X, q.Z) - _world.Position; lo = lo.Min(p[k]); hi = hi.Max(p[k]); }
            for (int z = Math.Max(0, (int)(lo.Y / Square)); z <= Math.Min(d, (int)(hi.Y / Square) + 1); z++) for (int x = Math.Max(0, (int)(lo.X / Square)); x <= Math.Min(w, (int)(hi.X / Square) + 1); x++)
            {
                var c = new Vector2(x, z) * Square; bool left = true, right = true; for (int k = 0; k < p.Length && (left || right); k++) { var a = p[k]; var b = p[(k + 1) % p.Length]; float s = (b - a).Cross(c - a); if (s < -1e-4f) left = false; if (s > 1e-4f) right = false; } if (left || right) corner[z * (w + 1) + x] = 1;
            }
        }
        // Obstacles are wider than a square, so four good corners mean good ground in between.
        var open = new bool[w * d]; for (int z = 0; z < d; z++) for (int x = 0; x < w; x++) { int k = z * (w + 1) + x; open[z * w + x] = corner[k] + corner[k + 1] + corner[k + w + 1] + corner[k + w + 2] == 4; }
        (_wide, _deep, _corner, _open) = (w, d, _world.Position, open);
    }
    public bool Inside(NVec p) { float x = (p.X - _corner.X) / Square, z = (p.Z - _corner.Y) / Square; return x >= 0 && z >= 0 && x < _wide && z < _deep && _open[(int)z * _wide + (int)x]; }

    public NVec ClosestPoint(NVec p) { if (Inside(p)) return p with { Y = 0 }; var q = NavigationServer3D.MapGetClosestPoint(_map, p.ToGodot()); return new NVec(q.X, 0, q.Z); }
}

public static class VectorExtensions
{
    public static Vector3 ToGodot(this NVec v) => new(v.X, v.Y, v.Z);
    public static NVec ToNumerics(this Vector3 v) => new(v.X, v.Y, v.Z);
}
