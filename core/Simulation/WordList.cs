using System.Text;
using System.Text.RegularExpressions;

namespace OstrichFarm.Core.Simulation;

/// <summary>The words of a text file, one per line, ready to be looked for in chat. Made once per version of the file and safe to use from any thread.</summary>
public sealed class WordList
{
    public static readonly WordList Empty = new("");
    private readonly Regex? _all; public int Count { get; }
    // What people write instead of a letter.
    private static readonly Dictionary<char, string> Alike = new() { ['a'] = "a4@", ['b'] = "b8", ['e'] = "e3", ['g'] = "g69", ['i'] = "i1!|l", ['l'] = "l1|i", ['o'] = "o0", ['s'] = "s5$z", ['t'] = "t7+", ['u'] = "uv", ['z'] = "z2s" };

    public WordList(string file)
    {
        var words = file.Split('\n').Select(l => l.Trim().ToLowerInvariant()).Where(l => l.Length is > 0 and <= 60 && l[0] != '#').Distinct().Take(3000).Select(One).Where(x => x != "").ToList(); Count = words.Count; if (Count == 0) return;
        // No backtracking: the time it takes depends on the length of the message only, whatever somebody writes.
        _all = new Regex($@"(?:^|[^\p{{L}}\p{{Nd}}])(?<w>{string.Join('|', words)})(?:$|[^\p{{L}}\p{{Nd}}])", RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);
    }

    private static string One(string line)
    {
        bool open = line.EndsWith('*'); line = line.TrimEnd('*').Trim(); var b = new StringBuilder(); int letters = 0;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i]; if (c == ' ') { b.Append(@"[\s._\-*]*"); continue; } int run = 1; while (i + 1 < line.Length && line[i + 1] == c) { run++; i++; }
            // More of the same letter is found too, fewer are not: with one letter less it may be a country.
            if (letters++ > 0 && b[^1] != '*') b.Append(@"[._\-*]{0,2}"); b.Append('[').Append(Regex.Escape(Alike.GetValueOrDefault(c, c.ToString())).Replace("]", @"\]").Replace("-", @"\-")).Append(run == 1 ? "]+" : $"]{{{run},}}");
        }
        return letters < 2 ? "" : b + (open ? @"\p{L}*" : "(?:e?s)?");
    }

    /// <summary>The text with a star for every letter of what was found.</summary>
    public string Cover(string text)
    {
        if (_all == null || text == "") return text; StringBuilder? b = null;
        // Two in a row share the space between them, so it is looked at until nothing is left.
        for (int from = 0; from <= text.Length && _all.Match(b?.ToString() ?? text, from) is { Success: true } m;) { var w = m.Groups["w"]; b ??= new StringBuilder(text); for (int i = w.Index; i < w.Index + w.Length; i++) if (!char.IsWhiteSpace(b[i])) b[i] = '*'; from = w.Index + w.Length; }
        return b?.ToString() ?? text;
    }
}
