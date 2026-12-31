using System.Text.Json;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Config;

/// <summary>What a channel point reward gives.</summary>
public enum RewardKind { ChooseItem, RandomItem, Item, Nameplate, Fence, Behavior, Roof, World, Look, Color, Size, Build }

/// <summary>One channel point reward. The streamer edits these; cosmetics.json and nameplates.json only supply the first set.</summary>
public sealed record Reward
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    /// <summary>Text under the title on Twitch. Empty: a fitting one is written.</summary>
    public string Prompt { get; init; } = "";
    public int Cost { get; init; } = 1000;
    public bool Enabled { get; init; } = true;
    public RewardKind Kind { get; init; }
    public CosmeticSlot? Slot { get; init; }
    public string? Item { get; init; }
    public string? Plate { get; init; }
    public string? Behavior { get; init; }
    public float Seconds { get; init; } = 20;
    /// <summary>For Behavior: goes on until the ostrich has something else to do, instead of for some seconds.</summary>
    public bool Hold { get; init; }
    /// <summary>For Fence: the viewer types what the ostrich says up there.</summary>
    public bool AskText { get; init; } = true;
    /// <summary>For World: which one. Empty: the viewer types it. "random": by chance.</summary>
    public string World { get; init; } = "";
    /// <summary>For World: seconds before the next viewer may change it again.</summary>
    public float Pause { get; init; } = 120;
    /// <summary>For Look: which one. Empty: the viewer types it.</summary>
    public string Look { get; init; } = "";
    /// <summary>For Color: empty when the viewer types it, or "random".</summary>
    public string Color { get; init; } = "";
    /// <summary>For Size: empty when the viewer types it, or "random", "bigger", "smaller", "taller", "shorter", "normal".</summary>
    public string Size { get; init; } = "";
    /// <summary>For Build: everything the streamer has put together.</summary>
    public LookPlan? Plan { get; init; }
    /// <summary>Id of the reward on Twitch, once it exists there.</summary>
    public string? TwitchId { get; init; }
    public bool NeedsText => Kind is RewardKind.ChooseItem || Kind == RewardKind.Fence && AskText || Kind == RewardKind.World && World == "" || Kind == RewardKind.Look && Look == "" || Kind == RewardKind.Color && Color == "" || Kind == RewardKind.Size && Size == "";
}

/// <summary>rewards.json.</summary>
public sealed record RewardFile { public List<Reward> Rewards { get; init; } = new(); public static List<Reward> Load(string json, string source = "rewards.json") => Json.Parse<RewardFile>(json, source).Rewards; }

/// <summary>The list of rewards. Reads are safe from any thread; changes happen on the main thread.</summary>
public sealed class RewardBook
{
    public const int Limit = 50;
    private volatile Reward[] _all; private readonly Func<Reward, string?> _check; private readonly Reward[] _defaults;
    public IReadOnlyList<Reward> All => _all;
    /// <summary>Raised after every change. The text is what to save.</summary>
    public event Action<string>? Changed;
    /// <summary>Rewards removed here that may still exist on Twitch.</summary>
    public event Action<Reward>? Removed;

    public RewardBook(IEnumerable<Reward> defaults, Func<Reward, string?>? check = null) { _defaults = defaults.ToArray(); _all = _defaults; _check = check ?? (_ => null); }

    public static RewardBook From(CosmeticCatalog? items, NameplateCatalog? plates, BehaviorCatalog? behaviors = null, IEnumerable<Reward>? actions = null)
    {
        var list = (items?.Rewards ?? []).Select(r => new Reward { Id = r.Id, Title = r.Title, Cost = r.Cost, Slot = r.Slot, Item = r.Item, Kind = r.Grant switch { RewardGrant.Random => RewardKind.RandomItem, RewardGrant.Item => RewardKind.Item, _ => RewardKind.ChooseItem } })
            .Concat((plates?.Rewards ?? []).Select(r => new Reward { Id = r.Id, Title = r.Title, Cost = r.Cost, Kind = RewardKind.Nameplate, Plate = r.Plate })).Concat(actions ?? []);
        return new RewardBook(list, r => r.Kind switch
        {
            RewardKind.Item when items != null && items.Get(r.Item) == null => "choose which item it gives",
            RewardKind.Nameplate when plates != null && plates.Get(r.Plate) == null => "choose which nameplate it gives",
            RewardKind.Behavior when behaviors != null && (r.Behavior == null || !behaviors.ById.ContainsKey(r.Behavior)) => "choose what the ostrich does",
            RewardKind.Build when r.Plan == null || r.Plan.Empty => "choose what it changes",
            RewardKind.Build when r.Plan!.Colors == LookPlan.Own && new[] { r.Plan.Feather, r.Plan.Plume, r.Plan.Neck, r.Plan.Legs, r.Plan.Beak }.Any(c => !Paint.IsColor(c)) => "choose all five colors",
            _ => null,
        });
    }

