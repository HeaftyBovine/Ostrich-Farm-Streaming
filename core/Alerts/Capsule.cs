using System.Numerics;

namespace OstrichFarm.Core.Alerts;

/// <summary>One flat piece of a capsule. Tone: 0 the color itself, below 0 darker, above 0 lighter. Line: 0 filled, otherwise the width of a stroke. Edge: drawn in the color of the outline.</summary>
public sealed record CapsulePiece(Vector2[] Points, float Tone = 0, float Line = 0, bool Edge = false, bool Closed = true);

/// <summary>
/// The shapes that can hold a text or a whole alert. They are worked out for every size, so corners, waves and planks keep their
/// proportions whether they hold one word or five lines. The page in OBS has the same rules in capsules.js; a test compares both.
/// </summary>
public static class Capsule
{
    public const string Bubble = "bubble", Cloud = "cloud", Sign = "sign", Ribbon = "ribbon", Burst = "burst", Card = "card", Board = "board", Ticket = "ticket", Own = "own";
    public sealed record Kind(string Id, string Name, string Back, string Text, string Edge, float EdgeWidth, float PadX, float PadY, float Grow = 0);
    /// <summary>Colors that suit each shape. The streamer can change them.</summary>
    public static readonly Kind[] All =
    [
        new(Bubble, "Speech bubble", "#fffdf7", "#2a2521", "#2a2521", 5, 30, 18), new(Cloud, "Cloud", "#ffffff", "#2d3a4a", "#6fa3cf", 5, 44, 30, 0.04f), new(Sign, "Wooden sign", "#b9793f", "#fff3dc", "#4a2a12", 5, 44, 20),
        new(Ribbon, "Ribbon", "#c8323f", "#ffffff", "#6d1220", 4, 34, 12), new(Burst, "Comic burst", "#ffd23f", "#b3161f", "#1b1714", 6, 24, 16, 0.31f),
        new(Card, "Card", "#20292c", "#ffffff", "#f0b44c", 8, 40, 24), new(Board, "Framed board", "#f7eeda", "#3a2a1c", "#8a5a2e", 6, 30, 22), new(Ticket, "Ticket", "#f4c95d", "#4a2410", "#a8472a", 4, 52, 26),
    ];
    /// <summary>For the shape behind a whole alert: those that hold several things come first.</summary>
    public static readonly string[] BackdropOrder = [Card, Board, Ticket, Sign, Ribbon, Cloud, Burst, Bubble];
    public static Kind? Get(string id) => Array.Find(All, k => k.Id == id);
    /// <summary>The least space between text and shape in a box of this size, across and down.</summary>
    public static (float X, float Y) Pad(Kind? k, float w, float h) => (MathF.Min(k?.PadX ?? 36, w * 0.14f), MathF.Min(k?.PadY ?? 24, h * 0.16f));
    /// <summary>How much of a length is left for text. Round shapes need more around longer text.</summary>
    public static float Room(float whole, float pad, float grow) => MathF.Min(whole - 2 * pad, whole / (1 + 2 * grow));
    /// <summary>How long the shape is around a text of this length.</summary>
    public static float Around(float text, float pad, float grow) => text + 2 * MathF.Max(pad, grow * text);
    /// <summary>Only these can point at somebody, and only when they hold nothing but that viewer's own words.</summary>
    public static bool CanPoint(string id) => id is Bubble or Cloud;

    private static Vector2 V(float x, float y) => new(x, y);
    private static Vector2 At(float a, float r = 1) => new(MathF.Cos(a) * r, MathF.Sin(a) * r);

