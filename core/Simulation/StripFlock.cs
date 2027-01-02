using System.Numerics;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Simulation;

/// <summary>A long empty field: everything can be reached in a straight line.</summary>
public sealed class StripField(float[] area) : INavigation
{
    public bool IsReady => true;
    public Vector3 ClosestPoint(Vector3 p) => new(Math.Clamp(p.X, area[0], area[2]), 0, Math.Clamp(p.Z, area[1], area[3]));
    public bool TryFindPath(Vector3 from, Vector3 to, List<Vector3> path) { path.Clear(); path.Add(ClosestPoint(to)); return true; }
}

/// <summary>
/// The ostriches of the bottom overlay. They are the same viewers as in the farm, with the same looks, but they walk on a field of
/// their own. It is as wide as the picture, whatever size they are shown in. What a viewer or the streamer asks for in the farm is done here too.
/// </summary>
public sealed class StripFlock
{
    public const float Back = 2.2f, Front = 9.2f, Fence = 9.42f, FenceHeight = 1.2f, FenceStep = 2.5f; private const float Outside = 3;
    private readonly FarmSimulation _farm; private readonly CelebrationDirector _shows; private readonly GameSettings _settings; private readonly SceneConfig _scene;
    private readonly float[] _inside = [-15, Back, 15, Front], _field = [-18, Back, 18, Front], _spawn = [18, 5.7f], _entry = [13, 5.7f]; private readonly Dictionary<string, ActiveBehavior> _seen = new();
    private double _look; private bool _full; private bool _twirled;
    /// <summary>Metres from the left to the right edge of the picture.</summary>
    public float Width { get; private set; } = 30;
    public float Rail { get; private set; } = FenceHeight;
    public EventBus Bus { get; } = new(); public FarmSimulation Sim { get; }
    /// <summary>The one standing on the fence here.</summary>
    public string? OnStage => _shows.Now is { } s && Sim.Get(s.Event.Viewer.UserId) is { Behavior.Current: { Phase: BehaviorPhase.Performing, Definition.Id: "fence_show" } } o ? o.Id : null;
    /// <summary>The fence is needed, even if it is otherwise hidden.</summary>
    public bool FenceInUse => Sim.Flock.Any(o => o.Body.Raised || o.Behavior.Current?.Definition.Id == "fence_show");

    public StripFlock(FarmSimulation farm, CelebrationDirector shows, BehaviorCatalog behaviors, ProfileFactory profiles, GameSettings settings, ulong seed)
    {
        (_farm, _shows, _settings) = (farm, shows, settings);
        _scene = new SceneConfig { Id = "strip", World = _field, Enclosure = _inside, Spawn = _spawn, Entry = _entry, Exit = _spawn, Presentation = new PresentationArea { Position = [0, 8], Radius = 1.5f } };
        Sim = new FarmSimulation(Bus, _scene, new StripField(_field), new Shared(farm), profiles, behaviors, settings, seed, mirror: true) { Company = (id, rng) => farm.Company(id, rng) }; Resize();
    }

    /// <summary>The farm owns the profiles. Here they are only read.</summary>
    private sealed class Shared(FarmSimulation farm) : IProfileStore { public OstrichProfile? Find(string id) => farm.Get(id)?.Profile; public void MarkDirty(OstrichProfile p) { } }

    /// <summary>Fits the field to the size of the ostriches. Everybody keeps their place in the picture.</summary>
    public void Resize()
    {
        float width = (_farm.Enclosure[2] - _farm.Enclosure[0] + 1) / _settings.Overlay.Size, rail = FenceHeight * _settings.Overlay.FenceSize; if (width == Width && rail == Rail && _scene.Perches.Count > 0) return;
        float k = width / Width, half = width / 2; (Width, Rail) = (width, rail); Sim.Roam = Math.Clamp(MathF.Sqrt(width / 28), 1, 2.6f); float room = Math.Max(1.5f, half - 1); (_inside[0], _inside[2]) = (-room, room); (_field[0], _field[2]) = (-half - Outside, half + Outside); _spawn[0] = half + Outside - 0.3f; _entry[0] = room;
        // One can jump on the fence anywhere, except close to the edges, where the message would have no room.
        _scene.Perches.Clear(); int n = Math.Max(0, (int)(half * 0.62f / FenceStep)); for (int i = -n; i <= n; i++) _scene.Perches.Add(new PerchConfig { Top = [i * FenceStep, rail, Fence], Ground = [i * FenceStep, 7.7f] });
        foreach (var o in Sim.Flock)
        {
            var at = o.Body.Position; bool up = o.Body.Raised; if (up) o.Behavior.Clear(o.Body, Sim); else if (k != 1) o.Behavior.Interrupt(o.Body, Sim); o.Body.Teleport(new Vector3(Math.Clamp(at.X * k, _field[0], _field[2]), 0, Math.Min(at.Z, Front))); Sim.ReleaseSpot(o.Id);
        }
        _look = 0;
    }

