using System.Text.RegularExpressions;

namespace OstrichFarm.Core.Config;

public enum PlateKind { Redeemable, Raid, Moderator, Vip, FirstTime, Broadcaster }

public sealed record NameplateDefinition
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public PlateKind Kind { get; init; }
    public string? Image { get; init; }
    public string Text { get; init; } = "#ffffff";
    public string Outline { get; init; } = "#1b1714";
    public string Caption { get; init; } = "";
    public string ImageName => Image ?? Id;
}
public sealed record NameplateReward { public string Id { get; init; } = ""; public string Title { get; init; } = ""; public int Cost { get; init; } = 1000; public string Plate { get; init; } = ""; }

public sealed partial record NameplateCatalog
{
    public List<NameplateDefinition> Plates { get; init; } = new();
    public List<NameplateReward> Rewards { get; init; } = new();

    public NameplateDefinition? Get(string? id) => id == null ? null : Plates.FirstOrDefault(p => p.Id == id);
    public IReadOnlyList<NameplateDefinition> Of(PlateKind kind) => Plates.Where(p => p.Kind == kind).ToList();
    public NameplateDefinition? Find(string text)
    {
        static string S(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        string t = S(text); if (t.Length < 3) return null;
        var hits = Plates.Where(p => S(p.Name) == t || S(p.Id) == t).ToList(); if (hits.Count == 0) hits = Plates.Where(p => S(p.Name).Contains(t)).ToList();
        return hits.Count == 1 ? hits[0] : null;
    }

    public static NameplateCatalog Load(string json, string source = "nameplates.json")
    {
        var c = Json.Parse<NameplateCatalog>(json, source);
        foreach (var p in c.Plates)
        {
            if (p.Id == "" || p.Name == "" || c.Plates.Count(x => x.Id == p.Id) > 1) throw new ConfigException($"{source}: plate '{p.Id}' needs a unique id and a name");
            if (!Hex().IsMatch(p.Text) || !Hex().IsMatch(p.Outline)) throw new ConfigException($"{source}: plate '{p.Id}' has an invalid colour");
        }
        if (c.Of(PlateKind.Raid).Count == 0) throw new ConfigException($"{source}: at least one raid plate is required");
        foreach (var k in new[] { PlateKind.Moderator, PlateKind.Vip, PlateKind.FirstTime, PlateKind.Broadcaster }) if (c.Of(k).Count != 1) throw new ConfigException($"{source}: exactly one plate of kind '{k}' is required");
        foreach (var r in c.Rewards)
        {
            if (r.Id == "" || c.Rewards.Count(x => x.Id == r.Id) > 1 || r.Title.Length is 0 or > 45 || r.Cost < 1) throw new ConfigException($"{source}: reward '{r.Id}' needs a unique id, a title of 1 to 45 characters and a cost");
            if (c.Get(r.Plate)?.Kind != PlateKind.Redeemable) throw new ConfigException($"{source}: reward '{r.Id}' must name a redeemable plate");
        }
        return c;
    }
    [GeneratedRegex("^#[0-9a-fA-F]{6}$")] private static partial Regex Hex();
}
