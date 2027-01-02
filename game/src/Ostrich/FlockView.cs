using System;
using System.Collections.Generic;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Ostriches;

/// <summary>Creates and removes ostrich views in response to simulation events, and keeps them in sync.</summary>
public sealed partial class FlockView : Node3D
{
    private readonly Dictionary<string, OstrichView> _views = new();
    private readonly List<Rect2> _placed = new();
    private readonly List<(OstrichView View, Rect2 Rect, float Distance)> _candidates = new();
    private float _declutterIn, _restyleIn; private bool _faded;
    private FarmSimulation _sim = null!;
    private SettingsService _settings = null!;
    private CameraRig _camera = null!;
    private AssetLibrary _assets = null!;
    private CosmeticCatalog _catalog = null!;
    private NameplateService _plates = null!;
    private NameplateArt _art = null!;
    private PackedScene _model = null!;
    private OstrichStyles _styles = null!;
    public OstrichStyles Styles => _styles;
    private float _fade;
    private string? _star;
    /// <summary>Set by Main: the ostrich that everyone else makes room for, or null.</summary>
    public string? Spotlight { get; set; }
    /// <summary>How far the others are faded right now, 0 to 1.</summary>
    public float FadeNow => _fade;

    /// <summary>The camera of the bottom overlay source while somebody watches it.</summary>
    public Camera3D? Bottom { get => _bottom; set { if (_bottom == value) return; _bottom = value; foreach (var v in _views.Values) v.SetBottomName(value != null); } }
    private Camera3D? _bottom;

    public string? SelectedId { get; private set; }
    public event Action? SelectionChanged;
    public double SyncMs { get; private set; }
    public IReadOnlyDictionary<string, OstrichView> Views => _views;

    public void Setup(FarmSimulation sim, EventBus bus, SettingsService settings, CameraRig camera, AssetLibrary assets, CosmeticCatalog catalog, NameplateService plates)
    {
        (_sim, _settings, _camera, _assets, _catalog, _plates) = (sim, settings, camera, assets, catalog, plates); _art = new NameplateArt(plates.Catalog); _styles = new OstrichStyles(assets); Name = "Flock";
        _model = GD.Load<PackedScene>("res://assets/models/ostrich.glb") ?? throw new InvalidOperationException("assets/models/ostrich.glb is missing. Run tools/build_assets.py.");
        bus.Subscribe<OstrichSpawned>(e => Add(e.ViewerId));
        bus.Subscribe<OstrichRemoved>(e => Remove(e.ViewerId));
        Fonts.Changed += () => { foreach (var v in _views.Values) v.ApplySettings(settings.Current.Nameplates); };
        settings.Changed += () => { foreach (var v in _views.Values) v.ApplySettings(settings.Current.Nameplates); Restyle(); };
    }

    /// <summary>The look of its own, if this viewer has one, otherwise the one for everybody.</summary>
    public OstrichLook LookOf(Core.Model.OstrichProfile p) => _styles.For(p.Appearance.Style is { } own && (own == OstrichStyles.Mixed || Array.Exists(OstrichStyles.All, s => s.Id == own)) ? own : _settings.Current.Graphics.OstrichStyle, p.ViewerId);
    private void Restyle() { foreach (var v in _views.Values) v.SetLook(LookOf(v.Profile)); }

    private void Add(string id)
    {
        if (_sim.Get(id) is not { } bird) return; if (_views.TryGetValue(id, out var old)) { if (old.Bird == bird) return; _views.Remove(id); old.QueueFree(); }
        var v = new OstrichView(); v.Setup(bird, _model, LookOf(bird.Profile), _assets, _catalog, _plates, _art); v.ApplySettings(_settings.Current.Nameplates);
        AddChild(v); v.SetBottomName(_bottom != null); _views[id] = v;
    }

    private void Remove(string id)
    {
        if (SelectedId == id) Select(null);
        if (_views.Remove(id, out var v)) v.QueueFree();
        // Somebody may have come back in the very moment of leaving, before this was told that they had left.
        Add(id);
    }

