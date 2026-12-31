using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using OstrichFarm.Core.Simulation;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// Knows the names of the running programs and which one is in front. It only reads the process list, like Task Manager:
/// it never opens, reads or changes another program, so games with anti-cheat see nothing unusual.
/// </summary>
public sealed class ProgramWatcher
{
    private double _in; private Task<(HashSet<string>, string?)>? _task;
    public IReadOnlySet<string> Running { get; private set; } = new HashSet<string>();
    public string? Foreground { get; private set; }
    /// <summary>For the acceptance test: replaces the real process list.</summary>
    public (string[] Running, string? Foreground)? Pretend { get; set; }

    public void Tick(double dt, bool wanted)
    {
        if (Pretend is { } p) { Running = p.Running.ToHashSet(); Foreground = p.Foreground; return; }
        if (_task is { IsCompleted: true } t) { _task = null; if (t.IsCompletedSuccessfully) (Running, Foreground) = t.Result; else GameLog.Warn("Worlds", $"The list of programs could not be read: {t.Exception?.InnerException?.Message}"); }
        if (!wanted) return;
        if ((_in -= dt) > 0 || _task != null) return;
        _in = 1.5; _task = Task.Run(Read);
    }

    private static (HashSet<string>, string?) Read()
    {
        var names = new HashSet<string>(); int front = 0; string? foreground = null;
        if (OperatingSystem.IsWindows()) GetWindowThreadProcessId(GetForegroundWindow(), out front);
        foreach (var p in Process.GetProcesses()) using (p) { string n = Name(p); if (n == "") continue; names.Add(n); if (p.Id == front) foreground = n; }
        return (names, foreground);
    }
    private static string Name(Process p) { try { return WorldSelector.Normalize(p.ProcessName); } catch (InvalidOperationException) { return ""; } } // it has just ended

    /// <summary>Where a running program is. Only asked when the streamer clicks its folder button. Null if Windows keeps it to itself.</summary>
    public static string? PathOf(string program)
    {
        foreach (var p in Process.GetProcesses()) using (p) try { if (Name(p) == WorldSelector.Normalize(program)) return p.MainModule?.FileName; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        return null;
    }

    /// <summary>Programs to choose from: those with a window on Windows, everything elsewhere.</summary>
    public static List<string> Candidates()
    {
        var all = Process.GetProcesses(); HashSet<int>? shown = null;
        if (OperatingSystem.IsWindows())
        {
            shown = new(); EnumWindows((w, _) => { var title = new StringBuilder(8); if (IsWindowVisible(w) && GetWindowText(w, title, 8) > 0) { GetWindowThreadProcessId(w, out int id); shown.Add(id); } return true; }, 0);
        }
        int self = System.Environment.ProcessId; var list = all.Where(p => p.Id != self && (shown == null || shown.Contains(p.Id))).Select(Name).Where(n => n != "" && n is not ("explorer" or "applicationframehost" or "textinputhost" or "shellexperiencehost" or "searchhost")).Distinct().Order().ToList();
        foreach (var p in all) p.Dispose(); return list;
    }

    private delegate bool WindowCallback(nint window, nint data);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int processId);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int max);
}
