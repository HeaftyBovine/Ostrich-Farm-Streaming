using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Simulation;

/// <summary>
/// Runs subscription shows: the ostrich goes to the front, jumps on the fence, says its message and jumps back.
/// One ostrich at a time has the fence to itself. Everyone else waits in line.
/// </summary>
public sealed class CelebrationDirector
{
    public enum Stage { Waiting, OnTheWay, OnStage }
    public sealed class Show { public required SubscriptionReceived Event { get; init; } /** <summary>Brought in by the streamer, without a subscription.</summary> */ public bool Invited { get; init; } /** <summary>Stays until freed, or until somebody else is waiting.</summary> */ public bool Open { get; internal set; } public Stage Stage { get; internal set; } internal int Attempts; internal double Since, NextTwirl, Held; /** <summary>When it reached the fence.</summary> */ public double OnStageAt { get; internal set; } }

    private const double GiveUpAfter = 90; private const int MaxAttempts = 3, MaxQueue = 500;
    private readonly EventBus _bus; private readonly FarmSimulation _sim; private readonly GameSettings _settings;
    private readonly EventDeduplicator _dedupe = new(); private readonly List<Show> _shows = new();
    private readonly string _behavior;

    public IReadOnlyList<Show> Shows => _shows;
    /// <summary>The ostrich standing on the fence, or null.</summary>
    public string? OnStage => _shows.Count > 0 && _shows[0].Stage == Stage.OnStage ? _shows[0].Event.Viewer.UserId : null;
    /// <summary>The one on the fence or on the way there.</summary>
    public Show? Now => AnyRunning ? _shows[0] : null;
    /// <summary>True while something else has the camera, such as a climb. The next show waits for it.</summary>
    public Func<bool> Hold { get; set; } = () => false;
    /// <summary>The camera is somewhere else for a moment. The time on the fence stands still, but never longer than this for one show.</summary>
    public bool Paused { get; set; } public const double LongestPause = 60;
    /// <summary>False once the show has waited for as long as it may.</summary>
    public bool MayPause => _shows.Count == 0 || _shows[0].Open || _shows[0].Held < LongestPause;
    private double _last;
    public bool AnyRunning => _shows.Count > 0 && _shows[0].Stage != Stage.Waiting;

    public CelebrationDirector(EventBus bus, FarmSimulation sim, GameSettings settings)
    {
        (_bus, _sim, _settings) = (bus, sim, settings);
        // A scene without raised places uses its foreground area instead.
        _behavior = sim.PerchCount > 0 ? "fence_show" : "visit";
        bus.Subscribe<SubscriptionReceived>(e =>
        {
            // An anonymous gift has no viewer, so there is no ostrich to send.
            if (!_settings.Events.FenceShow || string.IsNullOrWhiteSpace(e.Viewer.UserId) || !_dedupe.Accept(e.EventId) || _shows.Count >= MaxQueue) return;
            _shows.Add(new Show { Event = e });
        });
    }

    /// <summary>
    /// The streamer brings somebody in: they are next on the fence. Whoever is up there now finishes first.
    /// If they are already in line, they move to the front with their own message.
    /// </summary>
    public void BringToFront(ViewerRef v)
    {
        int at = AnyRunning ? 1 : 0; var s = _shows.Skip(at).FirstOrDefault(x => x.Event.Viewer.UserId == v.UserId);
        if (AnyRunning && _shows[0].Event.Viewer.UserId == v.UserId) return;
        if (s != null) _shows.Remove(s); else s = new Show { Event = new SubscriptionReceived("admin:" + Guid.NewGuid(), v, SubscriptionKind.New, 0, null, EventOrigin.Administrator), Invited = true };
        _shows.Insert(Math.Min(at, _shows.Count), s);
    }

    /// <summary>Puts a viewer in line like a subscriber, for a channel point reward.</summary>
    public void Enqueue(ViewerRef v, string? message) { if (_shows.Count < MaxQueue) _shows.Add(new Show { Event = new SubscriptionReceived("points:" + Guid.NewGuid(), v, SubscriptionKind.New, 0, message, EventOrigin.Administrator) }); }

    /// <summary>Takes a viewer out of the line, and off the fence.</summary>
    public void Drop(string viewerId) { foreach (var s in _shows.Where(s => s.Event.Viewer.UserId == viewerId).ToList()) End(s); }

