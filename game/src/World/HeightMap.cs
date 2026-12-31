using System;
using Godot;

namespace OstrichFarm.Game.World;

/// <summary>How high a building is at every point, seen from above. Measured on its model, so any building can be climbed.</summary>
public sealed class HeightMap
{
    private const float Cell = 0.1f; private readonly float[] _h; private readonly int _w, _d; private readonly Vector2 _from;

    public HeightMap(Mesh mesh, Transform3D at)
    {
        var box = at * mesh.GetAabb(); _from = new Vector2(box.Position.X - 0.3f, box.Position.Z - 0.3f); _w = Math.Min(400, (int)((box.Size.X + 0.6f) / Cell) + 1); _d = Math.Min(400, (int)((box.Size.Z + 0.6f) / Cell) + 1); _h = new float[_w * _d]; var f = mesh.GetFaces();
        for (int i = 0; i + 2 < f.Length; i += 3)
        {
            Vector3 a = at * f[i], b = at * f[i + 1], c = at * f[i + 2]; float area = (b.X - a.X) * (c.Z - a.Z) - (c.X - a.X) * (b.Z - a.Z);
            // Walls have no area from above. The roof over them does.
            if (Math.Abs(area) < 1e-6f) continue;
            int x0 = Math.Max(0, (int)Math.Ceiling((Math.Min(a.X, Math.Min(b.X, c.X)) - _from.X) / Cell)), x1 = Math.Min(_w - 1, (int)((Math.Max(a.X, Math.Max(b.X, c.X)) - _from.X) / Cell)), z0 = Math.Max(0, (int)Math.Ceiling((Math.Min(a.Z, Math.Min(b.Z, c.Z)) - _from.Y) / Cell)), z1 = Math.Min(_d - 1, (int)((Math.Max(a.Z, Math.Max(b.Z, c.Z)) - _from.Y) / Cell));
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float px = _from.X + x * Cell, pz = _from.Y + z * Cell, u = ((px - a.X) * (c.Z - a.Z) - (c.X - a.X) * (pz - a.Z)) / area, v = ((b.X - a.X) * (pz - a.Z) - (px - a.X) * (b.Z - a.Z)) / area;
                    if (u < -0.001f || v < -0.001f || u + v > 1.001f) continue; float h = a.Y + u * (b.Y - a.Y) + v * (c.Y - a.Y); ref float at0 = ref _h[z * _w + x]; if (h > at0) at0 = h;
                }
        }
    }

    public float At(float x, float z) { int i = (int)Math.Round((x - _from.X) / Cell), j = (int)Math.Round((z - _from.Y) / Cell); return i < 0 || j < 0 || i >= _w || j >= _d ? 0 : _h[j * _w + i]; }
}
