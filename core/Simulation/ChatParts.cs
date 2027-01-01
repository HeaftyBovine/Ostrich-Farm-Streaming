using System.Text.RegularExpressions;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Simulation;

/// <summary>A piece of a chat message as Twitch cuts it up: plain text, an emote, or a mention of somebody.</summary>
public sealed record ChatPart(string Text) { public string Emote { get; init; } = ""; public string UserId { get; init; } = ""; public string Login { get; init; } = ""; }

/// <summary>A message that is safe to draw. Each character from U+E000 on stands for one of the emotes.</summary>
public sealed record Said(string Text, IReadOnlyList<ChatPart> Emotes)
{
    public const char First = '\uE000'; public static readonly Said Nothing = new("", []);
    /// <summary>The emote a character stands for, or null for an ordinary one.</summary>
    public ChatPart? At(char c) => c >= First && c - First < Emotes.Count ? Emotes[c - First] : null;
    /// <summary>With the names of the emotes instead of pictures.</summary>
    public string Plain => Emotes.Count == 0 ? Text : string.Concat(Text.Select(c => At(c)?.Text ?? c.ToString()));

    public static Said From(IReadOnlyList<ChatPart>? parts, string? text, int max, string blocked, bool pictures)
    {
        if (!pictures || parts == null || parts.All(p => p.Emote == "")) return new(SpeechText.Clean(text, max, blocked), []);
        var emotes = new List<ChatPart>(); var b = new System.Text.StringBuilder();
        // Viewers cannot smuggle in such a character themselves: theirs are taken out first.
        foreach (var p in parts) if (p.Emote != "" && IsId(p.Emote) && emotes.Count < 200) { b.Append((char)(First + emotes.Count)); emotes.Add(p with { Text = SpeechText.Clean(p.Text, 40, blocked) }); } else b.Append(Regex.Replace(p.Text, "[\uE000-\uF8FF]", ""));
        return new(SpeechText.Clean(b.ToString(), max, blocked, emotes.Count), emotes);
    }
    /// <summary>Becomes part of a web address, so nothing but letters, digits and underscores.</summary>
    public static bool IsId(string id) => Regex.IsMatch(id, "^[A-Za-z0-9_]{1,100}$");
}

public static class Mentions
{
    /// <summary>Everybody a message is addressed to, by Twitch's own marking or, without it, by the @ in the text.</summary>
    public static List<ChatPart> In(ViewerChatted e)
    {
        if (e.Parts is { } p) return p.Where(x => x.UserId != "" || x.Login != "").DistinctBy(x => x.UserId + x.Login).ToList();
        return Regex.Matches(e.Text, @"(?<![\w@])@(\w{2,25})").Select(m => m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).Select(n => new ChatPart("@" + n) { Login = n }).ToList();
    }
    public static bool Of(ViewerChatted e, string login) => login != "" && In(e).Any(m => m.Login.Equals(login, StringComparison.OrdinalIgnoreCase));
}