    public void Cancel() { foreach (var s in _shows.ToList()) { if (s.Stage != Stage.Waiting && Running(s)) { var o = _sim.Get(s.Event.Viewer.UserId)!; o.Behavior.Clear(o.Body, _sim); } End(s); } }

    private bool Running(Show s) => _sim.Get(s.Event.Viewer.UserId)?.Behavior.Current is { } c && c.Definition.Id == _behavior && c.Priority == BehaviorPriority.MajorEvent;

    /// <summary>Call after the simulation has ticked.</summary>
    public void Tick()
    {
        double dt = Math.Clamp(_sim.Time - _last, 0, 1); _last = _sim.Time;
        if (Paused && OnStage is { } up && MayPause && _sim.Get(up)?.Behavior.Current is { } c && Running(_shows[0])) { if (!_shows[0].Open) { c.Remaining += (float)dt; _shows[0].Held += dt; } _shows[0].NextTwirl = Math.Max(_shows[0].NextTwirl, _sim.Time + 1); }
        // Only the first in line is ever active. When it ends, the next one starts right away.
        while (_shows.Count > 0)
        {
            var s = _shows[0]; int before = _shows.Count; Advance(s);
            if (_shows.Count == before) return;
        }
    }

    private void Advance(Show s)
    {
        string id = s.Event.Viewer.UserId;
        if (s.Stage == Stage.Waiting)
        {
            if (s.Since == 0 && Hold()) return;
            if (s.Since == 0) { s.Since = _sim.Time; _sim.EnsureOstrich(s.Event.Viewer, urgent: true); }
            if (_sim.Get(id) is not { } bird || _sim.Time - s.Since > GiveUpAfter) { End(s); return; }
            // Refused while the ostrich is still walking in through the gate: ask again next time.
            if (bird.Leaving || !_sim.RequestBehavior(id, new BehaviorRequest(_behavior, BehaviorPriority.MajorEvent, s.Invited ? "sent by you" : "celebrating", null, (s.Open = s.Invited && _settings.Events.FenceStay) ? float.PositiveInfinity : _settings.Events.FenceSeconds))) return;
            s.Stage = Stage.OnTheWay;
            if (s.Attempts++ == 0) _bus.Publish(new CelebrationStarted(s.Event.EventId, id));
            return;
        }
        if (!Running(s))
        {
            // Something got in the way before the fence was reached.
            if (s.Stage == Stage.OnTheWay && s.Attempts < MaxAttempts && _sim.Get(id) != null) { s.Stage = Stage.Waiting; return; }
            End(s); return;
        }
        if (s.Stage == Stage.OnTheWay && _sim.Get(id)!.Behavior.Current!.Phase == BehaviorPhase.Performing)
        {
            _sim.Awaited.Remove(id); s.Stage = Stage.OnStage; s.OnStageAt = _sim.Time; var e = s.Event; var set = _settings.Events;
            // Time to land and find its balance, and for everybody to read the message first.
            var words = s.Invited ? Said.Nothing : Said.From(e.Parts, e.Message, set.MessageLength, set.BlockedWords, _settings.Chat.Emotes); string said = words.Plain; s.NextTwirl = _sim.Time + (said == "" ? 2.5 : 4 + said.Length * 0.06);
            if (!s.Invited) _bus.Publish(new CelebrationOnStage(e.EventId, id, e.Viewer.DisplayName, e.Kind, Title(e), said) { Said = words });
        }
        // Without a timer it makes way for the next in line: at once if the streamer sends somebody else, otherwise after the usual time.
        else if (s is { Stage: Stage.OnStage, Open: true } && (_shows.Count > 1 || !_settings.Events.FenceStay || _sim.Awaited.Remove(id)))
        {
            double usual = s.OnStageAt + _settings.Events.FenceSeconds - _sim.Time; s.Open = false; _sim.Get(id)!.Behavior.Current!.Remaining = (float)(_shows.Count > 1 && _shows[1].Invited ? 1.5 : Math.Max(1.5, usual));
        }
        // Nothing left to do up there: a turn, so that the outfit is seen from all sides. Never right before the jump down.
        else if (s.Stage == Stage.OnStage && _settings.Events.Twirl && _sim.Time >= s.NextTwirl && _sim.Get(id) is { } star && star.Behavior.Current!.Remaining > Locomotion.TwirlSeconds + 0.4f && star.Body.StartTwirl())
            s.NextTwirl = _sim.Time + Locomotion.TwirlSeconds + _settings.Events.TwirlEvery;
    }

