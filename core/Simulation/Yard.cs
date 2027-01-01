using System.Numerics;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Core.Simulation;

/// <summary>How an object reacts to the vehicle.</summary>
public enum YardKind { Solid, Fence, Topple, Push }

/// <summary>One wheel, or whatever else touches the ground: place, half width, radius, and which way it leaves its mark.</summary>
public sealed record WheelConfig { public float X { get; init; } public float Z { get; init; } public float Width { get; init; } = 0.3f; public float Radius { get; init; } = 0.4f; public bool Steers { get; init; } }
/// <summary>The vehicle of a world. Tread: bars, blocks, line, track, glow or smear.</summary>
public sealed record RideConfig { public string Name { get; init; } = "Vehicle"; public string Tread { get; init; } = "blocks"; public string Mark { get; init; } = "#3a2f26"; public float Speed { get; init; } = 1; public float HalfWidth { get; init; } = 0.95f; public float HalfLength { get; init; } = 1.6f; public List<WheelConfig> Wheels { get; init; } = new(); }

public sealed class YardObject
{
    public required string Id { get; init; } public required string Type { get; init; } public required YardKind Kind { get; init; }
    public Vector3 Home { get; init; } public Quaternion HomeTurn { get; init; } = Quaternion.Identity;
    public float Radius { get; init; } = 0.5f; public float Height { get; init; } = 1;
    /// <summary>Flat boxes around the object in world space: centre, half size, direction of its x axis.</summary>
    public List<(Vector2 C, Vector2 Half, Vector2 Ax)> Boxes { get; init; } = new();
    public Vector3 Position; public Quaternion Turn = Quaternion.Identity; public Vector3 Velocity, Spin;
    /// <summary>A broken fence or fallen object.</summary>
    public bool Down; public bool Awake; public bool Moved; internal float Lean, LeanSpeed; internal Vector3 LeanAxis;
}

/// <summary>
/// The vehicle and everything it can hit. It runs beside the ostriches: walking areas never change, birds are only
/// nudged, and all damage is forgotten by Reset, which happens with every change of worlds.
/// </summary>
public sealed class Yard
{
    private const float Step = 1 / 60f; private float[] _bounds; private float _left; private Vector2 _vel; private double _quietFor; private bool _dirty;
    private readonly Dictionary<string, double> _bumped = new(); private double _time;

    public List<YardObject> Objects { get; } = new();
    public Vector3 HomePosition { get; private set; } public float HomeYaw { get; private set; }
    public Vector3 Position { get; private set; } public float Yaw { get; private set; } public float SteerAngle { get; private set; }
    /// <summary>Forward speed. Negative when reversing.</summary>
    public float Speed { get; private set; }
    /// <summary>Sideways speed: how much the tires are sliding.</summary>
    public float Slip { get; private set; }
    /// <summary>Total distance rolled, for turning the wheels.</summary>
    public float Rolled { get; private set; }
    public float Jolt { get; private set; }
    public bool Moved { get; private set; } public bool Driving { get; set; }
    public float Throttle { get; set; } public float Steer { get; set; } public bool Handbrake { get; set; }
    public RideConfig Ride { get; set; } = new();
    public float TopSpeed { get; set; } = 8; public float BumpStrength { get; set; } = 1;
    /// <summary>Fence sections that hold at the moment, because somebody stands on them.</summary>
    public Func<YardObject, bool>? Protected { get; set; }
    /// <summary>Everybody close enough to be nudged.</summary>
    public Func<IEnumerable<(string Id, Vector3 Position)>>? Birds { get; set; }

    /// <summary>Height of the ground at a place. Level unless somebody says otherwise.</summary>
    public Func<float, float, float> Ground { get; set; } = (_, _) => 0;
    /// <summary>How far the vehicle may go: minX, minZ, maxX, maxZ. It bounces off the edge like off a wall, also in the air, so it can never leave the map.</summary>
    public float[] Bounds { get => _bounds; set { if (value.Length != 4 || value[0] >= value[2] || value[1] >= value[3]) throw new ArgumentException("bounds"); _bounds = value; } }
    /// <summary>In the air after a crest or an edge. No grip until it lands.</summary>
    public bool Flying { get; private set; }
    private float _rise; private const float Gravity = 14;
    private float Floor(Vector3 p) => Ground(p.X, p.Z);
    /// <summary>Back to where it started, without touching anything else.</summary>
    public void BringHome() { (Position, Yaw, Speed, Slip, SteerAngle, _vel, Jolt, _rise, Flying) = (HomePosition, HomeYaw, 0, 0, 0, default, 0, 0, false); _dirty = true; Asleep = false; }

