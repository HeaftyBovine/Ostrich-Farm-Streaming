using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace OstrichFarm.Game.Ostriches;

/// <summary>Makes other versions of a model while the app runs: built from cubes, or with every face on its own. Bones keep working.</summary>
public static class MeshForge
{
    private sealed class Source
    {
        public Vector3[] P = [], N = []; public Vector2[] Uv = []; public Color[] C = []; public int[] I = [], B = []; public float[] W = []; public int PerVertex = 4;
    }

    private static IEnumerable<Source> Read(Mesh mesh)
    {
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var a = mesh.SurfaceGetArrays(s); var p = a[(int)Mesh.ArrayType.Vertex].AsVector3Array(); if (p.Length == 0) continue;
            T[] Get<[MustBeVariant] T>(Mesh.ArrayType t, Func<Variant, T[]> read) => a[(int)t].VariantType == Variant.Type.Nil ? [] : read(a[(int)t]);
            var bones = Get(Mesh.ArrayType.Bones, v => v.AsInt32Array());
            yield return new Source { P = p, N = Get(Mesh.ArrayType.Normal, v => v.AsVector3Array()), Uv = Get(Mesh.ArrayType.TexUV, v => v.AsVector2Array()), C = Get(Mesh.ArrayType.Color, v => v.AsColorArray()), B = bones, W = Get(Mesh.ArrayType.Weights, v => v.AsFloat32Array()), PerVertex = bones.Length / p.Length, I = Get(Mesh.ArrayType.Index, v => v.AsInt32Array()) is { Length: > 0 } i ? i : Enumerable.Range(0, p.Length).ToArray() };
        }
    }

    private sealed class Builder
    {
        public readonly List<Vector3> P = new(), N = new(); public readonly List<Vector2> Uv = new(); public readonly List<Color> C = new(); public readonly List<int> I = new(), B = new(); public readonly List<float> W = new(); public readonly List<byte> Edge = new();
        public ArrayMesh Mesh()
        {
            var a = new Godot.Collections.Array(); a.Resize((int)Godot.Mesh.ArrayType.Max); a[(int)Godot.Mesh.ArrayType.Vertex] = P.ToArray(); a[(int)Godot.Mesh.ArrayType.Normal] = N.ToArray(); a[(int)Godot.Mesh.ArrayType.TexUV] = Uv.ToArray(); a[(int)Godot.Mesh.ArrayType.Color] = C.ToArray(); a[(int)Godot.Mesh.ArrayType.Bones] = B.ToArray(); a[(int)Godot.Mesh.ArrayType.Weights] = W.ToArray();
            if (I.Count > 0) a[(int)Godot.Mesh.ArrayType.Index] = I.ToArray(); long flags = 0;
            if (Edge.Count > 0) { a[(int)Godot.Mesh.ArrayType.Custom0] = Edge.ToArray(); flags = (long)Godot.Mesh.ArrayCustomFormat.Rgba8Unorm << (int)Godot.Mesh.ArrayFormat.FormatCustom0Shift; }
            var m = new ArrayMesh(); m.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, a, null, null, (Godot.Mesh.ArrayFormat)flags); return m;
        }
    }

    /// <summary>Splits the model into separate faces that know where their sides are. The diagonal of a four-sided face is left out.</summary>
    public static ArrayMesh Faces(Mesh mesh, bool flat)
    {
        var o = new Builder();
        foreach (var s in Read(mesh))
        {
            int count = s.I.Length / 3; var hide = new int[count]; Array.Fill(hide, -1); Vector3 Normal(int t) => (s.P[s.I[t * 3 + 1]] - s.P[s.I[t * 3]]).Cross(s.P[s.I[t * 3 + 2]] - s.P[s.I[t * 3]]).Normalized();
            // Triangles are matched by position, because the importer reorders them and splits corners.
            var sides = new Dictionary<(Vector3, Vector3), int>(); Vector3 At(int t, int k) => s.P[s.I[t * 3 + k % 3]].Snapped(0.0005f);
            for (int t = 0; t < count; t++) for (int k = 0; k < 3; k++) sides[(At(t, k), At(t, k + 1))] = t * 3 + k;
            for (int t = 0; t < count; t++)
            {
                if (hide[t] >= 0) continue; int side = -1, other = -1; float longest = 0;
                for (int k = 0; k < 3; k++) { float len = At(t, k).DistanceSquaredTo(At(t, k + 1)); if (len > longest) { longest = len; side = k; } }
                if (side < 0 || !sides.TryGetValue((At(t, side + 1), At(t, side)), out other) || other / 3 == t || hide[other / 3] >= 0) continue;
                int q = other / 3; float far = Enumerable.Range(0, 3).Max(k => At(q, k).DistanceSquaredTo(At(q, k + 1))); if (far > longest * 1.001f || Normal(t).Dot(Normal(q)) < 0.80f) continue;
                hide[t] = side; hide[q] = other % 3;
            }
            for (int t = 0; t < count; t++) for (int k = 0; k < 3; k++)
            {
                int i = s.I[t * 3 + k]; o.P.Add(s.P[i]); o.N.Add(flat || s.N.Length == 0 ? -Normal(t) : s.N[i]); o.Uv.Add(s.Uv.Length > 0 ? s.Uv[i] : default); o.C.Add(s.C.Length > 0 ? s.C[i] : Colors.White);
                for (int b = 0; b < 4; b++) { o.B.Add(s.B[i * s.PerVertex + b]); o.W.Add(s.W[i * s.PerVertex + b]); }
                // Value c is 1 at corner c and 0 along the side opposite. Side k runs from corner k to k+1, opposite corner k+2.
                for (int c = 0; c < 3; c++) o.Edge.Add((byte)(c == k || hide[t] >= 0 && c == (hide[t] + 2) % 3 ? 255 : 0)); o.Edge.Add(255);
            }
        }
        return o.Mesh();
    }

    private sealed class Cell { public float Area; public readonly Dictionary<int, float> Region = new(), Bone = new(); public float Shade; public readonly Dictionary<Color, (float Area, float Glow)> Colors = new(); }

    /// <summary>Builds the model from cubes. A cube follows its bones as one piece and is never bent.</summary>
    public static ArrayMesh Voxels(Mesh mesh, float size)
    {
        var cells = new Dictionary<Vector3I, Cell>(); bool worn = false;
        foreach (var s in Read(mesh))
        {
            worn |= s.C.Length > 0;
            for (int t = 0; t < s.I.Length; t += 3)
            {
                int a = s.I[t], b = s.I[t + 1], c = s.I[t + 2]; Vector3 pa = s.P[a], pb = s.P[b], pc = s.P[c]; float area = (pb - pa).Cross(pc - pa).Length() / 2; if (area < 1e-9f) continue;
                int n = Math.Clamp((int)Math.Ceiling(Math.Sqrt(Math.Max(pa.DistanceSquaredTo(pb), Math.Max(pb.DistanceSquaredTo(pc), pc.DistanceSquaredTo(pa)))) / (size * 0.45f)), 1, 60); float share = area / (n * n);
                for (int i = 0; i < n; i++) for (int j = 0; j < n - i; j++) for (int half = 0; half < (i + j < n - 1 ? 2 : 1); half++)
                {
                    float u = (i + (half == 0 ? 1 / 3f : 2 / 3f)) / n, v = (j + (half == 0 ? 1 / 3f : 2 / 3f)) / n, w = 1 - u - v; var p = pa * w + pb * u + pc * v; var key = new Vector3I(Mathf.FloorToInt(p.X / size), Mathf.FloorToInt(p.Y / size), Mathf.FloorToInt(p.Z / size));
                    if (!cells.TryGetValue(key, out var cell)) cells[key] = cell = new Cell(); cell.Area += share; int near = w >= u && w >= v ? a : u >= v ? b : c; var uv = s.Uv.Length > 0 ? s.Uv[near] : default;
                    if (s.C.Length > 0) { var k = s.C[near]; var (sum, glow) = cell.Colors.GetValueOrDefault(k); cell.Colors[k] = (sum + share, glow + uv.X * share); }
                    // Eyes are small but matter most, so they count for more.
                    else { int region = (int)(uv.X * 16); float vote = share * (region is 5 or 11 ? 3 : region == 6 ? 0 : 1); cell.Region[region] = cell.Region.GetValueOrDefault(region) + vote; }
                    cell.Shade += uv.Y * share; for (int x = 0; x < 4; x++) { float bw = s.W[near * s.PerVertex + x]; if (bw > 0) { int bone = s.B[near * s.PerVertex + x]; cell.Bone[bone] = cell.Bone.GetValueOrDefault(bone) + bw * share; } }
                }
            }
        }
        // Slivers that only graze a cube would make the outline ragged.
        foreach (var k in cells.Where(c => c.Value.Area < size * size * 0.06f).Select(c => c.Key).ToList()) cells.Remove(k);
        var o = new Builder(); Vector3I[] dirs = [Vector3I.Right, Vector3I.Left, Vector3I.Up, Vector3I.Down, Vector3I.Back, Vector3I.Forward];
        (int, float)[] Bones(Cell c) { var top = c.Bone.OrderByDescending(b => b.Value).Take(4).ToArray(); float sum = top.Sum(b => b.Value); return top.Select(b => (b.Key, b.Value / sum)).ToArray(); }
        var bound = cells.ToDictionary(c => c.Key, c => Bones(c.Value));
        foreach (var (key, cell) in cells)
        {
            var bones = bound[key]; int region = cell.Region.Count > 0 ? cell.Region.MaxBy(r => r.Value).Key : 0; var paint = worn ? cell.Colors.MaxBy(c => c.Value.Area) : default; var uv = worn ? new Vector2(paint.Value.Glow / paint.Value.Area, 0) : new Vector2((region + 0.5f) / 16, Mathf.Clamp(cell.Shade / cell.Area + ((key.X * 7 + key.Y * 13 + key.Z * 5) % 3) * 0.025f, 0, 1)); var col = worn ? paint.Key : Colors.White;
            foreach (var d in dirs)
            {
                // Sides between two cubes that move together are never seen.
                if (cells.ContainsKey(key + d) && bound[key + d][0].Item1 == bones[0].Item1 && Math.Abs(bound[key + d][0].Item2 - bones[0].Item2) < 0.25f) continue;
                Vector3 n = d, up = Math.Abs(n.Y) > 0.5f ? Vector3.Back : Vector3.Up, side = up.Cross(n), mid = ((Vector3)key + Vector3.One * 0.5f + n * 0.5f) * size; int at = o.P.Count; float h = size / 2;
                foreach (var (x, y) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                {
                    o.P.Add(mid + (side * x + up * y) * h); o.N.Add(n); o.Uv.Add(uv); o.C.Add(col); for (int b = 0; b < 4; b++) { o.B.Add(b < bones.Length ? bones[b].Item1 : 0); o.W.Add(b < bones.Length ? bones[b].Item2 : 0); }
                }
                o.I.AddRange([at, at + 2, at + 1, at, at + 3, at + 2]);
            }
        }
        return o.Mesh();
    }
}
