using System.Collections.Generic;
using Godot;

namespace OstrichFarm.Game.Admin;

/// <summary>The icons of the control window, drawn as strokes on a 24 x 24 grid.</summary>
public static class Icons
{
    private static readonly Dictionary<string, string> Shapes = new()
    {
        ["home"] = "M4 11 12 4l8 7v9h-5v-6H9v6H4z", ["bird"] = "M8 21l1-5M13 21l-1-5M5 12c0 3 3 5 6 5s6-2 6-5c0-2-2-3-3-3V5c0-1.500-1-2-2-2s-2 .8-2 2v5c-3-1-5 0-5 2zM10 4.500H7.500",
        ["globe"] = "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM3 12h18M12 3c-5 5-5 13 0 18M12 3c5 5 5 13 0 18", ["gift"] = "M4 11h16v9H4zM3 7h18v4H3zM12 7v13M12 7c-5 0-5-4-3-4s3 4 3 4c0 0 1-4 3-4s2 4-3 4",
        ["megaphone"] = "M4 10v5h3l9 4V6l-9 4zM8 15l1 5h3l-1-4M19 9c1.500 2 1.500 5 0 7", ["camera"] = "M3 7h12v11H3zM15 11l6-3v9l-6-3z", ["sun"] = "M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8zM12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M5 19l2-2M17 7l2-2",
        ["screen"] = "M3 5h18v12H3zM8 21h8M12 17v4", ["gauge"] = "M4 18a9 9 0 1 1 16 0M12 14l4-5", ["disk"] = "M5 4h11l3 3v13H5zM8 4v5h7V4M8 20v-6h8v6", ["wrench"] = "M14 6a4 4 0 0 1 5-1l-3 3 1 2 2 1 3-3a4 4 0 0 1-6 5l-8 8-3-3 8-8a4 4 0 0 1 1-4z",
        ["filter"] = "M4 5h16l-6 7v6l-4 2v-8z", ["pencil"] = "M4 20l1-5L16 4l4 4L9 19zM14 6l4 4", ["text"] = "M5 7V4h14v3M12 4v16M9 20h6", ["car"] = "M4 17v-5l3-6h10l3 6v5zM4 12h16M7 17v2M17 17v2M7 14.500h1M16 14.500h1", ["chat"] = "M4 5h16v11h-9l-4 4v-4H4zM9 9v3M14 9v3",
        ["down"] = "M6 9l6 6 6-6", ["right"] = "M9 6l6 6-6 6", ["search"] = "M10 4a6 6 0 1 0 0 12a6 6 0 1 0 0-12zM15 15l5 5", ["close"] = "M6 6l12 12M18 6 6 18", ["people"] = "M9 5a3 3 0 1 0 0 6a3 3 0 1 0 0-6zM3 20c0-4 2-6 6-6s6 2 6 6M16 5c3 0 3 6 0 6M17 14c3 0 4 3 4 6",
        ["palette"] = "M12 3a9 9 0 1 0 0 18c2 0 2-1.500 1.500-2.500S14 16 16 16h2a3 3 0 0 0 3-3c0-6-4-10-9-10zM8 9v.1M12 7v.1M16 9v.1M7 13v.1",
        ["bell"] = "M6 16V11a6 6 0 0 1 12 0v5l2 2H4zM10 21h4M12 5V3",
        ["folder"] = "M3 6h6l2 3h10v10H3z", ["grip"] = "M9 6v.1M15 6v.1M9 12v.1M15 12v.1M9 18v.1M15 18v.1", ["back"] = "M10 6l-6 6 6 6M4 12h16", ["plug"] = "M9 3v5M15 3v5M6 8h12v3a6 6 0 0 1-12 0zM12 17v4",
        ["heart"] = "M12 20C2 13 4 5 8.500 5 11 5 12 8 12 8s1-3 3.500-3C20 5 22 13 12 20z", ["star"] = "M12 4l2.500 5.500 6 .5-4.500 4 1.500 6-5.500-3.200L6.500 20 8 14 3.500 10l6-.5z", ["bits"] = "M12 3l6 9-6 9-6-9zM6 12h12", ["door"] = "M6 21V4h12v17M4 21h16M14 12v1", ["ufo"] = "M3 12c0-2 4-3 9-3s9 1 9 3-4 3-9 3-9-1-9-3zM8 9c0-6 8-6 8 0M8 17l-2 4M16 17l2 4M12 17v4",
        ["eye"] = "M2 12c5-8 15-8 20 0-5 8-15 8-20 0zM12 9a3 3 0 1 0 0 6a3 3 0 1 0 0-6z",
        ["play"] = "M7 5l12 7-12 7z",
        ["layout"] = "M4 5h16v14H4zM4 14h16M11 14v5",
        ["left"] = "M4 6h16M4 11h10M4 16h16M4 21h10", ["center"] = "M4 6h16M7 11h10M4 16h16M7 21h10", ["rightalign"] = "M4 6h16M10 11h10M4 16h16M10 21h10", ["trash"] = "M5 7h14M9 7V4h6v3M7 7l1 14h8l1-14M10 11v6M14 11v6", ["refresh"] = "M20 11a8 8 0 1 0-2 6M20 5v6h-6", ["bed"] = "M3 6v12M3 14h18v4M21 14v-2a3 3 0 0 0-3-3H9v5M6 10v.1", ["clock"] = "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM12 7v5l4 2", ["plus"] = "M12 5v14M5 12h14", ["stop"] = "M6 6h12v12H6z",
    };
    private static readonly Dictionary<(string, int), Texture2D> Cache = new();

    /// <summary>For places where the theme cannot colour an icon.</summary>
    public static Texture2D Get(string name, int size, Color c) => Svg($"<path d='{Shapes[name]}' fill='none' stroke='#{c.ToHtml(false)}' stroke-width='1.9' stroke-linecap='round' stroke-linejoin='round'/>", 24, 24, size / 24f);
    public static Texture2D Get(string name, int size = 18) => Cache.TryGetValue((name, size), out var t) ? t
        : Cache[(name, size)] = Svg($"<path d='{Shapes[name]}' fill='none' stroke='#fff' stroke-width='1.9' stroke-linecap='round' stroke-linejoin='round'/>", 24, 24, size / 24f);

    public static Texture2D Svg(string body, int w, int h, float scale = 1)
    {
        var img = new Image(); img.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' width='{w}' height='{h}' viewBox='0 0 {w} {h}'>{body}</svg>", scale); return ImageTexture.CreateFromImage(img);
    }
}
