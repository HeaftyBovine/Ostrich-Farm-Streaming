namespace OstrichFarm.Core.Config;

/// <summary>A milestone. Seek: how often, out of all free choices, the ostrich goes to be with this friend.</summary>
public sealed record RelationLevel { public string Id { get; init; } = ""; public string Name { get; init; } = ""; public int Points { get; init; } public float Seek { get; init; } }

public sealed record RelationLevels
{
    public List<RelationLevel> Levels { get; init; } = new();
    public RelationLevel? At(int points) { RelationLevel? l = null; foreach (var x in Levels) if (points >= x.Points) l = x; return l; }
    public static RelationLevels Load(string json)
    {
        var f = Json.Parse<RelationLevels>(json, "relationships.json"); int last = 0; float seek = 0; if (f.Levels.Count == 0) throw new ConfigException("relationships.json: there must be at least one level");
        foreach (var l in f.Levels) { if (l.Id == "" || l.Name == "" || l.Points <= last || l.Seek < seek || l.Seek > 0.85f) throw new ConfigException($"relationships.json: level '{l.Id}' needs a name, more points than the one before, and a seek that does not go down and stays below 0.85"); last = l.Points; seek = l.Seek; }
        return f;
    }
}
