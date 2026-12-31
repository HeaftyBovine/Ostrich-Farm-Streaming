namespace OstrichFarm.Core.Config;

/// <summary>A key with optional modifiers, written as "Ctrl+Alt+Shift+F5".</summary>
public sealed record Hotkey(bool Ctrl, bool Alt, bool Shift, string Key)
{
    public static readonly string[] ModifierKeys = ["Ctrl", "Control", "Alt", "Shift", "Meta", "Windows", "CapsLock", "NumLock"];

    public static Hotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        // "Ctrl++" means the plus key.
        var parts = text.EndsWith("++") ? [.. text[..^2].Split('+'), "+"] : text.Split('+'); string key = parts[^1].Trim(); bool c = false, a = false, s = false;
        foreach (var p in parts[..^1]) switch (p.Trim().ToLowerInvariant()) { case "ctrl": c = true; break; case "alt": a = true; break; case "shift": s = true; break; default: return null; }
        return key == "" || ModifierKeys.Contains(key, StringComparer.OrdinalIgnoreCase) ? null : new Hotkey(c, a, s, key);
    }
    public bool Plain => !Ctrl && !Alt && !Shift;
    public override string ToString() => (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + Key;

    /// <summary>Windows virtual key code, or 0 when the key can only be used inside the app.</summary>
    public static int VirtualKey(string key)
    {
        if (key.Length == 1 && char.ToUpperInvariant(key[0]) is var ch && ch is >= 'A' and <= 'Z' or >= '0' and <= '9') return char.ToUpperInvariant(key[0]);
        if (key.Length is 2 or 3 && key[0] == 'F' && int.TryParse(key[1..], out int f) && f is >= 1 and <= 24) return 0x6F + f;
        if (key.StartsWith("Kp ") && key.Length == 4 && char.IsAsciiDigit(key[3])) return 0x60 + key[3] - '0';
        return key switch
        {
            "Space" => 0x20, "Enter" => 0x0D, "Tab" => 0x09, "Backspace" => 0x08, "Escape" => 0x1B, "Insert" => 0x2D, "Delete" => 0x2E, "Home" => 0x24, "End" => 0x23, "PageUp" => 0x21, "PageDown" => 0x22, "Left" => 0x25, "Up" => 0x26, "Right" => 0x27, "Down" => 0x28,
            "Kp Multiply" => 0x6A, "Kp Add" => 0x6B, "Kp Subtract" => 0x6D, "Kp Period" => 0x6E, "Kp Divide" => 0x6F, "Pause" => 0x13, "ScrollLock" => 0x91, _ => 0,
        };
    }
}
