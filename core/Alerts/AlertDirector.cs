using System.Text.RegularExpressions;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Core.Alerts;

/// <summary>What is known about one event. Amount is what an alert's minimum is compared with.</summary>
public sealed record AlertFacts(AlertKind Kind, ViewerRef? Viewer, int Amount, IReadOnlyDictionary<string, string> Words, string RewardId = "", string OwnReward = "")
{
    /// <summary>The placeholders each kind of event can fill, for the editor.</summary>
    public static string[] WordsOf(AlertKind k) => k switch
    {
        AlertKind.Subscription => ["name", "tier", "message"], AlertKind.Resub => ["name", "length", "months", "streak", "tier", "message"], AlertKind.Gift => ["name", "gifts", "count", "recipient", "total", "tier", "message"], AlertKind.Cheer => ["name", "bits", "count", "message"], AlertKind.Raid => ["name", "viewers", "count"], AlertKind.Reward => ["name", "reward", "message"], _ => ["name"],
    };

    private static readonly HashSet<string> Known = Enum.GetValues<AlertKind>().SelectMany(WordsOf).ToHashSet();

    /// <summary>
    /// Fills in the placeholders. A line that contains one without a value is left out, so an unknown streak
    /// does not leave half a sentence behind. What a viewer typed is never searched for placeholders.
    /// </summary>
    public RichText Rich(string marked) => RichText.Parse(marked).Fill(w => Words.TryGetValue(w, out var v) ? v : Known.Contains(w) ? "" : null);
    public string Fill(string marked) => Rich(marked).Plain;
    /// <summary>True when a part holds only what the viewer wrote. Only then may a bubble point at their ostrich.</summary>
    public static bool OnlyTheirWords(string marked) => RichText.Parse(marked).Plain.Trim() == "{message}";

    public static string Count(int n, string one, string many) => $"{n:N0} {(n == 1 ? one : many)}".Replace(' ', ' ');

    /// <summary>An invented event for trying out an alert.</summary>
    public static AlertFacts Sample(Alert a, ViewerRef who)
    {
        int n = Math.Max(a.Min, a.Kind switch { AlertKind.Resub => 14, AlertKind.Gift => 5, AlertKind.Cheer => 500, AlertKind.Raid => 42, _ => 1 }); string say = a.Kind switch { AlertKind.Resub or AlertKind.Subscription or AlertKind.Cheer or AlertKind.Reward => "The viewer's own message appears here.", _ => "" };
        return a.Kind switch
        {
            AlertKind.Subscription or AlertKind.Resub or AlertKind.Gift => Of(new SubscriptionReceived("", who, a.Kind == AlertKind.Gift ? SubscriptionKind.Gift : a.Kind == AlertKind.Resub ? SubscriptionKind.Resub : SubscriptionKind.New, n, say, EventOrigin.Administrator) { Tier = 1, Streak = Math.Max(1, n / 2), TotalGifts = n * 3 }, 300, ""),
            AlertKind.Cheer => Of(new CheerReceived("", who, n, say, EventOrigin.Administrator), 300, ""), AlertKind.Raid => Of(new RaidReceived("", who, n, EventOrigin.Administrator)), AlertKind.Reward => Of(who, a.Reward, a.OwnReward != "" ? SpeechText.Clean(a.OwnReward, 60, "") : "Cool hat", say), _ => Simple(a.Kind, who),
        };
    }

