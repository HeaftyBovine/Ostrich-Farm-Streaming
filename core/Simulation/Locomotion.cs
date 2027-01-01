using System.Numerics;
using OstrichFarm.Core.Behavior;

namespace OstrichFarm.Core.Simulation;

/// <summary>Path queries. The game implements this with Godot's NavigationServer.</summary>
public interface INavigation
{
    bool IsReady { get; }
    /// <summary>Fills <paramref name="path"/>. False when the target cannot be reached.</summary>
    bool TryFindPath(Vector3 from, Vector3 to, List<Vector3> path);
    Vector3 ClosestPoint(Vector3 p);
}

/// <summary>Moves one ostrich along a path with believable acceleration and turning, and notices when it is stuck.</summary>
public sealed class Locomotion : IAgentBody
{
    private static readonly float[] Speeds = [1.35f, 4.2f, 7.5f];
    private const float Accel = 5f, Decel = 9f, ArriveRadius = 0.25f;

    private readonly List<Vector3> _path = new();
    private int _next;
    private float _targetSpeed, _stuckTime;
    private Vector3 _stuckAnchor;
    private const float HopSeconds = 1.15f, HopLift = 0.26f, HopLand = 0.83f; // crouch, flight, landing
    private Vector3 _hopFrom, _hopTo; private float _hopSeconds = HopSeconds;
    private const float WallSpeed = 1.15f, RoofSpeed = 1.7f;
    private readonly List<Vector3> _climb = new(); private int _climbNext;
    private Vector3? _face;

    public Vector3 Position { get; private set; }
    public float Yaw { get; private set; }
    public float Speed { get; private set; }
    public float SpeedMultiplier { get; set; } = 1;
    public Gait Gait { get; private set; }
    public bool Moving => HasPath || PathPending;
    public bool HasPath => _next < _path.Count;
    public bool PathPending { get; private set; }
    public bool Arrived { get; private set; } = true;
    public bool MoveFailed { get; private set; }
    public Vector3 Destination { get; private set; }
    public bool Hopping { get; private set; }
    /// <summary>0 to 1 through the jump, including the crouch before and the landing after.</summary>
    public float HopProgress { get; private set; }
    /// <summary>On the ground or not. Raised ostriches ignore the navigation mesh.</summary>
    public bool Raised => Hopping || Climbing || Position.Y > 0.01f;
    /// <summary>On the way up a wall or along a roof.</summary>
    public bool Climbing { get; private set; }
    /// <summary>0 on level ground, 1 straight up. For drawing.</summary>
    public float Slope { get; private set; }
    public int RecoveryAttempts { get; private set; }
    /// <summary>Set after no meaningful progress for a while. The simulation then recovers the ostrich.</summary>
    public bool Stuck { get; private set; }
    public IReadOnlyList<Vector3> Path => _path;
    public int NextIndex => _next;

    private Vector3 _slide; private float _air;
    /// <summary>Height of the harmless little bounce after a bump. Only for drawing: the ostrich still counts as standing.</summary>
    public float Bounce { get; private set; }
    /// <summary>Extra turn while bouncing, for drawing.</summary>
    public float Spin { get; private set; }
    private const float Hop0 = 0.55f; private float _airTime = Hop0, _lift = Hop0;
    /// <summary>Somersaults after a really hard bump, for drawing.</summary>
    public float Tumble { get; private set; }
    public bool Dazed => _air > 0 || _slide.LengthSquared() > 0.09f;

    public const float TwirlSeconds = 2.6f; private float _twirl = -1;
    /// <summary>Showing off on the fence with a full turn.</summary>
    public bool Twirling => _twirl >= 0;
    /// <summary>0 to 1 through the turn.</summary>
    public float TwirlProgress => MathF.Max(0, _twirl);
    /// <summary>Extra turn for drawing. Slow at both ends, and lingering a little while the back is in view.</summary>
    public float Twirl { get { if (_twirl < 0) return 0; float u = Math.Clamp((_twirl - 0.08f) / 0.84f, 0, 1), e = u * u * (3 - 2 * u); return MathF.Tau * (e - 0.05f * MathF.Sin(2 * MathF.Tau * e) * 0.6f); } }
    /// <summary>Only for an ostrich that stands on something with nothing else to do.</summary>
    public bool StartTwirl() { if (!Raised || Hopping || Climbing || Twirling) return false; _twirl = 0; return true; }