    public event Action<YardObject>? Broke; public event Action<string, Vector3>? Bumped; public event Action<float>? Crashed;
    /// <summary>Objects or the parked vehicle have come to rest somewhere new: paths have to be planned around them.</summary>
    public event Action? Settled;
    public event Action? WasReset;

    public Yard(float[] bounds, Vector3 home, float yaw) { _bounds = bounds; (HomePosition, HomeYaw) = (home, yaw); Position = home; Yaw = yaw; }

    public void Reset()
    {
        foreach (var o in Objects) Repair(o);
        Objects.RemoveAll(o => o.Id.StartsWith("loose.")); (Position, Yaw, Speed, Slip, SteerAngle, _vel, Moved, Rolled, Jolt) = (HomePosition, HomeYaw, 0, 0, 0, default, false, 0, 0); Throttle = Steer = _rise = 0; Flying = _dirty = false; _bumped.Clear(); Asleep = false; WasReset?.Invoke();
    }
    public static void Repair(YardObject o) { o.Position = o.Home; o.Turn = Quaternion.Identity; o.Velocity = o.Spin = default; o.Down = o.Awake = false; o.Moved = true; o.Lean = o.LeanSpeed = 0; }

    public Vector2 Forward => new(MathF.Sin(Yaw), MathF.Cos(Yaw));
    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    /// <summary>Parked, and everything it has hit lies still. Then there is nothing to work out.</summary>
    public bool Asleep { get; private set; }
    public void Tick(float dt)
    {
        if (Asleep) { if (!Driving) return; Asleep = false; }
        _left = Math.Min(_left + dt, 0.25f);
        while (_left >= Step) { _left -= Step; _time += Step;
            // At silly speeds it moves in many small steps, so that it cannot jump through a wall or over the edge.
            int parts = Math.Clamp((int)MathF.Ceiling(_vel.Length() * Step / 0.35f), 1, 24); for (int i = 0; i < parts; i++) Drive(Step / parts);
            foreach (var o in Objects) if (o.Awake) Move(o, Step); }
        bool quiet = Math.Abs(Speed) < 0.05f && Objects.All(o => !o.Awake); _quietFor = quiet ? _quietFor + dt : 0;
        if (_dirty && _quietFor > 0.4) { _dirty = false; Settled?.Invoke(); }
        Asleep = !Driving && !_dirty && !Flying && Jolt <= 0 && _quietFor > 0.5;
    }

    // ---- Vehicle --------------------------------------------------------------------------------