    public void Clear() { Sim.Clear(); _seen.Clear(); _full = false; }

    public void Tick(float dt)
    {
        Resize(); Sim.IsNight = _farm.IsNight; Sim.CameraPosition = new(0, 3, 900); if (Sim.Time >= _look) { _look = Sim.Time + 0.2; Follow(); } Sim.Tick(dt);
        // A turn on the fence of the farm is a turn here.
        bool twirl = _shows.OnStage is { } s && _farm.Get(s)?.Body.Twirling == true; if (twirl && !_twirled && OnStage is { } star) Sim.Get(star)!.Body.StartTwirl(); _twirled = twirl;
    }

    private static bool Here(Ostrich o) => !o.Leaving && !o.Abducted;

    private void Follow()
    {
        foreach (var o in Sim.Flock.ToArray()) if (!o.Leaving && (_farm.Get(o.Id) is not { } there || !Here(there))) { Sim.SendHome(o.Id, "left the farm"); _seen.Remove(o.Id); }
        foreach (var there in _farm.Flock.Where(Here).ToArray())
        {
            var had = Sim.Get(there.Id); if (had != null && had.Profile != there.Profile) { Sim.Remove(there.Id); had = null; }
            if (had == null || had.Leaving) had = Sim.EnsureOstrich(new ViewerRef(there.Id, there.Profile.DisplayName), urgent: true); if (had == null) continue;
            // Whoever was in the farm before the picture was switched on is simply there.
            if (!_full) { had.Behavior.Clear(had.Body, Sim); had.Body.Teleport(new Vector3(had.Rng.Range(_inside[0], _inside[2]), 0, had.Rng.Range(Back, Front)), had.Rng.Range(0, MathF.Tau)); }
            Copy(there, had);
        }
        _full = true;
    }

    /// <summary>Repeats what somebody asked for. What an ostrich decides by itself is its own business on each of the two fields.</summary>
    private void Copy(Ostrich there, Ostrich here)
    {
        bool star = _shows.Now?.Event.Viewer.UserId == there.Id, up = here.Behavior.Current?.Definition.Id == "fence_show";
        if (star) { if (!up) Sim.RequestBehavior(here.Id, new BehaviorRequest("fence_show", BehaviorPriority.MajorEvent, "like in the farm", null, float.PositiveInfinity)); return; }
        if (up) { if (here.Behavior.Current!.Remaining > 1) { if (here.Body.Raised) here.Behavior.Current.Remaining = 0.4f; else here.Behavior.Clear(here.Body, Sim); } return; }
        if (there.InBed != here.InBed) { if (there.InBed) Sim.PutToBed(here.Id, "like in the farm"); else Sim.Wake(here.Id); }
        if (here.Behavior.HeldId is { } held && there.Behavior.HeldId != held) here.Behavior.Clear(here.Body, Sim);
        if (there.Behavior.Current is not { } now || _seen.TryGetValue(here.Id, out var last) && last == now || !Asked(now)) return; _seen[here.Id] = now;
        Sim.RequestBehavior(here.Id, new BehaviorRequest(now.Definition.Id, now.Priority, now.Reason, now.TargetId, now.Remaining > 0 ? now.Remaining : null) { Hold = there.Behavior.HeldId == now.Definition.Id });
    }
    private static bool Asked(ActiveBehavior a) => a.Roof == null && a.Definition.Target is not (TargetKind.Poi or TargetKind.Roof or TargetKind.Perch or TargetKind.Bed or TargetKind.Entry or TargetKind.Exit)
        && (a.Priority <= BehaviorPriority.ViewerCommand || a.Definition.Id is "chatty" or "meet");
}
