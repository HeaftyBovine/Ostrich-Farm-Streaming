using System.Numerics;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Simulation;

/// <summary>Loads and saves profiles. Implemented by the persistence layer.</summary>
public interface IProfileStore
{
    OstrichProfile? Find(string viewerId);
    void MarkDirty(OstrichProfile profile);
}

/// <summary>A live ostrich: persistent profile plus this session's needs, body and behavior.</summary>
public sealed class Ostrich
{
    public required OstrichProfile Profile { get; init; }
    public required ValueSet<Need> Needs { get; init; }
    public required Locomotion Body { get; init; }
    public required BehaviorController Behavior { get; init; }
    public required Rng Rng { get; init; }
    public string Id => Profile.ViewerId;
    public double LastActive { get; set; }
    public bool Leaving { get; set; }
    /// <summary>Lying down until its viewer writes again, also while something else interrupts that for a moment.</summary>
    public bool InBed => Behavior.Current?.Definition.Id == FarmSimulation.Bed || Behavior.SuspendedId == FarmSimulation.Bed;
    /// <summary>In the hands of the UFO: it no longer thinks or walks.</summary>
    public bool Abducted { get; set; }
    /// <summary>In the streamer's hand.</summary>
    public bool Carried { get; internal set; }
    internal double NextLook; internal Vector3 Apart, Past;
    /// <summary>Order of arrival.</summary>
    internal int Serial { get; init; }
    internal int Setbacks { get; set; }
    internal Vector3 SetbackAt { get; set; }
    internal int LeaveAttempts { get; set; }
    internal double NextThink { get; set; }
    internal double LastThink { get; set; }
}

/// <summary>
/// The living world. Knows nothing about rendering, Twitch or SQLite: it consumes ViewerChatted events
/// and exposes the state that views draw.
/// </summary>
public sealed class FarmSimulation : IWorldQuery
{
    public const string Bed = "lurk", RoofShow = "roof_show";
    private readonly EventBus _bus;
    private readonly INavigation _nav;
    private readonly IProfileStore _store;
    private readonly ProfileFactory _factory;
    private readonly BehaviorCatalog _behaviors;
    private readonly GameSettings _settings;
    private readonly EventDeduplicator _dedupe = new();
    private readonly Dictionary<string, Ostrich> _byId = new();
    private readonly List<Ostrich> _list = new();
    private int _serial; private readonly Queue<Ostrich> _pathQueue = new();
    private readonly HashSet<string> _pathQueued = new();
    private readonly LinkedList<ViewerRef> _waiting = new();
    private readonly HashSet<string> _visited = new();
    private readonly SpatialHash<Ostrich> _grid = new(2.5f);
    private readonly List<(Vector3 Pos, Ostrich Item)> _near = new();
    private readonly SpotRegistry _spots;
    private readonly Dictionary<int, string> _perches = new();
    private readonly SceneConfig _scene;
    /// <summary>Where ostriches live: minX, minZ, maxX, maxZ.</summary>
    public float[] Enclosure => _scene.Enclosure;
    private readonly Rng _rng;
    private readonly Func<DateTimeOffset> _clock;

    public FarmSimulation(EventBus bus, SceneConfig scene, INavigation nav, IProfileStore store, ProfileFactory factory,
        BehaviorCatalog behaviors, GameSettings settings, ulong seed, Func<DateTimeOffset>? clock = null)
    {
        (_bus, _scene, _nav, _store, _factory, _behaviors, _settings) = (bus, scene, nav, store, factory, behaviors, settings);
        _spots = new SpotRegistry(scene.Pois); _roof = Measured(null);
        _rng = new Rng(seed);
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        bus.Subscribe<ViewerChatted>(OnChat);
    }

    public IReadOnlyList<Ostrich> Flock => _list;
    public int WaitingCount => _waiting.Count;
    public int PathQueueLength => _pathQueue.Count;
    public double Time { get; private set; }
    public int PerchCount => _scene.Perches.Count;
    public bool IsNight { get; set; }
    public Vector3 CameraPosition { get; set; } = new(0, 5, 20);
    public Ostrich? Get(string viewerId) => _byId.GetValueOrDefault(viewerId);

    // ---- Viewers -------------------------------------------------------------------------------

    private void OnChat(ViewerChatted e)
    {
        if (string.IsNullOrWhiteSpace(e.Viewer.UserId) || !_dedupe.Accept(e.MessageId)) return;
        EnsureOstrich(e.Viewer);
    }