    private void Drive(float dt)
    {
        Jolt = Math.Max(0, Jolt - dt * 4); float top = TopSpeed * Ride.Speed, gas = Driving ? Math.Clamp(Throttle, -1, 1) : 0, turn = Driving ? Math.Clamp(Steer, -1, 1) : 0; bool brake = Driving ? Handbrake : true;
        if (!float.IsFinite(_vel.X + _vel.Y + Yaw + Position.Y)) { BringHome(); return; }
        if (Flying) { Fly(dt); return; }
        SteerAngle += Math.Clamp(turn * 0.62f - SteerAngle, -3.5f * dt, 3.5f * dt);
        if (Math.Abs(Speed) < 0.02f && gas == 0 && Math.Abs(Slip) < 0.02f) { Speed = Slip = 0; _vel = default; return; }
        var f = Forward; var side = new Vector2(f.Y, -f.X); float along = Vector2.Dot(_vel, f), across = Vector2.Dot(_vel, side);
        float target = gas > 0 ? gas * top : gas * top * 0.5f, rate = gas == 0 ? 3.5f : Math.Sign(gas) != Math.Sign(along) && Math.Abs(along) > 0.3f ? Math.Max(14, top * 1.6f) : Math.Max(7, top * 0.7f); if (brake) { target = 0; rate = Driving ? Math.Max(7, top * 0.5f) : Math.Max(12, top * 1.2f); }
        along += Math.Clamp(target - along, -rate * dt, rate * dt); across *= MathF.Exp(-(brake && Driving ? 1.6f : 7f) * dt);
        float yaw = along / Math.Max(1.4f, Ride.HalfLength * 1.35f) * MathF.Tan(SteerAngle); if (brake && Driving) yaw *= 1.5f;
        Yaw = MathF.IEEERemainder(Yaw + Math.Clamp(yaw, -2.6f, 2.6f) * dt, MathF.Tau);
        // Velocity keeps its direction for a moment when the nose turns: that is the slide.
        _vel = f * along + side * across; var p = Flat(Position) + _vel * dt; if (_vel.LengthSquared() > 0.001f) { Moved = _dirty = true; }
        Cliff(); p = Flat(Position) + _vel * dt; float was = Position.Y, y = Ground(p.X, p.Y); Rolled += along * dt;
        // Over a crest the ground falls away faster than the vehicle does: it takes off.
        float rise = Math.Min(16, _rise); if (_vel.LengthSquared() > 9 && was + (rise - Gravity * dt) * dt > y + 0.03f) { Position = new Vector3(p.X, Math.Max(was, y), p.Y); _rise = rise; Flying = true; }
        else { _rise = dt > 0 ? _rise + ((y - was) / dt - _rise) * Math.Min(1, dt * 25) : 0; Position = new Vector3(p.X, y, p.Y); }
        Collide(); if (!Flying) Position = Position with { Y = Floor(Position) }; f = Forward; side = new(f.Y, -f.X); Speed = Vector2.Dot(_vel, f); Slip = Vector2.Dot(_vel, side);
    }

    private void Fly(float dt)
    {
        _rise -= Gravity * dt; Cliff(); Position += new Vector3(_vel.X, _rise, _vel.Y) * dt; Moved = _dirty = true; Collide(); float y = Floor(Position); Speed = Vector2.Dot(_vel, Forward); Slip = Vector2.Dot(_vel, new Vector2(Forward.Y, -Forward.X)); if (Position.Y > y) return;
        Position = Position with { Y = y }; Flying = false; if (_rise < -4) { Jolt = 1; Crashed?.Invoke(-_rise); } _rise = 0;
    }

    /// <summary>Slopes are for driving up. Anything much steeper than 45 degrees is a wall.</summary>
    private void Cliff()
    {
        float speed = _vel.Length(); if (speed < 0.01f) return; var dir = _vel / speed; float reach = Math.Max(0.8f, Ride.HalfWidth); var nose = Flat(Position) + dir * reach; if (Ground(nose.X, nose.Y) - Position.Y < reach * 1.3f) return;
        var down = -new Vector2(Ground(nose.X + 0.6f, nose.Y) - Ground(nose.X - 0.6f, nose.Y), Ground(nose.X, nose.Y + 0.6f) - Ground(nose.X, nose.Y - 0.6f)); var n = down.LengthSquared() > 0.01f ? Vector2.Normalize(down) : -dir; if (Vector2.Dot(n, dir) > -0.15f) n = -dir; Bounce(n, 0.35f);
    }

    /// <summary>The vehicle as three circles along its length: quick, and it slides along walls instead of catching.</summary>
    private IEnumerable<(Vector2 C, float R)> Hull() { float r = Ride.HalfWidth, reach = Math.Max(0, Ride.HalfLength - r); var f = Forward; for (int i = -1; i <= 1; i++) yield return (Flat(Position) + f * reach * i, r); }

    private void Shift(Vector2 by) => Position += new Vector3(by.X, 0, by.Y);
    private void Bounce(Vector2 n, float back)
    {
        float into = Vector2.Dot(_vel, n); if (into >= 0) return;
        _vel -= n * into * (1 + back); if (into < -2) { Jolt = 1; Crashed?.Invoke(-into); }
    }

