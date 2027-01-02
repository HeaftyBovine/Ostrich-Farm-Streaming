namespace OstrichFarm.Core.Model;

public enum Trait { Curiosity, Energy, Sociability, Aggression, Mischievousness, Laziness, Courage, Destructiveness, Territoriality }
public enum Need { Hunger, Thirst, Fatigue, Loneliness, Boredom, Curiosity }

/// <summary>Values in 0..1 indexed by an enum. Persisted by enum name, so reordering an enum is safe.</summary>
public sealed class ValueSet<TKey> where TKey : struct, Enum
{
    private static readonly TKey[] Keys = Enum.GetValues<TKey>();
    private readonly float[] _v = new float[Keys.Length];

    public float this[TKey k]
    {
        // Without Convert, which would make a new object for every look.
        get => _v[At(k)];
        set => _v[At(k)] = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0.5f;
    }

    private static int At(TKey k) => System.Runtime.CompilerServices.Unsafe.As<TKey, int>(ref k);
    public static IReadOnlyList<TKey> All => Keys;
    public Dictionary<string, float> ToMap() => Keys.ToDictionary(k => k.ToString(), k => this[k]);

    public static ValueSet<TKey> FromMap(IReadOnlyDictionary<string, float>? map, float missing = 0.5f)
    {
        var s = new ValueSet<TKey>();
        foreach (var k in Keys)
            s[k] = map != null && map.TryGetValue(k.ToString(), out var v) ? v : missing;
        return s;
    }
}

/// <summary>Colours are #rrggbb. Independent of any mesh so subscriber mappings can replace them later.</summary>
public sealed record Appearance
{
    public string PaletteId { get; init; } = "classic_black";
    public string Feather { get; init; } = "#2b2724";
    public string Plume { get; init; } = "#e9e2d3";
    public string Neck { get; init; } = "#c9a79a";
    public string Legs { get; init; } = "#b79a8b";
    public string Beak { get; init; } = "#b98f6b";
    public float BodyScale { get; init; } = 1f;
    public float HeightScale { get; init; } = 1f;
    public float FeatherVariation { get; init; } = 0.5f;
    /// <summary>A look of its own, such as "gold". Null: the look chosen for everybody.</summary>
    public string? Style { get; init; }
    /// <summary>What it sounds like when it arrives: a sound chosen by the streamer. Null: whatever is set for everybody.</summary>
    public string? EntrySound { get; init; }
}

public sealed class OstrichStats
{
    public int Visits { get; set; }
    public double ActiveSeconds { get; set; }
    public double RestSeconds { get; set; }
    public double DistanceMeters { get; set; }
    public int Meals { get; set; }
    public int Drinks { get; set; }
    public int Dances { get; set; }
}

/// <summary>Everything about a viewer's ostrich that outlives a session.</summary>
public sealed class OstrichProfile
{
    public required string ViewerId { get; init; }
    public required string DisplayName { get; set; }
    public required Appearance Appearance { get; set; }
    private string? _borrowed, _over;
    /// <summary>A look for the time being. It is gone as soon as the ostrich gets another one, and is not saved.</summary>
    public string? Borrowed { get => Appearance.Style == _over ? _borrowed : null; set => (_borrowed, _over) = (value, Appearance.Style); }
    public required ValueSet<Trait> Personality { get; init; }
    public OstrichStats Stats { get; init; } = new();
    public PlateCollection Plates { get; init; } = new();
    public Wardrobe Wardrobe { get; init; } = new();
    public DateTimeOffset FirstSeen { get; init; }
    public DateTimeOffset LastSeen { get; set; }
}