    /// <summary>Returns the viewer's ostrich, spawning it if there is room. A viewer can never have two.</summary>
    /// <param name="urgent">Lets the ostrich in even when the farm is full, for a subscriber.</param>
    public Ostrich? EnsureOstrich(ViewerRef v, bool urgent = false)
    {
        if (Barred.Contains(v.UserId)) return null;
        if (_byId.TryGetValue(v.UserId, out var existing))
        {
            existing.LastActive = Time;
            if (existing.Profile.DisplayName != v.DisplayName) { existing.Profile.DisplayName = v.DisplayName; _store.MarkDirty(existing.Profile); }
            if (existing.Leaving) { existing.Leaving = false; existing.Behavior.Clear(existing.Body, this); }
            return existing;
        }
        if (urgent) StopWaiting(v.UserId);
        else if (_list.Count >= _settings.Population.MaxActive)
        {
            // Tick makes room (if the policy allows it) and then admits waiting viewers in order.
            if (_waiting.All(w => w.UserId != v.UserId))
            {
                _waiting.AddLast(v);
                _bus.Publish(new SpawnDeferred(v.UserId, v.DisplayName, "population limit reached"));
            }
            return null;
        }
        // Somebody at the front of the line may find a free place before the line is served. They must not be let in a second time.
        StopWaiting(v.UserId); return Spawn(v);
    }

    /// <summary>Banned viewers get no ostrich until the ban is lifted.</summary>
    public HashSet<string> Barred { get; } = new();
    /// <summary>Takes a viewer out of the line at the gate.</summary>
    public void StopWaiting(string viewerId) { for (var n = _waiting.First; n != null; n = n.Next) if (n.Value.UserId == viewerId) { _waiting.Remove(n); break; } }

    /// <summary>A push from the vehicle. The ostrich hops and slides, stays inside its walking area, and then carries on.</summary>
    public void Bump(string viewerId, Vector3 push) { if (float.IsFinite(push.X + push.Z) && Get(viewerId) is { Abducted: false } o && !o.Body.Raised) o.Body.Knock(push); }

    /// <summary>The viewer's profile, whether or not the ostrich is in the farm. Created if this viewer is new.</summary>
    public OstrichProfile ProfileFor(ViewerRef v)
    {
        if (Get(v.UserId) is { } o) return o.Profile;
        if (_store.Find(v.UserId) is { } known) return known;
        var p = _factory.Create(v.UserId, v.DisplayName, _clock()); _store.MarkDirty(p); return p;
    }

    private Ostrich Spawn(ViewerRef v)
    {
        var now = _clock();
        var profile = _store.Find(v.UserId);
        bool isNew = profile == null || profile.Stats.Visits == 0;
        profile ??= _factory.Create(v.UserId, v.DisplayName, now);
        profile.DisplayName = v.DisplayName;
        profile.LastSeen = now;
        if (isNew) profile.Plates.FirstVisit = true;
        // Leaving and returning in one session is still one visit.
        if (_visited.Add(v.UserId)) profile.Stats.Visits++;
        _store.MarkDirty(profile);

        var rng = new Rng(_rng.NextULong());
        var needs = new ValueSet<Need>();
        foreach (var n in ValueSet<Need>.All) needs[n] = rng.Range(0.1f, 0.6f);
        var body = new Locomotion { SpeedMultiplier = SpeedOf(profile.Personality) };
        // Several arrivals at once spread out along the entrance instead of overlapping.
        var spawn = new Vector3(_scene.Spawn[0] + rng.Range(-2.5f, 2.5f), 0, _scene.Spawn[1] + rng.Range(-1.2f, 1.2f));
        if (_nav.IsReady) spawn = _nav.ClosestPoint(spawn);
        body.Teleport(spawn, MathF.Atan2(_scene.Entry[0] - spawn.X, _scene.Entry[1] - spawn.Z));

        var o = new Ostrich
        {
            Serial = ++_serial, Profile = profile, Needs = needs, Body = body, Rng = rng, LastActive = Time,
            Behavior = new BehaviorController(v.UserId, _behaviors, profile.Personality, needs, rng),
            NextThink = Time + rng.Range(0, 60f / _settings.Performance.AiUpdatesPerMinute), LastThink = Time,
        };
        o.Behavior.Started += a => _bus.Publish(new BehaviorChanged(o.Id, profile.DisplayName, a.Definition.Id, a.Priority, a.Reason));
        o.Behavior.Ended += (a, done) => OnBehaviorEnded(o, a, done);
        _byId[o.Id] = o; _list.Add(o);
        _bus.Publish(new OstrichSpawned(o.Id, profile.DisplayName, isNew));
        o.Behavior.Request(new BehaviorRequest("enter", BehaviorPriority.NavigationRecovery, "arriving"), body, this);
        return o;
    }

    /// <summary>Ostriches that are never sent home or to bed for being inactive, such as the one on the roof.</summary>
    public Func<string, bool> Protected { get; set; } = _ => false;

