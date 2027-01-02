using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Events;
using OstrichFarm.Game.World;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// The farm as browser sources: the normal picture at /farm, and the bottom overlay with a world of its own at /bottom, so both can be used
/// at the same time. Nothing is drawn or packed for a source that nobody watches.
/// </summary>
public sealed partial class FarmSources : Node
{
    /// <summary>OBS may reload a source when the scene changes. The ostriches should not run off and back for that.</summary>
    private const double Grace = 10;
    private SettingsService _settings = null!; private BroadcastOutput _output = null!; private AlertHost _host = null!; private World.OverlayFarm _low = null!;
    private double _last, _sinceDraw, _seen;
    /// <summary>The bottom overlay, finished. Only up to date while it is wanted.</summary>
    public SubViewport Picture => _low.Picture;
    public FrameStream Farm { get; private set; } = null!; public FrameStream Bottom { get; private set; } = null!;
    public bool Watched(string view) => _host.Server?.Watching(view).Length > 0;
    /// <summary>For the preview on the settings page and for tests: draws the bottom overlay although no browser asks for it.</summary>
    public bool KeepDrawing { get; set; } public bool Preview { get; set; }
    /// <summary>Drawing continues while every window is minimised or hidden.</summary>
    public bool DrawingHidden { get; private set; }

    public void Setup(SettingsService settings, BroadcastOutput output, AlertHost host, World.OverlayFarm low)
    {
        (_settings, _output, _host, _low) = (settings, output, host, low); Name = "FarmSources"; AddChild(Farm = new FrameStream(AlertServer.Farm, output.Picture)); AddChild(Bottom = new FrameStream(AlertServer.Bottom, Picture)); StayAwake();
    }

    public override void _Process(double delta)
    {
        double now = Time.GetTicksMsec() / 1000.0; var server = _host.Server; if (KeepDrawing || Preview || Watched(AlertServer.Bottom) || _output.ShowsOverlay) _last = now; _low.Running = _last > 0 && now - _last < Grace;
        var o = _settings.Current.Sources; Farm.Tick(delta, server, o, _settings.Current.SeeThrough); Bottom.Tick(delta, server, o, true);
        // The farm itself rests while nobody looks. A source that OBS reloads finds it running.
        if (!_settings.Current.Layout.HidePreview || _output.IsOpen && !_output.ShowsOverlay || Farm.Busy) _seen = now; _output.Drawing = now - _seen < Grace / 5;
        // Godot stops drawing when no window can be seen. A browser source still needs its pictures, and the talking ostrich its face.
        _sinceDraw += delta; bool wanted = Farm.Busy || Bottom.Busy || _host.Head.Running && _host.Server?.Screens.Count > 0; DrawingHidden = wanted && !AnyWindowDraws();
        if (DrawingHidden && _sinceDraw >= 0.85 / o.FrameRate) { RenderingServer.ForceDraw(false, _sinceDraw); _sinceDraw = 0; }
    }
    private static bool AnyWindowDraws() { if (DisplayServer.GetName() == "headless") return true; foreach (int w in DisplayServer.GetWindowList()) if (DisplayServer.WindowCanDraw(w)) return true; return false; }

    // ---- Windows slows programs down whose windows cannot be seen ----------------------------------

    [StructLayout(LayoutKind.Sequential)] private struct PowerThrottling { public uint Version, ControlMask, StateMask; }
    [DllImport("kernel32.dll")] private static extern bool SetProcessInformation(IntPtr process, int kind, ref PowerThrottling info, int size);
    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
    private static void StayAwake()
    {
        if (!OperatingSystem.IsWindows()) return;
        // Full speed (1) and exact timers (4), also in the background. Older versions of Windows do not know the second one.
        try { foreach (uint mask in new uint[] { 5, 1 }) { var p = new PowerThrottling { Version = 1, ControlMask = mask, StateMask = 0 }; if (SetProcessInformation(GetCurrentProcess(), 4, ref p, Marshal.SizeOf<PowerThrottling>())) return; } } catch (EntryPointNotFoundException) { }
    }
}