    public void Sync(float dt)
    {
        // Channel points and the Ostriches page can give one ostrich another look at any time. Nothing happens for those that stay the same.
        if ((_restyleIn -= dt) <= 0) { _restyleIn = 0.25f; Restyle(); } ulong t = Time.GetTicksUsec(); float full = _settings.Current.Performance.FullAnimationDistance;
        var planes = new Plane[6]; var sides = _camera.Camera.GetFrustum(); for (int i = 0; i < 6; i++) planes[i] = sides[i]; var eye = _camera.Camera.GlobalPosition; foreach (var v in _views.Values) v.Sync(dt, planes, eye, full);
        // The last star stays solid while the others come back.
        if (Spotlight != null) _star = Spotlight;
        _fade = Mathf.MoveToward(_fade, Spotlight != null ? _settings.Current.Events.SpotlightFade : 0, dt / 0.6f); _styles.SetFade(_fade); if (_fade == 0) _star = null;
        if (_fade != 0 || _faded) { foreach (var (id, v) in _views) v.Fade(id == _star ? 0 : _fade); _faded = _fade != 0; }
        if ((_declutterIn -= dt) <= 0) { _declutterIn = 0.2f; Declutter(_camera.Camera, false); if (_bottom != null) Declutter(_bottom, true); }
        SyncMs = SyncMs * 0.95 + (Time.GetTicksUsec() - t) / 1000.0 * 0.05;
    }

    /// <summary>How far away a name may be from this camera. The setting goes from the front edge of the farm to its far end, so it means the same in every scene.</summary>
    private float Reach(Camera3D camera, bool bottom)
    {
        float k = _settings.Current.Nameplates.Range; if (k <= 0) return -1; if (k >= 1) return float.MaxValue; var b = _sim.Enclosure; var c = camera.GlobalPosition; const float high = 2.6f; if (bottom) return Mathf.Lerp(30 - b[3], 30 - b[1], k);
        float near = c.DistanceTo(new Vector3(Mathf.Clamp(c.X, b[0], b[2]), high, Mathf.Clamp(c.Z, b[1], b[3]))), far = 0; foreach (int x in new[] { 0, 2 }) foreach (int z in new[] { 1, 3 }) far = Math.Max(far, c.DistanceTo(new Vector3(b[x], high, b[z]))); return Mathf.Lerp(near, far, k);
    }

    /// <summary>Shows the nearest names and hides any that would overlap them, so a crowd stays readable. At the highest setting every name is shown, and those in the way move up.</summary>
    private void Declutter(Camera3D camera, bool bottom)
    {
        _placed.Clear(); _candidates.Clear(); bool all = _settings.Current.Nameplates.Range >= 1 || !_settings.Current.Nameplates.HideCovered; float reach = Reach(camera, bottom);
        void Show(OstrichView v, bool on) { if (bottom) v.BottomNameShown = on; else v.NameplateShown = on; if (!on) v.LiftName(bottom, 0); }
        var screen = camera.GetViewport().GetVisibleRect().Size; _art.Through(all);
        foreach (var v in _views.Values)
            if (v.NameplateArea(camera, screen, bottom, reach) is { } a) _candidates.Add((v, a.Rect, (bottom ? v.BottomNameShown : v.NameplateShown) ? a.Distance - 1.5f : a.Distance)); else Show(v, false);
        // The bonus for names already visible stops two birds side by side from flickering.
        _candidates.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        foreach (var (v, rect, _) in _candidates)
        {
            var at = rect; bool free = Free(at); if (all) { for (int i = 0; i < 40 && !free; i++) { float top = at.Position.Y; foreach (var r in _placed) if (r.Intersects(at)) top = Math.Min(top, r.Position.Y - rect.Size.Y - 1); if (top < 0) break; at.Position = new Vector2(at.Position.X, top); free = Free(at); } if (!free) at = rect; v.LiftName(bottom, rect.Position.Y - at.Position.Y); } else v.LiftName(bottom, 0);
            if (!all) v.LiftName(bottom, 0); Show(v, free || all); if (free || all) _placed.Add(at);
        }
    }
    private bool Free(Rect2 a) { foreach (var r in _placed) if (r.Intersects(a)) return false; return true; }

    public void Select(string? id)
    {
        if (SelectedId == id) return;
        if (SelectedId != null && _views.TryGetValue(SelectedId, out var old)) old.Selected = false;
        SelectedId = id;
        if (id != null && _views.TryGetValue(id, out var v)) v.Selected = true;
        SelectionChanged?.Invoke();
    }

    /// <summary>The nearest ostrich along a ray.</summary>
    public (string Id, float Distance)? HitTest(Vector3 o, Vector3 d)
    {
        string? best = null; float dist = float.MaxValue;
        foreach (var (id, v) in _views) if (v.HitTest(o, d) is { } h && h < dist) { dist = h; best = id; }
        return best != null ? (best, dist) : null;
    }
}
