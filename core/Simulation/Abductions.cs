using System.Numerics;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Simulation;

/// <summary>A banned chatter's ostrich is picked up by a UFO. One after another when several are banned.</summary>
public sealed class Abductions
{
    public enum Step { Idle, Arriving, Beaming, Leaving }
    public const float ArriveSeconds = 2.6f, BeamSeconds = 3.4f, LeaveSeconds = 2.2f, HoverHeight = 7.5f;
    private readonly EventBus _bus; private readonly FarmSimulation _sim; private readonly CelebrationDirector _shows; private readonly GameSettings _settings;
    private readonly Queue<ViewerRef> _line = new(); private Vector3 _from, _over, _to, _lift; private float _t, _yaw, _rush = 1;

    private readonly RoofDirector? _roof; private readonly Func<DateTimeOffset> _clock; private readonly Dictionary<string, DateTimeOffset> _until = new(); private float _look;
    public Step Now { get; private set; }
    public Vector3 Ship { get; private set; }
    /// <summary>0 to 1: how strongly the beam shines.</summary>
    public float Beam { get; private set; }
    public string? Target { get; private set; }
    public int Waiting => _line.Count;

    public Abductions(EventBus bus, FarmSimulation sim, CelebrationDirector shows, GameSettings settings, RoofDirector? roof = null, Func<DateTimeOffset>? clock = null)
    {
        _roof = roof; _clock = clock ?? (() => DateTimeOffset.UtcNow);
        (_bus, _sim, _shows, _settings) = (bus, sim, shows, settings);
        bus.Subscribe<ViewerBanned>(e => { if (!e.Permanent && !_settings.Twitch.UfoOnTimeout) return; if (e.Permanent) _until.Remove(e.Viewer.UserId); else if (e.Until is { } end && !(_sim.Barred.Contains(e.Viewer.UserId) && !_until.ContainsKey(e.Viewer.UserId))) _until[e.Viewer.UserId] = end; Take(e.Viewer, e.Permanent || e.Until != null); });
        bus.Subscribe<ViewerUnbanned>(e => { _until.Remove(e.Viewer.UserId); _sim.Barred.Remove(e.Viewer.UserId); });
    }

    /// <param name="bar">Keeps the viewer out until they are unbanned.</param>
    public void Take(ViewerRef v, bool bar)
    {
        if (string.IsNullOrWhiteSpace(v.UserId)) return;
        if (bar) _sim.Barred.Add(v.UserId);
        _sim.StopWaiting(v.UserId); _shows.Drop(v.UserId); _roof?.Drop(v.UserId);
        if (_sim.Get(v.UserId) == null || Target == v.UserId || _line.Any(x => x.UserId == v.UserId)) return;
        _line.Enqueue(v);
    }

    public void Tick(float dt)
    {
        // A timeout that is over lets its viewer in again.
        if (_until.Count > 0 && (_look -= dt) <= 0) { _look = 1; var now = _clock(); foreach (var (id, end) in _until.ToArray()) if (now >= end) { _until.Remove(id); _sim.Barred.Remove(id); } }
        // A ban wave should not take all evening.
        _rush = _line.Count > 3 ? 2.5f : 1; dt = Math.Clamp(dt, 0, 0.1f) * _rush;
        if (Now is Step.Idle or Step.Leaving && _line.Count > 0) { Next(); }
        if (Now == Step.Idle) return;
        _t += dt; var bird = Target != null ? _sim.Get(Target) : null;
        switch (Now)
        {
            case Step.Arriving:
                if (bird == null) { Go(); break; }
                // It follows the ostrich until it is right above.
                if (!bird.Abducted) _over = new Vector3(bird.Body.Position.X, HoverHeight, bird.Body.Position.Z);
                float a = Math.Clamp(_t / ArriveSeconds, 0, 1); a = 1 - (1 - a) * (1 - a) * (1 - a); Ship = Vector3.Lerp(_from, _over, a) + new Vector3(0, MathF.Sin(_t * 3) * 0.15f, 0); Beam = 0;
                if (_t < ArriveSeconds || bird.Body.Hopping) break; // still jumping down from the fence or the barn
                _sim.PutDown(bird.Id); bird.Behavior.Clear(bird.Body, _sim); bird.Abducted = true; _lift = bird.Body.Position; _yaw = bird.Body.Yaw; Now = Step.Beaming; _t = 0;
                _bus.Publish(new OstrichAbducted(bird.Id, bird.Profile.DisplayName)); break;
            case Step.Beaming:
                if (bird == null) { Go(); break; }
                float b = Math.Clamp((_t - 0.6f) / (BeamSeconds - 0.6f), 0, 1); Beam = Math.Min(1, _t / 0.4f); Ship = _over + new Vector3(0, MathF.Sin(_t * 3) * 0.12f, 0);
                bird.Body.Carry(Vector3.Lerp(_lift, new Vector3(_over.X, HoverHeight - 1.6f, _over.Z), b * b), _yaw + b * b * 9);
                if (_t >= BeamSeconds) { _sim.Remove(bird.Id); Go(); }
                break;
            case Step.Leaving:
                float c = Math.Clamp(_t / LeaveSeconds, 0, 1); Beam = Math.Max(0, 1 - _t / 0.3f); Ship = Vector3.Lerp(_from, _to, c * c * c);
                if (c >= 1) Now = Step.Idle;
                break;
        }
    }

    /// <summary>The session is over: nobody is left to pick up. Bans stay.</summary>
    public void Reset() { _line.Clear(); Target = null; Now = Step.Idle; Beam = 0; }

    private void Next()
    {
        var v = _line.Dequeue(); if (_sim.Get(v.UserId) is not { } o) return;
        _from = Now == Step.Leaving ? Ship : new Vector3(o.Body.Position.X > 0 ? -40 : 40, 26, -45); Target = v.UserId; Now = Step.Arriving; _t = 0; Ship = _from;
    }
    private void Go() { Target = null; _from = Ship; _to = Ship + new Vector3(Ship.X > 0 ? -45 : 45, 38, -60); Now = Step.Leaving; _t = 0; }
}