    /// <summary>One ostrich is retired per waiting viewer: those in bed first, if wanted. Awake ones who chatted in the last minute are safe.</summary>
    private void MakeRoom()
    {
        var policy = _settings.Population.WhenFull; if (_waiting.Count == 0 || policy == PopulationPolicy.Queue) return;
        // Enough places are free or about to be.
        if (_list.Count - _list.Count(o => o.Leaving) + _waiting.Count <= _settings.Population.MaxActive) return;
        Ostrich? idle = null;
        if (policy is PopulationPolicy.SleepersThenLeastActive or PopulationPolicy.SleepersThenQueue) idle = _list.Where(o => !o.Leaving && !o.Abducted && o.InBed && !Protected(o.Id)).MinBy(o => o.LastActive);
        if (policy is PopulationPolicy.SleepersThenLeastActive or PopulationPolicy.ReplaceLeastActive) idle ??= _list.Where(o => !o.Leaving && !o.Abducted && Time - o.LastActive > 60 && !Protected(o.Id)).MinBy(o => o.LastActive);
        if (idle != null) SendHome(idle.Id, "made room for a new arrival");
    }

    /// <summary>Walks an ostrich out through the exit. Its profile is kept.</summary>
    public void SendHome(string viewerId, string reason)
    {
        if (Get(viewerId) is not { Leaving: false, Abducted: false } o) return;
        PutDown(viewerId); o.Leaving = true; o.LeaveAttempts = 0; o.Behavior.Clear(o.Body, this);
        o.Behavior.Request(new BehaviorRequest("leave", BehaviorPriority.Administrative, reason), o.Body, this);
        _bus.Publish(new OstrichLeft(o.Id, o.Profile.DisplayName, reason));
    }

    /// <summary>Everybody walks out and the line at the gate is dissolved. Whoever chats again comes back.</summary>
    public int SendEveryoneHome(string reason)
    {
        _waiting.Clear(); _visited.Clear(); int n = 0;
        foreach (var o in _list.ToArray()) if (!o.Leaving && !o.Abducted) { SendHome(o.Id, reason); n++; }
        return n;
    }

    /// <summary>The session is over: the farm is empty at once, and every profile is saved.</summary>
    public void Clear() { _waiting.Clear(); _visited.Clear(); foreach (var o in _list.ToArray()) Remove(o.Id); }

    /// <summary>Lies down in the barn until the viewer writes again. False while something more important is going on.</summary>
    public bool PutToBed(string viewerId, string reason)
    {
        if (Get(viewerId) is not { Leaving: false, Abducted: false } o) return false;
        if (o.Carried) return false; if (o.InBed) return true;
        // Being told to lie down replaces what it was told before.
        if (o.Behavior.HeldId != null && o.Behavior.Current is { Priority: >= BehaviorPriority.ViewerCommand } or null) o.Behavior.Clear(o.Body, this);
        return o.Behavior.HeldId == null && o.Behavior.Request(new BehaviorRequest(Bed, BehaviorPriority.Lurking, reason), o.Body, this);
    }

    /// <summary>Gets up again.</summary>
    public void Wake(string viewerId) { if (Get(viewerId) is not { InBed: true } o) return; if (o.Behavior.Current?.Definition.Id == Bed) o.Behavior.Clear(o.Body, this); else o.Behavior.Forget(); }

    public void Remove(string viewerId)
    {
        if (!_byId.Remove(viewerId, out var o)) return; _shoved.Remove(viewerId);
        _list.Remove(o); ReleaseSpot(viewerId);
        o.Profile.LastSeen = _clock(); _store.MarkDirty(o.Profile);
        _bus.Publish(new OstrichRemoved(viewerId));
    }

    private void OnBehaviorEnded(Ostrich o, ActiveBehavior a, bool completed)
    {
        if (!completed) return;
        switch (a.Definition.Counts)
        {
            case "meal": o.Profile.Stats.Meals++; break;
            case "drink": o.Profile.Stats.Drinks++; break;
            case "dance": o.Profile.Stats.Dances++; break;
        }
    }

    /// <summary>Ostriches that are wanted for something else, such as a reward, while they stand on the fence without a time limit.</summary>
    public HashSet<string> Awaited { get; } = new();
    public bool RequestBehavior(string viewerId, BehaviorRequest r) => Get(viewerId) is { Abducted: false, Carried: false } o && o.Behavior.Request(r, o.Body, this);

    // ---- Picked up by the streamer -----------------------------------------------------------------

