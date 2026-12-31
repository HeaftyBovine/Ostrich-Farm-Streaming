using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Godot;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// The events page in a window of its own. Videos from the web need a browser, so the window belongs to the one every
/// Windows has (Edge), started without bars and with separate data, so it neither shows nor touches the streamer's own browsing.
/// </summary>
public sealed class EventsWindow(Func<string> address, Action<string> log)
{
    public const string Title = "Ostrich Farm Overlays"; private Process? _browser;
    public bool Running { get { try { return _browser is { HasExited: false }; } catch (InvalidOperationException) { return false; } } }

    private static string? Browser()
    {
        if (!OperatingSystem.IsWindows()) return new[] { "/usr/bin/google-chrome", "/usr/bin/chromium", "/usr/bin/microsoft-edge" }.FirstOrDefault(File.Exists);
        var roots = new[] { "ProgramFiles(x86)", "ProgramFiles", "LocalAppData" }.Select(System.Environment.GetEnvironmentVariable).Where(r => !string.IsNullOrEmpty(r)).ToList();
        return new[] { @"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe", @"BraveSoftware\Brave-Browser\Application\brave.exe" }.SelectMany(p => roots.Select(r => Path.Combine(r!, p))).FirstOrDefault(File.Exists);
    }

    /// <summary>Returns what went wrong, or null.</summary>
    public string? Open(int width, int height)
    {
        if (Running) return null; if (Browser() is not { } exe) { OS.ShellOpen(address()); return "Neither Edge nor Chrome was found, so the page was opened in your normal browser."; }
        var start = new ProcessStartInfo(exe) { UseShellExecute = false }; double k = Math.Min(1, Math.Min(1280.0 / width, 720.0 / height));
        foreach (var a in new List<string>
        {
            "--app=" + address(), "--user-data-dir=" + Path.Combine(OS.GetUserDataDir(), "events-window"), $"--window-size={(int)(width * k) + 16},{(int)(height * k) + 39}", "--no-first-run", "--no-default-browser-check", "--disable-sync", "--disable-extensions",
            // Sound without a click, and full speed while the window is behind the game.
            "--autoplay-policy=no-user-gesture-required", "--disable-background-timer-throttling", "--disable-renderer-backgrounding", "--disable-backgrounding-occluded-windows", "--disable-features=CalculateNativeWinOcclusion,Translate,MediaRouter",
        }.Concat((OS.GetEnvironment("OSTRICH_BROWSER_ARGS") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))) start.ArgumentList.Add(a);
        try { _browser = Process.Start(start); return null; } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { log(e.Message); return "The overlay window could not be opened."; }
    }
    public void Close() { try { if (Running) _browser!.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException or AggregateException) { log(e.Message); } _browser = null; }
}
