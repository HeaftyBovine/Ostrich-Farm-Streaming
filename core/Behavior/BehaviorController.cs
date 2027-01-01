using System.Numerics;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Behavior;

public enum BehaviorPhase { Travelling, Mounting, Performing }

public sealed class ActiveBehavior
{
    public required BehaviorDefinition Definition { get; init; }
    public required BehaviorPriority Priority { get; init; }
    public required string Reason { get; init; }
    public string? TargetId { get; set; }
    public BehaviorPhase Phase { get; set; }
    public float Remaining { get; set; }
    public float Age { get; set; }
    public float RetargetIn { get; set; }
    public Vector3? LookAt { get; set; }
    /// <summary>Set while the behavior takes place on a raised spot. Ground is where the ostrich jumps back to.</summary>
    public Vector3? Perch { get; set; }
    public Vector3 Ground { get; set; }
    /// <summary>Set while the raised spot is the top of the barn.</summary>
    public RoofRoute? Roof { get; set; }
    /// <summary>Following somebody and close enough for now.</summary>
    public bool Near { get; set; }
}

/// <summary>
/// Per-ostrich state machine: choose, travel, perform, finish. Exactly one behavior is active, so
/// movement and animation commands can never conflict.
/// </summary>
public sealed class BehaviorController(string agentId, BehaviorCatalog catalog, ValueSet<Trait> traits, ValueSet<Need> needs, Rng rng)
{
    private const float MaxTravelSeconds = 45f;
    private readonly Dictionary<string, float> _cooldowns = new();
    private BehaviorRequest? _suspended;
    private string? _previous;
    private BehaviorRequest? _held;

    public ActiveBehavior? Current { get; private set; }
    public string? SuspendedId => _suspended?.BehaviorId;
    /// <summary>What the administrator told this ostrich to keep doing, or null.</summary>
    public string? HeldId => _held?.BehaviorId;
    public event Action<ActiveBehavior>? Started;
    public event Action<ActiveBehavior, bool>? Ended;

    /// <summary>Animation the view should play when the body is not moving.</summary>
    public string Animation => Current is { } c && (c.Phase == BehaviorPhase.Performing || c.Near) ? c.Definition.Animation : "idle";

    /// <summary>
    /// Asks for a behavior. Accepted if it outranks the current one, or ties with it (a newer command
    /// replaces an older one). Rejected requests are reported, not queued.
    /// </summary>
    public bool Request(BehaviorRequest r, IAgentBody body, IWorldQuery world)
    {
        if (!catalog.ById.TryGetValue(r.BehaviorId, out var def)) return false;
        if (Current is { } c)
        {
            if (r.Priority > c.Priority) return false;
            // A finite event must not cancel lurking or sleeping, only pause it.
            if (_held == null && c.Definition.Resumable && !def.Resumable && c.Definition.Id != def.Id)
                _suspended = new BehaviorRequest(c.Definition.Id, c.Priority, "resumed", c.TargetId, c.Remaining);
            else if (def.Resumable) _suspended = null;
            End(false, body, world);
        }
        if (r.Hold)
        {
            // From here on it only outranks the bird's own ideas, so a show on the fence can still borrow it.
            _suspended = null; _held = r; return StartHeld(body, world);
        }
        return Start(def, r.Priority, r.Reason, r.TargetId, r.Duration, body, world);
    }

    /// <summary>Drops the current behavior and any suspended one (unlurk, administrative reset).</summary>
    public void Clear(IAgentBody body, IWorldQuery world) { _suspended = null; _held = null; End(false, body, world); }

    /// <summary>What it is doing right now is no longer kept up afterwards.</summary>
    public void Unhold() => _held = null;
    /// <summary>Whatever was interrupted is not resumed.</summary>
    public void Forget() => _suspended = null;
    /// <summary>Ends what it is doing right now. Something it was told to keep doing starts again as soon as that is possible.</summary>
    public void Interrupt(IAgentBody body, IWorldQuery world) => End(false, body, world);

    /// <summary>The barn has changed shape under its feet.</summary>
    public void MoveRoof(RoofRoute route)
    {
        if (Current is not { Roof: not null } c) return;
        c.Roof = route; c.Perch = route.Top; c.Ground = route.Ground;
    }