    private void Collide()
    {
        foreach (var o in Objects)
        {
            if (o.Down || o.Position.Y - Position.Y > 1.4f || Position.Y - o.Position.Y > o.Height + 0.2f || Vector2.Distance(Flat(o.Position), Flat(Position)) > 12) continue;
            for (int i = 0; i < 3; i++)
            {
                float r = Ride.HalfWidth; var c = Flat(Position) + Forward * Math.Max(0, Ride.HalfLength - r) * (i - 1);
                if (o.Kind is YardKind.Push or YardKind.Topple)
                {
                    var d = Flat(o.Position) - c; float len = d.Length(), gap = r + o.Radius - len; if (gap <= 0) continue;
                    var n = len > 0.01f ? d / len : Forward; float hit = Math.Max(0, Vector2.Dot(_vel, n));
                    if (o.Kind == YardKind.Topple) { if (hit > 0.6f) { Knock(o, n, hit); _vel *= 0.9f; Jolt = 0.6f; break; } Shift(-n * gap); Bounce(-n, 0.1f); continue; }
                    o.Position += new Vector3(n.X, 0, n.Y) * gap; o.Velocity += new Vector3(n.X, 0, n.Y) * Math.Max(0, hit * 1.25f - Vector2.Dot(Flat(o.Velocity), n)); o.Spin = new Vector3(0, (n.X * Forward.Y - n.Y * Forward.X) * hit * 0.9f, 0); o.Awake = o.Moved = true; _dirty = true; if (hit > 1) { _vel *= 0.985f; }
                    continue;
                }
                foreach (var b in o.Boxes)
                {
                    if (!Overlap(c, r, b, out var n, out float gap)) continue;
                    float hit = -Vector2.Dot(_vel, n);
                    if (o.Kind == YardKind.Fence && hit > 1.6f && Protected?.Invoke(o) != true) { Smash(o, -n, hit); _vel *= 0.86f; Jolt = 1; break; }
                    Shift(n * gap); Bounce(n, 0.35f);
                }
                if (o.Down) break;
            }
        }
        foreach (var (c, r) in Hull().ToList())
        {
            if (c.X - r < _bounds[0]) { Shift(new(_bounds[0] - c.X + r, 0)); Bounce(Vector2.UnitX, 0.4f); } if (c.X + r > _bounds[2]) { Shift(new(_bounds[2] - c.X - r, 0)); Bounce(-Vector2.UnitX, 0.4f); }
            if (c.Y - r < _bounds[1]) { Shift(new(0, _bounds[1] - c.Y + r)); Bounce(Vector2.UnitY, 0.4f); } if (c.Y + r > _bounds[3]) { Shift(new(0, _bounds[3] - c.Y - r)); Bounce(-Vector2.UnitY, 0.4f); }
        }
        if (Birds == null || BumpStrength <= 0) return;
        foreach (var (id, at) in Birds())
        {
            if (Math.Abs(at.X - Position.X) > 6 || Math.Abs(at.Z - Position.Z) > 6 || Position.Y > 1.8f) continue;
            foreach (var (c, r) in Hull())
            {
                var d = Flat(at) - c; float len = d.Length(); if (len > r + 0.45f) continue;
                if (_bumped.TryGetValue(id, out var last) && _time - last < 0.35) break; _bumped[id] = _time;
                var n = len > 0.01f ? d / len : Forward; float hit = Math.Max(0, Vector2.Dot(_vel, n)); var push = (n * (2.5f + hit * 1.1f) + _vel * 0.25f) * BumpStrength;
                Bumped?.Invoke(id, new Vector3(push.X, 0, push.Y)); _vel -= n * hit * 0.25f; if (hit > 1) Jolt = Math.Max(Jolt, 0.7f); break;
            }
        }
    }

