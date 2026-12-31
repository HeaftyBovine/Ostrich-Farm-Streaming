using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Godot;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// Shortcuts that move the camera to a preset. On Windows they also work while a game is in front: the app asks
/// whether exactly the chosen keys are down, a few dozen times per second. It sees and stores no other typing.
/// </summary>
public sealed partial class CameraHotkeys : Node
{
    private SettingsService _settings = null!; private CameraRig _camera = null!; private readonly HashSet<string> _down = new();
    /// <summary>Set while a shortcut is being recorded, so that it does not fire at the same time.</summary>
    public bool Paused { get; set; }
    public void Setup(SettingsService settings, CameraRig camera) { (_settings, _camera) = (settings, camera); Name = "CameraHotkeys"; }

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    private static bool Held(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private bool Global(Hotkey k) => OperatingSystem.IsWindows() && _settings.Current.Hotkeys.Everywhere && Hotkey.VirtualKey(k.Key) != 0;

    /// <summary>Written the way shortcuts are stored, for example "Ctrl+Alt+1".</summary>
    public static Hotkey? Read(InputEventKey e) { var key = e.KeyLabel != Key.None ? e.KeyLabel : e.Keycode; return Hotkey.Parse(new Hotkey(e.CtrlPressed, e.AltPressed, e.ShiftPressed, OS.GetKeycodeString(key & (Key)KeyModifierMask.CodeMask)).ToString()); }

    public override void _Input(InputEvent e) { if (e is InputEventKey k && Handle(k)) GetViewport().SetInputAsHandled(); }

    /// <summary>While one of the app's own windows is in front.</summary>
    public bool Handle(InputEventKey k)
    {
        if (Paused || k is not { Pressed: true, Echo: false } || Read(k) is not { } pressed || Global(pressed)) return false;
        // A plain letter must not fire while somebody is typing.
        if (pressed.Plain && GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return false;
        foreach (var (preset, text) in _settings.Current.Hotkeys.Cameras) if (Hotkey.Parse(text) == pressed) { Go(preset); return true; }
        return false;
    }

    /// <summary>Windows, whichever program is in front.</summary>
    public override void _Process(double delta)
    {
        if (!OperatingSystem.IsWindows()) return;
        foreach (var (preset, text) in _settings.Current.Hotkeys.Cameras)
        {
            // The lowest bit reports a short tap between two frames.
            if (Hotkey.Parse(text) is not { } k || !Global(k)) continue; bool down = (GetAsyncKeyState(Hotkey.VirtualKey(k.Key)) & 0x8001) != 0 && Held(0x11) == k.Ctrl && Held(0x12) == k.Alt && Held(0x10) == k.Shift;
            if (down && k.Plain && GetWindow().HasFocus() && GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) down = false;
            if (!down) _down.Remove(preset); else if (_down.Add(preset) && !Paused) Go(preset);
        }
    }
    public void Go(string preset) { if (_camera.Presets().Where(p => p.Preset.Name == preset).Select(p => p.Preset).FirstOrDefault() is { } p) _camera.Apply(p, true); }
}