    public Reward? Get(string? id) => Array.Find(_all, r => r.Id == id);
    public Reward? ByTwitchId(string? id) => string.IsNullOrEmpty(id) ? null : Array.Find(_all, r => r.TwitchId == id);

    /// <summary>Null when the reward can be used, otherwise what is wrong with it.</summary>
    public string? Problem(Reward r)
    {
        if (r.Title.Trim().Length is 0 or > 45) return "the title needs 1 to 45 characters";
        if (r.Cost is < 1 or > 1_000_000_000) return "the price must be at least 1";
        // Twitch refuses two rewards with one title, whatever the capitals.
        if (_all.Any(x => x.Id != r.Id && x.Title.Trim().Equals(r.Title.Trim(), StringComparison.OrdinalIgnoreCase))) return "another reward already has this title";
        return _check(r);
    }

    /// <summary>Adds a reward or replaces the one with the same id. Returns what is wrong, or null.</summary>
    public string? Save(Reward r)
    {
        r = r with { Title = r.Title.Trim(), Prompt = r.Prompt.Trim() };
        if (r.Id == "") r = r with { Id = "reward_" + Guid.NewGuid().ToString("N")[..10] };
        if (Problem(r) is { } p) return p;
        int i = Array.FindIndex(_all, x => x.Id == r.Id);
        if (i < 0 && _all.Length >= Limit) return $"Twitch allows {Limit} rewards per channel";
        if (i < 0) Set([.. _all, r]); else if (_all[i] != r) { var c = _all.ToArray(); c[i] = r; Set(c); }
        return null;
    }
    public void Remove(string id) { if (Get(id) is not { } r) return; Set(_all.Where(x => x.Id != id).ToArray()); Removed?.Invoke(r); }
    /// <summary>Brings back missing rewards of the first set and leaves everything else alone.</summary>
    public void AddMissingDefaults() { var add = _defaults.Where(d => Get(d.Id) == null && Problem(d) == null).ToArray(); if (add.Length > 0) Set([.. _all, .. add]); }

    /// <summary>Adds rewards that are new in this version of the app, once. Known: the ids that were offered before. Returns the ids to remember.</summary>
    public string[] Offer(IReadOnlyCollection<string> known)
    {
        var add = _defaults.Where(d => !known.Contains(d.Id) && Get(d.Id) == null && Problem(d) == null).Take(Limit - _all.Length).ToArray(); if (add.Length > 0) Set([.. _all, .. add]);
        return [.. known.Union(_defaults.Select(d => d.Id))];
    }
    /// <summary>The first set as it was before rewards were remembered.</summary>
    public static readonly string[] BeforeActions = ["unlock_hat", "unlock_glasses", "unlock_neck", "unlock_back", "mystery", "plate_neon", "plate_gold"];

    /// <summary>Remembers who listens now. The result removes everybody who came later.</summary>
    public Action Scope() { var (c, r) = (Changed, Removed); return () => (Changed, Removed) = (c, r); }
    private void Set(Reward[] all) { _all = all; Changed?.Invoke(Write()); }
    public string Write() => JsonSerializer.Serialize(_all, Json.Options);
    /// <summary>Loads a saved list. Entries whose item no longer exists are switched off, not dropped.</summary>
    public void Read(string json) { var l = Json.Parse<List<Reward>>(json, "saved rewards"); _all = l.Where(r => r.Id != "").DistinctBy(r => r.Id).Select(r => _check(r) == null ? r : r with { Enabled = false }).Take(Limit).ToArray(); }
}