    public void Knock(Vector3 push) { push.Y = 0; _slide += push; float m = _slide.Length(); if (m > 45) _slide *= 45 / m;
        // Ordinary bumps make a small hop. What goes beyond is somebody having fun with the settings: higher, longer, head over heels. Nobody is ever hurt.
        if (_air <= 0) { float wild = Math.Max(0, push.Length() - 11); _lift = Math.Min(22, Hop0 + wild * 0.22f); _airTime = wild > 0 ? Math.Max(Hop0, 2 * MathF.Sqrt(2 * _lift / 14)) : Hop0; _air = _airTime; }
        Speed = 0; }

    /// <summary>Placed by somebody else, at any height. Used by the UFO.</summary>
    public void Carry(Vector3 p, float yaw) { _path.Clear(); _next = 0; PathPending = false; Arrived = true; Position = p; Yaw = yaw; Speed = 0; Hopping = Climbing = false; Slope = 0; _twirl = -1; _slide = default; _air = Bounce = Spin = Tumble = 0; }

    public const float DropSeconds = 0.75f; private bool _fall;
    /// <summary>Let go: straight down, with a landing.</summary>
    public void Drop(Vector3 to) { float h = Position.Y - to.Y; if (h < 0.05f) { Teleport(to); return; } Hop(to); _fall = true; HopProgress = HopLift; _hopSeconds = MathF.Sqrt(2 * h / 9.8f) / (HopLand - HopLift) ; _hopSeconds = Math.Clamp(_hopSeconds, 0.5f, 1.6f); }

    public void Teleport(Vector3 p, float? yaw = null)
    {
        Position = p; if (yaw is { } y) Yaw = y;
        Speed = 0; Hopping = Climbing = false; Slope = 0; _twirl = -1; _stuckAnchor = p; _stuckTime = 0; Stuck = false;
    }

    public void MoveTo(Vector3 target, Gait gait)
    {
        Destination = target; Gait = gait; _targetSpeed = Speeds[(int)gait];
        PathPending = true; Arrived = false; MoveFailed = false; Stuck = false; RecoveryAttempts = 0; _stuckTime = 0; _stuckAnchor = Position; _face = null;
    }

    public void Stop() { _path.Clear(); _next = 0; PathPending = false; Arrived = true; MoveFailed = false; Stuck = false; }
    public void Face(Vector3? point) => _face = point;
    public void Climb(IReadOnlyList<Vector3> route) { _climb.Clear(); _climb.AddRange(route); _climbNext = 0; Climbing = route.Count > 0; Hopping = false; Speed = 0; _twirl = -1; }
    /// <summary>A jump. From high up it becomes a longer, fluttering glide.</summary>
    public void Hop(Vector3 to) { _hopFrom = Position; _hopTo = to; Climbing = false; Slope = 0; _hopSeconds = HopSeconds + Math.Clamp(MathF.Abs(to.Y - Position.Y) - 1.3f, 0, 12) * 0.4f; HopProgress = 0; Hopping = true; _fall = false; Speed = 0; _twirl = -1; }

    /// <summary>Called when the throttled path queue reaches this ostrich.</summary>
    public void ResolvePath(INavigation nav)
    {
        PathPending = false;
        if (!nav.TryFindPath(Position, Destination, _path)) { _path.Clear(); _next = 0; MoveFailed = true; return; }
        _next = _path.Count > 1 ? 1 : 0;
    }

