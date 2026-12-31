using System.Text;
using System.Text.RegularExpressions;

namespace OstrichFarm.Core.Alerts;

public enum Offset { Normal, Super, Sub }
/// <summary>How letters look where they differ from the rest of the text. Null or empty: like the rest.</summary>
public sealed record LetterStyle(bool? Bold = null, bool Italic = false, bool Underline = false, Offset Script = Offset.Normal, float Size = 0, string Font = "", string Color = "") { public static readonly LetterStyle Plain = new(); }
/// <summary>Letters in a row that look the same.</summary>
public sealed record TextRun(string Text, LetterStyle Style);

/// <summary>
/// Text with formatting, one style per letter. It is saved with marks such as [b]bold[/b]. Only what the streamer wrote is ever read
/// this way: words from chat are put in afterwards, as plain letters, so nobody can format anything from outside.
/// </summary>
public sealed class RichText
{
    public const int Limit = 500;
    private readonly List<LetterStyle> _styles; private readonly StringBuilder _text;
    public string Plain => _text.ToString();
    public int Length => _text.Length;
    private RichText(string text, List<LetterStyle> styles) { _text = new(text); _styles = styles; }
    public RichText Clone() => new(Plain, [.. _styles]);
    public LetterStyle StyleAt(int i) => _styles.Count == 0 ? LetterStyle.Plain : _styles[Math.Clamp(i, 0, _styles.Count - 1)];

    // ---- Marks -------------------------------------------------------------------------------------

    private static readonly Regex Mark = new(@"\G\[(?:(/)(b|i|u|sup|sub|size|font|color)|(b)(=0)?|(i|u|sup|sub)|(size)=(\d{1,3})|(font)=([^\[\]\r\n]{1,120})|(color)=(#[0-9a-fA-F]{6}))\]", RegexOptions.CultureInvariant);

    public static RichText Parse(string marked)
    {
        var text = new StringBuilder(); var styles = new List<LetterStyle>(); var open = new List<(string Name, LetterStyle Before)>(); var now = LetterStyle.Plain;
        for (int i = 0; i < marked.Length;)
        {
            if (marked[i] == '\r') { i++; continue; }
            if (marked[i] == '[')
            {
                if (i + 1 < marked.Length && marked[i + 1] == '[') { text.Append('['); styles.Add(now); i += 2; continue; }
                var m = Mark.Match(marked, i);
                if (m.Success)
                {
                    i += m.Length; string G(int n) => m.Groups[n].Value;
                    if (G(1) != "") { int at = open.FindLastIndex(o => o.Name == G(2)); if (at >= 0) { now = open[at].Before; open.RemoveRange(at, open.Count - at); } continue; }
                    string name = G(3) + G(5) + G(6) + G(8) + G(10); open.Add((name, now));
                    now = name switch { "b" => now with { Bold = G(4) == "" }, "i" => now with { Italic = true }, "u" => now with { Underline = true }, "sup" => now with { Script = Offset.Super }, "sub" => now with { Script = Offset.Sub }, "size" => now with { Size = Math.Clamp(int.Parse(G(7)), 8, 400) }, "font" => now with { Font = G(9) == "standard" ? "standard" : G(9) }, _ => now with { Color = G(11).ToLowerInvariant() } };
                    continue;
                }
            }
            text.Append(marked[i++]); styles.Add(now);
        }
        return new(text.ToString(), styles);
    }

    /// <summary>The text with marks, as it is saved. Reading it again gives the same.</summary>
    public string ToMarks()
    {
        var b = new StringBuilder(); foreach (var r in Runs())
        {
            var s = r.Style; var close = ""; void Tag(string name, string value = "") { b.Append('[').Append(name).Append(value).Append(']'); close = $"[/{name}]" + close; }
            if (s.Bold is { } bold) Tag("b", bold ? "" : "=0"); if (s.Italic) Tag("i"); if (s.Underline) Tag("u"); if (s.Script != Offset.Normal) Tag(s.Script == Offset.Super ? "sup" : "sub"); if (s.Size > 0) Tag("size", $"={(int)s.Size}"); if (s.Font != "") Tag("font", "=" + s.Font); if (s.Color != "") Tag("color", "=" + s.Color);
            // A bracket that would be read as a mark is doubled.
            for (int i = 0; i < r.Text.Length; i++) { b.Append(r.Text[i]); if (r.Text[i] == '[' && (i + 1 < r.Text.Length && r.Text[i + 1] == '[' || Mark.IsMatch(r.Text, i) || i + 1 == r.Text.Length)) b.Append('['); }
            b.Append(close);
        }
        return b.ToString();
    }

    public IReadOnlyList<TextRun> Runs()
    {
        var l = new List<TextRun>(); for (int i = 0, from = 0; i < Length; i++) if (i + 1 == Length || _styles[i + 1] != _styles[from]) { l.Add(new(_text.ToString(from, i + 1 - from), _styles[from])); from = i + 1; }
        return l;
    }

    // ---- Changes -----------------------------------------------------------------------------------

    public void Remove(int from, int count) { from = Math.Clamp(from, 0, Length); count = Math.Clamp(count, 0, Length - from); _text.Remove(from, count); _styles.RemoveRange(from, count); }
    /// <summary>Returns how many letters fitted.</summary>
    public int Insert(int at, string text, LetterStyle style)
    {
        text = text.Replace("\r", ""); at = Math.Clamp(at, 0, Length); int room = Math.Max(0, Limit - Length); if (text.Length > room) { text = text[..room]; if (text.Length > 0 && char.IsHighSurrogate(text[^1])) text = text[..^1]; }
        _text.Insert(at, text); _styles.InsertRange(at, Enumerable.Repeat(style, text.Length)); return text.Length;
    }
    public void Change(int from, int count, Func<LetterStyle, LetterStyle> f) { for (int i = Math.Max(0, from); i < Math.Min(Length, from + count); i++) _styles[i] = f(_styles[i]); }

    /// <summary>
    /// Puts the words in. A line with a word that has no value is left out. The word takes the look of the first letter of its
    /// placeholder. It is never read again, whatever it contains.
    /// </summary>
    public RichText Fill(Func<string, string?> word)
    {
        var o = new RichText("", []); int start = 0; bool first = true; string all = Plain;
        while (start <= all.Length)
        {
            int end = all.IndexOf('\n', start); if (end < 0) end = all.Length; string line = all[start..end]; var made = new RichText("", []); int at = 0; bool gap = false;
            void Copy(int to) { for (; at < to; at++) { made._text.Append(line[at]); made._styles.Add(_styles[start + at]); } }
            foreach (Match m in Regex.Matches(line, @"\{(\w+)\}")) { if (word(m.Groups[1].Value.ToLowerInvariant()) is not { } v) continue; Copy(m.Index); if (v == "") gap = true; made._text.Append(v); made._styles.AddRange(Enumerable.Repeat(_styles[start + m.Index], v.Length)); at = m.Index + m.Length; }
            Copy(line.Length);
            if (!gap) { if (!first) { o._text.Append('\n'); o._styles.Add(o.StyleAt(o.Length)); } first = false; o._text.Append(made._text); o._styles.AddRange(made._styles); }
            start = end + 1;
        }
        int a = 0, z = o.Length; while (a < z && o._text[a] == '\n') a++; while (z > a && o._text[z - 1] == '\n') z--; o.Remove(z, o.Length - z); o.Remove(0, a); return o;
    }
}
