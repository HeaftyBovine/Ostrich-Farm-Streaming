using System;
using Godot;
using OstrichFarm.Core.App;

namespace OstrichFarm.Game.Systems;

/// <summary>What this copy of the app is, and where its own files are.</summary>
public static class Release
{
    public static string Version => ProjectSettings.GetSetting("application/config/version").AsString();
    public static ReleaseInfo Info { get; private set; } = new();
    public static void Load(string json) => Info = ReleaseInfo.Load(json);
    /// <summary>True in the finished OstrichFarm.exe, false when started from the source folder.</summary>
    public static bool Exported => OS.HasFeature("template");
    /// <summary>Set by the installer, which also knows how to replace an older version.</summary>
    public static bool Installed => Exported && OperatingSystem.IsWindows() && System.IO.File.Exists(System.IO.Path.Combine(Beside, "Uninstall.exe"));
    private static string Beside => System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? ".";
    private static readonly string Web = OS.HasFeature("template") ? System.IO.Path.Combine(Beside, "web") : "";
    /// <summary>
    /// The path of a file that a browser reads, such as a page, a sound or a font. The finished app has them in the folder "web" beside the
    /// .exe, because Godot packs its own versions of sounds and fonts. Usable on any thread.
    /// </summary>
    public static string Shared(string name) => Web != "" ? System.IO.Path.Combine(Web, name) : System.IO.Path.Combine(Source, name.Replace("sounds/", "assets/sounds/").Replace("fonts/", "assets/ui/fonts/").Replace("body.woff2", "assets/ui/body.woff2"));
    private static readonly string Source = ProjectSettings.GlobalizePath("res://");

    /// <summary>Opens a page of the project in the browser.</summary>
    public static void Browse(string url) { if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https") OS.ShellOpen(u.AbsoluteUri); }
}
