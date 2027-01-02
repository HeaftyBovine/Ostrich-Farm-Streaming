namespace OstrichFarm.Core.Model;

public enum CosmeticSlot { Hat, Glasses, Neck, Back }

public sealed record UnlockedItem(DateTimeOffset At, string Source);

/// <summary>What a viewer has unlocked and what the ostrich is wearing: at most one item per slot. Always starts empty.</summary>
public sealed class Wardrobe
{
    private readonly Dictionary<string, UnlockedItem> _unlocked = new();
    private readonly Dictionary<CosmeticSlot, string> _worn = new();

    public IReadOnlyDictionary<string, UnlockedItem> Unlocked => _unlocked;
    public IReadOnlyDictionary<CosmeticSlot, string> Worn => _worn;
    private readonly Dictionary<CosmeticSlot, string> _lent = new();
    /// <summary>What is seen: the own things, and over them whatever is only lent. That is never saved.</summary>
    public IReadOnlyDictionary<CosmeticSlot, string> Shown { get { if (_lent.Count == 0) return _worn; var all = new Dictionary<CosmeticSlot, string>(_worn); foreach (var (s, i) in _lent) all[s] = i; return all; } }
    /// <summary>Worn without being owned, until something else is put on or taken off in this place.</summary>
    public void Lend(CosmeticSlot slot, string itemId) { if (_lent.GetValueOrDefault(slot) == itemId) return; _lent[slot] = itemId; Version++; }
    /// <summary>Increases with every change, so views and storage can tell when to update.</summary>
    public int Version { get; private set; }
    public int SavedVersion { get; set; }

    public bool Owns(string itemId) => _unlocked.ContainsKey(itemId);
    public string? In(CosmeticSlot slot) => _worn.GetValueOrDefault(slot);

    public bool Unlock(string itemId, string source, DateTimeOffset at) { if (!_unlocked.TryAdd(itemId, new(at, source))) return false; Version++; return true; }

    /// <summary>Only unlocked items can be worn.</summary>
    public bool Wear(CosmeticSlot slot, string itemId) { if (!Owns(itemId)) return false; if (_lent.Remove(slot)) Version++; if (In(slot) != itemId) { _worn[slot] = itemId; Version++; } return true; }
    public bool TakeOff(CosmeticSlot slot) { bool lent = _lent.Remove(slot); if (!_worn.Remove(slot) && !lent) return false; Version++; return true; }
    public void Revoke(string itemId) { if (!_unlocked.Remove(itemId)) return; foreach (var s in _worn.Where(p => p.Value == itemId).Select(p => p.Key).ToList()) _worn.Remove(s); Version++; }
}