    private bool StartHeld(IAgentBody body, IWorldQuery world)
    {
        if (_held is not { } h || !catalog.ById.TryGetValue(h.BehaviorId, out var def)) { _held = null; return false; }
        // Standing behaviors simply never end. Those that go somewhere start again each time they are done.
        bool moving = def.Target is TargetKind.Wander or TargetKind.Neighbor or TargetKind.NeighborDynamic or TargetKind.AwayFromTarget;
        return Start(def, BehaviorPriority.ViewerCommand, h.Reason, h.TargetId, moving ? null : float.PositiveInfinity, body, world);
    }

    public void Tick(float dt, IAgentBody body, IWorldQuery world)
    {
        foreach (var k in _cooldowns.Keys.ToArray())
            if ((_cooldowns[k] -= dt) <= 0) _cooldowns.Remove(k);

        if (Current == null) { StartNext(body, world); return; }
        var c = Current;
        c.Age += dt;
        if (c.Phase == BehaviorPhase.Travelling) Travel(c, dt, body, world);
        else if (c.Phase == BehaviorPhase.Mounting) { if (!body.Hopping && !body.Climbing) BeginPerform(c, body, world); }
        else Perform(c, dt, body, world);
    }

    private void Travel(ActiveBehavior c, float dt, IAgentBody body, IWorldQuery world)
    {
        if (c.Definition.Target == TargetKind.NeighborDynamic)
        {
            if (c.TargetId == null || !world.TryPosition(c.TargetId, out var p)) { Finish(false, body, world); return; }
            c.LookAt = p;
            ApplyEffects(c, dt);
            // Moving targets are chased for the duration of the behavior rather than until arrival.
            if ((c.Remaining -= dt) <= 0) { Finish(true, body, world); return; }
            if ((c.RetargetIn -= dt) <= 0)
            {
                c.RetargetIn = 0.8f;
                float gap = c.Definition.Distance[0];
                var d = p - body.Position; float len = d.Length();
                c.Near = len <= gap + 0.5f; if (!c.Near) body.MoveTo(p - d / len * gap, c.Definition.Gait); else { body.Stop(); body.Face(p); }
            }
            return;
        }
        if (body.MoveFailed || c.Age > MaxTravelSeconds) { Finish(false, body, world); return; }
        if (!body.Arrived) return;
        if (c.Roof is { } roof) { c.Phase = BehaviorPhase.Mounting; body.Climb(roof.Climb); }
        else if (c.Perch is { } perch) { c.Phase = BehaviorPhase.Mounting; body.Face(perch); body.Hop(perch); }
        else BeginPerform(c, body, world);
    }

    private void Perform(ActiveBehavior c, float dt, IAgentBody body, IWorldQuery world)
    {
        ApplyEffects(c, dt);
        if (c.Definition.Look == LookKind.Camera) body.Face(world.CameraPosition);
        if ((c.Remaining -= dt) <= 0) Finish(true, body, world);
    }

    private void ApplyEffects(ActiveBehavior c, float dt) { foreach (var (n, rate) in c.Definition.EffectTerms) needs[n] += rate * dt; }

    private void StartNext(IAgentBody body, IWorldQuery world)
    {
        if (_held != null && _suspended == null)
        {
            if (!StartHeld(body, world)) Start(catalog["idle"], BehaviorPriority.Idle, "waiting to continue", null, 2f, body, world);
            return;
        }
        if (_suspended is { } s && catalog.ById.TryGetValue(s.BehaviorId, out var sd))
        {
            _suspended = null;
            if (Start(sd, s.Priority, s.Reason, s.TargetId, s.Duration, body, world)) return;
        }
        if (catalog.ById.TryGetValue("with_friend", out var together) && world.TryCompany(agentId, rng, out var friend) && Start(together, together.Priority, "with a friend", friend, null, body, world)) return;
        // A choice can be impossible right now (all feeding places taken), so try a few before idling.
        for (int attempt = 0; attempt < 4; attempt++)
        {
            var def = BehaviorSelector.Pick(catalog, traits, needs, world.IsNight, b => !_cooldowns.ContainsKey(b.Id), _previous, rng);
            if (Start(def, def.Priority, "autonomous", null, null, body, world)) return;
            _cooldowns[def.Id] = 5f;
        }
        Start(catalog["idle"], BehaviorPriority.Idle, "nothing else possible", null, null, body, world);
    }

