using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Game.Systems;

/// <summary>Fonts for the stream picture: the ones that ship with the app, those installed on the computer, and files the streamer adds.</summary>
public static class Fonts
{
    /// <summary>Id and the name to show.</summary>
    public static readonly (string Id, string Name)[] Shipped = [("", "Standard"), ("fredoka", "Fredoka, round"), ("luckiest-guy", "Luckiest Guy, cartoon"), ("bangers", "Bangers, comic"), ("rye", "Rye, western"), ("creepster", "Creepster, horror"), ("orbitron", "Orbitron, sci-fi"), ("audiowide", "Audiowide, neon"), ("uncial-antiqua", "Uncial Antiqua, magic"), ("medievalsharp", "MedievalSharp, medieval"), ("pirata-one", "Pirata One, pirate"), ("black-ops-one", "Black Ops One, military"), ("special-elite", "Special Elite, typewriter"), ("press-start-2p", "Press Start 2P, pixels"), ("permanent-marker", "Permanent Marker, brush"), ("pacifico", "Pacifico, script"), ("mountains-of-christmas", "Mountains of Christmas")];
    private static readonly Dictionary<string, Font> Cache = new(); private static FontSettings _s = new(); private static string _seen = "";
    public static event Action? Changed;
    public static Action Scope() { var c = Changed; return () => Changed = c; }
    public static Font Names { get; private set; } = ThemeDB.FallbackFont; public static Font Bubbles { get; private set; } = ThemeDB.FallbackFont;
    public static string Folder => Path.Combine(OS.GetUserDataDir(), "fonts");
    public static IEnumerable<string> Files() => Directory.Exists(Folder) ? Directory.GetFiles(Folder).Select(Path.GetFileName).OfType<string>().Where(IsFont).Order() : [];
    private static bool IsFont(string f) => Path.GetExtension(f).ToLowerInvariant() is ".ttf" or ".otf" or ".woff" or ".woff2";

    public static void Use(FontSettings s) { _s = s; string now = $"{s.Names}|{s.Bubbles}|{s.Signs}"; if (now == _seen) return; _seen = now; Names = Get(s.Names); Bubbles = Get(s.Bubbles); Changed?.Invoke(); }
    /// <summary>The font for signs: the streamer's, or the one that suits the world.</summary>
    public static string SignFont(string ofWorld) => _s.Signs == "auto" ? ofWorld : _s.Signs;

    public static Font Get(string id)
    {
        if (id == "") return ThemeDB.FallbackFont; if (Cache.TryGetValue(id, out var f)) return f;
        Font? made = null;
        try
        {
            if (id.StartsWith("system:")) made = new SystemFont { FontNames = [id[7..]] };
            else if (id.StartsWith("file:")) { string path = Path.Combine(Folder, Path.GetFileName(id[5..])); if (File.Exists(path)) made = new FontFile { Data = File.ReadAllBytes(path) }; }
            else if (Shipped.Any(x => x.Id == id)) made = GD.Load<FontFile>($"res://assets/ui/fonts/{id}.woff2");
        }
        catch (IOException e) { GameLog.Warn("Fonts", $"{id} could not be read: {e.Message}"); }
        if (made == null) { GameLog.Warn("Fonts", $"The font '{id}' was not found. The standard font is used."); return Cache[id] = ThemeDB.FallbackFont; }
        // Letters a decorative font lacks, such as Cyrillic or Japanese names, come from the standard font.
        return Cache[id] = new FontVariation { BaseFont = made, Fallbacks = [ThemeDB.FallbackFont] };
    }

    /// <summary>Copies a font file into the app's own folder, so it still works when the original is moved.</summary>
    public static string? Add(string path)
    {
        if (!IsFont(path)) return null; Directory.CreateDirectory(Folder); string name = Path.GetFileName(path), to = Path.Combine(Folder, name); if (Path.GetFullPath(path) != Path.GetFullPath(to)) File.Copy(path, to, true); Cache.Remove("file:" + name); return "file:" + name;
    }
}
