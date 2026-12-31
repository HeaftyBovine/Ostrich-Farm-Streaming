using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.World;

namespace OstrichFarm.Game.Systems;

/// <summary>Changes worlds behind a transition, by hand or because of a running program.</summary>
public sealed partial class WorldDirector : CanvasLayer
{
    private const double LongestWait = 60;
    private readonly ColorRect _curtain = new() { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
    private readonly ShaderMaterial _effect = new() { Shader = GD.Load<Shader>("res://assets/shaders/transitions.gdshader") };
    private EventBus _bus = null!; private FarmScene _scene = null!; private SettingsService _settings = null!; private CelebrationDirector _shows = null!; private WorldSelector _selector = null!;
    private WorldConfig? _next; private string _reason = "", _refused = ""; private float _t; private bool _swapped; private int _settle; private double _now, _waiting;
    private string[] _files = [];
    private long _began, _swapAt; private double _filesMs, _buildMs, _firstMs; private static double Since(long t) => System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds;
    /// <summary>A world is completely on screen.</summary>
    public event Action<WorldLoad>? Loaded;

    public WorldCatalog Catalog { get; private set; } = null!;
    public ProgramWatcher Programs { get; } = new();
    public WorldConfig Current => _scene.World;
    /// <summary>The world being moved to, or null.</summary>
    public WorldConfig? Next => _next;
    public string? ActiveProgram => _selector.ActiveProgram;

    public void Setup(WorldCatalog catalog, EventBus bus, FarmScene scene, SettingsService settings, CelebrationDirector shows)
    {
        (Catalog, _bus, _scene, _settings, _shows) = (catalog, bus, scene, settings, shows); Name = "Worlds"; Layer = 50;
        _selector = new WorldSelector(() => _settings.Current.Worlds);
        _curtain.Material = _effect; _curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); AddChild(_curtain);
    }

    /// <summary>The streamer picks a world. Starts at once.</summary>
    public void Choose(string id) => Choose(id, "");
    /// <summary>With a reason when somebody else decided, such as a viewer with channel points.</summary>
    public void Choose(string id, string reason)
    {
        if (Catalog.Get(id) is not { } w) return;
        _selector.Choose(id); _settings.Change(_ => { }); Go(w, reason); By = reason;
    }
    /// <summary>Who chose the current world, if it was not the streamer.</summary>
    public string By { get; private set; } = "";

    private void Go(WorldConfig w, string reason)
    {
        if (_next == null ? w.Id == Current.Id : _next.Id == w.Id) return;
        if (_next != null && _swapped) return; // still revealing: Tick asks again when it is done
        _reason = reason;
        if (_next != null) { _next = w; Load(w); return; } // changed its mind while the picture is still being covered
        _next = w; _t = 0; _swapped = false; _settle = 0; Load(w); Effect(w); _curtain.Visible = !_settings.Current.SeeThrough;
    }
    private void Effect(WorldConfig w) { var size = GetViewport().GetVisibleRect().Size; _effect.SetShaderParameter("kind", w.Transition); _effect.SetShaderParameter("aspect", size.X / size.Y); _effect.SetShaderParameter("t", _t); }
    private void Load(WorldConfig w) { _began = System.Diagnostics.Stopwatch.GetTimestamp(); _filesMs = -1; _files = WorldModels.Files(w.Id).ToArray(); foreach (var f in _files) ResourceLoader.LoadThreadedRequest(f); }

    public void Tick(double dt)
    {
        _now += dt; var s = _settings.Current.Worlds;
        Programs.Tick(dt, s.AutoSwitch && s.Rules.Count > 0);
        string wanted = _selector.Decide(Programs.Running, Programs.Foreground, _now);
        if (_next == null && wanted != Current.Id && wanted != _refused)
        {
            // An automatic change does not cut into a show on the fence, but does not wait forever either.
            _waiting = _shows.AnyRunning ? _waiting + dt : LongestWait;
            if (_waiting >= LongestWait) { _waiting = 0; if (Catalog.Get(wanted) is { } w) Go(w, _selector.ActiveProgram is { } p ? $"{p} is running" : "program closed"); else { _refused = wanted; GameLog.Warn("Worlds", $"There is no world '{wanted}'."); } }
        }
        else if (wanted == Current.Id) _waiting = 0;
        if (_next != null) Advance((float)dt, s.TransitionSeconds);
    }

    private void Advance(float dt, float seconds)
    {
        // A slow frame must not skip the covered moment.
        float step = Math.Min(dt, 0.1f) / seconds;
        // A curtain would hide the game underneath a transparent picture. There, only the few visible objects change.
        if (!_curtain.Visible) step = 1;
        if (!_swapped)
        {
            bool loading = _filesMs < 0 && _files.Any(f => ResourceLoader.LoadThreadedGetStatus(f) == ResourceLoader.ThreadLoadStatus.InProgress); if (!loading && _filesMs < 0) _filesMs = Since(_began);
            _t = Math.Min(0.5f, _t + step); Effect(_next!); if (_t < 0.5f || loading) return;
            if (_settle++ == 0) return; // make sure a completely covered picture has been drawn
            foreach (var f in _files) if (ResourceLoader.LoadThreadedGetStatus(f) == ResourceLoader.ThreadLoadStatus.Loaded) ResourceLoader.LoadThreadedGet(f);
            long built = System.Diagnostics.Stopwatch.GetTimestamp(); _scene.SetWorld(_next!); _buildMs = Since(built); _swapAt = System.Diagnostics.Stopwatch.GetTimestamp(); _swapped = true; _settle = 0; _bus.Post(new WorldChanged(_next!.Id, _next.Name, _reason)); return;
        }
        if (_settle == 4) _firstMs = Since(_swapAt);
        if (_settle++ < 4) return; // the first frames of a new world may stutter; they stay hidden
        _t += step; Effect(_next!);
        if (_t >= 1) { string name = _next!.Name; _next = null; _curtain.Visible = false; Loaded?.Invoke(new WorldLoad(DateTime.Now, name, _filesMs, _buildMs, _firstMs, Since(_began))); }
    }
}
