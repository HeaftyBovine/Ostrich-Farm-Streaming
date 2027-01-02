using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Persistence;

namespace OstrichFarm.Game.Systems;

/// <summary>The virtual scene camera. Stationary unless someone moves it; every change is saved per scene.</summary>
public sealed partial class CameraRig : Node3D
{
    private const string LastUsed = "\u0001current";
    private Database _db = null!;
    private SettingsService _settings = null!;
    private SceneConfig _scene = null!;
    private List<CameraPresetConfig> _saved = new();
    private Tween? _tween;
    private double _saveIn = -1;
    private CameraPresetConfig? _own, _goal;

    public Camera3D Camera { get; } = new() { Current = true };
    public event Action? Changed;
    public event Action? PresetsChanged;
    public bool Locked => _settings.Current.Camera.Locked;

    public void Setup(Database db, SettingsService settings, SceneConfig scene)
    {
        (_db, _settings, _scene) = (db, settings, scene);
        Name = "CameraRig";
        AddChild(Camera);
        Reload();
        var last = _saved.FirstOrDefault(p => p.Name == LastUsed) ?? scene.Cameras[0]; Move(last, false);
        _saveIn = -1; Camera.Attributes = _lens;
    }

    private void Reload() { _db.Flush(); _saved = _db.CameraPresets(_scene.Id).Where(p => !p.Overlay && !p.AutoFit).ToList(); PresetsChanged?.Invoke(); }

    /// <summary>User presets first, then the ones shipped with the scene that the user has not replaced.</summary>
    public IEnumerable<(CameraPresetConfig Preset, bool BuiltIn)> Presets()
    {
        foreach (var p in _saved) if (p.Name != LastUsed) yield return (p, false);
        foreach (var p in _scene.Cameras) if (_saved.All(s => s.Name != p.Name)) yield return (p, true);
    }

    public CameraPresetConfig Capture(string name)
    {
        var p = Camera.Position; var r = Camera.RotationDegrees;
        return new CameraPresetConfig
        {
            Name = name, Position = [p.X, p.Y, p.Z], Rotation = [r.X, r.Y, r.Z], Fov = Camera.Fov, OrthoSize = Camera.Size,
            Orthographic = Camera.Projection == Camera3D.ProjectionType.Orthogonal, Near = Camera.Near, Far = Camera.Far,
        };
    }

    public void SavePreset(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return;
        _db.SaveCameraPreset(_scene.Id, Capture(name)); Reload();
    }

    public void DeletePreset(string name) { _db.DeleteCameraPreset(_scene.Id, name); Reload(); }
    public void ResetToDefault() => Apply(_scene.Cameras[0], true);

    /// <summary>True while the show has the camera. The streamer's own view is remembered, and is what gets saved.</summary>
    public bool Automatic => _own != null;
    /// <summary>Raised when the streamer moves the camera during an automatic shot.</summary>
    public event Action? TakenOver;

    /// <summary>Cuts to a preset by name without forgetting the current view. Null returns to that view.</summary>
    /// <param name="see">A point that has to be in the picture. The camera looks up as far as that takes.</param>
    public void ShowAutomatic(string? preset, Vector3? see = null)
    {
        if (preset == null) { if (_own is not { } own) return; _own = null; Move(own, true); return; }
        var p = Presets().Select(x => x.Preset).FirstOrDefault(x => x.Name == preset);
        if (p == null) { GameLog.Warn("Camera", $"There is no camera preset named '{preset}'."); return; }
        if (see is { } point && !p.Orthographic)
        {
            var way = point - new Vector3(p.Position[0], p.Position[1], p.Position[2]); float up = Mathf.RadToDeg(MathF.Atan2(way.Y, new Vector2(way.X, way.Z).Length())), edge = p.Rotation[0] + p.Fov * 0.44f;
            if (up > edge) p = p with { Rotation = [Math.Min(60, p.Rotation[0] + up - edge), p.Rotation[1], p.Rotation[2]] };
        }
        // Captured from the goal if a movement is still under way.
        _own ??= _tween?.IsRunning() == true && _goal != null ? _goal : Capture("");
        Move(p, true);
    }

    private void Release() { if (_own == null) return; _own = null; TakenOver?.Invoke(); }

    public void Apply(CameraPresetConfig p, bool smooth)
    {
        Release(); Move(p, smooth);
    }

    // ---- Depth blur ------------------------------------------------------------------------------

    private readonly CameraAttributesPractical _lens = new(); private float _focus = 20;
    /// <summary>What should stay sharp. Null for whatever the camera is aimed at.</summary>
    public Vector3? FocusOn { get; set; }
    private void Focus(float dt)
    {
        float amount = _settings.Current.Graphics.DepthBlur; bool on = amount > 0.01f && !_settings.Current.SeeThrough && Camera.Projection == Camera3D.ProjectionType.Perspective;
        _lens.DofBlurFarEnabled = _lens.DofBlurNearEnabled = on; if (!on) return;
        float want = Math.Clamp(Camera.Position.DistanceTo(FocusOn ?? Pivot()), 2, 80); _focus = Mathf.Lerp(_focus, want, 1 - Mathf.Exp(-4 * dt));
        // Everybody who stands together with the one in focus is still sharp.
        _lens.DofBlurAmount = 0.16f * amount; _lens.DofBlurFarDistance = _focus * (1.45f - 0.25f * amount) + 1; _lens.DofBlurFarTransition = _focus * 0.8f; _lens.DofBlurNearDistance = _focus * (0.18f + 0.07f * amount); _lens.DofBlurNearTransition = _focus * 0.12f;
    }