    /// <summary>Close enough counts: used when a crowd blocks the last step.</summary>
    public void AcceptPosition() { _path.Clear(); _next = 0; PathPending = false; Stuck = false; Arrived = true; }
    /// <summary>Abandons the journey. The behavior sees MoveFailed and something else is chosen.</summary>
    public void GiveUp() { _path.Clear(); _next = 0; PathPending = false; Stuck = false; MoveFailed = true; }

    public void Repath() { RecoveryAttempts++; Stuck = false; _stuckTime = 0; _stuckAnchor = Position; PathPending = true; }

    /// <summary>Returns the distance moved.</summary>
    /// <summary>Pushed by a body in the way. Stays on walkable ground.</summary>
    public void Nudge(Vector3 by, INavigation nav) { by.Y = 0; var to = Position + by; Position = nav.IsReady ? nav.ClosestPoint(to) : to; }
    /// <summary>Where it wants to go right now: the direction to the next corner of its path, or nothing.</summary>
    public Vector3 Heading { get { if (!HasPath) return default; var d = _path[_next] - Position; d.Y = 0; float l = d.Length(); return l < 0.01f ? default : d / l; } }

    /// <param name="around">Sideways, to walk around somebody.</param>
    public float Step(float dt, Vector3 separation, INavigation nav, Vector3 around = default)
    {
        if (dt <= 0) return 0;
        if (Climbing)
        {
            var start = Position; float left = dt;
            while (left > 0 && _climbNext < _climb.Count)
            {
                var way = _climb[_climbNext] - Position; float d = way.Length(), flat = MathF.Sqrt(way.X * way.X + way.Z * way.Z);
                if (d < 0.001f) { _climbNext++; continue; }
                Slope = Approach(Slope, Math.Clamp(way.Y / d, -1, 1), 3f * left);
                if (flat > 0.02f) Turn(MathF.Atan2(way.X, way.Z), left, 5f);
                float speed = way.Y / d > 0.75f ? WallSpeed : RoofSpeed, step = MathF.Min(d, speed * left);
                Position += way / d * step; left -= step / speed; if (step >= d - 0.0001f) _climbNext++;
            }
            if (_climbNext >= _climb.Count) { Climbing = false; Slope = 0; _stuckAnchor = Position; _stuckTime = 0; }
            return Vector3.Distance(start, Position);
        }
        if (Raised)
        {
            if (_face is { } look && (look - Position) is var v && v.X * v.X + v.Z * v.Z > 0.04f) Turn(MathF.Atan2(v.X, v.Z), dt, Hopping ? 7f : 3f);
            if (!Hopping) { if (_twirl >= 0 && (_twirl += dt / TwirlSeconds) >= 1) _twirl = -1; return 0; }
            HopProgress = MathF.Min(1, HopProgress + dt / _hopSeconds);
            float u = Math.Clamp((HopProgress - HopLift) / (HopLand - HopLift), 0, 1);
            if (_fall) Position = new Vector3(_hopFrom.X + (_hopTo.X - _hopFrom.X) * u, _hopFrom.Y + (_hopTo.Y - _hopFrom.Y) * u * u, _hopFrom.Z + (_hopTo.Z - _hopFrom.Z) * u); else {
            // A parabola that clears the higher end by 70 cm.
            float peak = MathF.Max(_hopFrom.Y, _hopTo.Y) + 0.7f, mid = 2 * peak - (_hopFrom.Y + _hopTo.Y) / 2, w = 1 - u;
            Position = new Vector3(_hopFrom.X + (_hopTo.X - _hopFrom.X) * u, w * w * _hopFrom.Y + 2 * w * u * mid + u * u * _hopTo.Y, _hopFrom.Z + (_hopTo.Z - _hopFrom.Z) * u); }
            if (HopProgress >= 1) { Hopping = false; Position = _hopTo; _stuckAnchor = Position; _stuckTime = 0; }
            return 0;
        }
        if (Dazed)
        {
            _air = MathF.Max(0, _air - dt); float u = 1 - _air / _airTime; Bounce = _air > 0 ? 4 * u * (1 - u) * _lift : 0; Tumble = _air > 0 && _airTime > Hop0 ? u * MathF.Tau * MathF.Max(1, MathF.Round(_airTime * 0.9f)) : 0; Spin = _air > 0 ? MathF.Sin(u * MathF.PI) * 0.7f * MathF.Sign(_slide.X + 0.01f) : 0;
            var from = Position;
            // In short steps, so that even the hardest bump cannot carry anybody to the other side of a fence.
            int parts = Math.Clamp((int)MathF.Ceiling(_slide.Length() * dt / 0.2f), 1, 12); for (int i = 0; i < parts; i++) { var to = Position + _slide * dt / parts; Position = nav.IsReady ? nav.ClosestPoint(to) : to; }
            // Against a wall the push is used up instead of building up.
            if (Vector3.Distance(from, Position) < _slide.Length() * dt * 0.3f) _slide *= 0.6f;
            _slide *= MathF.Exp(-3.2f * dt); if (!Dazed) { _slide = default; Bounce = Spin = Tumble = 0; if (HasPath) Repath(); RecoveryAttempts = 0; }
            _stuckAnchor = Position; _stuckTime = 0; return Vector3.Distance(from, Position);
        }
        Vector3 desired = default;
        float goal = 0;
        if (HasPath)
        {
            var to = _path[_next] - Position; to.Y = 0;
            float d = to.Length();
            bool last = _next == _path.Count - 1;
            // Corners are cut a little at speed, otherwise a running bird would orbit the waypoint.
            float reach = last ? ArriveRadius : 0.35f + Speed * 0.12f;
            if (d <= reach)
            {
                if (++_next >= _path.Count) { _path.Clear(); _next = 0; Arrived = true; }
            }
            else
            {
                desired = to / d;
                goal = _targetSpeed * SpeedMultiplier;
                float remaining = d + (last ? 0 : 3f);
                goal = MathF.Min(goal, MathF.Sqrt(2 * Decel * 0.5f * remaining) + 0.2f);
            }
        }

        if (desired != default)
        {
            var steer = desired + separation * 0.6f + around;
            if (steer.LengthSquared() < 0.01f) steer = desired;
            float turn = Turn(MathF.Atan2(steer.X, steer.Z), dt, 3.2f + Speed * 0.6f);
            // Slow down for sharp turns instead of skating sideways.
            goal *= Math.Clamp(1.15f - MathF.Abs(turn) / 1.9f, 0.12f, 1f);
        }
        else if (_face is { } f)
        {
            var to = f - Position;
            if (to.X * to.X + to.Z * to.Z > 0.04f) Turn(MathF.Atan2(to.X, to.Z), dt, 2.6f);
        }

        Speed = Approach(Speed, goal, (goal > Speed ? Accel : Decel) * dt);
        var move = new Vector3(MathF.Sin(Yaw), 0, MathF.Cos(Yaw)) * Speed * dt;
        // Standing birds still shuffle apart when they overlap.
        if (separation.LengthSquared() > 0.0025f) move += separation * (HasPath ? 0.5f : 0.35f) * dt;
        if (move.LengthSquared() < 1e-10f) return 0;

        var before = Position;
        var wanted = Position + move;
        Position = nav.IsReady ? nav.ClosestPoint(wanted) : wanted;

        if (HasPath)
        {
            _stuckTime += dt;
            if (Vector3.DistanceSquared(Position, _stuckAnchor) > 0.36f) { _stuckAnchor = Position; _stuckTime = 0; }
            else if (_stuckTime > 2.5f) Stuck = true;
        }
        return Vector3.Distance(before, Position);
    }

    private float Turn(float target, float dt, float rate)
    {
        float diff = MathF.IEEERemainder(target - Yaw, MathF.Tau);
        Yaw = MathF.IEEERemainder(Yaw + Math.Clamp(diff, -rate * dt, rate * dt), MathF.Tau);
        return diff;
    }

    private static float Approach(float v, float to, float step) => v < to ? MathF.Min(v + step, to) : MathF.Max(v - step, to);
}
