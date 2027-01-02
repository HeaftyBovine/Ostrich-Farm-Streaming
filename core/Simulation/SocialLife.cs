using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Simulation;

/// <summary>How close two chatters are. A comes before B in the alphabet of ids, so each pair exists once.</summary>
public sealed record Relation(string A, string B, int Points, DateTimeOffset At) { public string Other(string id) => id == A ? B : A; }
public interface IRelationStore { List<Relation> Relations(string viewerId); void Save(Relation r); void Forget(string a, string b); }

/// <summary>
/// What grows out of talking: chatty ostriches come up to the fence, two who talk to each other meet, and those who do it often become friends.
/// Everything is asked for politely, with a priority below anything the streamer, a reward or a subscription wants.
/// </summary>
public sealed class SocialLife
{
    /// <summary>One message in this many seconds counts towards a friendship, so that flooding the chat does not pay.</summary>
    /// <summary>Even the best of friends have lives of their own.</summary>
    public const int MostAtFence = 6; public const float MostSeek = 0.85f; public const double Apart = 8, ReplyWithin = 300; private const int MostMentions = 3; private const double Patience = 30;
    private sealed record Wish(string Who, BehaviorRequest What, double Until);
    private readonly EventBus _bus; private readonly FarmSimulation _sim; private readonly GameSettings _settings; private readonly IRelationStore _store; private readonly RelationLevels _levels; private readonly Func<DateTimeOffset> _clock;
    private readonly Dictionary<string, Queue<double>> _talk = new(); private readonly Dictionary<(string From, string To), double> _spoke = new(); private readonly Dictionary<string, Dictionary<string, Relation>> _known = new(); private readonly List<Wish> _wishes = new(); private double _next;

    public IReadOnlyList<RelationLevel> Levels => _levels.Levels;

    public SocialLife(EventBus bus, FarmSimulation sim, GameSettings settings, RelationLevels levels, IRelationStore store, Func<DateTimeOffset>? clock = null)
    {
        (_bus, _sim, _settings, _levels, _store, _clock) = (bus, sim, settings, levels, store, clock ?? (() => DateTimeOffset.UtcNow)); sim.Company = Friend;
        bus.Subscribe<ViewerChatted>(OnChat); bus.Subscribe<OstrichRemoved>(e => { _talk.Remove(e.ViewerId); _wishes.RemoveAll(w => w.Who == e.ViewerId); });
    }

    private void OnChat(ViewerChatted e)
    {
        string raw = e.Text.TrimStart(); if (raw.StartsWith('!') || LurkCommand.Is(raw) || OwnerCommands.Is(raw)) return; var c = _settings.Social; string id = e.Viewer.UserId, me = _settings.Twitch.OwnListed; var ignored = _settings.Twitch.IgnoredChatters.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        // Another chatter, by account or by the name on the farm. Talking to the streamer is no reason to walk over to somebody.
        var others = new List<string>();
        foreach (var m in Mentions.In(e).Take(MostMentions))
        {
            string? to = m.UserId != "" ? m.UserId : _sim.Flock.FirstOrDefault(o => o.Profile.DisplayName.Equals(m.Login, StringComparison.OrdinalIgnoreCase))?.Id;
            if (to != null && to != id && !others.Contains(to) && !(_sim.Get(to) == null && (m.Login.Equals(me, StringComparison.OrdinalIgnoreCase) || ignored.Contains(m.Login, StringComparer.OrdinalIgnoreCase)))) others.Add(to);
        }
        if (others.Count > 0)
        {
            if (c.Bonds) foreach (var to in others) Spoke(id, e.Viewer.DisplayName, to);
            string? with = c.Meet ? others.FirstOrDefault(o => _sim.Get(o) != null) : null; if (with != null) { Ask(id, "meet", "talking to " + _sim.Get(with)!.Profile.DisplayName, with); Ask(with, "meet", "spoken to by " + e.Viewer.DisplayName, id); }
            return;
        }
        if (!c.Chatty) return; if (!_talk.TryGetValue(id, out var q)) _talk[id] = q = new(); q.Enqueue(_sim.Time); while (q.Count > 0 && _sim.Time - q.Peek() > c.ChattySeconds) q.Dequeue(); if (q.Count < c.ChattyMessages) return;
        // Somebody who is there already simply stays as long as they go on talking.
        if (_sim.Get(id)?.Behavior.Current is { Definition.Id: "chatty" } now) now.Remaining = Math.Max(now.Remaining, now.Definition.Duration[1]); else Ask(id, "chatty", "has a lot to say", null);
    }