    private static string Name(ViewerRef v) => SpeechText.Clean(v.DisplayName, 50, "");
    public static AlertFacts Simple(AlertKind k, ViewerRef v) => new(k, v, 1, new Dictionary<string, string> { ["name"] = Name(v) });
    public static AlertFacts Of(RaidReceived e) => new(AlertKind.Raid, e.Raider, e.Viewers, new Dictionary<string, string> { ["name"] = Name(e.Raider), ["viewers"] = Count(e.Viewers, "viewer", "viewers"), ["count"] = $"{e.Viewers:N0}" });
    public static AlertFacts Of(CheerReceived e, int length, string blocked) => new(AlertKind.Cheer, e.Viewer, e.Bits, new Dictionary<string, string> { ["name"] = Name(e.Viewer), ["bits"] = Count(e.Bits, "bit", "bits"), ["count"] = $"{e.Bits:N0}", ["message"] = SpeechText.Clean(e.Message, length, blocked) });
    public static AlertFacts Of(ViewerRef v, string id, string title, string typed) => new(AlertKind.Reward, v, 1, new Dictionary<string, string> { ["name"] = Name(v), ["reward"] = title, ["message"] = typed }, id);
    public static AlertFacts Of(SubscriptionReceived e, int length, string blocked)
    {
        var w = new Dictionary<string, string> { ["name"] = Name(e.Viewer), ["tier"] = e.Prime ? "Prime" : e.Tier > 0 ? $"Tier {e.Tier}" : "", ["message"] = SpeechText.Clean(e.Message, length, blocked), ["count"] = $"{e.Count:N0}" };
        if (e.Kind == SubscriptionKind.Resub) { w["months"] = $"{e.Count:N0}"; w["length"] = Length(e.Count); w["streak"] = e.Streak > 0 ? Count(e.Streak, "month", "months") : ""; }
        if (e.Kind == SubscriptionKind.Gift) { w["gifts"] = Count(e.Count, "sub", "subs"); w["recipient"] = e.Recipient == "" ? "" : SpeechText.Clean(e.Recipient, 50, ""); w["total"] = e.TotalGifts > 0 ? Count(e.TotalGifts, "sub", "subs") : ""; }
        return new(e.Kind switch { SubscriptionKind.Gift => AlertKind.Gift, SubscriptionKind.Resub => AlertKind.Resub, _ => AlertKind.Subscription }, e.Viewer.UserId == "" ? null : e.Viewer, e.Count, w);
    }
    /// <summary>"14 months" becomes "1 year and 2 months".</summary>
    public static string Length(int months) { int y = months / 12, m = months % 12; return y == 0 ? Count(months, "month", "months") : Count(y, "year", "years") + (m == 0 ? "" : " and " + Count(m, "month", "months")); }
}

/// <summary>An alert on its way to the screen. Held ones stay until released, for arranging the picture.</summary>
public sealed record AlertPlay(int Id, Alert Alert, AlertFacts Facts, bool Held = false);

/// <summary>Chooses the alert for each event and shows one after the other.</summary>
public sealed class AlertDirector
{
    public const int QueueLimit = 40;
    private readonly AlertBook _book; private readonly Func<GameSettings> _settings; private readonly Queue<AlertPlay> _queue = new(); private readonly HashSet<string> _followed = new(); private readonly Random _rng; private int _ids; private double _time, _started, _pause; private bool _mediaDone;
    public AlertPlay? Current { get; private set; }
    public int Waiting => _queue.Count;
    /// <summary>Seconds since the current alert appeared.</summary>
    public double Elapsed => Current == null ? 0 : _time - _started;
    /// <summary>False while neither the events window nor OBS is showing the page. Alerts are then skipped: nobody wants an hour-old raid.</summary>
    public Func<bool> HasScreen { get; set; } = () => true;
    public event Action<AlertPlay>? Started; public event Action<AlertPlay>? Ended; public event Action<string>? Skipped;

