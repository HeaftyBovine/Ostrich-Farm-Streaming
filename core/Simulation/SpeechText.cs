using System.Globalization;
using System.Text;

namespace OstrichFarm.Core.Simulation;

/// <summary>Makes viewer text safe to show on stream. The result is always plain text on normal lines.</summary>
public static class SpeechText
{
    /// <summary>In front of the streamer's own words: the word list applies as well.</summary>
    public const char WithList = '\u0001';
    /// <summary>The words from the file. Replaced as a whole when the file changes.</summary>
    public static WordList List { get => _list; set => _list = value; } private static volatile WordList _list = WordList.Empty;
    public static string Clean(string? text, int maxLength, string blockedWords, int placeholders = 0)
    {
        if (string.IsNullOrWhiteSpace(text) || maxLength <= 0) return "";
        var b = new StringBuilder(); int marks = 0; bool space = false;
        foreach (var r in text.EnumerateRunes())
        {
            var c = Rune.GetUnicodeCategory(r);
            if (Rune.IsWhiteSpace(r) || c == UnicodeCategory.Control) { space = b.Length > 0; marks = 0; continue; }
            if (r.Value >= Said.First && r.Value < Said.First + placeholders) { if (space) { b.Append(' '); space = false; } marks = 0; b.Append(r.ToString()); continue; }
            // Invisible and direction-changing characters. The joiner is kept because emoji need it.
            if (c is UnicodeCategory.Format or UnicodeCategory.PrivateUse or UnicodeCategory.Surrogate && r.Value != 0x200D) continue;
            // Stacked accents ("zalgo") would climb out of the bubble.
            if (c is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark) { if (++marks > 2) continue; } else marks = 0;
            if (space) { b.Append(' '); space = false; }
            b.Append(r.ToString());
        }
        string s = b.ToString();
        if (blockedWords.StartsWith(WithList)) { blockedWords = blockedWords[1..]; s = List.Cover(s); }
        foreach (var w in blockedWords.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            s = s.Replace(w, new string('*', w.Length), StringComparison.OrdinalIgnoreCase);
        var info = new StringInfo(s);
        return info.LengthInTextElements <= maxLength ? s : info.SubstringByTextElements(0, maxLength).TrimEnd() + "\u2026";
    }
}
