using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Simulation;

public sealed record RaidRecord(string RaidId, ViewerRef Raider, int Viewers, string PlateId, DateTimeOffset At);
public interface IRaidLog { int RaidCount(); bool RaidSeen(string raidId); void RecordRaid(RaidRecord raid); }

/// <summary>
/// Decides who has which nameplate.
/// Twitch says who raided and how many came along, but not who they are. So for a while after a raid, chatters
/// who have not been seen this stream count as raiders, never more than the size of the raid.
/// </summary>
public sealed class NameplateService
{
    private sealed class ActiveRaid { public required RaidRecord Raid; public double Until; public int Left; }
    private readonly EventBus _bus; private readonly FarmSimulation _sim; private readonly IProfileStore _store; private readonly IRedemptionLog _redemptions; private readonly IRaidLog _raids; private readonly GameSettings _settings;
    private readonly HashSet<string> _present = new(), _seenRedemptions = new(), _seenRaids = new();
    private readonly List<ActiveRaid> _active = new();
    private readonly Dictionary<string, double> _lastCommand = new();
    private readonly DateTimeOffset _sessionStart = DateTimeOffset.UtcNow;
    private int _raidCount; private readonly RewardBook _book;
    public NameplateCatalog Catalog { get; }

    public NameplateService(EventBus bus, FarmSimulation sim, IProfileStore store, IRedemptionLog redemptions, IRaidLog raids, NameplateCatalog catalog, GameSettings settings, RewardBook? book = null)
    {
        _book = book ?? RewardBook.From(null, catalog);
        (_bus, _sim, _store, _redemptions, _raids, Catalog, _settings) = (bus, sim, store, redemptions, raids, catalog, settings);
        _raidCount = raids.RaidCount();
        bus.Subscribe<RaidReceived>(OnRaid); bus.Subscribe<ViewersPresent>(e => _present.UnionWith(e.UserIds)); bus.Subscribe<ViewerChatted>(OnChat); bus.Subscribe<RewardRedeemed>(OnRedeemed);
    }

    /// <summary>The plate to show, with its caption. Null means a plain name.</summary>
    public (NameplateDefinition Plate, string Caption)? Resolve(PlateCollection p)
    {
        if (Catalog.Get(p.Lent) is { } lent) return With(lent, p);
        if (Catalog.Get(p.Chosen) is { } c && MayWear(p, c)) return With(c, p);
        if (p.Roles.HasFlag(ViewerRoles.Broadcaster)) return With(Catalog.Of(PlateKind.Broadcaster)[0], p);
        if (p.Roles.HasFlag(ViewerRoles.Moderator)) return With(Catalog.Of(PlateKind.Moderator)[0], p);
        if (p.Roles.HasFlag(ViewerRoles.Vip)) return With(Catalog.Of(PlateKind.Vip)[0], p);
        var raid = !_settings.Nameplates.RaidPlates ? null : p.Owned.Where(o => Catalog.Get(o.Key)?.Kind == PlateKind.Raid && (_settings.Nameplates.KeepRaidPlates || o.Value.At >= _sessionStart)).OrderByDescending(o => o.Value.At).Select(o => o.Key).FirstOrDefault();
        if (raid != null) return With(Catalog.Get(raid)!, p);
        return p.FirstVisit && _settings.Nameplates.FirstTimePlates ? With(Catalog.Of(PlateKind.FirstTime)[0], p) : null;
    }

    private static (NameplateDefinition, string)? With(NameplateDefinition d, PlateCollection p)
    {
        string raider = p.Owned.TryGetValue(d.Id, out var o) ? o.Detail : "";
        return (d, d.Caption.Contains("{raider}") ? raider == "" ? "" : d.Caption.Replace("{raider}", raider) : d.Caption);
    }

    /// <summary>Owned plates, and the role plates for as long as the role lasts.</summary>
    public bool MayWear(PlateCollection p, NameplateDefinition d) => p.Owned.ContainsKey(d.Id) || d.Kind switch
    {
        PlateKind.Broadcaster => p.Roles.HasFlag(ViewerRoles.Broadcaster), PlateKind.Moderator => p.Roles.HasFlag(ViewerRoles.Moderator), PlateKind.Vip => p.Roles.HasFlag(ViewerRoles.Vip), PlateKind.FirstTime => p.FirstVisit, _ => false,
    };

    // ---- Raids and roles -------------------------------------------------------------------------

    private void OnRaid(RaidReceived e)
    {
        if (string.IsNullOrWhiteSpace(e.Raider.UserId) || string.IsNullOrEmpty(e.RaidId) || _seenRaids.Contains(e.RaidId) || _raids.RaidSeen(e.RaidId)) return;
        _seenRaids.Add(e.RaidId);
        var plates = Catalog.Of(PlateKind.Raid);
        var raid = new RaidRecord(e.RaidId, e.Raider, Math.Max(0, e.Viewers), plates[_raidCount++ % plates.Count].Id, DateTimeOffset.UtcNow);
        _raids.RecordRaid(raid);
        // Without automatic plates everybody still comes in, just without one.
        bool give = _settings.Nameplates.RaidPlates; if (give) _active.Add(new ActiveRaid { Raid = raid, Until = _sim.Time + _settings.Nameplates.RaidWindowMinutes * 60, Left = raid.Viewers });
        // The raider is the one person known by name.
        if (give) Award(e.Raider, raid); _present.Add(e.Raider.UserId); _sim.EnsureOstrich(e.Raider);
        _bus.Publish(new RaidStarted(raid.RaidId, e.Raider.DisplayName, raid.Viewers, give ? raid.PlateId : "", give ? Catalog.Get(raid.PlateId)!.Name : ""));
    }

