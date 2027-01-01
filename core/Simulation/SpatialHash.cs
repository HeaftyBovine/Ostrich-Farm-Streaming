using System.Numerics;

namespace OstrichFarm.Core.Simulation;

/// <summary>Uniform grid for neighbour lookups, so separation costs O(n) instead of O(n^2).</summary>
public sealed class SpatialHash<T>(float cell)
{
    // A fixed board of cells around the middle of the farm. Whatever lies beyond its edge is kept in the outermost cells.
    private const int Side = 64; private readonly List<(Vector3 Pos, T Item)>?[] _cells = new List<(Vector3, T)>?[Side * Side]; private readonly List<List<(Vector3 Pos, T Item)>> _used = new();

    private int Index(float v) => Math.Clamp((int)MathF.Floor(v / cell) + Side / 2, 0, Side - 1);

    public void Clear() { foreach (var l in _used) l.Clear(); _used.Clear(); }

    public void Add(Vector3 p, T item) { var l = _cells[Index(p.Z) * Side + Index(p.X)] ??= new(); if (l.Count == 0) _used.Add(l); l.Add((p, item)); }

    public void Query(Vector3 p, float radius, List<(Vector3 Pos, T Item)> results)
    {
        results.Clear(); int x0 = Index(p.X - radius), x1 = Index(p.X + radius), z0 = Index(p.Z - radius), z1 = Index(p.Z + radius); float r2 = radius * radius;
        for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
                if (_cells[z * Side + x] is { Count: > 0 } l)
                    foreach (var e in l)
                        if (Vector3.DistanceSquared(e.Pos, p) <= r2) results.Add(e);
    }
}