    public AlertDirector(EventBus bus, AlertBook book, Func<GameSettings> settings, Func<string, string?> rewardTitle, int seed = 0)
    {
        (_book, _settings, _rng) = (book, settings, new Random(seed)); int Len() => settings().Events.MessageLength; string Bad() => settings().Events.BlockedWords;
        // People who follow, leave and follow again get one alert per session.
        bus.Subscribe<FollowReceived>(e => { if (_followed.Add(e.Viewer.UserId) || e.Origin != EventOrigin.Twitch) Offer(AlertFacts.Simple(AlertKind.Follow, e.Viewer)); });
        bus.Subscribe<SubscriptionReceived>(e => Offer(AlertFacts.Of(e, Len(), Bad()))); bus.Subscribe<AnonymousGift>(e => Offer(AlertFacts.Of(new SubscriptionReceived(e.EventId, new ViewerRef("", "Somebody"), SubscriptionKind.Gift, e.Count, "", e.Origin) { Tier = e.Tier, Recipient = e.Recipient }, 0, "")));
        bus.Subscribe<CheerReceived>(e => Offer(AlertFacts.Of(e, Len(), Bad()))); bus.Subscribe<RaidReceived>(e => Offer(AlertFacts.Of(e)));
        bus.Subscribe<RewardResolved>(e => { if (e.Accepted) Offer(AlertFacts.Of(e.Viewer, e.RewardId, rewardTitle(e.RewardId) ?? e.RewardId, SpeechText.Clean(_typed.GetValueOrDefault(e.RedemptionId), Len(), Bad()))); _typed.Remove(e.RedemptionId); });
        bus.Subscribe<RewardRedeemed>(e => { if (_typed.Count > 200) _typed.Clear(); _typed[e.RedemptionId] = e.Input ?? ""; });
        // The streamer's own rewards never pass through the farm, so nothing has to accept them first. Alerts for "every reward" include them.
        bus.Subscribe<OtherRewardRedeemed>(e => Offer(AlertFacts.Of(e.Viewer, "", SpeechText.Clean(e.Title, 60, ""), SpeechText.Clean(e.Input, Len(), Bad())) with { OwnReward = e.Title }));
        bus.Subscribe<OstrichSpawned>(e => { if (e.IsNew) Offer(AlertFacts.Simple(AlertKind.FirstVisit, new(e.ViewerId, e.DisplayName))); }); bus.Subscribe<OstrichAbducted>(e => Offer(AlertFacts.Simple(AlertKind.Ban, new(e.ViewerId, e.DisplayName))));
    }
    private readonly Dictionary<string, string> _typed = new();

    public Alert? Choose(AlertFacts f)
    {
        var fit = _book.All.Where(a => a.Enabled && a.Kind == f.Kind && f.Amount >= a.Min && (a.Reward == "" || a.Reward == f.RewardId) && (a.OwnReward == "" || OwnRedeems.Same(a.OwnReward, f.OwnReward))).ToList(); if (fit.Count == 0) return null;
        // An alert made for this reward beats one for all rewards; then the highest number; then chance.
        var best = fit.GroupBy(a => (a.Reward != "" || a.OwnReward != "", a.Min)).OrderByDescending(g => g.Key).First().ToList(); return best[_rng.Next(best.Count)];
    }

    private void Offer(AlertFacts f)
    {
        if (!_settings().Alerts.Enabled || Choose(f) is not { } a) return; if (!HasScreen()) { Skipped?.Invoke($"{a.Name}: the events window is closed and OBS is not connected"); return; }
        if (_queue.Count >= QueueLimit) { Skipped?.Invoke($"{a.Name}: too many are waiting"); return; } _queue.Enqueue(new(++_ids, a, f));
    }

    /// <summary>Shows an alert right after the current one, whether it is switched on or not.</summary>
    public void Test(Alert a, AlertFacts f) => _queue.Enqueue(new(++_ids, a, f));
    /// <summary>Keeps one alert on the screen while it is being arranged. Call again after every change, and with null when done.</summary>
    public void Hold(Alert? a, AlertFacts? f = null) { if (a == null) { if (Current?.Held == true) Finish(); return; } if (Current is { Held: false }) Finish(); var p = Current = new(Current?.Id ?? ++_ids, a, f!, true); _started = _time; Started?.Invoke(p); }
    public void Skip() { if (Current != null) Finish(); }
    public void Clear() { _queue.Clear(); Skip(); }
    /// <summary>The page reports that sound and video are over.</summary>
    public void MediaEnded(int id) { if (Current?.Id == id) _mediaDone = true; }

    public void Tick(double dt)
    {
        _time += dt; if (Current is { } c)
        {
            if (c.Held) return; bool media = c.Alert.Length == AlertLength.UntilSoundEnds && (c.Alert.Sound != "" || c.Alert.Media != ""); double e = _time - _started;
            if (media ? (_mediaDone && e >= 2) || e >= c.Alert.MaxSeconds : e >= c.Alert.Seconds) Finish(); return;
        }
        if ((_pause -= dt) > 0 || !_queue.TryDequeue(out var next)) return; Current = next; _started = _time; _mediaDone = false; Started?.Invoke(next);
    }
    private void Finish() { var c = Current!; Current = null; _pause = Math.Max(0.6, _settings().Alerts.Pause); Ended?.Invoke(c); }
}