    private void End(Show s) { _shows.Remove(s); _bus.Publish(new CelebrationEnded(s.Event.EventId, s.Event.Viewer.UserId)); }

    /// <summary>What happened, for the caption above. It is never part of what the ostrich says. Empty when there is nothing to report.</summary>
    public static string Title(SubscriptionReceived e) => e.Kind switch
    {
        SubscriptionKind.New => e.Count == 0 ? "" : "just subscribed!",
        SubscriptionKind.Resub => e.Count > 1 ? $"resubscribed: {e.Count} months!" : "resubscribed!",
        _ => e.Count > 1 ? $"gifted {e.Count} subs!" : "gifted a sub!",
    };
}

/// <summary>Decides which camera preset the show needs right now. Null means the streamer's own view.</summary>
public sealed class CameraCues
{
    private readonly FarmSimulation _sim; private readonly CelebrationDirector _shows; private readonly NameplateService _plates; private readonly GameSettings _settings;
    private readonly HashSet<string> _arrivals = new();
    private double _gateUntil = -1, _gateRest = -1, _fenceUntil = -1;
    private string? _dismissed; private readonly RoofDirector? _roof;

    public CameraCues(EventBus bus, FarmSimulation sim, CelebrationDirector shows, NameplateService plates, GameSettings settings, RoofDirector? roof = null)
    {
        _roof = roof; (_sim, _shows, _plates, _settings) = (sim, shows, plates, settings);
        bus.Subscribe<OstrichSpawned>(e => _arrivals.Add(e.ViewerId));
    }

    /// <summary>The streamer took the camera: leave it alone until the current cue is over.</summary>
    public void Dismiss() => _dismissed = Wanted();

    public string? Tick()
    {
        // Whoever is on the fence, or in line for it, has the spotlight. Arrivals meanwhile are skipped for good,
        // and a gate shot that is still running ends.
        // Unless the streamer wants to see them: then the show waits while the camera is at the gate.
        var ev = _settings.Events; bool busy = _shows.Shows.Count > 0 || _sim.Time < _fenceUntil || _roof?.InPicture == true, spotlight = busy && (ev.GateDuring == GateDuringShow.Skip || !_shows.MayPause);
        if (spotlight) { _arrivals.Clear(); _gateUntil = -1; }
        // Looked up here rather than on arrival, because the plate is decided by the same chat message.
        foreach (var id in _arrivals)
            if (_settings.Events.GateCamera && (_sim.Time >= _gateRest || _sim.Time < _gateUntil) && _sim.Get(id) is { } o && (ev.GateFor == GateGuests.Everybody || _plates.Resolve(o.Profile.Plates) != null)) { _gateUntil = _sim.Time + _settings.Events.GateSeconds; _gateRest = _gateUntil + _settings.Events.GatePause; }
        _arrivals.Clear();
        // Stay a moment longer to see the jump back down, and stay put while more are in line.
        if (_shows.AnyRunning || (_shows.Shows.Count > 0 && _sim.Time < _fenceUntil)) _fenceUntil = _sim.Time + 2.5;
        var want = Wanted(); AtGate = want != null && _gate;
        if (_dismissed != null) { if (want == _dismissed) { AtGate = _shows.Paused = false; return null; } _dismissed = null; }
        _shows.Paused = AtGate; return want;
    }

    /// <summary>The camera shows an arrival right now.</summary>
    public bool AtGate { get; private set; } private bool _gate;
    // The overlay view shows the gate side and the fence at the same time, and must not jump.
    private string? Wanted() => _settings.Overlay.Active ? null : (_gate = _settings.Events.GateCamera && _sim.Time < _gateUntil) ? _settings.Events.GatePreset : _settings.Events.FenceCamera && _sim.Time < _fenceUntil ? _settings.Events.FencePreset : _settings.Roof.Camera && _roof?.InPicture == true ? _settings.Roof.Preset : null;
}