    private static bool Overlap(Vector2 c, float r, (Vector2 C, Vector2 Half, Vector2 Ax) b, out Vector2 n, out float gap)
    {
        var ay = new Vector2(-b.Ax.Y, b.Ax.X); var d = c - b.C; float x = Vector2.Dot(d, b.Ax), y = Vector2.Dot(d, ay), cx = Math.Clamp(x, -b.Half.X, b.Half.X), cy = Math.Clamp(y, -b.Half.Y, b.Half.Y); var q = new Vector2(x - cx, y - cy); float len = q.Length();
        if (len > r) { n = default; gap = 0; return false; }
        if (len > 1e-4f) { n = (b.Ax * q.X + ay * q.Y) / len; gap = r - len; return true; }
        // The centre is inside: leave through the nearest side.
        float ex = b.Half.X - Math.Abs(x), ey = b.Half.Y - Math.Abs(y); if (ex < ey) { n = b.Ax * (x < 0 ? -1 : 1); gap = ex + r; } else { n = ay * (y < 0 ? -1 : 1); gap = ey + r; } return true;
    }

    // ---- Objects --------------------------------------------------------------------------------

    private void Smash(YardObject o, Vector2 dir, float hit)
    {
        o.Down = o.Awake = o.Moved = true; _dirty = true; hit = Math.Min(hit, 45); var v = dir * hit * 0.75f + _vel * 0.35f; if (v.Length() > 40) v *= 40 / v.Length(); o.Velocity = new Vector3(v.X, 2.6f + hit * 0.25f, v.Y);
        float wobble = (o.Id.GetHashCode(StringComparison.Ordinal) % 7 - 3) * 0.35f; o.Spin = new Vector3(dir.Y, 0, -dir.X) * (2.2f + hit * 0.35f) + new Vector3(0, wobble, 0); Broke?.Invoke(o);
    }
    private void Knock(YardObject o, Vector2 dir, float hit) { hit = Math.Min(hit, 30); o.Down = o.Awake = o.Moved = true; _dirty = true; o.LeanAxis = Vector3.Normalize(new Vector3(dir.Y, 0, -dir.X)); o.LeanSpeed = 1.2f + hit * 0.45f; o.Velocity = new Vector3(dir.X, 0, dir.Y) * hit * 0.35f; Broke?.Invoke(o); }

