using System;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Ostriches;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.World;

/// <summary>
/// The bottom overlay: a world of its own with a front fence as wide as the picture, seen straight from the front and nearly level, without
/// perspective. The farm is not touched by anything here. See StripFlock for how the ostriches move.
/// </summary>
public sealed partial class OverlayFarm : Node
{
    private const float Pitch = 7, Foot = 9.62f; // degrees down, and the foot of the fence
    private readonly SubViewport _stage = new() { Name = "BottomStage", OwnWorld3D = true, PositionalShadowAtlasSize = 0, HandleInputLocally = false, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, MeshLodThreshold = 1.5f };
    private readonly Camera3D _camera = new() { Projection = Camera3D.ProjectionType.Orthogonal, Near = 0.1f, Far = 120, Position = new Vector3(0, 0, 26) }; private readonly DirectionalLight3D _sun = new();
    private readonly MultiMeshInstance3D _fence = new() { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D } };
    private readonly MeshInstance3D _ground = new() { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Position = new Vector3(0, 0.005f, 5.7f), MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/shadow_ground.gdshader"), RenderPriority = -10 } };
    private SettingsService _settings = null!; private FarmScene _scene = null!; private BroadcastOutput _output = null!; private (float, float, int, int) _fitFor; private bool _running;
    /// <summary>The finished picture. Only up to date while it is wanted.</summary>
    public SubViewport Picture { get; } = new() { Name = "BottomPicture", Disable3D = true, HandleInputLocally = false, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled };
    public StripFlock Strip { get; private set; } = null!; public FlockView Flock { get; } = new(); public BubbleLayer Bubbles { get; } = new(); public bool FenceVisible => _fence.Visible; public int FenceSections => _fence.Multimesh.InstanceCount;
    /// <summary>Milliseconds per frame for thinking and walking.</summary>
    public double SimulationMs { get; private set; }

    public void Setup(EventBus bus, SettingsService settings, BroadcastOutput output, FarmScene scene, StripFlock strip, AssetLibrary assets, CosmeticCatalog catalog, NameplateService plates, ChatBubbles lines)
    {
        (_settings, _output, _scene, Strip) = (settings, output, scene, strip); Name = "OverlayFarm"; AddChild(Picture); Picture.AddChild(_stage); foreach (var n in new Node[] { _sun, _ground, _fence, _camera }) _stage.AddChild(n); _camera.Environment = scene.Light.Clear; _camera.Current = true;
        _stage.AddChild(Flock); Flock.Setup(strip.Sim, strip.Bus, settings, _camera, assets, catalog, plates, true); var filter = new PictureFilter(); Picture.AddChild(filter); filter.Setup(settings, _stage, true); Picture.AddChild(Bubbles); Bubbles.Setup(bus, Flock, _camera, settings, lines, true);
        settings.Changed += Apply; scene.WorldChanged += () => _fitFor = default; Apply();
    }

    /// <summary>Somebody is looking. Without that, nobody walks here and nothing is drawn.</summary>
    public bool Running
    {
        get => _running;
        set { if (_running == value) return; _running = value; _stage.RenderTargetUpdateMode = Picture.RenderTargetUpdateMode = value ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled; if (!value) Strip.Clear(); }
    }

    private void Apply()
    {
        var s = _settings.Current; var size = new Vector2I(s.Sources.BottomWidth, s.Sources.BottomHeight); if (_stage.Size != size) _stage.Size = Picture.Size = size;
        _stage.Scaling3DScale = s.Performance.RenderScale; _stage.Msaa3D = _output.Stage.Msaa3D; _ground.Visible = s.Overlay.Shadows; _sun.ShadowEnabled = s.Overlay.Shadows && s.Performance.ShadowQuality > 0; Strip.Resize(); Fit(size);
    }

    /// <summary>The lower edge of the picture is the foot of the fence. Everything above the ostriches stays empty for the stream underneath.</summary>
    private void Fit(Vector2I size)
    {
        var want = (Strip.Width, Strip.Rail, size.X, size.Y); if (want == _fitFor) return; _fitFor = want; float height = Strip.Width * size.Y / size.X, a = Mathf.DegToRad(Pitch), middle = -Foot * Mathf.Sin(a) - 0.06f + height / 2; // measured along the picture's own up direction
        _camera.Size = height; _camera.Position = new Vector3(0, (middle + 26 * Mathf.Sin(a)) / Mathf.Cos(a), 26); _camera.RotationDegrees = new Vector3(-Pitch, 0, 0); _ground.Mesh = new PlaneMesh { Size = new Vector2(Strip.Width + 10, 7.5f) };
        // A new picture of the fence for every world, repeated until it is wide enough.
        float k = Strip.Rail / StripFlock.FenceHeight, step = StripFlock.FenceStep * k; int n = (int)Math.Ceiling(Strip.Width / step / 2) + 1; var m = _fence.Multimesh; if (_scene.Objects.TryGetValue("fence.front.01", out var one)) { m.Mesh = one.Mesh; m.InstanceCount = 2 * n + 1; for (int i = -n; i <= n; i++) m.SetInstanceTransform(i + n, new Transform3D(one.Basis.Orthonormalized().Scaled(Vector3.One * k), new Vector3(i * step, 0, 9.5f))); }
    }

    public void Tick(float dt)
    {
        if (!_running) return; ulong t = Time.GetTicksUsec(); Strip.Tick(dt); SimulationMs = SimulationMs * 0.95 + (Time.GetTicksUsec() - t) / 1000.0 * 0.05; Fit(_stage.Size);
        _fence.Visible = _settings.Current.Overlay.Scenery == OverlayScenery.FrontFence || Strip.FenceInUse; _scene.Light.Copy(_sun); Flock.Spotlight = Strip.OnStage; Flock.Sync(dt);
    }
}
