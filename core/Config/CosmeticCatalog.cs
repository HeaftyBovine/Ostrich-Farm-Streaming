using System.Text;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Config;

public sealed record CosmeticItem
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public CosmeticSlot Slot { get; init; }
    public string? Model { get; init; }
    public List<string> Aliases { get; init; } = new();
    public bool Available { get; init; } = true;
    public string ModelName => Model ?? Id;
}

public enum RewardGrant { Choose, Random, Item }
public sealed record CosmeticReward
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public int Cost { get; init; } = 1000;
    public RewardGrant Grant { get; init; }
    public CosmeticSlot? Slot { get; init; }
    public string? Item { get; init; }
}

public sealed record CosmeticCatalog
{
    public List<CosmeticItem> Items { get; init; } = new();
    public List<CosmeticReward> Rewards { get; init; } = new();
    private readonly Dictionary<string, CosmeticItem> _byId = new();
    private readonly Dictionary<string, CosmeticItem> _byName = new();

    public CosmeticItem? Get(string? id) => id != null && _byId.TryGetValue(id, out var i) ? i : null;
    public CosmeticReward? Reward(string id) => Rewards.FirstOrDefault(r => r.Id == id);
    public IEnumerable<CosmeticItem> In(CosmeticSlot slot) => Items.Where(i => i.Slot == slot);

    public static CosmeticCatalog Load(string json, string source = "cosmetics.json")
    {
        var c = Json.Parse<CosmeticCatalog>(json, source);
        foreach (var i in c.Items)
        {
            if (i.Id == "" || i.Name == "") throw new ConfigException($"{source}: every item needs an id and a name");
            if (!c._byId.TryAdd(i.Id, i)) throw new ConfigException($"{source}: item '{i.Id}' is defined twice");
            foreach (var n in i.Aliases.Append(i.Name).Append(i.Id).Select(Simplify).Distinct())
                if (!c._byName.TryAdd(n, i)) throw new ConfigException($"{source}: '{n}' could mean both '{c._byName[n].Id}' and '{i.Id}'");
        }
        foreach (var r in c.Rewards)
        {
            string where = $"{source}: reward '{r.Id}'";
            if (r.Id == "" || c.Rewards.Count(x => x.Id == r.Id) > 1) throw new ConfigException($"{where}: reward ids must be present and unique");
            if (r.Title.Length is 0 or > 45) throw new ConfigException($"{where}: the title must have 1 to 45 characters");
            if (r.Cost < 1) throw new ConfigException($"{where}: the cost must be at least 1");
            if (r.Grant == RewardGrant.Item && c.Get(r.Item) == null) throw new ConfigException($"{where}: unknown item '{r.Item}'");
        }
        return c;
    }

    /// <summary>Matches what a viewer typed. Exact names and aliases first, then a part of a name if only one item fits.</summary>
    public CosmeticItem? Find(string text, CosmeticSlot? slot = null)
    {
        string t = Simplify(text);
        if (t.Length == 0) return null;
        if (_byName.TryGetValue(t, out var exact) && (slot == null || exact.Slot == slot)) return exact;
        if (t.Length < 3) return null;
        var near = _byName.Where(p => p.Key.Contains(t) && (slot == null || p.Value.Slot == slot)).Select(p => p.Value).Distinct().Take(2).ToList();
        return near.Count == 1 ? near[0] : null;
    }

    /// <summary>Lower case, letters and digits only, and without a leading article: "The Top-Hat!" becomes "tophat".</summary>
    private static string Simplify(string s)
    {
        s = s.Trim().ToLowerInvariant();
        foreach (var article in new[] { "a ", "an ", "the " }) if (s.StartsWith(article)) { s = s[article.Length..]; break; }
        var b = new StringBuilder();
        foreach (char ch in s) if (char.IsLetterOrDigit(ch)) b.Append(ch);
        return b.ToString();
    }
}