    /// <summary>The pieces from back to front for a body of w times h. Aim: what it points at, in the same coordinates, or null.</summary>
    public static List<CapsulePiece> Shape(string kind, float w, float h, Vector2? aim, float edge)
    {
        var l = new List<CapsulePiece>(); if (w < 4 || h < 4) return l;
        switch (kind)
        {
            case Bubble:
            {
                var p = Round(w, h, MathF.Min(h * 0.42f, 42)); if (aim is { } t) p = Tail(p, w, h, t); l.Add(new(p)); if (edge > 0) l.Add(new(p, 0, edge, true)); break;
            }
            case Cloud:
            {
                // Bumps of about even width around a box with very round corners. Each one is an arc between two points on it.
                float a = w / 2, b = h / 2, small = MathF.Min(w, h), bump = Math.Clamp(small * 0.42f, 18, 64), inset = MathF.Min(bump * 0.36f, small * 0.2f); var way = Round(w - 2 * inset, h - 2 * inset, MathF.Min((small - 2 * inset) * 0.46f, 70)); float around = 0; for (int i = 0; i < way.Length; i++) around += Vector2.Distance(way[i], way[(i + 1) % way.Length]);
                int n = Math.Max(6, (int)MathF.Round(around / bump)); var on = new List<Vector2>(); float each = around / n, gone = 0; for (int i = 0; i < way.Length && on.Count < n; i++) { Vector2 q = way[i], z = way[(i + 1) % way.Length]; float d = Vector2.Distance(q, z); while (on.Count < n && on.Count * each <= gone + d) { on.Add(V(inset, inset) + (d < 1e-6f ? q : Vector2.Lerp(q, z, (on.Count * each - gone) / d))); } gone += d; } while (on.Count < n) on.Add(on[0]);
                var p = new List<Vector2>(); for (int i = 0; i < n; i++) { Vector2 q = on[i], z = on[(i + 1) % n], d = z - q; float high = 0.40f + 0.10f * MathF.Sin(i * 2.1f); for (int k = 0; k < 8; k++) { float u = k / 8f * MathF.PI; p.Add(q + d * (0.5f - 0.5f * MathF.Cos(u)) + V(d.Y, -d.X) * (MathF.Sin(u) * high)); } }
                var o = p.ToArray(); if (aim is { } t)
                {
                    var c = V(a, b); var d = t - c; float far = d.Length(); if (far > 1) { d /= far; float rim = MathF.Min(MathF.Abs(d.X) < 1e-4f ? 1e9f : a / MathF.Abs(d.X), MathF.Abs(d.Y) < 1e-4f ? 1e9f : b / MathF.Abs(d.Y)), left = MathF.Min(far - rim, h * 0.75f + 20); float r = Math.Clamp(h * 0.11f, 7, 24); for (int i = 0; i < 2 && left > r; i++) { var q = Circle(c + d * (rim + left * (0.32f + 0.42f * i)), r * (1 - 0.38f * i)); l.Add(new(q)); if (edge > 0) l.Add(new(q, 0, edge * 0.8f, true)); } }
                }
                l.Add(new(o)); if (edge > 0) l.Add(new(o, 0, edge, true)); break;
            }
            case Sign:
            {
                float post = Math.Clamp(w * 0.05f, 12, 34), down = h * 0.42f, cut = Math.Clamp(h * 0.12f, 6, 20); var stick = new[] { V(w / 2 - post, h * 0.5f), V(w / 2 + post, h * 0.5f), V(w / 2 + post * 0.92f, h + down), V(w / 2 - post * 0.92f, h + down) }; l.Add(new(stick, -0.28f)); if (edge > 0) l.Add(new(stick, 0, edge, true));
                int n = Math.Clamp((int)MathF.Round(h / 86), 1, 6); float each = h / n;
                for (int i = 0; i < n; i++)
                {
                    float y = i * each, s = (i % 2 == 0 ? 1 : -1) * cut * 0.35f; var q = new[] { V(cut * 0.5f + s, y), V(w - cut * 0.6f + s, y + 1), V(w + s, y + each * 0.32f), V(w - cut * 0.7f + s, y + each * 0.58f), V(w - cut * 0.2f + s, y + each - 1), V(cut * 0.2f + s, y + each), V(cut * 0.9f + s, y + each * 0.6f), V(s, y + each * 0.3f) };
                    l.Add(new(q, i % 2 == 0 ? 0 : -0.07f)); foreach (float f in new[] { 0.28f, 0.72f }) l.Add(new([V(w * (0.08f + 0.05f * f) + s, y + each * f), V(w * 0.4f, y + each * (f + 0.03f)), V(w * (0.93f - 0.1f * f) + s, y + each * (f - 0.02f))], -0.14f, MathF.Max(1.5f, edge * 0.45f), false, false));
                    if (edge > 0) l.Add(new(q, 0, edge, true)); foreach (float x in new[] { cut * 1.7f, w - cut * 1.9f }) l.Add(new(Circle(V(x + s, y + each / 2), Math.Clamp(cut * 0.3f, 2.5f, 6)), -0.5f));
                }
                break;
            }
            case Ribbon:
            {
                float tail = Math.Clamp(h * 0.55f, 18, 70), drop = h * 0.2f, fold = tail * 0.55f;
                foreach (int side in new[] { 0, 1 }) { Vector2 M(float x, float y) => V(side == 0 ? x : w - x, y); var back = new[] { M(fold, drop), M(-tail, drop), M(-tail * 0.45f, drop + h / 2), M(-tail, drop + h), M(fold, drop + h) }; l.Add(new(back, -0.18f)); if (edge > 0) l.Add(new(back, 0, edge, true)); var under = new[] { M(0, h), M(fold, h), M(fold, h + drop) }; l.Add(new(under, -0.5f)); if (edge > 0) l.Add(new(under, 0, edge, true)); }
                var front = new[] { V(0, 0), V(w, 0), V(w, h), V(0, h) }; l.Add(new(front)); foreach (float y in new[] { h * 0.09f, h * 0.91f }) l.Add(new([V(0, y), V(w, y)], 0.28f, MathF.Max(1.5f, edge * 0.5f), false, false)); if (edge > 0) l.Add(new(front, 0, edge, true)); break;
            }
            case Card:
            {
                // A panel with a bar in the second color down its left side, and a soft step below it.
                float r = MathF.Min(MathF.Min(w, h) * 0.18f, 26), bar = MathF.Min(edge * 1.6f, w * 0.2f); var p = Round(w, h, r); l.Add(new([.. p.Select(q => q + V(0, 9))], -0.55f)); l.Add(new(p)); if (bar <= 0) break;
                float Lean(float y) { float over = Math.Clamp(r - MathF.Min(y, h - y), 0, r); return r - MathF.Sqrt(r * r - over * over); } var side = new List<Vector2>(); float top = bar >= r ? 0 : r - MathF.Sqrt(r * r - (r - bar) * (r - bar)); for (int i = 0; i <= 24; i++) { float y = top + (h - 2 * top) * i / 24f; side.Add(V(Lean(y), y)); } side.Add(V(bar, h - top)); side.Add(V(bar, top)); l.Add(new([.. side], 0, 0, true)); break;
            }
            case Board:
            {
                // The frame lies around the body, so the text keeps all of it.
                float f = edge * 3.4f; Vector2[] Box(float o) => [V(-o, -o), V(w + o, -o), V(w + o, h + o), V(-o, h + o)]; if (f > 0) l.Add(new(Box(f), 0, 0, true)); l.Add(new(Box(0))); if (f <= 0) break; l.Add(new(Box(0), -0.45f, MathF.Max(1.5f, edge * 0.5f))); l.Add(new(Box(f), -0.62f, MathF.Max(1.5f, edge * 0.45f)));
                foreach (int sx in new[] { 0, 1 }) foreach (int sy in new[] { 0, 1 }) { float X(float o) => sx == 0 ? -o : w + o; float Y(float o) => sy == 0 ? -o : h + o; l.Add(new([V(X(0), Y(0)), V(X(f), Y(f))], -0.62f, MathF.Max(1.2f, edge * 0.35f), false, false)); } break;
            }
            case Ticket:
            {
                float r = Math.Clamp(MathF.Min(w, h) * 0.17f, 5, 30), mid = r * 0.62f; var p = new List<Vector2>(); void Bite(float x, float y, float rr, float from, float sweep) { for (int i = 0; i <= 8; i++) p.Add(V(x, y) + At(from + sweep * i / 8f, rr)); } const float half = MathF.PI / 2;
                Bite(w, 0, r, MathF.PI, -half); Bite(w, h / 2, mid, -half, -MathF.PI); Bite(w, h, r, -half, -half); Bite(0, h, r, 0, -half); Bite(0, h / 2, mid, half, -MathF.PI); Bite(0, 0, r, half, -half); var o = p.ToArray(); l.Add(new(o)); if (edge > 0) l.Add(new(o, 0, edge, true));
                // The line to tear along, near both ends.
                float stub = MathF.Min(r * 1.55f, w * 0.25f), dash = MathF.Max(5, h * 0.05f); int n = Math.Max(1, (int)((h - 2 * dash) / (2 * dash))); float gap = (h - n * dash) / (n + 1); foreach (float x in new[] { stub, w - stub }) for (int i = 0; i < n; i++) { float y = gap + i * (dash + gap); l.Add(new([V(x, y), V(x, y + dash)], -0.32f, MathF.Max(2, edge * 0.7f), false, false)); } break;
            }
            case Burst:
            {
                float a = w / 2, b = h / 2; int n = Math.Clamp((int)MathF.Round((w + h) / 62), 11, 34); var p = new Vector2[n * 2];
                for (int i = 0; i < p.Length; i++) { float u = i / (float)p.Length * MathF.Tau - MathF.PI / 2, k = i % 2 == 1 ? 0.80f : 0.98f + 0.09f * MathF.Sin(i * 2.4f); p[i] = V(a + Squircle(MathF.Cos(u)) * a * k, b + Squircle(MathF.Sin(u)) * b * k); }
                l.Add(new(p)); if (edge > 0) l.Add(new(p, 0, edge, true)); break;
            }
        }
        return l;
    }

