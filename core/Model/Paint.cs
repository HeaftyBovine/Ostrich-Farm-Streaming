using System.Text.RegularExpressions;

namespace OstrichFarm.Core.Model;

/// <summary>What a reward the streamer has built changes on an ostrich. Whatever is "keep" stays as it is.</summary>
public sealed record LookPlan
{
    public const string Keep = "keep", Original = "original", Random = "random", Own = "own", Everybody = "everybody";
    /// <summary>"keep", "everybody" for the look all others have, or the id of a look.</summary>
    public string Style { get; init; } = Keep;
    /// <summary>"keep", "original", "random", the id of a palette, or "own" for the five colors below.</summary>
    public string Colors { get; init; } = Keep;
    public string Feather { get; init; } = "#4aa3d8"; public string Plume { get; init; } = "#f4efe2"; public string Neck { get; init; } = "#e2a58f"; public string Legs { get; init; } = "#d0937e"; public string Beak { get; init; } = "#e0a050";
    /// <summary>"keep", "original", "random" or "own" for the two numbers below.</summary>
    public string Shape { get; init; } = Keep;
    public float Size { get; init; } = 1; public float Height { get; init; } = 1;
    public bool Empty => Style == Keep && Colors == Keep && Shape == Keep;
}

/// <summary>Colors and sizes of ostriches, as rewards and viewers may choose them.</summary>
public static class Paint
{
    public const float Smallest = 0.70f, Largest = 1.40f, Lowest = 0.80f, Highest = 1.20f;
    private static readonly (string Name, string Feather)[] Words =
    [
        ("red", "#c23b30"), ("orange", "#dd7a2a"), ("yellow", "#e8c23a"), ("green", "#4d9a48"), ("lime", "#94c93d"), ("teal", "#2b9a94"), ("turquoise", "#3dbfb8"), ("blue", "#3b6fc4"), ("navy", "#26365f"), ("purple", "#7d4fb0"), ("violet", "#8a5cc9"), ("pink", "#e489b0"), ("magenta", "#c93a90"),
        ("brown", "#6f4a2f"), ("black", "#1f1d1e"), ("white", "#f1efe9"), ("gray", "#7b7d80"), ("grey", "#7b7d80"), ("gold", "#d3a63a"), ("silver", "#b6bcc2"),
    ];
    /// <summary>For the description of a reward and the list of what can be typed.</summary>
    public static IEnumerable<string> ColorNames => Words.Select(w => w.Name).Where(n => n != "grey");
    public static readonly string[] SizeNames = ["tiny", "small", "big", "giant", "tall", "short", "normal"];