    /// <summary>Lifts an ostrich off the ground. It stops what it was doing. Something it was told to keep doing goes on once it is back down.</summary>
    public bool PickUp(string viewerId)
    {
        if (Get(viewerId) is not { Leaving: false, Abducted: false, Carried: false } o) return false; o.Behavior.Forget(); o.Behavior.Interrupt(o.Body, this); o.Behavior.Forget(); o.Carried = true; o.Body.Carry(o.Body.Position, o.Body.Yaw); return true;
    }
    /// <summary>Anywhere over the walking area, at the given height.</summary>
    public void CarryTo(string viewerId, Vector3 p) { if (float.IsFinite(p.X + p.Y + p.Z) && Get(viewerId) is { Carried: true } o) { var e = _walkArea ?? _scene.Enclosure; o.Body.Carry(new Vector3(Math.Clamp(p.X, e[0], e[2]), Math.Max(0, p.Y), Math.Clamp(p.Z, e[1], e[3])), o.Body.Yaw); } }
    public void PutDown(string viewerId) { if (Get(viewerId) is not { Carried: true } o) return; o.Carried = false; o.Body.Drop(_nav.ClosestPoint(o.Body.Position with { Y = 0 })); o.LastThink = Time; o.NextThink = Time + Locomotion.DropSeconds + 0.6; }

    // ---- Update --------------------------------------------------------------------------------

    public void Tick(float dt)
    {
        // After a stall, continue from where we were rather than simulating the gap in one leap.
        dt = Math.Clamp(dt, 0, 0.1f);
        Time += dt;
        _bus.Drain();
        if (!_nav.IsReady) return;

        _grid.Clear();
        foreach (var o in _list) if (!o.Carried) _grid.Add(o.Body.Position, o);

        for (int i = _list.Count - 1; i >= 0; i--)
        {
            var o = _list[i];
            if (o.Abducted || o.Carried) continue;
            if (Time >= o.NextThink) Think(o);
            if (i >= _list.Count || _list[i] != o) continue;
            if (o.Body.PathPending && !o.Body.Raised && _pathQueued.Add(o.Id)) _pathQueue.Enqueue(o);
            // Looking around 20 times a second is enough to steer. In turns, so that the work is spread out.
            if (Time >= o.NextLook) { o.NextLook = Time + 0.05 * o.Rng.Range(0.9f, 1.1f); o.Apart = Separation(o); o.Past = Around(o); }
            float moved = o.Body.Step(dt, o.Apart, _nav, o.Past);
            var st = o.Profile.Stats;
            st.DistanceMeters += moved; st.ActiveSeconds += dt;
            if (o.Behavior.Current is { Phase: BehaviorPhase.Performing, Definition.Resting: true }) st.RestSeconds += dt;
            if (o.Body.Stuck) Recover(o);
        }

        KeepApart();
        for (int n = _settings.Performance.PathRequestsPerFrame; n > 0 && _pathQueue.TryDequeue(out var o); )
        {
            _pathQueued.Remove(o.Id);
            if (!o.Body.PathPending || o.Body.Raised || !_byId.ContainsKey(o.Id)) continue;
            o.Body.ResolvePath(_nav); n--;
        }

        MakeRoom();
        while (_waiting.First is { } w && _list.Count < _settings.Population.MaxActive) { _waiting.RemoveFirst(); if (!_byId.ContainsKey(w.Value.UserId) && !Barred.Contains(w.Value.UserId)) Spawn(w.Value); }
    }

    private static float SpeedOf(ValueSet<Trait> p) => 0.88f + 0.24f * p[Trait.Energy];

    private void Think(Ostrich o)
    {
        float dt = (float)(Time - o.LastThink);
        o.LastThink = Time;
        // Small jitter keeps updates staggered instead of drifting into step.
        o.NextThink = Time + 60f / _settings.Performance.AiUpdatesPerMinute * o.Rng.Range(0.9f, 1.1f);

        var n = o.Needs; var p = o.Profile.Personality;
        o.Body.SpeedMultiplier = SpeedOf(p); // the administrator can change it at any time
        n[Need.Hunger] += dt / 240f;
        n[Need.Thirst] += dt / 200f;
        n[Need.Fatigue] += dt / 300f * (0.6f + 0.8f * p[Trait.Laziness]) * (1 + o.Body.Speed * 0.5f);
        n[Need.Loneliness] += dt / 180f * (0.4f + 1.2f * p[Trait.Sociability]);
        n[Need.Boredom] += dt / 120f * (0.5f + p[Trait.Energy]);
        n[Need.Curiosity] += dt / 150f * (0.4f + 1.2f * p[Trait.Curiosity]);

        o.Behavior.Tick(dt, o.Body, this);

        if (o.Leaving && o.Behavior.Current?.Definition.Id != "leave")
        {
            // Out of the gate, or repeatedly unable to get there.
            if (Vector3.Distance(o.Body.Position, ExitPoint) < 3 || ++o.LeaveAttempts > 5) { Remove(o.Id); return; }
            o.Behavior.Request(new BehaviorRequest("leave", BehaviorPriority.Administrative, "still leaving"), o.Body, this);
        }
        float limit = _settings.Population.InactiveMinutes * 60, tired = _settings.Population.BedMinutes * 60; double quiet = Time - o.LastActive;
        if (limit > 0 && !o.Leaving && quiet > limit && !Protected(o.Id)) SendHome(o.Id, "inactive");
        // Ostriches that were told to do something keep doing it.
        else if (tired > 0 && !o.Leaving && quiet > tired && !o.InBed && o.Behavior.HeldId == null && !Protected(o.Id)) o.Behavior.Request(new BehaviorRequest(Bed, BehaviorPriority.Lurking, "inactive"), o.Body, this);
        _store.MarkDirty(o.Profile);
    }

