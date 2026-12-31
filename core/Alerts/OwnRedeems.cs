using System.Text.Json;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Alerts;

/// <summary>A channel point reward the streamer made on Twitch, and how often it has been redeemed since it was added here.</summary>
public sealed record OwnRedeem { public string Title { get; init; } = ""; public int Count { get; init; } public string LastBy { get; init; } = ""; public DateTimeOffset? LastAt { get; init; } }

/// <summary>Rewards that belong to the streamer and not to Ostrich Farm. They are only listened to: nothing is ever changed on Twitch.</summary>
public sealed class OwnRedeems
{
    public const int Limit = 50;
    private List<OwnRedeem> _all = new();
    public IReadOnlyList<OwnRedeem> All => _all;
    /// <summary>Raised after every change. The text is what to save.</summary>
    public event Action<string>? Changed;

    public OwnRedeems(EventBus bus) => bus.Subscribe<OtherRewardRedeemed>(e => { int i = At(e.Title); if (i < 0) return; _all[i] = _all[i] with { Count = _all[i].Count + 1, LastBy = e.Viewer.DisplayName, LastAt = DateTimeOffset.UtcNow }; Tell(); });

    /// <summary>Twitch does not allow two rewards whose titles differ only in capitals.</summary>
    public static bool Same(string a, string b) => a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);
    private int At(string title) => _all.FindIndex(r => Same(r.Title, title));
    public OwnRedeem? Get(string title) => At(title) is >= 0 and var i ? _all[i] : null;
    /// <summary>Returns what is wrong, or null.</summary>
    public string? Add(string title)
    {
        title = title.Trim(); if (title.Length is 0 or > 45) return "Enter the name of the reward exactly as it is on Twitch."; if (At(title) >= 0) return "This reward is already in the list."; if (_all.Count >= Limit) return $"There can be {Limit} at most."; _all.Add(new() { Title = title }); Tell(); return null;
    }
    public void Remove(string title) { if (_all.RemoveAll(r => Same(r.Title, title)) > 0) Tell(); }
    public void Read(string json) => _all = Json.Parse<List<OwnRedeem>>(json, "own redeems").Where(r => r.Title.Trim() != "").DistinctBy(r => r.Title.Trim().ToLowerInvariant()).Take(Limit).ToList();
    /// <summary>Remembers who listens now. The result removes everybody who came later.</summary>
    public Action Scope() { var c = Changed; return () => Changed = c; }
    private void Tell() => Changed?.Invoke(JsonSerializer.Serialize(_all, Json.Options));
}
