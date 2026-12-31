using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Simulation;

public sealed record RedemptionRecord(string RedemptionId, ViewerRef Viewer, string RewardId, string Input, bool Accepted, string? ItemId, string Message, DateTimeOffset At);

public interface IRedemptionLog
{
    bool Seen(string redemptionId);
    /// <summary>Stores the outcome together with the viewer's new wardrobe, straight away: points were spent.</summary>
    void Record(RedemptionRecord record);
}

/// <summary>
/// The only place where viewers obtain items. A redemption unlocks one item for good and puts it on.
/// Anything that cannot be honoured is rejected, and the Twitch adapter (Phase 2) then refunds the points.
/// </summary>
public sealed class CosmeticsService
{
    private const double CommandCooldown = 2;
    private readonly EventBus _bus;
    private readonly FarmSimulation _sim;
    private readonly IProfileStore _store;
    private readonly IRedemptionLog _log;
    private readonly HashSet<string> _seen = new();
    private readonly Dictionary<string, double> _lastCommand = new();
    private readonly Rng _rng;
    public CosmeticCatalog Catalog { get; }
    public RewardBook Rewards { get; }

    public CosmeticsService(EventBus bus, FarmSimulation sim, IProfileStore store, IRedemptionLog log, CosmeticCatalog catalog, ulong seed, RewardBook? book = null)
    {
        Rewards = book ?? RewardBook.From(catalog, null);
        (_bus, _sim, _store, _log, Catalog, _rng) = (bus, sim, store, log, catalog, new Rng(seed));
        bus.Subscribe<RewardRedeemed>(OnRedeemed);
        bus.Subscribe<ViewerChatted>(OnChat);
    }

    private void OnRedeemed(RewardRedeemed e)
    {
        // Rewards that are not ours belong to the streamer or to another program.
        if (Rewards.Get(e.RewardId) is not { Kind: RewardKind.ChooseItem or RewardKind.RandomItem or RewardKind.Item } reward || string.IsNullOrWhiteSpace(e.Viewer.UserId) || string.IsNullOrEmpty(e.RedemptionId)) return;
        // The same redemption can arrive twice. The second must not become "already owned" and a refund.
        if (_seen.Contains(e.RedemptionId) || _log.Seen(e.RedemptionId)) return;
        _seen.Add(e.RedemptionId);

        // Works even while the farm is full: the profile is updated and the ostrich arrives dressed.
        var profile = _sim.ProfileFor(e.Viewer);
        var (item, problem) = Choose(reward, e.Input ?? "", profile.Wardrobe);
        if (item != null)
        {
            profile.Wardrobe.Unlock(item.Id, "channel_points", DateTimeOffset.UtcNow);
            profile.Wardrobe.Wear(item.Slot, item.Id);
            _store.MarkDirty(profile);
        }
        string message = item != null ? $"{e.Viewer.DisplayName} unlocked {item.Name}" : $"{e.Viewer.DisplayName}: {problem}";
        _log.Record(new RedemptionRecord(e.RedemptionId, e.Viewer, e.RewardId, e.Input ?? "", item != null, item?.Id, message, DateTimeOffset.UtcNow));
        _sim.EnsureOstrich(e.Viewer);
        _bus.Publish(new RewardResolved(e.RedemptionId, e.RewardId, e.Viewer, item != null, item?.Id, message));
    }

    private (CosmeticItem?, string) Choose(Reward r, string input, Wardrobe w)
    {
        if (!r.Enabled) return (null, "this reward is switched off");
        if (r.Kind == RewardKind.RandomItem)
        {
            var left = Catalog.Items.Where(i => i.Available && (r.Slot == null || i.Slot == r.Slot) && !w.Owns(i.Id)).ToList();
            return left.Count > 0 ? (left[_rng.Int(left.Count)], "") : (null, "already owns everything in this reward");
        }
        var item = r.Kind == RewardKind.Item ? Catalog.Get(r.Item) : Catalog.Find(input, r.Slot);
        if (item == null) return (null, input.Trim() == "" ? "no item name was entered" : "no single item matches the name that was entered");
        if (!item.Available) return (null, $"{item.Name} is not available at the moment");
        return w.Owns(item.Id) ? (null, $"already owns {item.Name}") : (item, "");
    }

    /// <summary>!wear ITEM and !takeoff ITEM, SLOT or all. They only move items the viewer already owns.</summary>
    private void OnChat(ViewerChatted e)
    {
        string text = e.Text.Trim();
        if (!text.StartsWith('!')) return;
        int space = text.IndexOf(' '); string cmd = (space < 0 ? text : text[..space]).ToLowerInvariant(), arg = space < 0 ? "" : text[(space + 1)..].Trim();
        if (cmd is not ("!wear" or "!takeoff")) return;
        if (_lastCommand.TryGetValue(e.Viewer.UserId, out var last) && _sim.Time - last < CommandCooldown) return;
        _lastCommand[e.Viewer.UserId] = _sim.Time;

        var p = _sim.ProfileFor(e.Viewer); var w = p.Wardrobe; int before = w.Version;
        if (cmd == "!wear") { if (Catalog.Find(arg) is { } item) w.Wear(item.Slot, item.Id); }
        else if (arg == "" || arg.Equals("all", StringComparison.OrdinalIgnoreCase)) foreach (var s in Enum.GetValues<CosmeticSlot>()) w.TakeOff(s);
        else if (Enum.TryParse<CosmeticSlot>(arg, true, out var slot) && Enum.IsDefined(slot)) w.TakeOff(slot);
        else if (Catalog.Find(arg) is { } off && w.In(off.Slot) == off.Id) w.TakeOff(off.Slot);
        if (w.Version != before) _store.MarkDirty(p);
    }

    /// <summary>Administrator: sets what is worn in one slot, giving the item to the viewer if needed. Null takes it off.</summary>
    public void Set(OstrichProfile p, CosmeticSlot slot, string? itemId)
    {
        if (itemId == null) p.Wardrobe.TakeOff(slot);
        else if (Catalog.Get(itemId) is { } i && i.Slot == slot) { p.Wardrobe.Unlock(i.Id, "administrator", DateTimeOffset.UtcNow); p.Wardrobe.Wear(slot, i.Id); }
        _store.MarkDirty(p);
    }

    public void Revoke(OstrichProfile p, string itemId) { p.Wardrobe.Revoke(itemId); _store.MarkDirty(p); }
}