/// <summary>Turns one picture into a stream of photos for browsers. Reading back and packing happen beside the game, never in its way.</summary>
public sealed partial class FrameStream : Node
{
    private readonly string _view; private readonly SubViewport _source; private readonly SubViewport _pack; private readonly ShaderMaterial _look; private readonly ColorRect _rect;
    private double _due, _second; private int _step, _seq, _sent, _count; private int _working; private Rid _texture; private int _off, _w, _h; private volatile int _bytes; private long _micros;
    /// <summary>A browser is waiting for pictures.</summary>
    public bool Busy { get; private set; }
    /// <summary>What was measured during the last second.</summary>
    public int FramesPerSecond { get; private set; } public double PackMs => Interlocked.Read(ref _micros) / 1000.0; public double MegabitsPerSecond => _bytes * 8.0 * FramesPerSecond / 1e6;

    public FrameStream(string view, SubViewport source)
    {
        _view = view; _source = source; Name = "Stream_" + view; _look = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/pack.gdshader") }; _look.SetShaderParameter("picture", source.GetTexture());
        _pack = new SubViewport { Disable3D = true, HandleInputLocally = false, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Size = new Vector2I(64, 64) }; _rect = new ColorRect { Material = _look }; _rect.SetAnchorsPreset(Control.LayoutPreset.FullRect); _pack.AddChild(_rect); AddChild(_pack);
    }

    public void Tick(double delta, AlertServer? server, Core.Config.SourceSettings o, bool seeThrough)
    {
        Busy = server?.Watching(_view).Length > 0; if ((_second += delta) >= 1) { FramesPerSecond = (int)Math.Round(_count / _second); _count = 0; _second = 0; }
        if (server == null || !Busy) { _step = 0; _due = 0; return; }
        _due += delta; double each = 1.0 / o.FrameRate; int quality = o.Quality;
        // The step after drawing: fetch the picture without waiting for the graphics card.
        if (_step == 1) { _step = 0; Fetch(server, quality); }
        // A quarter frame early is close enough, otherwise 30 of 60 would sometimes become 20.
        if (_due < each - Math.Min(delta, each) * 0.25 || Volatile.Read(ref _working) >= 3 || !server.Ready(_view)) return; _due = Math.Min(_due - each, each);
        int w = Math.Max(16, (int)Math.Round(_source.Size.X * o.Scale)), h = Math.Max(16, (int)Math.Round(_source.Size.Y * o.Scale)), off = seeThrough ? (h + 15) / 16 * 16 : 0, all = off + h; var size = new Vector2I(w, all);
        if (_pack.Size != size) _pack.Size = size; (_w, _h, _off) = (w, h, off); _look.SetShaderParameter("rows", new Vector4(h, off, all, 0)); _pack.RenderTargetUpdateMode = SubViewport.UpdateMode.Once; _step = 1;
    }

    private void Fetch(AlertServer server, int quality)
    {
        if (DisplayServer.GetName() == "headless") return; int w = _w, h = _h, off = _off, all = _pack.Size.Y, seq = ++_seq; _count++; Interlocked.Increment(ref _working);
        if (RenderingServer.GetRenderingDevice() is { } rd)
        {
            var t = RenderingServer.TextureGetRdTexture(_pack.GetTexture().GetRid());
            if (t.IsValid && rd.TextureGetDataAsync(t, 0, Callable.From<byte[]>(b => Pack(server, () => b.Length == w * all * 4 ? Image.CreateFromData(w, all, false, Image.Format.Rgba8, b) : null, w, h, off, seq, quality))) == Error.Ok) return;
        }
        var img = _pack.GetTexture().GetImage(); Pack(server, () => img, w, h, off, seq, quality);
    }

    private void Pack(AlertServer server, Func<Image?> get, int w, int h, int off, int seq, int quality) => Task.Run(() =>
    {
        try
        {
            long from = System.Diagnostics.Stopwatch.GetTimestamp(); using var img = get(); if (img == null) return; img.Convert(Image.Format.Rgb8); var jpg = img.SaveJpgToBuffer(quality / 100f); if (jpg.Length == 0) return;
            var data = new byte[8 + jpg.Length]; foreach (var (at, v) in new[] { (0, w), (2, h), (4, off), (6, seq & 0xffff) }) { data[at] = (byte)v; data[at + 1] = (byte)(v >> 8); } jpg.CopyTo(data, 8);
            Interlocked.Exchange(ref _micros, (long)System.Diagnostics.Stopwatch.GetElapsedTime(from).TotalMicroseconds); _bytes = data.Length;
            // A picture that was overtaken by a newer one is of no use.
            lock (_look) { if (seq <= _sent) return; _sent = seq; } server.SendFrame(_view, data);
        }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException) { }
        finally { Interlocked.Decrement(ref _working); }
    });
}
