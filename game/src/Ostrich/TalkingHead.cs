using System;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Model;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Ostriches;

/// <summary>
/// A close view of one ostrich that talks, in a small scene of its own. Costs nothing while nobody is talking.
/// Each finished picture is handed over as WebP with transparency.
/// </summary>
public sealed partial class TalkingHead : Node
{
    public const int Pixels = 512; private const double Rate = 24;
    private readonly SubViewport _view = new() { Name = "HeadStudio", Size = new Vector2I(Pixels, Pixels), OwnWorld3D = true, TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Msaa3D = Viewport.Msaa.Msaa4X, PositionalShadowAtlasSize = 0, HandleInputLocally = false };
    private AssetLibrary _assets = null!; private CosmeticCatalog _catalog = null!; private PackedScene _model = null!; private Figure? _figure; private double _next; private float _time, _talk; private int _busy;
    public event Action<byte[]>? Picture;
    public bool Running => _figure != null;
    public SubViewport View => _view;

    private sealed partial class Figure : OstrichFigure
    {
        private readonly Pose _pose = new();
        public void Setup(OstrichProfile p, PackedScene m, OstrichLook l, AssetLibrary a, CosmeticCatalog c) { Build(p, m, l, a, c); Update(); Scale = Vector3.One; }
        public void Say(float t, float talk) { Update(); Scale = Vector3.One; _pose.Clear(); PoseLibrary.Talk(_pose, t, Rng.StableHash(Profile.ViewerId) % 997 / 997f, talk); _rig.Apply(_pose); }
    }

    public void Setup(AssetLibrary assets, CosmeticCatalog catalog)
    {
        (_assets, _catalog) = (assets, catalog); Name = "TalkingHead"; _model = GD.Load<PackedScene>("res://assets/models/ostrich.glb"); AddChild(_view);
        _view.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0, 0, 0, 0), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color("#dfe6f2"), AmbientLightEnergy = 0.55f, TonemapMode = Godot.Environment.ToneMapper.Linear } });
        _view.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-38, 32, 0), LightColor = new Color("#fff3dc"), LightEnergy = 1.15f }); _view.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-12, -150, 0), LightColor = new Color("#bcd2ff"), LightEnergy = 0.5f });
        // Room for tall hats above, and enough neck below to see scarves and ties.
        _view.AddChild(new Camera3D { Position = new Vector3(0.06f, 2.52f, 5.4f), RotationDegrees = new Vector3(-0.6f, 0, 0), Fov = 18.6f, Current = true });
        RenderingServer.FramePostDraw += Drawn;
    }
    public override void _ExitTree() => RenderingServer.FramePostDraw -= Drawn;

    /// <summary>Starts talking. Seconds is how long the beak keeps moving; afterwards it just looks around.</summary>
    public void Show(OstrichProfile who, OstrichLook look, float seconds)
    {
        Hide(); _figure = new Figure { Name = "Speaker", RotationDegrees = new Vector3(0, 23, 0) }; _view.AddChild(_figure); _figure.Setup(who, _model, look, _assets, _catalog); _time = 0; _talk = seconds; _next = 0; _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
    }
    public void Hide() { _figure?.QueueFree(); _figure = null; _view.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled; }

    public override void _Process(double delta) { if (_figure == null) return; _time += (float)delta; _next -= delta; float left = _talk - (_time - 0.5f); _figure.Say(_time, _time < 0.5f ? 0 : Math.Clamp(left * 4, 0, 1)); }

    private void Drawn()
    {
        // The first pictures would still show the previous speaker.
        if (_figure == null || _next > 0 || _time < 0.06f || DisplayServer.GetName() == "headless" || Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
        _next = Math.Max(0, _next + 1 / Rate); var image = _view.GetTexture().GetImage(); if (image == null) { _busy = 0; return; }
        // Packing takes a few milliseconds, so it happens beside the game.
        Task.Run(() => { try { Clean(image); Picture?.Invoke(image.SaveWebpToBuffer(true, 0.86f)); } catch (Exception e) { GD.PushWarning($"Talking head: {e.Message}"); } finally { image.Dispose(); _busy = 0; } });
    }

    /// <summary>Soft edges arrive mixed with black. Browsers expect the true colour beside the transparency.</summary>
    private static void Clean(Image i)
    {
        if (i.GetFormat() != Image.Format.Rgba8) i.Convert(Image.Format.Rgba8); var d = i.GetData(); int w = i.GetWidth(), h = i.GetHeight();
        for (int k = 0; k < d.Length; k += 4) { int a = d[k + 3]; if (a is 0 or 255) continue; for (int c = 0; c < 3; c++) d[k + c] = (byte)Math.Min(255, 255 * Math.Pow(Math.Min(1, Math.Pow(d[k + c] / 255.0, 2.2) * 255 / a), 1 / 2.2)); }
        i.SetData(w, h, false, Image.Format.Rgba8, d);
    }
}
