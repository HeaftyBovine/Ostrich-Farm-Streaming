using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Simulation;

/// <summary>Something a viewer can name: a world or a look.</summary>
public sealed record Choosable(string Id, string Name)
{
    private static string S(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
    /// <summary>The one that was meant, or null when nothing or more than one fits.</summary>
    public static Choosable? Find(IEnumerable<Choosable> all, string? typed)
    {
        string t = S(typed ?? ""); if (t.StartsWith("the") && t.Length > 5) t = t[3..]; if (t.Length < 2) return null; var l = all.ToList();
        foreach (var fits in new Func<Choosable, bool>[] { x => S(x.Name) == t || S(x.Id) == t || S(x.Name) == "the" + t, x => t.Length >= 3 && S(x.Name).Contains(t), x => S(x.Name).Length >= 4 && t.Contains(S(x.Name)) }) { var hits = l.Where(fits).ToList(); if (hits.Count == 1) return hits[0]; if (hits.Count > 1) return null; }
        return null;
    }
}

/// <summary>Rewards that change how things look: the world for everybody, or one's own ostrich.</summary>
public sealed class LookRewards
{
    /// <summary>What the drawing side can do. Change returns false if a change is already under way.</summary>
    public sealed record Stage(IReadOnlyList<Choosable> Worlds, IReadOnlyList<Choosable> Looks, Func<string> World, Func<bool> Changing, Action<string, string> Change, ProfileFactory Profiles);
    private readonly HashSet<string> _seen = new(); private double _until = double.MinValue; private string? _next, _by; private readonly FarmSimulation _sim; private readonly Stage _stage; private readonly CelebrationDirector _shows; private double _asked;

    public LookRewards(EventBus bus, FarmSimulation sim, IProfileStore store, IRedemptionLog log, RewardBook book, CelebrationDirector shows, Stage stage, Random? dice = null)
    {
        (_sim, _stage, _shows) = (sim, stage, shows); dice ??= Random.Shared;
        bus.Subscribe<RewardRedeemed>(e =>
        {
            if (book.Get(e.RewardId) is not { Kind: RewardKind.World or RewardKind.Look or RewardKind.Color or RewardKind.Size or RewardKind.Build } r || string.IsNullOrWhiteSpace(e.Viewer.UserId) || string.IsNullOrEmpty(e.RedemptionId) || _seen.Contains(e.RedemptionId) || log.Seen(e.RedemptionId)) return;
            _seen.Add(e.RedemptionId); string? no = null; string what = ""; if (!r.Enabled) no = "this reward is switched off"; else if (sim.Barred.Contains(e.Viewer.UserId)) no = "is not in the farm";
            else if (r.Kind == RewardKind.World)
            {
                string now = _next ?? stage.World(); var others = stage.Worlds.Where(w => w.Id != now).ToList(); var to = r.World switch { "" => Choosable.Find(stage.Worlds, e.Input), "random" => others.Count > 0 ? others[dice.Next(others.Count)] : null, var id => stage.Worlds.FirstOrDefault(w => w.Id == id) };
                if (to == null) no = "there is no world with this name"; else if (to.Id == now) no = $"{to.Name} is already here"; else if (_next != null || stage.Changing() || sim.Time < _until) no = "the world has only just changed"; else { (_next, _by, _asked) = (to.Id, e.Viewer.DisplayName, sim.Time); _until = sim.Time + r.Pause; what = $"brings {to.Name}"; }
            }
            else if (r.Kind == RewardKind.Look)
            {
                var to = r.Look == "" ? Choosable.Find(stage.Looks, e.Input) : stage.Looks.FirstOrDefault(l => l.Id == r.Look); var p = sim.ProfileFor(e.Viewer);
                if (to == null) no = "there is no look with this name"; else if ((p.Appearance.Style ?? "") == to.Id) no = "already has this look"; else { p.Appearance = p.Appearance with { Style = to.Id }; store.MarkDirty(p); sim.EnsureOstrich(e.Viewer); what = $"has a new look: {to.Name}"; }
            }
            else
            {
                var p = sim.ProfileFor(e.Viewer); var made = r.Kind switch { RewardKind.Color => Paint.Colored(stage.Profiles, p, r.Color == "" ? e.Input : r.Color, dice), RewardKind.Size => Paint.Sized(stage.Profiles, p, r.Size == "" ? e.Input : r.Size, dice), _ => (Paint.Apply(stage.Profiles, p, r.Plan ?? new(), dice), r.Title) };
                if (made is not { } m) no = r.Kind == RewardKind.Color ? "there is no color with this name" : "there is no size with this name"; else if (m.Look == p.Appearance) no = r.Kind == RewardKind.Size && r.Size is "bigger" or "smaller" or "taller" or "shorter" ? $"cannot get any {r.Size}" : "already looks like this";
                else { p.Appearance = m.Look; store.MarkDirty(p); sim.EnsureOstrich(e.Viewer); what = r.Kind switch { RewardKind.Color => $"has new colors: {m.Name}", RewardKind.Size => $"has a new size: {m.Name}", _ => $"has a new look: {m.Name}" }; }
            }
            string message = $"{e.Viewer.DisplayName}: {no ?? what}"; log.Record(new RedemptionRecord(e.RedemptionId, e.Viewer, e.RewardId, e.Input ?? "", no == null, null, message, DateTimeOffset.UtcNow)); bus.Publish(new RewardResolved(e.RedemptionId, e.RewardId, e.Viewer, no == null, null, message));
        });
    }
    /// <summary>A paid change does not cut into a show on the fence, but does not wait forever either.</summary>
    public void Tick() { if (_next == null || _shows.AnyRunning && _sim.Time - _asked < 60) return; var id = _next; _next = null; _stage.Change(id, $"{_by} redeemed it"); }
}