    private void Move(YardObject o, float dt)
    {
        o.Moved = true;
        if (o.Kind == YardKind.Topple)
        {
            // Falls like a tree, gets a small bounce, and lies.
            o.LeanSpeed += 7.5f * MathF.Sin(Math.Max(0.12f, o.Lean)) * dt; o.Lean += o.LeanSpeed * dt; if (o.Lean > 1.5f) { o.Lean = 1.5f; o.LeanSpeed = -o.LeanSpeed * 0.28f; if (Math.Abs(o.LeanSpeed) < 0.35f) { o.LeanSpeed = 0; o.Awake = false; } }
            o.Turn = Quaternion.CreateFromAxisAngle(o.LeanAxis, o.Lean); float over = o.Position.Y - Floor(o.Position); o.Position += o.Velocity * dt; o.Velocity *= MathF.Exp(-4 * dt); Inside(o); o.Position.Y = Floor(o.Position) + over; return;
        }
        if (o.Kind == YardKind.Fence)
        {
            o.Velocity.Y -= 9.8f * dt; o.Position += o.Velocity * dt; float w = o.Spin.Length(); if (w > 0.001f) o.Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(o.Spin / w, w * dt) * o.Turn);
            // Panels come to rest lying flat, 12 cm above the ground because of their thickness.
            float floor = Floor(o.Position) + 0.12f; if (o.Position.Y < floor && o.Velocity.Y < 0)
            {
                o.Position.Y = floor; if (o.Velocity.Y < -2.2f) { o.Velocity = o.Velocity with { Y = -o.Velocity.Y * 0.3f } * 0.6f; o.Spin *= 0.5f; } else { o.Velocity *= MathF.Exp(-7 * dt); o.Velocity.Y = 0; o.Spin = default; Flatten(o, dt); if (Flat(o.Velocity).Length() < 0.05f && o.Lean >= 1) o.Awake = false; }
            }
            Inside(o); return;
        }
        // Barrels, crates and bales.
        var before = Flat(o.Position); o.Position += o.Velocity * dt; // Whatever is pulled out quickly no longer holds up what stood on it.
        bool supported = Objects.Any(u => u != o && Flat(u.Velocity).Length() < 1.2f && u.Kind == YardKind.Push && Math.Abs(u.Position.Y + u.Height - o.Position.Y) < 0.12f && Vector2.Distance(Flat(u.Position), Flat(o.Position)) < u.Radius + 0.35f);
        float ground = Floor(o.Position); if (o.Position.Y > ground + 0.02f && !supported) { o.Velocity.Y -= 9.8f * dt; if (o.Position.Y + o.Velocity.Y * dt <= ground) { o.Position.Y = ground; o.Velocity.Y = 0; } } else { o.Velocity.Y = 0; if (!supported) o.Position.Y = ground; }
        float drag = MathF.Exp(-2.4f * dt); o.Velocity = new Vector3(o.Velocity.X * drag, o.Velocity.Y, o.Velocity.Z * drag); o.Spin *= drag; if (Math.Abs(o.Spin.Y) > 0.001f) o.Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY, o.Spin.Y * dt) * o.Turn);
        foreach (var u in Objects)
        {
            if (u == o || u.Down || Math.Abs(u.Position.Y - o.Position.Y) > 0.6f) continue;
            if (u.Kind is YardKind.Push or YardKind.Topple)
            {
                var d = Flat(u.Position) - Flat(o.Position); float len = d.Length(), gap = u.Radius + o.Radius - len; if (gap <= 0) continue; var n = len > 0.01f ? d / len : Vector2.UnitX; float hit = Vector2.Dot(Flat(o.Velocity - u.Velocity), n);
                if (u.Kind == YardKind.Topple) { if (hit > 2) Knock(u, n, hit * 0.6f); else o.Position -= new Vector3(n.X, 0, n.Y) * gap; continue; }
                // Resting neighbours that only touch are left in peace.
                if (hit < 0.05f && gap < 0.12f) continue;
                o.Position -= new Vector3(n.X, 0, n.Y) * gap * 0.5f; u.Position += new Vector3(n.X, 0, n.Y) * gap * 0.5f; if (hit > 0) { var j = new Vector3(n.X, 0, n.Y) * hit * 0.8f; o.Velocity -= j; u.Velocity += j; } u.Awake = true;
            }
            else foreach (var b in u.Boxes) if (Overlap(Flat(o.Position), o.Radius, b, out var n, out float gap)) { o.Position += new Vector3(n.X, 0, n.Y) * gap; float into = Vector2.Dot(Flat(o.Velocity), n); if (into < 0) o.Velocity -= new Vector3(n.X, 0, n.Y) * into * 1.4f; }
        }
        if (Flat(o.Velocity).Length() is > 40 and var wild) { o.Velocity.X *= 40 / wild; o.Velocity.Z *= 40 / wild; } Inside(o); if (o.Position.Y <= Floor(o.Position) + 0.03f || supported) if (o.Velocity.LengthSquared() < 0.01f && Vector2.Distance(before, Flat(o.Position)) < 0.004f) { o.Velocity = o.Spin = default; o.Awake = false; }
    }

    private static void Flatten(YardObject o, float dt)
    {
        // Turns the panel the short way until its face points up or down.
        var face = Vector3.Transform(Vector3.UnitZ, o.Turn * o.HomeTurn); var up = face.Y < 0 ? -Vector3.UnitY : Vector3.UnitY; var axis = Vector3.Cross(face, up); float s = axis.Length(), angle = MathF.Atan2(s, Vector3.Dot(face, up));
        if (s < 0.01f || angle < 0.02f) { o.Lean = 1; return; }
        o.Turn = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(axis / s, Math.Min(angle, 6 * dt)) * o.Turn);
    }
    private void Inside(YardObject o) { o.Position.X = Math.Clamp(o.Position.X, Math.Min(_bounds[0], o.Home.X), Math.Max(_bounds[2], o.Home.X)); o.Position.Z = Math.Clamp(o.Position.Z, Math.Min(_bounds[1], o.Home.Z), Math.Max(_bounds[3], o.Home.Z)); }
}
