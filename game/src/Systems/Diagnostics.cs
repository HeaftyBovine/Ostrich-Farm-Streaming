using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Godot;

namespace OstrichFarm.Game.Systems;

/// <summary>One change of world. Work is what the computer needed; Total also contains the transition the streamer chose.</summary>
public sealed record WorldLoad(DateTime At, string World, double FilesMs, double BuildMs, double FirstFramesMs, double TotalMs) { public double WorkMs => FilesMs + BuildMs + FirstFramesMs; }

/// <summary>What one second cost. Cpu is the share of the whole processor, as Task Manager shows it.</summary>
public readonly record struct PerfSample(double Seconds, double Fps, double FrameMs, double WorstMs, double Cpu, double RamMb, double ManagedMb, double EngineMb, double GraphicsMb, double GpuMs, double DrawMs, double SimulationMs, double AnimationMs, int DrawCalls, int Ostriches, int Collections, string World);

/// <summary>Measures the start, every change of world and the running costs, and writes them to a file on request.</summary>
public sealed partial class Diagnostics : Node
{
    public const int Keep = 600;
    private Services _s = null!; private Func<double> _simulation = () => 0; private readonly List<PerfSample> _samples = new(); private readonly List<WorldLoad> _worlds = new();
    private double _second, _worst, _writeIn; private int _frames, _collections, _ready; private TimeSpan _cpu; private long _at; private bool _measuring, _off; private StreamWriter? _file; private ulong _watched; private int _firstFrame;
    public IReadOnlyList<PerfSample> Samples => _samples; public IReadOnlyList<WorldLoad> Worlds => _worlds; public event Action? WorldsChanged;

    // ---- Start -------------------------------------------------------------------------------------

    private static readonly List<(string Name, double Ms)> Steps = new(); private static double _lastStep;
    public static IReadOnlyList<(string Name, double Ms)> Startup => Steps;
    /// <summary>From opening the farm until everything is usable. 0 until then.</summary>
    public static double ReadyMs { get; private set; }
    private static double SinceStart() { using var p = Process.GetCurrentProcess(); return Math.Max(0, (DateTime.Now - p.StartTime).TotalMilliseconds); }
    private static int _before; private static double _opened;
    /// <summary>Until the welcome screen could be used.</summary>
    public static double WelcomeMs => _before > 0 ? Steps.Take(_before).Sum(s => s.Ms) : 0;
    /// <summary>The streamer opens the farm. Whatever was measured for an earlier farm is dropped.</summary>
    public static void Begin() { if (_before == 0) _before = Steps.Count; Steps.RemoveRange(_before, Steps.Count - _before); ReadyMs = 0; _opened = _lastStep = SinceStart(); }
    /// <summary>Ends a part of the start and names it.</summary>
    public static void Step(string name) { double now = SinceStart(); Steps.Add((name, now - _lastStep)); _lastStep = now; }

    public void Setup(Services s, Func<double> simulation) { (_s, _simulation) = (s, simulation); Name = "Diagnostics"; _cpu = System.Environment.CpuUsage.TotalTime; _at = Stopwatch.GetTimestamp(); s.Worlds.Loaded += Add; _firstFrame = Engine.GetFramesDrawn(); ProcessPriority = 100; }

    private void Add(WorldLoad l)
    {
        _worlds.Add(l); if (_worlds.Count > 100) _worlds.RemoveAt(0); GameLog.Info("Timing", $"{l.World} ready after {l.WorkMs:0} ms of work (files {l.FilesMs:0}, building {l.BuildMs:0}, first pictures {l.FirstFramesMs:0}), {l.TotalMs / 1000:0.0} s with its transition.");
        Write("world", _samples.Count > 0 ? _samples[^1] : default, l); WorldsChanged?.Invoke();
    }

    // ---- Every second ------------------------------------------------------------------------------

    /// <summary>Called by the page while it is open. Measuring the graphics card costs a little, so it rests otherwise.</summary>
    public void Watch() => _watched = Time.GetTicksMsec();