    /// <summary>Somebody who is just walking in through the gate cannot do it yet, so it is tried for a while.</summary>
    private void Ask(string who, string what, string why, string? with)
    {
        _wishes.RemoveAll(w => w.Who == who); var r = new BehaviorRequest(what, BehaviorPriority.Environmental, why, with); if (!Try(new(who, r, 0))) _wishes.Add(new(who, r, _sim.Time + Patience));
    }
    private bool Try(Wish w)
    {
        if (_sim.Get(w.Who) is not { Leaving: false } o) return false; if (o.Behavior.HeldId != null || o.Body.Raised) return false;
        if (w.What.BehaviorId == "chatty" && _sim.Flock.Count(x => x.Behavior.Current?.Definition.Id == "chatty") >= MostAtFence) return false;
        // Up on the fence or the barn nobody can be met.
        if (w.What.TargetId is { } with && (_sim.Get(with) is not { Leaving: false } other || other.Body.Raised)) return false; return _sim.RequestBehavior(w.Who, w.What);
    }

    /// <summary>Call after the simulation has ticked.</summary>
    public void Tick() { if (_wishes.Count == 0 || _sim.Time < _next) return; _next = _sim.Time + 1; _wishes.RemoveAll(w => _sim.Time > w.Until || Try(w)); }
    public void Clear() { _talk.Clear(); _wishes.Clear(); _spoke.Clear(); }

    // ---- Friendship ------------------------------------------------------------------------------

    private void Spoke(string from, string name, string to)
    {
        double now = _sim.Time; if (_spoke.TryGetValue((from, to), out var last) && now - last < Apart) return; _spoke[(from, to)] = now;
        // An answer is worth more than talking to somebody who never does.
        Grow(from, to, _spoke.TryGetValue((to, from), out var theirs) && now - theirs < ReplyWithin ? 2 : 1, name);
    }
    private void Grow(string a, string b, int points, string name)
    {
        var old = Between(a, b); int before = old?.Points ?? 0; Put(Pair(a, b, Math.Min(1_000_000, before + points))); var (was, now) = (_levels.At(before), _levels.At(before + points));
        if (now != null && now != was) _bus.Publish(new FriendshipGrew(a, _sim.Get(a)?.Profile.DisplayName ?? name, b, _sim.Get(b)?.Profile.DisplayName ?? "", now.Name));
    }
    private Relation Pair(string a, string b, int points) => string.CompareOrdinal(a, b) < 0 ? new(a, b, points, _clock()) : new(b, a, points, _clock());
    private void Put(Relation r) { Known(r.A)[r.B] = r; Known(r.B)[r.A] = r; _store.Save(r); }
    private Dictionary<string, Relation> Known(string id) { if (_known.TryGetValue(id, out var d)) return d; d = new(); foreach (var r in _store.Relations(id)) d[r.Other(id)] = r; foreach (var (other, all) in _known) if (all.TryGetValue(id, out var r)) d[other] = r; return _known[id] = d; }

    public Relation? Between(string a, string b) => Known(a).GetValueOrDefault(b);
    /// <summary>The closest first.</summary>
    public IEnumerable<Relation> Of(string id) => Known(id).Values.OrderByDescending(r => r.Points);
    public RelationLevel? LevelOf(int points) => _levels.At(points); public RelationLevel? After(int points) => _levels.Levels.FirstOrDefault(l => l.Points > points);
    /// <summary>Changed by the streamer.</summary>
    public void Set(string a, string b, int points) { if (a == b) return; if (points > 0) Put(Pair(a, b, points)); else { Known(a).Remove(b); Known(b).Remove(a); var r = Pair(a, b, 0); _store.Forget(r.A, r.B); } }

    /// <summary>
    /// Asked each time an ostrich has to think of something to do. The closest friend present decides how likely it is that it looks for company,
    /// and among several the closer ones are chosen more often. The rest of the time it lives its own life.
    /// </summary>
    private string? Friend(string id, Rng rng)
    {
        if (!_settings.Social.Bonds || _settings.Social.Seek <= 0) return null; float best = 0, all = 0; var here = new List<(string Id, float Seek)>();
        foreach (var r in Known(id).Values) if (_levels.At(r.Points) is { } l && _sim.Get(r.Other(id)) is { Leaving: false, Abducted: false, Carried: false, InBed: false } o && !o.Body.Raised) { here.Add((o.Id, l.Seek)); all += l.Seek; best = Math.Max(best, l.Seek); }
        if (here.Count == 0 || rng.Unit() >= Math.Min(MostSeek, best * _settings.Social.Seek)) return null; float roll = rng.Range(0, all); foreach (var (who, seek) in here) if ((roll -= seek) <= 0) return who; return here[^1].Id;
    }
}