    /// <summary>Between an oval and a box, so corners of the text stay inside.</summary>
    private static float Squircle(float v) => MathF.Sign(v) * MathF.Pow(MathF.Abs(v), 0.72f);
    private static Vector2[] Circle(Vector2 c, float r) => [.. Enumerable.Range(0, 20).Select(i => c + At(i / 20f * MathF.Tau, r))];
    private static Vector2[] Round(float w, float h, float r)
    {
        r = MathF.Min(r, MathF.Min(w, h) / 2); var p = new List<Vector2>(); (float X, float Y, float A)[] corners = [(w - r, r, -MathF.PI / 2), (w - r, h - r, 0), (r, h - r, MathF.PI / 2), (r, r, MathF.PI)];
        foreach (var (x, y, a) in corners) for (int i = 0; i <= 8; i++) p.Add(V(x, y) + At(a + i / 8f * MathF.PI / 2, r)); return [.. p];
    }

    /// <summary>Opens the outline where it faces the target and draws it out to a point.</summary>
    private static Vector2[] Tail(Vector2[] p, float w, float h, Vector2 aim)
    {
        var c = V(w / 2, h / 2); if (aim.X > 0 && aim.X < w && aim.Y > 0 && aim.Y < h) return p; var d = aim - c;
        // Out of the side that faces the target most, not always where the straight line leaves: from a long flat bubble that would be a sliver along the edge.
        float beside = MathF.Max(-aim.X, aim.X - w), below = MathF.Max(-aim.Y, aim.Y - h); bool flat = below >= beside; float k = flat ? h / 2 / MathF.Max(0.01f, MathF.Abs(d.Y)) : w / 2 / MathF.Max(0.01f, MathF.Abs(d.X)); var gate = c + d * k; float wide = Math.Clamp(MathF.Min(w, h) * 0.17f, 9, 30), r = MathF.Min(MathF.Min(h * 0.42f, 42), MathF.Min(w, h) / 2);
        // Never on a round corner.
        gate = flat ? V(Hold(gate.X, r + wide, w - r - wide), gate.Y) : V(gate.X, Hold(gate.Y, r + wide * 0.5f, h - r - wide * 0.5f)); if (!flat) wide = MathF.Min(wide, h * 0.24f);
        var go = aim - gate; float len = MathF.Min(go.Length(), Math.Clamp(h * 0.55f, 26, 110)); if (len < 6) return p; var tip = gate + Vector2.Normalize(go) * len; var side = flat ? V(1, 0) : V(0, 1);
        Vector2 a = gate - side * wide, b = gate + side * wide; if (flat ? gate.Y > c.Y : gate.X < c.X) (a, b) = (b, a);
        // The outline runs clockwise; the three new points go between the two corners they lie between.
        int at = flat ? gate.Y > c.Y ? 18 : 0 : gate.X < c.X ? 27 : 9; if (flat) return [.. p[..at], a, tip, b, .. p[at..]];
        // Beside a low bubble the root of the tail reaches into the round corners: it starts on their curve, and what lies between is left out.
        bool left = gate.X < c.X; Vector2 Rim(Vector2 q) { float over = Math.Clamp(r - MathF.Min(q.Y, h - q.Y), 0, r), x = r - MathF.Sqrt(r * r - over * over); return V(left ? x : w - x, q.Y); } bool Out(Vector2 q) => MathF.Abs(q.Y - gate.Y) >= wide || (left ? q.X > r + 0.5f : q.X < w - r - 0.5f); return [.. p[..at].Where(Out), Rim(a), tip, Rim(b), .. p[at..].Where(Out)];
    }
    private static float Hold(float v, float lo, float hi) => lo > hi ? (lo + hi) / 2 : Math.Clamp(v, lo, hi);
}