    private Vector3 Separation(Ostrich o)
    {
        const float r = 1.25f;
        _grid.Query(o.Body.Position, r, _near);
        var push = Vector3.Zero;
        foreach (var (pos, other) in _near)
        {
            if (other == o) continue;
            var d = o.Body.Position - pos; d.Y = 0;
            float len = d.Length();
            // Two birds on exactly the same spot part in an arbitrary but fixed direction.
            if (len < 0.01f) { d = string.CompareOrdinal(o.Id, other.Id) < 0 ? Vector3.UnitX : -Vector3.UnitX; len = 1; }
            push += d / len * (1 - Math.Min(len, r) / r);
        }
        float m = push.Length();
        return m > 1 ? push / m : push;
    }

    // ---- Nobody walks through anybody ----------------------------------------------------------------

    /// <summary>How close two bodies can get, for two of normal size.</summary>
    public const float BodyWidth = 0.95f; private const double ShovePause = 50;
    private readonly Dictionary<string, double> _shoved = new();
    private static float Room(Ostrich a, Ostrich b) => BodyWidth * (a.Profile.Appearance.BodyScale + b.Profile.Appearance.BodyScale) / 2;
    /// <summary>Sleepers in the barn lie close together and the way to a bed leads between them, and nobody on the fence or in the air is in the way.</summary>
    private static bool Solid(Ostrich o) => !o.InBed && !o.Carried && !o.Abducted && !o.Body.Raised;
    /// <summary>A whole raid comes through the gate at once. Those on the way in or out let each other through, so that it never jams.</summary>
    private static bool AtGate(Ostrich o) => o.Behavior.Current?.Definition.Id is "enter" or "leave";
    private static bool Firm(Ostrich o) => o.Behavior.Current is { Phase: BehaviorPhase.Performing } c && (c.Definition.Resting || c.Definition.Target == TargetKind.Poi || c.Definition.Animation is "rest" or "sleep");

    /// <summary>Looks ahead and bends the way around whoever is in it. Aggressive ones bother less, and now and then not at all.</summary>
    private Vector3 Around(Ostrich o)
    {
        var dir = o.Body.Heading; if (dir == default || !Solid(o)) return default; float speed = o.Body.Speed, ahead = 1.6f + speed * 0.7f; _grid.Query(o.Body.Position, ahead, _near); var side = new Vector3(dir.Z, 0, -dir.X); float best = 0, turn = 0, goal = Vector3.Distance(o.Body.Position, o.Body.Destination);
        foreach (var (pos, other) in _near)
        {
            if (other == o || !Solid(other) || AtGate(o) && AtGate(other) || Pushy(o, other)) continue; var d = pos - o.Body.Position; d.Y = 0; float along = Vector3.Dot(d, dir); if (along < -0.1f || along > goal + 0.3f) continue;
            // Where the other one will be by the time they meet.
            if (other.Body.Speed > 0.3f) { var v = new Vector3(MathF.Sin(other.Body.Yaw), 0, MathF.Cos(other.Body.Yaw)) * other.Body.Speed; float closing = speed - Vector3.Dot(v, dir); if (closing < 0.1f) continue; d += v * Math.Clamp(along / closing, 0, 1.5f); }
            float across = Vector3.Dot(d, side), need = Room(o, other) + 0.3f; if (MathF.Abs(across) >= need) continue; float urgent = (1 - MathF.Abs(across) / need) * 0.6f + (1 - Math.Clamp(along / ahead, 0, 1)) * 0.9f; if (urgent <= best) continue; best = urgent;
            // Everybody keeps to the same side when they meet head on, so that they do not dance in front of each other.
            turn = MathF.Abs(across) < 0.08f ? 1 : -MathF.Sign(across);
        }
        return side * turn * best * (1.25f - 0.75f * o.Profile.Personality[Trait.Aggression]);
    }

