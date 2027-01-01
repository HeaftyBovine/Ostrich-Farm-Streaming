using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Simulation;

/// <summary>
/// One ostrich at a time may be king of the barn. The climb gets the camera for a moment. Afterwards the ostrich stays up there,
/// in every world, for as long as the streamer has chosen.
/// </summary>
public sealed class RoofDirector
{
    private const double PatienceForFence = 120, GiveUpAfter = 90, AtLeast = 12, Near = 8; private const int MaxLine = 50;
    private readonly EventBus _bus; private readonly FarmSimulation _sim; private readonly CelebrationDirector _shows; private readonly GameSettings _settings;
    private readonly List<ViewerRef> _line = new(); private double _asked = -1, _began, _up = -1, _camUntil = -1, _nextTwirl; private bool _shown;

    /// <summary>The ostrich on the roof or on its way there, or null.</summary>
    public string? Holder { get; private set; }
    public IReadOnlyList<ViewerRef> Line => _line;
    /// <summary>True once the holder has reached the top.</summary>
    public bool OnTop => _up >= 0;
    /// <summary>True while the climb should be seen.</summary>
    public bool InPicture { get; private set; }

    public RoofDirector(EventBus bus, FarmSimulation sim, CelebrationDirector shows, GameSettings settings)
    {
        (_bus, _sim, _shows, _settings) = (bus, sim, shows, settings); sim.Protected = id => id == Holder || shows.Now?.Event.Viewer.UserId == id; shows.Hold = () => InPicture;
    }

    /// <summary>Returns why it is not possible, or null.</summary>
    public string? Enqueue(ViewerRef v)
    {
        if (_sim.Barred.Contains(v.UserId)) return "is not in the farm";
        if (_sim.Roof == null) return "the barn is not in the picture right now";
        if (Holder == v.UserId) return "is on the barn already"; if (_line.Any(x => x.UserId == v.UserId)) return "is next on the barn already";
        if (_settings.Roof.Stay == RoofStay.UntilEnd && (Holder != null || _line.Count > 0)) return "the barn is taken until the stream ends";
        if (_line.Count >= MaxLine) return "too many are waiting for the barn";
        _line.Add(v); return null;
    }

    /// <summary>Takes a viewer off the roof and out of the line.</summary>
    public void Drop(string viewerId) { _line.RemoveAll(x => x.UserId == viewerId); if (Holder == viewerId) Release(); }
    public void Reset() { _line.Clear(); Release(); _asked = -1; }

    private void Release()
    {
        if (Holder is not { } id) return; Forget();
        if (_sim.Get(id) is { } o && o.Behavior.HeldId == FarmSimulation.RoofShow) { if (o.Behavior.Current?.Definition.Id == FarmSimulation.RoofShow) o.Behavior.Clear(o.Body, _sim); else o.Behavior.Unhold(); }
    }
    private void Forget() { Holder = null; _up = -1; InPicture = false; _shown = false; }

    /// <summary>Call after the simulation and the fence shows.</summary>
    public void Tick()
    {
        if (Holder != null) Watch(); if (Holder != null || _line.Count == 0) return;
        // The fence comes first, but a long line there does not keep the barn waiting forever.
        if (_asked < 0) _asked = _sim.Time; if (_shows.Shows.Count > 0 && _sim.Time - _asked < PatienceForFence) return;
        var v = _line[0]; if (_sim.Time - _asked > PatienceForFence + GiveUpAfter) { Next(); return; }
        // Closed for the moment, for example in the view for the bottom edge.
        if (_sim.Roof == null || _sim.EnsureOstrich(v, urgent: true) is not { Leaving: false, Abducted: false } bird) { if (_sim.Barred.Contains(v.UserId)) Next(); return; }
        // Refused while it is still walking in through the gate: ask again next time.
        if (!_sim.RequestBehavior(bird.Id, new BehaviorRequest(FarmSimulation.RoofShow, BehaviorPriority.MajorEvent, "climbing the barn") { Hold = true })) return;
        Next(); Forget(); Holder = bird.Id; _began = _sim.Time;
    }
    private void Next() { _line.RemoveAt(0); _asked = -1; }

    private void Watch()
    {
        // It went home, or it was given something else to do.
        if (_sim.Get(Holder!) is not { Leaving: false, Abducted: false } o || o.Behavior.HeldId != FarmSimulation.RoofShow) { Forget(); return; }
        var c = o.Behavior.Current; bool climbing = c?.Definition.Id == FarmSimulation.RoofShow; var set = _settings.Roof;
        if (climbing && c!.Phase == BehaviorPhase.Performing)
        {
            if (_up < 0) { _up = _sim.Time; _camUntil = _sim.Time + set.CameraSeconds; _nextTwirl = _sim.Time + 1.5; _bus.Publish(new RoofReached(o.Id, o.Profile.DisplayName)); }
            if (_settings.Events.Twirl && _sim.Time >= _nextTwirl && o.Body.StartTwirl()) _nextTwirl = _sim.Time + Locomotion.TwirlSeconds + _settings.Events.TwirlEvery * 3;
        }
        else if (_up < 0 && _shows.Shows.Count == 0 && _sim.Roof != null && _sim.Time - _began > GiveUpAfter) { Release(); return; }
        // Only the first climb is shown. Later ones, such as after a turn on the fence, are not worth another cut.
        if (_up >= 0 && _sim.Time >= _camUntil) _shown = true;
        InPicture = !_shown && (_up >= 0 || climbing && (c!.Phase == BehaviorPhase.Mounting || System.Numerics.Vector3.Distance(o.Body.Position, c.Ground) < Near));
        if (_up < 0) return; double up = _sim.Time - _up;
        if (set.Stay == RoofStay.ForTime ? up >= set.Seconds : set.Stay == RoofStay.UntilNext && _line.Count > 0 && up >= Math.Max(AtLeast, set.CameraSeconds)) Release();
    }
}