    public override void _Process(double delta)
    {
        if (_ready < 2)
        {
            // The first picture is on screen when the second frame begins.
            if (_ready == 0 && Engine.GetFramesDrawn() > _firstFrame + 1) { Step("First picture"); _ready = 1; }
            if ((_ready == 1 || DisplayServer.GetName() == "headless") && _s.Scene.Navigation.IsReady) { Step("Walking area"); ReadyMs = _lastStep - _opened; _ready = 2; GameLog.Info("Timing", $"Ready {ReadyMs / 1000:0.0} s after opening the farm: {string.Join(", ", Steps.Skip(_before).Select(x => $"{x.Name.ToLowerInvariant()} {x.Ms:0} ms"))}."); }
        }
        bool on = _s.Settings.Current.Performance.Measure; if (!on && _file != null) Close();
        bool measure = on && (_file != null || Time.GetTicksMsec() - _watched < 3000 && _watched > 0); if (measure != _measuring) { _measuring = measure; RenderingServer.ViewportSetMeasureRenderTime(_s.Output.Stage.GetViewportRid(), measure); }
        if (!on) { if (_samples.Count > 0) _samples.Clear(); _off = true; return; }
        // The first second after a pause would count everything that was missed.
        if (_off) { _off = false; _second = _worst = 0; _frames = 0; _cpu = System.Environment.CpuUsage.TotalTime; _at = Stopwatch.GetTimestamp(); _collections = GC.CollectionCount(0); }
        _frames++; _worst = Math.Max(_worst, delta * 1000); if ((_second += delta) < 1) return;
        double wall = Stopwatch.GetElapsedTime(_at).TotalSeconds; _at = Stopwatch.GetTimestamp(); var cpu = System.Environment.CpuUsage.TotalTime; int gc = GC.CollectionCount(0); const double mb = 1048576.0; var stage = _s.Output.Stage.GetViewportRid();
        var x = new PerfSample(Time.GetTicksMsec() / 1000.0, _frames / _second, _second / _frames * 1000, _worst, wall > 0 ? Math.Clamp((cpu - _cpu).TotalSeconds / wall / System.Environment.ProcessorCount * 100, 0, 100) : 0, System.Environment.WorkingSet / mb, GC.GetTotalMemory(false) / mb, OS.GetStaticMemoryUsage() / mb, RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / mb,
            _measuring ? RenderingServer.ViewportGetMeasuredRenderTimeGpu(stage) : 0, _measuring ? RenderingServer.ViewportGetMeasuredRenderTimeCpu(stage) : 0, _simulation(), _s.Flock.SyncMs, (int)RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame), _s.Simulation.Flock.Count, gc - _collections, _s.Worlds.Current.Id);
        double passed = _second; _cpu = cpu; _collections = gc; _second = 0; _worst = 0; _frames = 0; _samples.Add(x); if (_samples.Count > Keep) _samples.RemoveAt(0);
        if (_file != null && (_writeIn -= passed) <= 0.01) { _writeIn = Every; Write("sample", x, null); }
    }

    // ---- File --------------------------------------------------------------------------------------

    public static string Folder => ProjectSettings.GlobalizePath("user://logs");
    public int Every { get; set; } = 5; public bool Recording => _file != null; public string? File { get; private set; } public string Problem { get; private set; } = "";
    public void Record(bool on)
    {
        if (on == Recording || on && !_s.Settings.Current.Performance.Measure) return; Problem = ""; if (!on) { Close(); return; }
        try
        {
            Directory.CreateDirectory(Folder); File = Path.Combine(Folder, $"measurements-{DateTime.Now:yyyyMMdd-HHmmss}.csv"); _file = new StreamWriter(File, false, new UTF8Encoding(true)) { AutoFlush = true }; _writeIn = 0;
            _file.WriteLine("time,kind,world,fps,frame_ms,worst_frame_ms,cpu_percent,ram_mb,dotnet_mb,engine_mb,graphics_memory_mb,gpu_ms,draw_cpu_ms,simulation_ms,animation_ms,draw_calls,ostriches,garbage_collections,world_files_ms,world_build_ms,world_first_frames_ms,world_total_ms");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Fail(e); }
    }
    private void Write(string kind, PerfSample x, WorldLoad? l)
    {
        if (_file == null) return; string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture); string w = (l?.World ?? _s.Worlds.Current.Name).Replace("\"", "\"\"");
        try { _file.WriteLine(string.Join(',', DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), kind, $"\"{w}\"", N(x.Fps), N(x.FrameMs), N(x.WorstMs), N(x.Cpu), N(x.RamMb), N(x.ManagedMb), N(x.EngineMb), N(x.GraphicsMb), N(x.GpuMs), N(x.DrawMs), N(x.SimulationMs), N(x.AnimationMs), x.DrawCalls, x.Ostriches, x.Collections, l == null ? ",,," : string.Join(',', N(l.FilesMs), N(l.BuildMs), N(l.FirstFramesMs), N(l.TotalMs)))); }
        catch (IOException e) { Fail(e); }
    }
    private void Fail(Exception e) { Problem = $"Not recorded: {e.Message}"; GameLog.Warn("Timing", Problem); _file = null; }
    public void Close() { try { _file?.Dispose(); } catch (IOException) { } _file = null; }

    /// <summary>Everything in words, to paste into a message. Holds nothing about viewers or accounts.</summary>
    public string Report()
    {
        var b = new StringBuilder(); var c = _s.Settings.Current; b.AppendLine($"Ostrich Farm {ProjectSettings.GetSetting("application/config/version")}, {DateTime.Now:yyyy-MM-dd HH:mm}").AppendLine($"{OS.GetDistributionName()} {OS.GetVersion()}, {OS.GetProcessorName()}, {System.Environment.ProcessorCount} threads, {GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1073741824.0:0} GB RAM").AppendLine($"{RenderingServer.GetVideoAdapterName()}, {c.Broadcast.Width} x {c.Broadcast.Height}, limit {c.Broadcast.FrameRate} fps, style {c.Graphics.OstrichStyle}, filter {c.Graphics.Filter}").AppendLine();
        b.AppendLine($"Start: {(ReadyMs > 0 ? $"ready after {ReadyMs:0} ms" : "not ready yet")}"); foreach (var (n, ms) in Steps) b.AppendLine($"  {n}: {ms:0} ms"); b.AppendLine().AppendLine("Worlds:"); foreach (var l in _worlds.TakeLast(20)) b.AppendLine($"  {l.At:HH:mm:ss} {l.World}: {l.WorkMs:0} ms of work (files {l.FilesMs:0}, building {l.BuildMs:0}, first pictures {l.FirstFramesMs:0}), {l.TotalMs:0} ms with transition"); if (_worlds.Count == 0) b.AppendLine("  none changed yet");
        b.AppendLine().AppendLine($"Last {Math.Min(60, _samples.Count)} seconds, average and peak:"); foreach (var (n, unit, f) in Rows) { var v = _samples.TakeLast(60).Select(f).ToList(); if (v.Count > 0) b.AppendLine($"  {n}: {v.Average():0.0} / {v.Max():0.0} {unit}"); } b.AppendLine($"  Ostriches: {_s.Simulation.Flock.Count}"); return b.ToString();
    }
    public static readonly (string Name, string Unit, Func<PerfSample, double> Of)[] Rows = [("Processor", "%", x => x.Cpu), ("RAM", "MB", x => x.RamMb), ("Frame", "ms", x => x.FrameMs), ("Slowest frame", "ms", x => x.WorstMs), ("Graphics card", "ms", x => x.GpuMs), ("Preparing the picture", "ms", x => x.DrawMs), ("Simulation", "ms", x => x.SimulationMs), ("Animation", "ms", x => x.AnimationMs), ("Graphics memory", "MB", x => x.GraphicsMb), (".NET memory", "MB", x => x.ManagedMb), ("Engine memory", "MB", x => x.EngineMb), ("Draw calls", "", x => x.DrawCalls)];
}