    /// <summary>Bodies are solid: whoever touches is moved apart, and an aggressive one in a hurry shoves the other out of the way.</summary>
    private void KeepApart()
    {
        _grid.Clear(); foreach (var o in _list) if (Solid(o)) _grid.Add(o.Body.Position, o);
        foreach (var a in _list)
        {
            if (!Solid(a)) continue; _grid.Query(a.Body.Position, BodyWidth * 1.45f, _near); foreach (var (_, b) in _near)
            {
                if (a == b || a.Serial >= b.Serial || AtGate(a) && AtGate(b)) continue; var d = b.Body.Position - a.Body.Position; d.Y = 0; float len = d.Length(), gap = Room(a, b) - len; if (gap <= 0) continue; var n = len > 0.01f ? d / len : Vector3.UnitX;
                if (Shove(a, b, n) || Shove(b, a, -n)) continue;
                // Who stands and eats or rests stays put, and the one who is moving gives way.
                float wa = Firm(a) ? 0.05f : a.Body.HasPath ? 0.6f : 1, wb = Firm(b) ? 0.05f : b.Body.HasPath ? 0.6f : 1, sum = wa + wb; gap = Math.Min(gap, 0.12f);
                // Straight against each other they would only push. A little sideways gets both past.
                var slip = new Vector3(n.Z, 0, -n.X) * gap * 0.5f; a.Body.Nudge(-n * gap * wa / sum - (a.Body.HasPath ? slip : default), _nav); b.Body.Nudge(n * gap * wb / sum + (b.Body.HasPath ? slip : default), _nav);
            }
        }
    }
    /// <summary>Rather pushes this one aside than walks around it. Not one that eats or rests, and everybody has a while of peace afterwards.</summary>
    private bool Pushy(Ostrich by, Ostrich other)
    {
        if (by.Body.Speed < 1) return false; float temper = by.Profile.Personality[Trait.Aggression]; if (temper < 0.6f) return false; bool Peace(string id) => _shoved.TryGetValue(id, out var last) && Time - last < ShovePause;
        return temper > other.Profile.Personality[Trait.Aggression] + 0.1f && !other.Body.Dazed && !Firm(other) && other.Behavior.Current is not { Priority: <= BehaviorPriority.MajorEvent } && !Peace(by.Id) && !Peace(other.Id);
    }
    private bool Shove(Ostrich by, Ostrich other, Vector3 n)
    {
        if (!Pushy(by, other) || Vector3.Dot(by.Body.Heading, n) < 0.5f) return false; _shoved[other.Id] = _shoved[by.Id] = Time; var side = new Vector3(n.Z, 0, -n.X) * (other.Rng.Unit() < 0.5f ? -0.8f : 0.8f); other.Body.Knock((n + side) * (1.6f + by.Body.Speed * 0.5f)); _bus.Publish(new OstrichShoved(by.Id, by.Profile.DisplayName, other.Id, other.Profile.DisplayName)); return true;
    }

    private void Recover(Ostrich o)
    {
        // Escalate gently: accept a near miss, try another route, do something else, and only then teleport.
        if (Vector3.Distance(o.Body.Position, o.Body.Destination) < 1.6f) { o.Body.AcceptPosition(); return; }
        if (o.Body.RecoveryAttempts < 2) { o.Body.Repath(); return; }
        if (Vector3.Distance(o.Body.Position, o.SetbackAt) > 1.5f) o.Setbacks = 0;
        o.SetbackAt = o.Body.Position;
        if (++o.Setbacks < 5) { o.Body.GiveUp(); _bus.Publish(new NavigationRecovered(o.Id, o.Profile.DisplayName, "gave up and chose something else")); return; }
        o.Setbacks = 0;
        Unstick(o.Id);
    }

    /// <summary>Last resort: put the ostrich on free ground nearby and let it choose something else.</summary>
    public void Unstick(string viewerId)
    {
        if (Get(viewerId) is not { } o) return;
        var target = TryWanderPoint(o.Body.Position, 1.5f, 5, o.Rng, out var p) ? p : new Vector3(_scene.Entry[0], 0, _scene.Entry[1]);
        o.Behavior.Clear(o.Body, this);
        o.Body.Teleport(_nav.ClosestPoint(target));
        _bus.Publish(new NavigationRecovered(o.Id, o.Profile.DisplayName, "moved to free ground"));
    }

    // ---- IWorldQuery ---------------------------------------------------------------------------

    public Vector3 EntryPoint
    {
        get
        {
            // Fan out past the gate so arrivals do not pile up on one point.
            return _nav.ClosestPoint(new Vector3(_scene.Entry[0] - _rng.Range(0, 5), 0, _scene.Entry[1] + _rng.Range(-4, 4)));
        }
    }
    public Vector3 ExitPoint => new(_scene.Exit[0], 0, _scene.Exit[1]);

