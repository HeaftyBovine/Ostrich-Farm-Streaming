using System.Globalization;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Core.Model;

/// <summary>Creates a new viewer's ostrich. Deterministic per viewer id, then persisted.</summary>
public sealed class ProfileFactory(PaletteCatalog palettes)
{
    public OstrichProfile Create(string viewerId, string displayName, DateTimeOffset now)
    {
        var rng = new Rng(Rng.StableHash(viewerId));
        var personality = new ValueSet<Trait>();
        foreach (var t in ValueSet<Trait>.All) personality[t] = 0.05f + 0.9f * Stretch(rng.Bell());
        return new OstrichProfile
        {
            ViewerId = viewerId, DisplayName = displayName, Personality = personality,
            Appearance = CreateAppearance(rng), FirstSeen = now, LastSeen = now,
        };
    }

    public Appearance CreateAppearance(Rng rng)
    {
        float total = palettes.Palettes.Sum(p => p.Weight), roll = rng.Range(0, total);
        var pal = palettes.Palettes[^1];
        foreach (var p in palettes.Palettes) { if ((roll -= p.Weight) <= 0) { pal = p; break; } }
        float j = pal.Jitter;
        return new Appearance
        {
            PaletteId = pal.Id,
            Feather = Jitter(pal.Feather, j, rng), Plume = Jitter(pal.Plume, j * 0.6f, rng),
            Neck = Jitter(pal.Neck, j, rng), Legs = Jitter(pal.Legs, j, rng), Beak = Jitter(pal.Beak, j, rng),
            BodyScale = 0.88f + 0.24f * rng.Bell(), HeightScale = 0.9f + 0.2f * rng.Bell(),
            FeatherVariation = rng.Unit(),
        };
    }

    /// <summary>The exact colours of one palette, for the administrator.</summary>
    public Appearance WithPalette(Appearance a, string paletteId) =>
        palettes.Palettes.FirstOrDefault(p => p.Id == paletteId) is { } p ? a with { PaletteId = p.Id, Feather = p.Feather, Plume = p.Plume, Neck = p.Neck, Legs = p.Legs, Beak = p.Beak } : a;
    public IReadOnlyList<string> PaletteIds => palettes.Palettes.Select(p => p.Id).ToList();

    private static float Stretch(float v) => Math.Clamp(0.5f + (v - 0.5f) * 1.6f, 0, 1);

    private static string Jitter(string hex, float amount, Rng rng)
    {
        float light = rng.Range(-amount, amount), warm = rng.Range(-amount, amount) * 0.35f;
        int C(int i, float bias) =>
            Math.Clamp((int)(int.Parse(hex.AsSpan(1 + i * 2, 2), NumberStyles.HexNumber) + (light + bias) * 255f), 0, 255);
        return $"#{C(0, warm):x2}{C(1, 0):x2}{C(2, -warm):x2}";
    }
}
