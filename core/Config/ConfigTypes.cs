using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Config;

public sealed class ConfigException(string message) : Exception(message);

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        // A misspelled key is reported instead of being silently ignored.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly JsonSerializerOptions Kind = new(Options) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip };
    /// <summary>For what the app has saved itself. A version that knows more or less than this one must not cost anybody their data, so unknown fields are skipped.</summary>
    public static T Saved<T>(string json, string source)
    {
        try { return JsonSerializer.Deserialize<T>(json, Kind) ?? throw new ConfigException($"{source}: nothing was saved"); }
        catch (JsonException e) { throw new ConfigException($"{source}: {e.Message}"); }
    }
    public static object Saved(string json, Type type, string source)
    {
        try { return JsonSerializer.Deserialize(json, type, Kind) ?? throw new ConfigException($"{source}: nothing was saved"); }
        catch (JsonException e) { throw new ConfigException($"{source}: {e.Message}"); }
    }
    /// <summary>One entry that cannot be read does not take the others with it.</summary>
    public static List<T> SavedList<T>(string json, string source)
    {
        var all = new List<T>(); System.Text.Json.Nodes.JsonNode? root; try { root = System.Text.Json.Nodes.JsonNode.Parse(json); } catch (JsonException e) { throw new ConfigException($"{source}: {e.Message}"); }
        if (root is not System.Text.Json.Nodes.JsonArray list) throw new ConfigException($"{source}: a list was expected");
        foreach (var x in list) try { if (x != null && x.Deserialize<T>(Kind) is { } v) all.Add(v); } catch (JsonException) { }
        if (all.Count == 0 && list.Count > 0) throw new ConfigException($"{source}: no entry could be read"); return all;
    }

    public static T Parse<T>(string json, string source)
    {
        try { return JsonSerializer.Deserialize<T>(json, Options) ?? throw new ConfigException($"{source}: file is empty"); }
        catch (JsonException e) { throw new ConfigException($"{source}: {e.Message}"); }
    }
}

public sealed record Palette
{
    public string Id { get; init; } = "";
    public float Weight { get; init; } = 1;
    public string Feather { get; init; } = "";
    public string Plume { get; init; } = "";
    public string Neck { get; init; } = "";
    public string Legs { get; init; } = "";
    public string Beak { get; init; } = "";
    public float Jitter { get; init; } = 0.04f;
}

public sealed partial record PaletteCatalog
{
    public List<Palette> Palettes { get; init; } = new();

    public static PaletteCatalog Load(string json, string source = "palettes.json")
    {
        var c = Json.Parse<PaletteCatalog>(json, source);
        if (c.Palettes.Count == 0) throw new ConfigException($"{source}: at least one palette is required");
        foreach (var p in c.Palettes)
        {
            if (p.Weight <= 0) throw new ConfigException($"{source}: palette '{p.Id}' needs a weight above 0");
            foreach (var h in new[] { p.Feather, p.Plume, p.Neck, p.Legs, p.Beak })
                if (!Hex().IsMatch(h)) throw new ConfigException($"{source}: palette '{p.Id}' has invalid colour '{h}'");
        }
        return c;
    }

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")] private static partial Regex Hex();
}

public sealed record BehaviorCatalog
{
    public List<BehaviorDefinition> Behaviors { get; init; } = new();
    [JsonIgnore] public Dictionary<string, BehaviorDefinition> ById { get; private set; } = new();
    public BehaviorDefinition this[string id] => ById[id];

    public static BehaviorCatalog Load(string json, string source = "behaviors.json")
    {
        var c = Json.Parse<BehaviorCatalog>(json, source);
        foreach (var b in c.Behaviors)
        {
            string where = $"{source}: behavior '{b.Id}'";
            if (string.IsNullOrWhiteSpace(b.Id)) throw new ConfigException($"{source}: a behavior has no id");
            if (!c.ById.TryAdd(b.Id, b)) throw new ConfigException($"{where} is defined twice");
            if (b.Weight < 0) throw new ConfigException($"{where} has a negative weight");
            if (!Valid(b.Duration) || !Valid(b.Cooldown)) throw new ConfigException($"{where}: ranges must be [min, max] with 0 <= min <= max");
            if (b.Target == TargetKind.Poi && b.Poi == null) throw new ConfigException($"{where} targets a poi but names no poi type");
            foreach (var k in b.Traits.Keys) if (!Enum.TryParse<Trait>(k, true, out _)) throw new ConfigException($"{where}: unknown trait '{k}'");
            foreach (var k in b.Needs.Keys.Concat(b.Effects.Keys)) if (!Enum.TryParse<Need>(k, true, out _)) throw new ConfigException($"{where}: unknown need '{k}'");
            b.Compile();
        }
        foreach (var required in new[] { "idle", "walk", "enter", "leave" })
            if (!c.ById.ContainsKey(required)) throw new ConfigException($"{source}: required behavior '{required}' is missing");
        return c;
    }

    private static bool Valid(float[] r) => r.Length == 2 && r[0] >= 0 && r[1] >= r[0];
}
