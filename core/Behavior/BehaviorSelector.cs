using OstrichFarm.Core.Config;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Behavior;

/// <summary>Weighted choice: base weight x personality x needs x context. Never a uniform random pick.</summary>
public static class BehaviorSelector
{
    public static float Score(BehaviorDefinition b, ValueSet<Trait> traits, ValueSet<Need> needs, bool night)
    {
        if (b.Weight <= 0) return 0;
        float w = b.Weight;
        // Exponential, so a trait of 0.5 is neutral and opposite extremes are symmetrical.
        foreach (var (t, k) in b.TraitTerms) w *= MathF.Exp(k * (traits[t] - 0.5f) * 2f);
        foreach (var (n, k) in b.NeedTerms)
        {
            float v = needs[n];
            // Positive: near zero until the need builds up, then rising sharply. Negative: suppressed by the need.
            w *= k >= 0 ? 0.03f + k * v * v : MathF.Max(0.05f, 1f + k * v);
        }
        return night ? w * b.NightFactor : w;
    }

    public static BehaviorDefinition Pick(BehaviorCatalog catalog, ValueSet<Trait> traits, ValueSet<Need> needs, bool night,
        Func<BehaviorDefinition, bool> available, string? previous, Rng rng)
    {
        Span<float> scores = stackalloc float[catalog.Behaviors.Count];
        float total = 0;
        for (int i = 0; i < scores.Length; i++)
        {
            var b = catalog.Behaviors[i];
            float s = b.Weight > 0 && available(b) ? Score(b, traits, needs, night) : 0;
            if (b.Id == previous) s *= 0.25f;
            total += scores[i] = s;
        }
        if (total <= 0) return catalog["idle"];
        float roll = rng.Range(0, total);
        for (int i = 0; i < scores.Length; i++)
            if (scores[i] > 0 && (roll -= scores[i]) <= 0) return catalog.Behaviors[i];
        return catalog["idle"];
    }
}
