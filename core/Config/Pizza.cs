namespace OstrichFarm.Core.Config;

/// <summary>A pizza standing in a world as a sign. Its toppings are chosen by the streamer.</summary>
public sealed record PizzaConfig
{
    public string Id { get; init; } = ""; public string Name { get; init; } = "";
    /// <summary>In the world, or relative to the moving part if <see cref="Turning"/>.</summary>
    public float[] Position { get; init; } = [0, 0, 0]; public float Yaw { get; init; } public float Radius { get; init; } = 1;
    /// <summary>A slice standing on its tip: Radius is its height, Width its width. Otherwise the pizza is round.</summary>
    public float Width { get; init; }
    /// <summary>Adds crust, sauce and cheese. Off if the model already has them.</summary>
    public bool Base { get; init; } public bool BothSides { get; init; } public bool Turning { get; init; }
    /// <summary>Share of the height across the middle that stays free for writing.</summary>
    public float Free { get; init; }
    /// <summary>Length of a stick below it, 0 for none.</summary>
    public float Stick { get; init; }
}
public readonly record struct PizzaSpot(float X, float Y, float Turn, int Topping);

public static class Pizza
{
    public static readonly (string Id, string Name)[] Toppings = [("pineapple", "Pineapple"), ("ham", "Ham"), ("pepperoni", "Pepperoni"), ("mushroom", "Mushrooms"), ("olive", "Black olives"), ("onion", "Red onion"), ("pepper", "Green pepper"), ("bacon", "Bacon"), ("tomato", "Tomato"), ("basil", "Basil")];
    public static readonly string[] Standard = ["pineapple", "ham"];
    public static bool Known(string id) => Toppings.Any(t => t.Id == id);

    /// <summary>Where toppings lie. Always the same for the same choice, in units of the pizza's own size.</summary>
    public static List<PizzaSpot> Spots(PizzaConfig p, int kinds, float amount)
    {
        var l = new List<PizzaSpot>(); if (kinds < 1 || amount <= 0) return l; int n = (int)MathF.Round((p.Width > 0 ? 12 : 34) * amount), used = 0;
        for (int i = 0; i < n; i++)
        {
            float a = i * 2.39996f, x, y;
            if (p.Width > 0) { float v = 0.30f + 0.58f * MathF.Sqrt((i + 0.5f) / n); x = (i * 0.618034f % 1 - 0.5f) * 0.72f * v; y = v; }
            else { float r = 0.78f * MathF.Sqrt((i + 0.6f) / n); (x, y) = (MathF.Cos(a) * r, MathF.Sin(a) * r); if (MathF.Abs(y) < p.Free) continue; }
            l.Add(new(x, y, a * 1.7f, used++ % kinds));
        }
        return l;
    }
}

/// <summary>The streamer's choice. A sign that is not listed has the standard toppings; an empty list is a plain cheese pizza.</summary>
public sealed class PizzaSettings
{
    public Dictionary<string, List<string>> Signs { get; set; } = new(); public float Amount { get; set; } = 1;
    public IReadOnlyList<string> Of(string sign) => Signs.TryGetValue(sign, out var l) ? l : Pizza.Standard;
    public void Set(string sign, string topping, bool on)
    {
        var l = Of(sign).ToList(); if (on && !l.Contains(topping)) l.Add(topping); else if (!on) l.Remove(topping); Signs[sign] = l;
    }
    public void Normalize() { Signs ??= new(); foreach (var k in Signs.Keys.ToList()) Signs[k] = (Signs[k] ?? []).Where(Pizza.Known).Distinct().ToList(); Amount = float.IsFinite(Amount) ? Math.Clamp(Amount, 0.2f, 2) : 1; }
}
