using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Simulation;

/// <summary>Rewards that make the ostrich do something instead of unlocking an item.</summary>
public sealed class RewardActions
{
    private const double Patience = 90;
    private sealed record Waiting(RewardRedeemed Event, Reward Reward, double Until);
    private readonly EventBus _bus; private readonly FarmSimulation _sim; private readonly IRedemptionLog _log; private readonly HashSet<string> _seen = new(); private readonly List<Waiting> _waiting = new();

    public RewardActions(EventBus bus, FarmSimulation sim, IRedemptionLog log, RewardBook book, CelebrationDirector shows, RoofDirector? roof = null)
    {
        (_bus, _sim, _log) = (bus, sim, log);
        bus.Subscribe<RewardRedeemed>(e =>
        {
            if (book.Get(e.RewardId) is not { Kind: RewardKind.Fence or RewardKind.Behavior or RewardKind.Roof } r || string.IsNullOrWhiteSpace(e.Viewer.UserId) || string.IsNullOrEmpty(e.RedemptionId)) return;
            if (_seen.Contains(e.RedemptionId) || log.Seen(e.RedemptionId)) return;
            _seen.Add(e.RedemptionId);
            if (!r.Enabled) { Resolve(e, "this reward is switched off", false); return; }
            if (sim.Barred.Contains(e.Viewer.UserId)) { Resolve(e, "is not in the farm", false); return; }
            if (r.Kind == RewardKind.Fence) { shows.Enqueue(e.Viewer, e.Input); Resolve(e, "is in line for the fence", true); return; }
            if (r.Kind == RewardKind.Roof) { string? no = roof == null ? "there is no barn to climb" : roof.Enqueue(e.Viewer); Resolve(e, no ?? "climbs the barn", no == null); return; }
            // A viewer who is not here yet has to walk in first, and nobody is pulled off the fence.
            var w = new Waiting(e, r, sim.Time + Patience); if (!Try(w)) _waiting.Add(w);
        });
    }

    /// <summary>Call after the simulation has ticked.</summary>
    public void Tick()
    {
        for (int i = 0; i < _waiting.Count; i++)
        {
            var w = _waiting[i]; if (Try(w)) { _waiting.RemoveAt(i--); continue; }
            if (_sim.Time > w.Until || _sim.Barred.Contains(w.Event.Viewer.UserId)) { _waiting.RemoveAt(i--); Resolve(w.Event, "the ostrich is busy right now", false); }
        }
    }
    /// <summary>The session is over. Whatever has not begun is refunded.</summary>
    public void Reset() { foreach (var w in _waiting.ToArray()) Resolve(w.Event, "the farm is closing", false); _waiting.Clear(); }

    private bool Try(Waiting w)
    {
        var r = w.Reward; if (_sim.EnsureOstrich(w.Event.Viewer, urgent: true) is not { Leaving: false, Abducted: false } bird) return false;
        bool sleeping = bird.InBed; if (!_sim.RequestBehavior(bird.Id, new BehaviorRequest(r.Behavior!, BehaviorPriority.ViewerCommand, "channel points", null, r.Hold ? null : r.Seconds) { Hold = r.Hold })) { _sim.Awaited.Add(bird.Id); return false; }
        // Whoever spends points is awake.
        if (sleeping) bird.Behavior.Forget();
        Resolve(w.Event, r.Behavior!.Replace('_', ' '), true); return true;
    }

    private void Resolve(RewardRedeemed e, string what, bool ok)
    {
        string message = $"{e.Viewer.DisplayName}: {what}"; _log.Record(new RedemptionRecord(e.RedemptionId, e.Viewer, e.RewardId, e.Input ?? "", ok, null, message, DateTimeOffset.UtcNow));
        _bus.Publish(new RewardResolved(e.RedemptionId, e.RewardId, e.Viewer, ok, null, message));
    }
}

/// <summary>!lurk, and getting up again with the next message.</summary>
public sealed class LurkCommand
{
    private readonly FarmSimulation _sim; private readonly Dictionary<string, double> _pending = new();

    public LurkCommand(EventBus bus, FarmSimulation sim)
    {
        _sim = sim;
        bus.Subscribe<ViewerChatted>(e =>
        {
            if (sim.Get(e.Viewer.UserId) is not { } o) return;
            if (Is(e.Text)) PutToBed(o.Id, "lurking");
            else { _pending.Remove(o.Id); sim.Wake(o.Id); }
        });
    }

    /// <summary>True for "!lurk" in any spelling of capitals, with or without words behind it.</summary>
    public static bool Is(string text)
    {
        // Some chat programs add an invisible character so that a message can be sent twice.
        string t = new string(text.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) is not (System.Globalization.UnicodeCategory.Format or System.Globalization.UnicodeCategory.OtherNotAssigned or System.Globalization.UnicodeCategory.Surrogate)).ToArray()).Trim();
        return t.Equals("lurk", StringComparison.OrdinalIgnoreCase) || t.Equals("!lurk", StringComparison.OrdinalIgnoreCase) || t.StartsWith("!lurk ", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Lies down in the barn as soon as possible: one that is still walking in, or on the fence, does so afterwards.</summary>
    public void PutToBed(string viewerId, string reason) { if (!_sim.PutToBed(viewerId, reason)) { _pending[viewerId] = _sim.Time + 700; _reasons[viewerId] = reason; } }
    private readonly Dictionary<string, string> _reasons = new();
    public void Reset() { _pending.Clear(); _reasons.Clear(); }
    public void Tick() { if (_pending.Count == 0) return; foreach (var (id, until) in _pending.ToArray()) if (_sim.Time > until || _sim.Get(id) is null or { Leaving: true } || _sim.PutToBed(id, _reasons.GetValueOrDefault(id, "lurking"))) { _pending.Remove(id); _reasons.Remove(id); } else _sim.Awaited.Add(id); }
}
