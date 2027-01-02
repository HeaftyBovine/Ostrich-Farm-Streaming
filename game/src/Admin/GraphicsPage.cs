using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Game.Ostriches;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

/// <summary>How the finished picture looks, and what that costs.</summary>
public sealed partial class GraphicsPage : Page
{
    public override string Title => "Graphics"; public override string About => "Filters, quality and the look of every ostrich";
    private GraphicsSettings G => S.Settings.Current.Graphics; private PerformanceSettings Q => S.Settings.Current.Performance;
    protected override void Build() => Parts(_ => true, ("Filter", Filters), ("Picture", Picture), ("Performance", Quality));

    private void Set(Action<GraphicsSettings> edit) => S.Settings.Change(s => edit(s.Graphics));
    /// <summary>Most values are easier to read in percent.</summary>
    private void Percent(string name, double lo, double hi, Func<float> get, Action<GraphicsSettings, float> set, string? tip = null) => Slider(name, lo, hi, 1, () => Math.Round(get() * 100), v => Set(g => set(g, (float)v / 100)), "%", tip);

    private void Filters()
    {
        Section("Filter"); Tiles("filters", PictureFilter.Filters, () => G.Filter, id => Set(g => g.Filter = id)); Percent("Strength", 0, 100, () => G.FilterStrength, (g, v) => g.FilterStrength = v, "For Pixel art and Old handheld this is the size of the blocks.");
        Note("Speech bubbles stay sharp. Names on the ostriches are part of the picture, so large blocks make them hard to read. Filters also work with a transparent background.");
    }

    private void Picture()
    {
        Section("Color"); Percent("Brightness", 30, 200, () => G.Brightness, (g, v) => g.Brightness = v); Percent("Contrast", 30, 200, () => G.Contrast, (g, v) => g.Contrast = v); Percent("Color strength", 0, 200, () => G.Saturation, (g, v) => g.Saturation = v); Percent("Warmth", -100, 100, () => G.Warmth, (g, v) => g.Warmth = v, "Below zero is colder.");
        Section("Lens"); Percent("Dark corners", 0, 100, () => G.Vignette, (g, v) => g.Vignette = v); Percent("Film grain", 0, 100, () => G.Grain, (g, v) => g.Grain = v); Percent("Sharpen", 0, 100, () => G.Sharpen, (g, v) => g.Sharpen = v); Percent("Color fringes", 0, 100, () => G.Fringe, (g, v) => g.Fringe = v); Percent("Depth blur", 0, 100, () => G.DepthBlur, (g, v) => g.DepthBlur = v, "Blurs what is far behind or right in front. Whoever is on the fence is always sharp.");
        Section("Air and light"); Percent("Glow", 0, 100, () => G.Glow, (g, v) => g.Glow = v); Percent("Fog", 0, 300, () => G.Fog, (g, v) => g.Fog = v, "100% is what each world was made with."); Percent("Soft shadows", 0, 400, () => G.ShadowSoftness, (g, v) => g.ShadowSoftness = v, "100% is the normal softness."); Slider("Snow, rain and petals", 0, 200, 10, () => Q.WeatherAmount * 100, v => S.Settings.Change(s => s.Performance.WeatherAmount = (float)v / 100), "%");
        Buttons(("Back to normal", () => Set(g => { var n = new GraphicsSettings { OstrichStyle = g.OstrichStyle, Filter = g.Filter, FilterStrength = g.FilterStrength, Smoothing = g.Smoothing }; S.Settings.Current.Graphics = n; })));
        Note("Depth blur and fog have no effect while the background is transparent. Depth blur also softens names that float in front of distant scenery.");
    }

    private void Quality()
    {
        var p = S.Settings.Current;
        Section("Ready-made levels"); Buttons(("Low", () => Preset(0.67f, 1, 0, 0.3f, 180, 30, 12)), ("Balanced", () => Preset(1, 2, 1, 1, 300, 60, 30)), ("High", () => Preset(1, 3, 2, 1, 480, 60, 60)));
        Section("Quality"); Slider("Render resolution", 25, 150, 1, () => Q.RenderScale * 100, v => S.Settings.Change(s => s.Performance.RenderScale = (float)v / 100), "%"); Choice("Shadows", ["Off", "Low", "Medium", "High"], () => Q.ShadowQuality, v => S.Settings.Change(s => s.Performance.ShadowQuality = v));
        Choice("Smooth edges", ["Off", "2x", "4x", "8x"], () => Q.AntiAliasing, v => S.Settings.Change(s => s.Performance.AntiAliasing = v)); Choice("Extra smoothing", ["Off", "Fast", "Fine"], () => G.Smoothing, v => Set(g => g.Smoothing = v)); Slider("Grass", 0, 100, 1, () => Q.GrassDensity * 100, v => S.Settings.Change(s => s.Performance.GrassDensity = (float)v / 100), "%");
        Note("Extra smoothing softens what the first setting misses, such as thin lines and pixels inside a surface. It rests while the background is transparent.");
        Section("Animation"); Slider("Full animation within", 0, 100, 1, () => p.Performance.FullAnimationDistance, v => S.Settings.Change(s => s.Performance.FullAnimationDistance = (float)v), " m", "Ostriches further away are animated at a third of the frame rate.");
        Section("Simulation"); Slider("Decisions per minute", 10, 1800, 10, () => p.Performance.AiUpdatesPerMinute, v => S.Settings.Change(s => s.Performance.AiUpdatesPerMinute = (float)v), "", "How often each ostrich thinks about what to do. Lower saves work but makes them slower to react."); Slider("Path searches per frame", 1, 32, 1, () => p.Performance.PathRequestsPerFrame, v => S.Settings.Change(s => s.Performance.PathRequestsPerFrame = (int)v));
        Section("Measured"); Value("Frame rate", () => $"{Engine.GetFramesPerSecond():0} fps"); Value("Main thread per frame", () => $"{Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:0.0} ms"); Value("Simulation", () => $"{App.SimulationMs:0.00} ms"); Value("Animation", () => $"{S.Flock.SyncMs:0.00} ms");
        Value("Draw calls", () => $"{RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)}"); Value("Graphics memory", () => $"{RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / 1048576.0:0} MB"); Value("Paths waiting", () => $"{S.Simulation.PathQueueLength}"); Value("Triangles drawn", () => $"{RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame):n0}"); Value("Memory", () => $"{OS.GetStaticMemoryUsage() / 1048576.0 + GC.GetTotalMemory(false) / 1048576.0:0} MB"); Value("Graphics adapter", () => RenderingServer.GetVideoAdapterName()); Buttons(("Load, loading times and recording", () => Panel.OpenPage("Developer tools").OpenPart(DeveloperPage.TimingPart)));
    }

    private void Preset(float scale, int shadow, int aa, float grass, float ai, int fps, float anim) => S.Settings.Change(s =>
    {
        var q = s.Performance; (q.RenderScale, q.ShadowQuality, q.AntiAliasing, q.GrassDensity, q.AiUpdatesPerMinute, q.FullAnimationDistance) = (scale, shadow, aa, grass, ai, anim); s.Broadcast.FrameRate = fps;
    });
}