    private static string S(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
    private static bool Back(string t) => t is "normal" or "original" or "default" or "back";

    /// <summary>The colors somebody asked for: a palette, a color word, #rrggbb, "random" or "normal". Null when nothing fits.</summary>
    public static (Appearance Look, string Name)? Colored(ProfileFactory f, OstrichProfile p, string? typed, Random dice)
    {
        string raw = (typed ?? "").Trim(), t = S(raw); if (t == "") return null; if (Back(t)) return (Colors(p.Appearance, Born(f, p)), "their first colors"); if (t is "random" or "surprise") return Chance(f, p, dice);
        if (Regex.Match(raw, "^#?([0-9a-fA-F]{6})$") is { Success: true } hex) return (Feathers(p.Appearance, "#" + hex.Groups[1].Value.ToLowerInvariant()), "#" + hex.Groups[1].Value.ToLowerInvariant());
        if (f.PaletteIds.FirstOrDefault(i => S(i) == t) is { } id) return (f.WithPalette(p.Appearance, id), id.Replace('_', ' '));
        var hits = Words.Where(w => Regex.IsMatch(raw, $@"\b{w.Name}\b", RegexOptions.IgnoreCase)).ToList(); return hits.Count == 1 ? (Feathers(p.Appearance, hits[0].Feather), hits[0].Name) : null;
    }
    /// <summary>Another palette or color than now.</summary>
    public static (Appearance Look, string Name) Chance(ProfileFactory f, OstrichProfile p, Random dice)
    {
        var all = f.PaletteIds.Where(i => i != p.Appearance.PaletteId).Select(i => (f.WithPalette(p.Appearance, i), i.Replace('_', ' '))).Concat(Words.Where(w => w.Name != "grey" && w.Feather != p.Appearance.Feather).Select(w => (Feathers(p.Appearance, w.Feather), w.Name))).ToList(); return all[dice.Next(all.Count)];
    }
    private static Appearance Born(ProfileFactory f, OstrichProfile p) => f.Create(p.ViewerId, p.DisplayName, p.FirstSeen).Appearance;
    private static Appearance Colors(Appearance a, Appearance from) => a with { PaletteId = from.PaletteId, Feather = from.Feather, Plume = from.Plume, Neck = from.Neck, Legs = from.Legs, Beak = from.Beak };
    /// <summary>One color for the body. The plumes become a light tint of it, so that they stay visible.</summary>
    private static Appearance Feathers(Appearance a, string c) => a with { PaletteId = "own", Feather = c, Plume = Mix(c, "#ffffff", 0.72f) };
    private static string Mix(string a, string b, float k) { int C(string s, int i) => Convert.ToInt32(s.Substring(1 + 2 * i, 2), 16); return "#" + string.Concat(Enumerable.Range(0, 3).Select(i => ((int)MathF.Round(C(a, i) + (C(b, i) - C(a, i)) * k)).ToString("x2"))); }

    /// <summary>A size somebody asked for in words or as a percentage, or a step: "bigger", "smaller", "taller", "shorter", "random". Null when nothing fits.</summary>
    public static (Appearance Look, string Name)? Sized(ProfileFactory f, OstrichProfile p, string? typed, Random dice)
    {
        var a = p.Appearance; string raw = (typed ?? "").Trim().ToLowerInvariant(), t = S(raw); if (t == "") return null; var born = Born(f, p); if (Back(t)) return (a with { BodyScale = born.BodyScale, HeightScale = born.HeightScale }, "their first size");
        float R(float lo, float hi) => MathF.Round(lo + (float)dice.NextDouble() * (hi - lo), 2); if (t is "random" or "surprise") return (a with { BodyScale = R(Smallest, Largest), HeightScale = R(Lowest, Highest) }, "a random size");
        if (Regex.Match(raw, @"^(\d{2,3})\s*%?$") is { Success: true } n) return (Fit(a with { BodyScale = int.Parse(n.Groups[1].Value) / 100f }), $"{MathF.Round(Math.Clamp(int.Parse(n.Groups[1].Value) / 100f, Smallest, Largest) * 100)}%");
        bool W(string words) => Regex.IsMatch(raw, $@"\b({words})\b"); var b = a; var said = new List<string>();
        if (W("bigger|larger")) { b = b with { BodyScale = b.BodyScale + 0.1f }; said.Add("bigger"); } else if (W("smaller")) { b = b with { BodyScale = b.BodyScale - 0.1f }; said.Add("smaller"); }
        else if (W("giant|huge|enormous|gigantic")) { b = b with { BodyScale = Largest }; said.Add("giant"); } else if (W("tiny|mini|smallest")) { b = b with { BodyScale = Smallest }; said.Add("tiny"); } else if (W("big|large")) { b = b with { BodyScale = 1.2f }; said.Add("big"); } else if (W("small|little")) { b = b with { BodyScale = 0.85f }; said.Add("small"); }
        if (W("taller")) { b = b with { HeightScale = b.HeightScale + 0.07f }; said.Add("taller"); } else if (W("shorter")) { b = b with { HeightScale = b.HeightScale - 0.07f }; said.Add("shorter"); } else if (W("tall")) { b = b with { HeightScale = Highest }; said.Add("tall"); } else if (W("short")) { b = b with { HeightScale = Lowest }; said.Add("short"); }
        return said.Count == 0 ? null : (Fit(b), string.Join(" and ", said));
    }
    public static Appearance Tall(Appearance a, float height) => Fit(a with { HeightScale = height });
    private static Appearance Fit(Appearance a) => a with { BodyScale = MathF.Round(Math.Clamp(a.BodyScale, Smallest, Largest), 2), HeightScale = MathF.Round(Math.Clamp(a.HeightScale, Lowest, Highest), 2) };

    /// <summary>Everything a built reward changes.</summary>
    public static Appearance Apply(ProfileFactory f, OstrichProfile p, LookPlan plan, Random dice)
    {
        var a = p.Appearance; if (plan.Style != LookPlan.Keep) a = a with { Style = plan.Style == LookPlan.Everybody ? null : plan.Style };
        a = plan.Colors switch { LookPlan.Keep => a, LookPlan.Original => Colors(a, Born(f, p)), LookPlan.Random => Colors(a, Chance(f, p, dice).Look), LookPlan.Own => a with { PaletteId = "own", Feather = plan.Feather, Plume = plan.Plume, Neck = plan.Neck, Legs = plan.Legs, Beak = plan.Beak }, var id => f.WithPalette(a, id) };
        return plan.Shape switch { LookPlan.Keep => a, LookPlan.Own => Fit(a with { BodyScale = plan.Size, HeightScale = plan.Height }), var how => Sized(f, p, how, dice)!.Value.Look is var s ? a with { BodyScale = s.BodyScale, HeightScale = s.HeightScale } : a };
    }
    public static bool IsColor(string? c) => c != null && Regex.IsMatch(c, "^#[0-9a-fA-F]{6}$");
}