    private void Move(CameraPresetConfig p, bool smooth)
    {
        _goal = p;
        _tween?.Kill();
        var pos = new Vector3(p.Position[0], p.Position[1], p.Position[2]);
        var rot = new Vector3(p.Rotation[0], p.Rotation[1], p.Rotation[2]);
        Camera.Projection = p.Orthographic ? Camera3D.ProjectionType.Orthogonal : Camera3D.ProjectionType.Perspective;
        Camera.Near = Math.Clamp(p.Near, 0.01f, 10); Camera.Far = Math.Clamp(p.Far, 20, 4000);
        float seconds = smooth ? _settings.Current.Camera.TransitionSeconds : 0;
        if (seconds <= 0) { Camera.Position = pos; Camera.RotationDegrees = rot; Camera.Fov = p.Fov; Camera.Size = p.OrthoSize; Touch(); return; }
        var from = Camera.Quaternion; var to = Quaternion.FromEuler(rot * (Mathf.Pi / 180));
        _tween = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        _tween.TweenProperty(Camera, "position", pos, seconds);
        _tween.TweenProperty(Camera, "fov", p.Fov, seconds);
        _tween.TweenProperty(Camera, "size", p.OrthoSize, seconds);
        _tween.TweenMethod(Callable.From((float t) => Camera.Quaternion = from.Slerp(to, t)), 0f, 1f, seconds);
        _tween.Chain().TweenCallback(Callable.From(() => { Camera.RotationDegrees = rot; Touch(); }));
    }

    private void Touch() { _saveIn = 1; Changed?.Invoke(); }
    private bool Begin() { if (Locked) return false; _tween?.Kill(); Release(); return true; }

    // ---- Interactive controls, driven by the live preview ----------------------------------------

    public void Look(Vector2 pixels)
    {
        if (!Begin()) return;
        float s = _settings.Current.Camera.LookSensitivity;
        var r = Camera.RotationDegrees;
        Camera.RotationDegrees = new Vector3(Math.Clamp(r.X - pixels.Y * s, -90, 90), r.Y - pixels.X * s, r.Z);
        Touch();
    }

    /// <summary>Local movement: x right, y up, z backwards.</summary>
    public void Fly(Vector3 direction, float dt)
    {
        if (direction == Vector3.Zero || !Begin()) return;
        Camera.Position = Bound(Camera.Position + Camera.Basis * direction * _settings.Current.Camera.MoveSpeed * dt);
        Touch();
    }

    public void Pan(Vector2 pixels)
    {
        if (!Begin()) return;
        float k = Camera.Projection == Camera3D.ProjectionType.Orthogonal ? Camera.Size / 500f : Camera.Position.DistanceTo(Pivot()) / 700f;
        Camera.Position = Bound(Camera.Position + Camera.Basis * new Vector3(-pixels.X, pixels.Y, 0) * k);
        Touch();
    }

    public void Dolly(float steps)
    {
        if (!Begin()) return;
        if (Camera.Projection == Camera3D.ProjectionType.Orthogonal) Camera.Size = Math.Clamp(Camera.Size * (1 - steps * 0.08f), 1, 200);
        else Camera.Position = Bound(Camera.Position - Camera.Basis.Z * steps * Math.Max(0.4f, Camera.Position.DistanceTo(Pivot()) * 0.08f));
        Touch();
    }

    public void Orbit(Vector2 pixels)
    {
        if (!Begin()) return;
        var pivot = Pivot(); var off = Camera.Position - pivot; float dist = off.Length();
        if (dist < 0.1f) return;
        float yaw = Mathf.Atan2(off.X, off.Z) - pixels.X * 0.006f;
        float pitch = Math.Clamp(Mathf.Asin(off.Y / dist) + pixels.Y * 0.006f, -0.1f, 1.5f);
        Camera.Position = Bound(pivot + new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch)) * dist);
        Camera.LookAt(pivot, Vector3.Up);
        Touch();
    }

    /// <summary>Where the view centre meets the ground, or a point ahead when looking at the sky.</summary>
    private Vector3 Pivot()
    {
        var f = -Camera.Basis.Z;
        return f.Y < -0.05f && Camera.Position.Y > 0.1f ? Camera.Position + f * Math.Min(-Camera.Position.Y / f.Y, 60) : Camera.Position + f * 15;
    }

    private static Vector3 Bound(Vector3 p) => p.Clamp(new Vector3(-150, 0.3f, -150), new Vector3(150, 120, 150));

    /// <summary>Numeric editing from the Camera page.</summary>
    public void Edit(Action<Camera3D> change) { if (!Begin()) return; change(Camera); Touch(); }

    public override void _Process(double delta)
    {
        Focus((float)delta);
        if (_saveIn > 0 && (_saveIn -= delta) <= 0) SaveCurrent();
    }

    public void SaveCurrent() { _db.SaveCameraPreset(_scene.Id, ((_own ?? (_tween?.IsRunning() == true ? _goal : null)) is { } keep ? keep : Capture("")) with { Name = LastUsed }); }
}
