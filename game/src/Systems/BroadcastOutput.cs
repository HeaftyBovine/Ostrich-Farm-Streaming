using System;
using Godot;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// The scene is rendered once into Stage. The broadcast window and the control window both display that
/// texture, so the live preview costs no second render and resizing a window never changes the output.
/// </summary>
public sealed partial class BroadcastOutput : Node
{
    /// <summary>OBS finds the window by this title. It must never change at runtime.</summary>
    public const string WindowTitle = "Ostrich Farm Broadcast";

    private SettingsService _settings = null!;
    private Window _window = null!;
    private ColorRect _backdrop = null!; private TextureRect _view = null!;
    /// <summary>The bottom overlay, for a window that shows it instead of the farm.</summary>
    public SubViewport? Overlay { get => _overlay; set { _overlay = value; Apply(); } } private SubViewport? _overlay;
    public bool ShowsOverlay => _overlay != null && _window.Visible && _settings.Current.Overlay.Active;

    public SubViewport Stage { get; } = new() { Name = "Stage", RenderTargetUpdateMode = SubViewport.UpdateMode.Always, PositionalShadowAtlasSize = 0, HandleInputLocally = false, MeshLodThreshold = 1.5f };
    /// <summary>The finished image: Stage after the filter, with speech bubbles and transitions on top. Everything that shows or records the output uses this one.</summary>
    public SubViewport Picture { get; } = new() { Name = "Picture", RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Disable3D = true, HandleInputLocally = false, TransparentBg = true };
    /// <summary>The picture already has its colours multiplied by its transparency, so it must be drawn accordingly or soft edges turn dark.</summary>
    public static readonly CanvasItemMaterial SeeThroughView = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };
    public bool IsOpen => _window.Visible;
    /// <summary>Off while nobody looks: no preview, no window and no browser source. Everything goes on, only the picture is not made.</summary>
    public bool Drawing { get => _drawing; set { if (value == _drawing) return; _drawing = value; Stage.RenderTargetUpdateMode = Picture.RenderTargetUpdateMode = value ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled; } }
    private bool _drawing = true;
    public Vector2I WindowSize => _window.Size;
    public event Action? VisibilityChanged;

    public void Setup(SettingsService settings)
    {
        _settings = settings; Name = "BroadcastOutput";
        // Inside Picture, so that it is always drawn first and nothing lags a frame behind.
        AddChild(Picture); Picture.AddChild(Stage);
        var b = settings.Current.Broadcast;
        _window = new Window
        {
            Name = "BroadcastWindow", Title = WindowTitle, Size = new Vector2I(Math.Min(b.Width, 1280), Math.Min(b.Height, 720)),
            MinSize = new Vector2I(320, 180), Visible = false, Transparent = true, InitialPosition = Window.WindowInitialPosition.CenterMainWindowScreen,
        };
        AddChild(_window);
        _backdrop = new ColorRect { Color = Colors.Black }; _backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect); _window.AddChild(_backdrop);
        var view = _view = new TextureRect { Texture = Picture.GetTexture(), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Material = SeeThroughView };
        view.SetAnchorsPreset(Control.LayoutPreset.FullRect); _window.AddChild(view);
        _window.CloseRequested += Close;
        _window.WindowInput += OnInput;
        settings.Changed += Apply;
        Apply();
        if (b.OpensNow && !Args.Has("smoke-test")) Open();
    }

    public void Open()
    {
        _window.Show(); Apply();
        if (DisplayServer.GetName() != "headless") DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled, _window.GetWindowId());
        VisibilityChanged?.Invoke();
    }
    public void Close() { _window.Hide(); VisibilityChanged?.Invoke(); }

    /// <summary>Makes one window pixel equal one rendered pixel, the sharpest result for OBS.</summary>
    public void MatchWindowToOutput() { var c = _settings.Current; _window.Size = c.Overlay.Active ? new Vector2I(c.Sources.BottomWidth, c.Sources.BottomHeight) : new Vector2I(c.Broadcast.Width, c.Broadcast.Height); }

    /// <summary>Keys pressed while the broadcast window is in front.</summary>
    public event Action<InputEventKey>? KeyInput;
    private void OnInput(InputEvent e)
    {
        if (e is InputEventKey k) KeyInput?.Invoke(k);
        // The only control in this window: a way out of fullscreen.
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && _settings.Current.Broadcast.Fullscreen) _settings.Change(s => s.Broadcast.Fullscreen = false);
    }

    private void Apply()
    {
        var b = _settings.Current.Broadcast; var p = _settings.Current.Performance;
        var size = new Vector2I(b.Width, b.Height);
        if (Stage.Size != size) Stage.Size = Picture.Size = size;
        Stage.Scaling3DScale = p.RenderScale;
        Stage.Msaa3D = p.AntiAliasing switch { 0 => Viewport.Msaa.Disabled, 1 => Viewport.Msaa.Msaa2X, 2 => Viewport.Msaa.Msaa4X, _ => Viewport.Msaa.Msaa8X };
        bool see = _settings.Current.SeeThrough;
        bool low = _overlay != null && _settings.Current.Overlay.Active; _view.Texture = (low ? _overlay! : Picture).GetTexture(); Stage.TransparentBg = see; see |= low; _backdrop.Visible = !see || b.KeyColor != ""; _backdrop.Color = see && b.KeyColor != "" ? new Color(b.KeyColor) : Colors.Black;
        // Smoothing works on finished colours only and would leave a rim around everything in a transparent picture.
        Stage.ScreenSpaceAA = _settings.Current.SeeThrough ? Viewport.ScreenSpaceAAEnum.Disabled : _settings.Current.Graphics.Smoothing switch { 1 => Viewport.ScreenSpaceAAEnum.Fxaa, 2 => Viewport.ScreenSpaceAAEnum.Smaa, _ => Viewport.ScreenSpaceAAEnum.Disabled };
        Engine.MaxFps = b.FrameRate;
        var mode = b.Fullscreen ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;
        // A window the streamer has minimised stays that way. Restoring it would also take the keyboard from the game.
        if (_window.Mode != mode && _window.Mode != Window.ModeEnum.Minimized) _window.Mode = mode;
        if (_window.Borderless != b.Borderless) _window.Borderless = b.Borderless;
    }
}