    public Vector3 PresentationPoint(string agentId)
    {
        var a = _scene.Presentation;
        return _nav.ClosestPoint(new Vector3(Math.Clamp(a.Position[0], _walkArea?[0] ?? -999, _walkArea?[2] ?? 999) + _rng.Range(-a.Radius, a.Radius), 0, a.Position[1] + _rng.Range(-a.Radius, a.Radius) * 0.4f));
    }

    public Vector3 FrontPoint(Vector3 from, Rng rng)
    {
        var e = _walkArea ?? _scene.Enclosure; float middle = (e[0] + e[2]) / 2, half = (e[2] - e[0]) * 0.28f; return _nav.ClosestPoint(new Vector3(Math.Clamp(from.X + rng.Range(-1.5f, 1.5f), middle - half, middle + half), 0, e[3] - rng.Range(0.1f, 0.7f)));
    }
    /// <summary>Set by SocialLife.</summary>
    public Func<string, Rng, string?> Company { get; set; } = (_, _) => null;
    public bool TryCompany(string agentId, Rng rng, out string friendId) { friendId = Company(agentId, rng) ?? ""; return friendId != ""; }

    public bool TryWanderPoint(Vector3 from, float min, float max, Rng rng, out Vector3 point)
    {
        var e = WalkArea ?? _scene.Enclosure;
        for (int i = 0; i < 8; i++)
        {
            float a = rng.Range(0, MathF.Tau), d = rng.Range(min, max);
            var p = from + new Vector3(MathF.Sin(a) * d, 0, MathF.Cos(a) * d);
            // Outside the enclosure, aim back in. This also herds in anyone standing at the gate.
            if (p.X < e[0] || p.X > e[2] || p.Z < e[1] || p.Z > e[3])
                p = i < 5 ? new Vector3(rng.Range(e[0], e[2]), 0, rng.Range(e[1], e[3])) : Vector3.Clamp(p, new(e[0], 0, e[1]), new(e[2], 0, e[3]));
            var c = _nav.ClosestPoint(p);
            if (Vector3.DistanceSquared(c, p) < 1f) { point = c; return true; }
        }
        point = default; return false;
    }

    private float[]? _walkArea;
    /// <summary>
    /// A smaller area to stay in, as [minX, minZ, maxX, maxZ], or null for the whole enclosure. Troughs, bales and the barn are
    /// left alone meanwhile. Whoever is outside comes over, except for ostriches the streamer has given something to do.
    /// </summary>
    public float[]? WalkArea
    {
        get => _walkArea;
        set
        {
            bool had = _walkArea != null; _walkArea = value;
            // Those who lay down in the open while the barn was out of the picture go there now.
            if (value == null) { if (had) foreach (var o in _list) if (!o.Leaving && !o.Abducted && o.Behavior.Current?.Definition.Id == Bed) o.Behavior.Request(new BehaviorRequest(Bed, BehaviorPriority.Lurking, o.Behavior.Current.Reason), o.Body, this); return; }
            foreach (var o in _list) if (!Inside(o.Body.Position) && !o.Leaving && !o.Abducted && o.Behavior.HeldId == null && o.Behavior.Current is { Priority: > BehaviorPriority.MajorEvent }) RequestBehavior(o.Id, new BehaviorRequest("walk", BehaviorPriority.Administrative, "coming into the picture"));
        }
    }
    private bool Inside(Vector3 p) => _walkArea is not { } a || (p.X >= a[0] - 1 && p.X <= a[2] + 1 && p.Z >= a[1] - 1 && p.Z <= a[3] + 1);

    public bool TryReserveSpot(string type, string agentId, Vector3 near, out Vector3 spot, out Vector3 lookAt) { spot = lookAt = default; return _walkArea == null && _spots.TryReserve(type, agentId, near, out spot, out lookAt); }
    public void ReleaseSpot(string agentId) { _spots.Release(agentId); foreach (var p in _perches.Where(p => p.Value == agentId).Select(p => p.Key).ToList()) _perches.Remove(p); if (_onRoof == agentId) _onRoof = null; }

    public bool TryReservePerch(string agentId, out Vector3 ground, out Vector3 perch)
    {
        ReleaseSpot(agentId);
        for (int i = 0; i < _scene.Perches.Count; i++)
        {
            if (!_perches.TryAdd(i, agentId)) continue;
            var c = _scene.Perches[i]; ground = _nav.ClosestPoint(new Vector3(c.Ground[0], 0, c.Ground[1])); perch = new Vector3(c.Top[0], c.Top[1], c.Top[2]); return true;
        }
        ground = perch = default; return false;
    }