    private bool Start(BehaviorDefinition def, BehaviorPriority priority, string reason, string? targetId, float? duration, IAgentBody body, IWorldQuery world)
    {
        var a = new ActiveBehavior
        {
            Definition = def, Priority = priority, Reason = reason, TargetId = targetId,
            Remaining = duration ?? rng.Range(def.Duration[0], def.Duration[1]),
        };
        Vector3? destination = null;
        var at = body.Position;
        switch (def.Target)
        {
            case TargetKind.Wander:
                if (!world.TryWanderPoint(at, def.Distance[0], def.Distance[1], rng, out var w)) return false;
                destination = w; break;
            case TargetKind.Poi:
                if (!world.TryReserveSpot(def.Poi!, agentId, at, out var spot, out var look)) return false;
                destination = spot; a.LookAt = look; break;
            case TargetKind.Neighbor or TargetKind.NeighborDynamic:
                if (a.TargetId == null)
                {
                    if (!world.TryNeighbor(agentId, at, def.Distance[1], rng, out var id)) return false;
                    a.TargetId = id;
                }
                if (!world.TryPosition(a.TargetId, out var np)) return false;
                a.LookAt = np;
                if (def.Target == TargetKind.Neighbor)
                {
                    var d = at - np; d.Y = 0;
                    destination = np + (d.LengthSquared() > 0.01f ? Vector3.Normalize(d) : Vector3.UnitX) * def.Distance[0];
                }
                break;
            case TargetKind.AwayFromTarget:
                var from = a.TargetId != null && world.TryPosition(a.TargetId, out var tp) ? tp : at + Vector3.UnitX;
                bool found = false; float best = 0;
                for (int i = 0; i < 6; i++)
                    if (world.TryWanderPoint(at, def.Distance[0], def.Distance[1], rng, out var q) && Vector3.Distance(q, from) is var s && s > best)
                    { best = s; destination = q; found = true; }
                if (!found) return false;
                break;
            case TargetKind.Front: destination = world.FrontPoint(at, rng); break;
            case TargetKind.Presentation: destination = world.PresentationPoint(agentId); break;
            case TargetKind.Perch:
                if (!world.TryReservePerch(agentId, out var ground, out var top)) return false;
                destination = ground; a.Ground = ground; a.Perch = top; break;
            case TargetKind.Bed:
                if (!world.TryReserveBed(agentId, at, rng, out var bed, out var bedLook)) return false;
                destination = bed; a.LookAt = bedLook; break;
            case TargetKind.Roof:
                if (!world.TryReserveRoof(agentId, out var route)) return false;
                destination = route.Ground; a.Ground = route.Ground; a.Perch = route.Top; a.Roof = route; break;
            case TargetKind.Entry: destination = world.EntryPoint; break;
            case TargetKind.Exit: destination = world.ExitPoint; break;
        }
        body.Face(null);
        Current = a;
        if (destination is { } dst) { a.Phase = BehaviorPhase.Travelling; body.MoveTo(dst, def.Gait); }
        else if (def.Target == TargetKind.NeighborDynamic) a.Phase = BehaviorPhase.Travelling;
        else BeginPerform(a, body, world);
        Started?.Invoke(a);
        if (def.TargetReaction != null && a.TargetId != null)
            world.Request(a.TargetId, new BehaviorRequest(def.TargetReaction, BehaviorPriority.Environmental, $"reacting to {def.Id}", agentId));
        return true;
    }

    private void BeginPerform(ActiveBehavior a, IAgentBody body, IWorldQuery world)
    {
        a.Phase = BehaviorPhase.Performing;
        body.Stop();
        if (a.Definition.Look == LookKind.Camera) body.Face(world.CameraPosition);
        else if (a.LookAt is { } p) body.Face(a.TargetId != null && world.TryPosition(a.TargetId, out var live) ? live : p);
    }

    private void Finish(bool completed, IAgentBody body, IWorldQuery world) { End(completed, body, world); }

    private void End(bool completed, IAgentBody body, IWorldQuery world)
    {
        if (Current is not { } c) return;
        Current = null;
        _previous = c.Definition.Id;
        if (c.Definition.Cooldown[1] > 0) _cooldowns[c.Definition.Id] = rng.Range(c.Definition.Cooldown[0], c.Definition.Cooldown[1]);
        world.ReleaseSpot(agentId);
        body.Stop(); body.Face(null);
        // However the show ends, nobody is left standing on the fence.
        if (c.Perch != null && c.Phase != BehaviorPhase.Travelling) { body.Face(c.Ground + (c.Ground - c.Perch.Value)); body.Hop(c.Ground); }
        Ended?.Invoke(c, completed);
    }
}