    private void OnChat(ViewerChatted e)
    {
        if (string.IsNullOrWhiteSpace(e.Viewer.UserId)) return;
        var p = _sim.ProfileFor(e.Viewer);
        if (e.Roles is { } roles && p.Plates.Roles != roles) { p.Plates.Roles = roles; _store.MarkDirty(p); }
        bool newHere = _present.Add(e.Viewer.UserId);
        _active.RemoveAll(r => r.Left <= 0 || _sim.Time > r.Until);
        // The channel's own moderators and VIPs belong here, whenever they first speak.
        if (newHere && _settings.Nameplates.RaidPlates && _active.Count > 0 && p.Plates.Roles == ViewerRoles.None) { var r = _active[^1]; r.Left--; Award(e.Viewer, r.Raid); }
        OnCommand(e, p);
    }

    private void Award(ViewerRef v, RaidRecord raid)
    {
        var p = _sim.ProfileFor(v);
        p.Plates.Grant(raid.PlateId, new OwnedPlate(raid.At, "raid", raid.Raider.DisplayName)); _store.MarkDirty(p);
    }

    // ---- Channel points --------------------------------------------------------------------------

    private void OnRedeemed(RewardRedeemed e)
    {
        if (_book.Get(e.RewardId) is not { Kind: RewardKind.Nameplate } reward || string.IsNullOrWhiteSpace(e.Viewer.UserId) || string.IsNullOrEmpty(e.RedemptionId)) return;
        if (_seenRedemptions.Contains(e.RedemptionId) || _redemptions.Seen(e.RedemptionId)) return;
        _seenRedemptions.Add(e.RedemptionId);
        var p = _sim.ProfileFor(e.Viewer); var plate = Catalog.Get(reward.Plate); if (plate == null) return; bool ok = reward.Enabled && !p.Plates.Owned.ContainsKey(plate.Id);
        if (ok) { p.Plates.Grant(plate.Id, new OwnedPlate(DateTimeOffset.UtcNow, "channel_points", "")); p.Plates.Chosen = plate.Id; _store.MarkDirty(p); }
        string message = ok ? $"{e.Viewer.DisplayName} unlocked the {plate.Name} nameplate" : !reward.Enabled ? $"{e.Viewer.DisplayName}: this reward is switched off" : $"{e.Viewer.DisplayName}: already owns the {plate.Name} nameplate";
        _redemptions.Record(new RedemptionRecord(e.RedemptionId, e.Viewer, e.RewardId, e.Input ?? "", ok, plate.Id, message, DateTimeOffset.UtcNow));
        _sim.EnsureOstrich(e.Viewer);
        _bus.Publish(new RewardResolved(e.RedemptionId, e.RewardId, e.Viewer, ok, plate.Id, message));
    }

    /// <summary>!plate NAME shows an owned plate, !plate auto goes back to the automatic choice.</summary>
    private void OnCommand(ViewerChatted e, OstrichProfile p)
    {
        string t = e.Text.Trim(); if (!t.StartsWith("!plate ", StringComparison.OrdinalIgnoreCase)) return;
        if (_lastCommand.TryGetValue(e.Viewer.UserId, out var last) && _sim.Time - last < 2) return;
        _lastCommand[e.Viewer.UserId] = _sim.Time; string arg = t[7..].Trim();
        if (arg.Equals("auto", StringComparison.OrdinalIgnoreCase)) p.Plates.Chosen = null;
        else if ((arg.Equals("vip", StringComparison.OrdinalIgnoreCase) ? Catalog.Of(PlateKind.Vip)[0] : Catalog.Find(arg)) is { } d && MayWear(p.Plates, d)) p.Plates.Chosen = d.Id;
        else return;
        _store.MarkDirty(p);
    }

    // ---- Administrator ---------------------------------------------------------------------------

    /// <summary>Shows a plate on this ostrich, giving it to the viewer if needed. Null returns to automatic.</summary>
    public void Set(OstrichProfile p, string? plateId)
    {
        if (plateId != null && Catalog.Get(plateId) == null) return;
        if (plateId != null && !MayWear(p.Plates, Catalog.Get(plateId)!)) p.Plates.Grant(plateId, new OwnedPlate(DateTimeOffset.UtcNow, "administrator", ""));
        p.Plates.Chosen = plateId; _store.MarkDirty(p);
    }
    public void Revoke(OstrichProfile p, string plateId) { p.Plates.Revoke(plateId); if (p.Plates.Chosen == plateId) p.Plates.Chosen = null; _store.MarkDirty(p); }
}
