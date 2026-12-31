using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Godot;
using OstrichFarm.Game.Admin;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// Puts the control window away into the notification area while the farm keeps running. There are three ways back: the icon,
/// its menu, and starting Ostrich Farm again, so that a lost icon never leaves a program running that nobody can reach.
/// </summary>
public sealed partial class TrayIcon : Node
{
    private StatusIndicator? _icon; private SettingsService _settings = null!; private static EventWaitHandle? _call;
    public bool Hidden { get; private set; }
    /// <summary>Elsewhere the window is minimised instead.</summary>
    public static bool Supported => OperatingSystem.IsWindows();

    /// <summary>True if Ostrich Farm already runs with this database. That one then shows its window.</summary>
    public static bool AlreadyRunning(string database)
    {
        if (!OperatingSystem.IsWindows()) return false;
        try { _call = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OstrichFarm-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(database.ToLowerInvariant())))[..16], out bool first); if (first) return false; _call.Set(); return true; }
        catch (Exception e) when (e is UnauthorizedAccessException or System.IO.IOException or WaitHandleCannotBeOpenedException) { GameLog.Warn("Window", e.Message); return false; }
    }

    public void Setup(SettingsService settings, Action quit)
    {
        _settings = settings; Name = "Tray"; settings.Changed += Apply; _quit = quit; Apply();
        if (_call is { } c) new Thread(() => { try { while (c.WaitOne()) CallDeferred(MethodName.Restore); } catch (ObjectDisposedException) { } }) { IsBackground = true, Name = "Second start" }.Start();
    }
    private Action _quit = () => { };

    private void Apply()
    {
        bool want = Supported && (_settings.Current.Layout.CloseToTray || Hidden); if (want == (_icon != null)) return; if (!want) { _icon!.QueueFree(); _icon = null; return; }
        const string bird = "M8 21l1-5M13 21l-1-5M5 12c0 3 3 5 6 5s6-2 6-5c0-2-2-3-3-3V5c0-1.5-1-2-2-2s-2 .8-2 2v5c-3-1-5 0-5 2zM10 4.5H7.5";
        _icon = new StatusIndicator { Tooltip = "Ostrich Farm", Icon = Icons.Svg($"<rect width='24' height='24' rx='5' fill='#f0b44c'/><path d='{bird}' fill='none' stroke='#15191a' stroke-width='2' stroke-linecap='round' stroke-linejoin='round'/>", 24, 24, 32 / 24f) };
        var menu = new PopupMenu { Name = "Menu" }; menu.AddItem("Open Ostrich Farm", 0); menu.AddItem("Quit", 1); menu.IdPressed += id => { if (id == 0) Restore(); else _quit(); }; _icon.AddChild(menu); _icon.Pressed += (_, _) => Restore(); AddChild(_icon); _icon.Menu = new NodePath("Menu");
    }

    /// <summary>Returns false if the window has to stay.</summary>
    public bool Hide()
    {
        var w = GetWindow(); w.Mode = Window.ModeEnum.Minimized; if (Supported) { Hidden = true; Apply(); ShowWindow(Handle, 0); } GameLog.Info("Window", "The control window was put away. The farm keeps running."); return true;
    }

    public void Restore()
    {
        if (Supported) { ShowWindow(Handle, 5); ShowWindow(Handle, 9); SetForegroundWindow(Handle); } else if (GetWindow().Mode == Window.ModeEnum.Minimized) GetWindow().Mode = Window.ModeEnum.Windowed;
        Hidden = false; Apply();
    }

    private IntPtr Handle => (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle, GetWindow().GetWindowId());
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int how);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
}
