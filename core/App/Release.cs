using System.Text;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Core.App;

/// <summary>A version such as 1.2.0 or 1.0.0-rc.1, compared the way semver.org describes.</summary>
public sealed record AppVersion(int Major, int Minor, int Patch, string Pre = "") : IComparable<AppVersion>
{
    public static AppVersion? Parse(string? text)
    {
        text = (text ?? "").Trim(); if (text.StartsWith('v') || text.StartsWith('V')) text = text[1..]; int plus = text.IndexOf('+'); if (plus >= 0) text = text[..plus]; int dash = text.IndexOf('-'); string pre = dash < 0 ? "" : text[(dash + 1)..]; var n = (dash < 0 ? text : text[..dash]).Split('.');
        if (dash >= 0 && (pre == "" || pre.Length > 40 || !pre.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-')) || n.Length != 3) return null; var v = new int[3]; for (int i = 0; i < 3; i++) if (n[i].Length is 0 or > 6 || !n[i].All(char.IsAsciiDigit)) return null; else v[i] = int.Parse(n[i]); return new(v[0], v[1], v[2], pre);
    }
    public int CompareTo(AppVersion? o)
    {
        if (o == null) return 1; int c = (Major, Minor, Patch).CompareTo((o.Major, o.Minor, o.Patch)); if (c != 0 || Pre == o.Pre) return c; if (Pre == "") return 1; if (o.Pre == "") return -1; var a = Pre.Split('.'); var b = o.Pre.Split('.');
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++) { bool x = int.TryParse(a[i], out int m), y = int.TryParse(b[i], out int n); c = x && y ? m.CompareTo(n) : x ? -1 : y ? 1 : string.CompareOrdinal(a[i], b[i]); if (c != 0) return c; } return a.Length.CompareTo(b.Length);
    }
    public override string ToString() => $"{Major}.{Minor}.{Patch}" + (Pre == "" ? "" : "-" + Pre);
}

/// <summary>Where this app comes from: release.json. Either part may be empty; the app then says so instead of offering something that cannot work.</summary>
public sealed record ReleaseInfo
{
    /// <summary>OWNER/NAME on GitHub.</summary>
    public string Repository { get; init; } = "";
    /// <summary>Link of a Google form or similar. Best is its pre-filled link with the word MESSAGE, and DETAILS if it has a field for them, and Problem as the type.</summary>
    public string FeedbackForm { get; init; } = "";
    /// <summary>True if the form can be filled in through its link. Otherwise the text is copied and has to be pasted.</summary>
    public bool Fills => FeedbackForm.Contains("MESSAGE");
    public string Page => Repository == "" ? "" : $"https://github.com/{Repository}";
    public static ReleaseInfo Load(string json)
    {
        var r = Json.Parse<ReleaseInfo>(json, "release.json"); var p = r.Repository.Split('/'); if (r.Repository != "" && (p.Length != 2 || p.Any(x => x == "" || x is "." or ".." || !x.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')))) throw new ConfigException("release.json: 'repository' must look like owner/name");
        if (r.FeedbackForm != "" && (!Uri.TryCreate(r.FeedbackForm, UriKind.Absolute, out var u) || u.Scheme != "https"))  throw new ConfigException("release.json: 'feedbackForm' must be an https link"); return r;
    }
}

/// <summary>A report or suggestion for the developer. Nothing is sent by the app: it opens a filled-in form, and the person presses Submit.</summary>
public static class Feedback
{
    /// <summary>Windows does not open much longer links.</summary>
    public const int LongestLink = 2000;
    public static string Text(bool problem, string message, string details) => (problem ? "Problem" : "Suggestion") + "\n\n" + message.Trim() + (details == "" ? "" : "\n\n" + details.Trim()) + "\n";

    /// <summary>The link, and whether everything fitted into it. Details give way first, then the end of the message.</summary>
    public static (string Url, bool Complete) Link(string form, bool problem, string message, string details)
    {
        message = message.Trim(); details = details.Trim();
        // A form without a field of its own for them gets the details below the message.
        if (!form.Contains("DETAILS") && details != "") { message += "\n\n" + details; details = ""; }
        if (!problem) form = form.Replace("=Problem", "=Suggestion"); string Make(string m, string d) => form.Replace("MESSAGE", "\u0001").Replace("DETAILS", "\u0002").Replace("\u0001", Uri.EscapeDataString(m)).Replace("\u0002", Uri.EscapeDataString(d));
        string all = Make(message, details); if (all.Length <= LongestLink) return (all, true); string d = Cut(details, x => Make(message, x).Length <= LongestLink); if (Make(message, d).Length <= LongestLink) return (Make(message, d), false); return (Make(Cut(message, x => Make(x, "").Length <= LongestLink), ""), false);
    }
    private static string Cut(string s, Func<string, bool> fits)
    {
        int lo = 0, hi = s.Length; string At(int n) => n >= s.Length ? s : (n > 0 && char.IsHighSurrogate(s[n - 1]) ? s[..(n - 1)] : s[..n]).TrimEnd() + "..."; while (lo < hi) { int mid = (lo + hi + 1) / 2; if (fits(At(mid))) lo = mid; else hi = mid - 1; } return lo == 0 ? "" : At(lo);
    }
}

/// <summary>The update log as headings and points, so it can be drawn without a web view.</summary>
public sealed record LogVersion(string Title, IReadOnlyList<(string Group, string Text)> Points)
{
    public static List<LogVersion> Read(string markdown)
    {
        var l = new List<LogVersion>(); string group = ""; List<(string, string)>? now = null;
        foreach (var raw in markdown.Split('\n')) { var line = raw.Trim(); if (line.StartsWith("## ")) { l.Add(new(line[3..], now = [])); group = ""; } else if (now == null || line == "") continue; else if (line.StartsWith("### ")) group = line[4..]; else if (line.StartsWith("- ")) now.Add((group, line[2..].Replace("**", ""))); else if (now.Count > 0 && raw.StartsWith("  ")) now[^1] = (now[^1].Item1, now[^1].Item2 + " " + line.Replace("**", "")); else now.Add((group, line.Replace("**", ""))); } return l;
    }
}
