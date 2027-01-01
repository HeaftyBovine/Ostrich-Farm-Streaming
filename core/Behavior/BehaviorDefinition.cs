using System.Numerics;
using System.Text.Json.Serialization;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Behavior;

/// <summary>Lower value wins. Mirrors the order in section 9 of the specification.</summary>
public enum BehaviorPriority { Administrative = 1, NavigationRecovery, MajorEvent, MiniGame, ViewerCommand, Lurking, Environmental, Needs, Social, Idle }

public enum TargetKind { None, Wander, Poi, Neighbor, NeighborDynamic, AwayFromTarget, Presentation, Entry, Exit, Perch, Bed, Roof, Front }
public enum Gait { Walk, Run, Sprint }
public enum LookKind { None, Target, Camera }

/// <summary>One behavior, defined entirely in behaviors.json. Adding a behavior normally needs no code.</summary>
public sealed record BehaviorDefinition
{
    public string Id { get; init; } = "";
    public BehaviorPriority Priority { get; init; } = BehaviorPriority.Idle;
    /// <summary>Base chance of being chosen autonomously. 0 means only on request.</summary>
    public float Weight { get; init; }
    public float[] Duration { get; init; } = [3, 6];
    public float[] Cooldown { get; init; } = [0, 0];
    public TargetKind Target { get; init; } = TargetKind.None;
    public string? Poi { get; init; }
    public float[] Distance { get; init; } = [3, 12];
    public Gait Gait { get; init; } = Gait.Walk;
    public LookKind Look { get; init; } = LookKind.None;
    /// <summary>Animation while performing. Travel always uses the locomotion gait.</summary>
    public string Animation { get; init; } = "idle";
    public Dictionary<string, float> Traits { get; init; } = new();
    public Dictionary<string, float> Needs { get; init; } = new();
    /// <summary>Change per second to needs while performing.</summary>
    public Dictionary<string, float> Effects { get; init; } = new();
    /// <summary>Resumed after an interruption (lurking, sleeping).</summary>
    public bool Resumable { get; init; }
    /// <summary>Behavior requested on the target when this one starts (chase makes the other bird flee).</summary>
    public string? TargetReaction { get; init; }
    public float NightFactor { get; init; } = 1;
    /// <summary>Statistic incremented on completion: meal, drink or dance.</summary>
    public string? Counts { get; init; }
    public bool Resting { get; init; }

    [JsonIgnore] public (Trait, float)[] TraitTerms { get; private set; } = [];
    [JsonIgnore] public (Need, float)[] NeedTerms { get; private set; } = [];
    [JsonIgnore] public (Need, float)[] EffectTerms { get; private set; } = [];

    internal void Compile()
    {
        TraitTerms = Traits.Select(p => (Enum.Parse<Trait>(p.Key, true), p.Value)).ToArray();
        NeedTerms = Needs.Select(p => (Enum.Parse<Need>(p.Key, true), p.Value)).ToArray();
        EffectTerms = Effects.Select(p => (Enum.Parse<Need>(p.Key, true), p.Value)).ToArray();
    }
}

public sealed record BehaviorRequest(string BehaviorId, BehaviorPriority Priority, string Reason, string? TargetId = null, float? Duration = null)
{
    /// <summary>Keep doing it until Clear is called.</summary>
    public bool Hold { get; init; }
}

/// <summary>The way up the barn: from the ground, up the wall and along the roof. The last point is where the ostrich stands.</summary>
public sealed record RoofRoute(Vector3 Ground, IReadOnlyList<Vector3> Climb) { public Vector3 Top => Climb[^1]; }

/// <summary>Answers questions about the world. Implemented by the simulation, faked in tests.</summary>
public interface IWorldQuery
{
    bool IsNight { get; }
    Vector3 CameraPosition { get; }
    Vector3 EntryPoint { get; }
    Vector3 ExitPoint { get; }
    Vector3 PresentationPoint(string agentId);
    /// <summary>Right behind the front fence, at the near side for whoever asks.</summary>
    Vector3 FrontPoint(Vector3 from, Rng rng);
    /// <summary>Somebody this ostrich likes to be with and wants to see right now.</summary>
    bool TryCompany(string agentId, Rng rng, out string friendId);
    bool TryWanderPoint(Vector3 from, float min, float max, Rng rng, out Vector3 point);
    bool TryReserveSpot(string type, string agentId, Vector3 near, out Vector3 spot, out Vector3 lookAt);
    void ReleaseSpot(string agentId);
    /// <summary>A raised place to stand on, and the spot on the ground to jump from.</summary>
    bool TryReservePerch(string agentId, out Vector3 ground, out Vector3 perch);
    /// <summary>A place to lie down: in the barn while there is room, otherwise nearby.</summary>
    bool TryReserveBed(string agentId, Vector3 near, Rng rng, out Vector3 spot, out Vector3? lookAt);
    /// <summary>The top of the barn, for one ostrich at a time.</summary>
    bool TryReserveRoof(string agentId, out RoofRoute route);
    bool TryNeighbor(string agentId, Vector3 at, float maxDistance, Rng rng, out string neighborId);
    bool TryPosition(string agentId, out Vector3 position);
    void Request(string agentId, BehaviorRequest request);
}

/// <summary>The body a behavior drives. Behaviors never touch positions or meshes themselves.</summary>
public interface IAgentBody
{
    Vector3 Position { get; }
    bool Arrived { get; }
    bool MoveFailed { get; }
    void MoveTo(Vector3 target, Gait gait);
    bool Hopping { get; }
    void Hop(Vector3 to);
    bool Climbing { get; }
    void Climb(IReadOnlyList<Vector3> route);
    void Stop();
    void Face(Vector3? point);
}