    /// <summary>In the barn from the back to the front, then on the grass before it. While only the front strip is in the picture, right there.</summary>
    public bool TryReserveBed(string agentId, Vector3 near, Rng rng, out Vector3 spot, out Vector3? lookAt)
    {
        lookAt = null;
        if (_walkArea == null)
        {
            if (_spots.TryReserveFirst("shelter", agentId, out spot, out var look)) { lookAt = look; return true; }
            // Somebody who only dozes in there gets up for one who has come to stay.
            if (_spots.Owners("shelter").Select(Get).FirstOrDefault(o => o is { InBed: false }) is { } guest) { guest.Behavior.Interrupt(guest.Body, this); if (_spots.TryReserveFirst("shelter", agentId, out spot, out look)) { lookAt = look; return true; } }
            if (_spots.TryReserveFirst("barn_front", agentId, out spot, out look)) { lookAt = look; return true; }
        }
        return TryWanderPoint(near, 1, 5, rng, out spot);
    }

    private string? _onRoof; private RoofRoute? _roof;
    /// <summary>The way up the barn as it stands now, or null while the barn is not in the picture. An ostrich on top moves along with a change.</summary>
    public RoofRoute? Roof
    {
        get => _roof;
        set
        {
            _roof = value;
            foreach (var o in _list)
            {
                if (o.Behavior.Current is not { Roof: not null } c) continue;
                if (value == null) { o.Behavior.Interrupt(o.Body, this); continue; }
                o.Behavior.MoveRoof(value); if (c.Phase != BehaviorPhase.Travelling) o.Body.Teleport(value.Top); 
            }
        }
    }
    /// <summary>The route for a building with these heights along the way, or with the usual ones.</summary>
    public RoofRoute? Measured(Func<float, float, float>? height) => _scene.Roof is { } r ? RoofPath.Find(r, height ?? ((x, z) => x > r.Area[0] - 1 && x < r.Area[2] + 1 ? r.Height : 0)) : null;

    public bool TryReserveRoof(string agentId, out RoofRoute route)
    {
        route = _roof!; if (_roof == null || _onRoof != null && _onRoof != agentId) return false;
        ReleaseSpot(agentId); _onRoof = agentId; return true;
    }

    public bool TryNeighbor(string agentId, Vector3 at, float maxDistance, Rng rng, out string neighborId)
    {
        _grid.Query(at, maxDistance, _near);
        _near.RemoveAll(n => n.Item.Id == agentId || n.Item.Leaving || !_byId.ContainsKey(n.Item.Id));
        neighborId = _near.Count > 0 ? _near[rng.Int(_near.Count)].Item.Id : "";
        return _near.Count > 0;
    }

    public bool TryPosition(string agentId, out Vector3 position)
    {
        var o = Get(agentId);
        position = o?.Body.Position ?? default;
        return o != null;
    }

    void IWorldQuery.Request(string agentId, BehaviorRequest request) => RequestBehavior(agentId, request);
}

/// <summary>Standing places at feeders, troughs and shelters. One ostrich per place.</summary>
public sealed class SpotRegistry(IEnumerable<PoiConfig> pois)
{
    private sealed record Spot(string Type, Vector3 Position, Vector3 LookAt) { public string? Owner; }
    private readonly List<Spot> _spots = pois.SelectMany(p => p.Slots.Select(s => new Spot(p.Type, new(s[0], 0, s[1]),
        p.LookAt.Length == 2 ? new(p.LookAt[0], 0, p.LookAt[1]) : new(s[0], 0, s[1])))).ToList();

    public bool TryReserve(string type, string owner, Vector3 near, out Vector3 position, out Vector3 lookAt)
    {
        Release(owner);
        var s = _spots.Where(x => x.Type == type && x.Owner == null).MinBy(x => Vector3.DistanceSquared(x.Position, near));
        if (s == null) { position = lookAt = default; return false; }
        s.Owner = owner; position = s.Position; lookAt = s.LookAt;
        return true;
    }

    /// <summary>The first free place in the order in which they are listed.</summary>
    public bool TryReserveFirst(string type, string owner, out Vector3 position, out Vector3 lookAt)
    {
        Release(owner); position = lookAt = default;
        if (_spots.Find(x => x.Type == type && x.Owner == null) is not { } s) return false;
        s.Owner = owner; position = s.Position; lookAt = s.LookAt; return true;
    }
    public IEnumerable<string> Owners(string type) => _spots.Where(x => x.Type == type && x.Owner != null).Select(x => x.Owner!).ToList();

    public void Release(string owner) { foreach (var s in _spots) if (s.Owner == owner) s.Owner = null; }
}
