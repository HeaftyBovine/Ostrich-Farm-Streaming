using System.Numerics;

namespace OstrichFarm.Core.Simulation;

/// <summary>Uniform grid for neighbour lookups, so separation costs O(n) instead of O(n^2).</summary>
public sealed class SpatialHash<T>(float cell)
{
    private readonly Dictionary<(int, int), List<(Vector3 Pos, T Item)>> _cells = new();

    private (int, int) Key(Vector3 p) => ((int)MathF.Floor(p.X / cell), (int)MathF.Floor(p.Z / cell));

    public void Clear() { foreach (var l in _cells.Values) l.Clear(); }

    public void Add(Vector3 p, T item)
    {
        var k = Key(p);
        if (!_cells.TryGetValue(k, out var l)) _cells[k] = l = new();
        l.Add((p, item));
    }

    public void Query(Vector3 p, float radius, List<(Vector3 Pos, T Item)> results)
    {
        results.Clear();
        var (x0, z0) = Key(p - new Vector3(radius)); var (x1, z1) = Key(p + new Vector3(radius));
        float r2 = radius * radius;
        for (int x = x0; x <= x1; x++)
            for (int z = z0; z <= z1; z++)
                if (_cells.TryGetValue((x, z), out var l))
                    foreach (var e in l)
                        if (Vector3.DistanceSquared(e.Pos, p) <= r2) results.Add(e);
    }
}
