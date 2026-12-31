using System.Numerics;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Core.Simulation;

/// <summary>Finds a good place on top of a building and the way up to it, from nothing but the height at each point.</summary>
public static class RoofPath
{
    private const float Step = 0.2f, Foot = 0.22f;

    public static RoofRoute Find(RoofConfig c, Func<float, float, float> height)
    {
        float best = float.MinValue, topX = (c.Area[0] + c.Area[2]) / 2, topZ = (c.Area[1] + c.Area[3]) / 2;
        for (float x = c.Area[0]; x <= c.Area[2] + 0.001f; x += Step)
            for (float z = c.Area[1]; z <= c.Area[3] + 0.001f; z += Step)
            {
                float h = height(x, z), low = h, high = h;
                foreach (var (dx, dz) in new[] { (Foot, 0f), (-Foot, 0f), (0f, Foot), (0f, -Foot) }) { float q = height(x + dx, z + dz); low = MathF.Min(low, q); high = MathF.Max(high, q); }
                // High up, but not on the tip of a spire or beside a chimney, and rather towards the camera.
                float score = h - 3f * MathF.Max(0, high - low - 0.3f) + 0.12f * z;
                // Not behind a sign or a gable that is higher.
                var way = Vector2.Normalize(new Vector2(c.View[0] - x, c.View[1] - z)); float cover = 0; for (float d = 0.4f; d < 6; d += 0.3f) cover = MathF.Max(cover, height(x + way.X * d, z + way.Y * d) - h - 0.3f); score -= 1.6f * cover;
                if (score > best) (best, topX, topZ) = (score, x, z);
            }
        var ground = new Vector3(c.Ground[0], 0, c.Ground[1]); var top = new Vector3(topX, height(topX, topZ), topZ);
        // First along the wall to the place below the top, then straight up and over the edge.
        var route = new List<Vector3>(); var flat = new Vector3(topX, 0, topZ) - ground; float length = MathF.Max(0.01f, flat.Length()); float last = 0;
        for (float d = Step; d < length; d += Step)
        {
            var p = ground + flat * (d / length); float h = MathF.Max(0, height(p.X, p.Z));
            // A wall is climbed in front of it, a drop is taken behind the edge.
            if (h - last > 0.45f) { var before = ground + flat * (MathF.Max(0, d - Step * 2) / length); route.Add(before with { Y = last }); route.Add(before with { Y = h }); }
            route.Add(p with { Y = h }); last = h;
        }
        route.Add(top); return new RoofRoute(ground, Simplify(route));
    }

    /// <summary>Leaves out points on a straight line.</summary>
    private static List<Vector3> Simplify(List<Vector3> p)
    {
        var r = new List<Vector3>(); for (int i = 0; i < p.Count; i++)
        {
            if (r.Count > 0 && i + 1 < p.Count) { var a = p[i] - r[^1]; var b = p[i + 1] - p[i]; if (a.LengthSquared() < 1e-6f || Vector3.Dot(Vector3.Normalize(a), b.LengthSquared() < 1e-6f ? Vector3.Normalize(a) : Vector3.Normalize(b)) > 0.9995f) continue; }
            r.Add(p[i]);
        }
        return r;
    }
}
