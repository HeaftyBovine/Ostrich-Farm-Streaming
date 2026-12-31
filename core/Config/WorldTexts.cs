using System.Text.Json;

namespace OstrichFarm.Core.Config;

/// <summary>A piece of writing that stands in a world.</summary>
public sealed record WorldText
{
    public string Id { get; init; } = "";
    /// <summary>The world it belongs to. Empty: all worlds.</summary>
    public string World { get; init; } = "";
    public string Text { get; init; } = "";
    public float[] Position { get; init; } = [0, 2, 0];
    public float Yaw { get; init; } public float Tilt { get; init; }
    /// <summary>Height of a capital letter in metres, roughly.</summary>
    public float Size { get; init; } = 0.4f;
    public string Color { get; init; } = "#fff6df"; public string Outline { get; init; } = "#2a211b";
    /// <summary>Colour of the board behind it. Empty: no board.</summary>
    public string Board { get; init; } = "";
    /// <summary>Empty: the font chosen for signs.</summary>
    public string Font { get; init; } = "";
    public bool Hidden { get; init; } public bool BothSides { get; init; }
}

/// <summary>The texts that ship with the worlds, plus what the streamer changed, added and hid.</summary>
public sealed class TextBook(IEnumerable<WorldText> shipped)
{
    private readonly Dictionary<string, WorldText> _shipped = shipped.ToDictionary(t => t.Id); private Dictionary<string, WorldText> _own = new();
    public event Action<string>? Changed;
    /// <summary>Remembers who listens now. The result removes everybody who came later.</summary>
    public Action Scope() { var c = Changed; return () => Changed = c; }
    public const int MaxLength = 120;

    public IEnumerable<WorldText> In(string world) => _shipped.Values.Where(t => !_own.ContainsKey(t.Id)).Concat(_own.Values).Where(t => t.World == "" || t.World == world).OrderBy(t => t.Id, StringComparer.Ordinal);
    public WorldText? Get(string? id) => id == null ? null : _own.GetValueOrDefault(id) ?? _shipped.GetValueOrDefault(id);
    public bool IsShipped(string id) => _shipped.ContainsKey(id);
    public bool IsChanged(string id) => _own.ContainsKey(id);

    public WorldText Add(string world, string text, float[] position) { var t = new WorldText { Id = "own." + Guid.NewGuid().ToString("N")[..8], World = world, Text = text, Position = position, Board = "#8a6238" }; Save(t); return t; }
    public void Save(WorldText t) { _own[t.Id] = t with { Text = t.Text.Length > MaxLength ? t.Text[..MaxLength] : t.Text, Size = Math.Clamp(t.Size, 0.05f, 5f) }; Tell(); }
    /// <summary>Removes the streamer's own text. A shipped one is hidden, so it can come back.</summary>
    public void Remove(string id) { if (IsShipped(id)) { if (Get(id) is { } t) Save(t with { Hidden = true }); } else if (_own.Remove(id)) Tell(); }
    /// <summary>Back to how a shipped text came.</summary>
    public void Restore(string id) { if (IsShipped(id) && _own.Remove(id)) Tell(); }
    private void Tell() => Changed?.Invoke(JsonSerializer.Serialize(_own.Values.ToArray(), Json.Options));
    public void Read(string json) => _own = Json.Parse<List<WorldText>>(json, "saved texts").Where(t => t.Id != "" && t.Position.Length == 3).DistinctBy(t => t.Id).ToDictionary(t => t.Id);
}
