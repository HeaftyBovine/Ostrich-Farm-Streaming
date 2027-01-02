using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Model;
using OstrichFarm.Game.Ostriches;
using OstrichFarm.Game.Systems;
using OstrichFarm.Game.World;

namespace OstrichFarm.Game.Admin;

/// <summary>
/// The view beside the barn wall. Sky, farm and front fence are pictures made once from the real farm (--pictures-only=welcome). Only the
/// clouds, the windmill and a few ostriches between them move, along simple routes: no simulation, no chat, no path finding.
/// It rests while the window is in the background, and is gone while the farm is open.
/// </summary>
public sealed partial class WelcomeFarm : Control
{
    /// <summary>The camera the pictures were made with. The live part has to use the same.</summary>
    public static readonly float[] Eye = [0.5f, 2.9f, 17.6f], Look = [-0.3f, 7.5f, 0]; public const float Fov = 44, Hour = 17.6f;
    /// <summary>The windmill stands nearer to the middle than on the real farm, so that it is in the picture.</summary>
    public const float MillX = 5.6f;
    private const float Aspect = 1920f / 1590;

    private readonly Control _stage = new() { MouseFilter = MouseFilterEnum.Ignore }; private readonly Sky _clouds = new(); private SubViewport? _back, _front; private TextureRect? _backShown, _frontShown; private MeshInstance3D? _rotor; private Actor? _star; private readonly List<Actor> _others = new();
    private readonly Rng _rng = new((ulong)DateTime.Now.Ticks); private AssetLibrary _assets = null!; private ProfileFactory _profiles = null!; private CosmeticCatalog _items = null!; private PackedScene _model = null!; private OstrichLook _look = null!; private double _start = 0.15, _settled; private bool _live; private int _made; private Func<bool> _wanted = () => true;

    public void Setup(Func<bool> wanted)
    {
        _wanted = wanted; Name = "WelcomeFarm"; ClipContents = true; MouseFilter = MouseFilterEnum.Stop; AddChild(_stage); Picture("sky"); _stage.AddChild(_clouds); _clouds.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); Picture("land"); Picture("front"); Resized += Place; Place();
        // While the farm is open, nothing of this is kept.
        VisibilityChanged += () => { if (!IsVisibleInTree()) Drop(); };
    }
    /// <summary>For the test: whether ostriches are there, and where everything stands right now.</summary>
    public bool Alive => _live; public string Moment => !_live ? "" : string.Join(" ", _others.Select(a => $"{a.Position.X:0.000},{a.Position.Z:0.000}").Append($"{_rotor!.Rotation.Z:0.000}"));
    private void Drop()
    {
        foreach (var n in new Node?[] { _backShown, _frontShown, _back, _front }) n?.QueueFree(); (_backShown, _frontShown, _back, _front, _rotor, _star) = (null, null, null, null, null, null); _others.Clear(); (_model, _look, _assets, _items, _profiles) = (null!, null!, null!, null!, null!); (_live, _made, _start, _settled) = (false, 0, 0.4, 0);
    }
    private TextureRect Picture(string name) => Put(GD.Load<Texture2D>($"res://assets/ui/welcome-{name}.webp"), false);
    private static ShaderMaterial Look_(bool live) { var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/welcome.gdshader") }; m.SetShaderParameter("live", live); m.SetShaderParameter("shown", live ? 0f : 1f); return m; }
    private TextureRect Put(Texture2D t, bool live) { var r = new TextureRect { Texture = t, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, MouseFilter = MouseFilterEnum.Ignore, Material = Look_(live) }; _stage.AddChild(r); r.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); return r; }
    /// <summary>Fills the room like a picture that is cut at its edges. A little more is cut on the left, so that the star stays in view.</summary>
    private void Place() { var s = Size; if (s.X < 1 || s.Y < 1) return; var full = s.X / s.Y > Aspect ? new Vector2(s.X, s.X / Aspect) : new Vector2(s.Y * Aspect, s.Y); _stage.Size = full; _stage.Position = new Vector2((s.X - full.X) * 0.5f, (s.Y - full.Y) * 0.7f); Sharpen(); }
    private void Sharpen() { foreach (var v in new[] { _back, _front }) if (v != null) { float h = Math.Clamp(_stage.Size.Y, 300, 1400); var want = new Vector2I((int)(h * Aspect), (int)h); if (v.Size != want) v.Size = want; } }

    // ---- The live part --------------------------------------------------------------------------------

    /// <summary>Made in small steps, so that the first picture is there at once and nothing stutters.</summary>
    private void Make()
    {
        switch (_made++)
        {
            case 0: _model = GD.Load<PackedScene>("res://assets/models/ostrich.glb"); _assets = new AssetLibrary(PropCatalog.Load(Read("props.json"))); _profiles = new ProfileFactory(PaletteCatalog.Load(Read("palettes.json"))); _items = CosmeticCatalog.Load(Read("cosmetics.json")); break;
            case 1: _look = new OstrichStyles(_assets).For("normal", ""); break;
            case 2:
                _back = Studio(); _front = Studio(); _backShown = Put(_back.GetTexture(), true); _stage.MoveChild(_backShown, 3); _frontShown = Put(_front.GetTexture(), true); Sharpen();
                var mill = SceneConfig.Load(Read("scenes/farm.json"), "scenes/farm.json").Props.First(p => p.Type == "windmill"); var tower = new Node3D { Position = new Vector3(MillX, 0, mill.Pos[1]), RotationDegrees = new Vector3(0, mill.Yaw, 0) }; _back.AddChild(tower); _rotor = new MeshInstance3D { Mesh = _assets.MeshFor("windmill_rotor"), MaterialOverride = _assets.PropMaterial, Position = new Vector3(0, 8.1f, 0.55f) }; tower.AddChild(_rotor); break;
            case 3: _star = new Actor(_rng) { Star = true }; _front!.AddChild(_star); _star.Dress(Hero(), _model, _look, _assets, _items); _star.Position = new Vector3(0, 1.2f, 9.42f); break;
            case <= 8: var a = new Actor(_rng); _back!.AddChild(a); a.Dress(NewProfile("guest" + _rng.Int(100000)), _model, _look, _assets, _items); a.Begin(_made - 4); _others.Add(a); break;
            default: _live = true; foreach (var r in new[] { _backShown!, _frontShown! }) CreateTween().TweenProperty(r.Material, "shader_parameter/shown", 1f, 0.5); break;
        }
    }
    private static string Read(string name) { using var f = FileAccess.Open($"res://config/{name}", FileAccess.ModeFlags.Read); return f.GetAsText(); }
    private OstrichProfile NewProfile(string id, float scale = 0) { var p = _profiles.Create("welcome:" + id, "", DateTimeOffset.UtcNow); if (scale > 0) p.Appearance = p.Appearance with { BodyScale = scale, HeightScale = 1 }; return p; }

    /// <summary>Black feathers, white plumes, pink neck: what everybody thinks of first.</summary>
    private OstrichProfile Hero() { var p = NewProfile("star", 1.04f); p.Appearance = _profiles.WithPalette(p.Appearance, _profiles.PaletteIds[0]); return p; }

    private SubViewport Studio()
    {
        var v = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, PositionalShadowAtlasSize = 0 }; AddChild(v); var light = new DayLight(); v.AddChild(light); light.Setup(new LightingConfig { TimeOfDay = Hour }); light.Apply(1, true);
        v.AddChild(new Camera3D { Position = new Vector3(Eye[0], Eye[1], Eye[2]), RotationDegrees = new Vector3(Look[0], Look[1], Look[2]), Fov = Fov, Environment = light.Clear, Current = true }); return v;
    }

    public override void _Process(double delta)
    {
        if (DisplayServer.GetName() == "headless" || !IsVisibleInTree()) return; bool move = _wanted(), on = GetWindow().Mode != Window.ModeEnum.Minimized && (_settled < 1 || move && GetWindow().HasFocus()); var mode = on ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        foreach (var v in new[] { _back, _front }) if (v != null && v.RenderTargetUpdateMode != mode) v.RenderTargetUpdateMode = mode;
        // Smooth while it is looked at. Otherwise the app rests, see Main.Rest.
        int rate = on && move ? 60 : 25; if (Engine.MaxFps != rate) { Engine.MaxFps = rate; OS.LowProcessorUsageModeSleepUsec = rate == 60 ? 6900 : 40000; } if (!on) return;
        float dt = (float)Math.Min(delta, 0.1); if (move) _clouds.Drift(dt); if (!_live) { if ((_start -= delta) < 0) Make(); return; }
        // Without movement everybody is still there, just standing still.
        if (_settled < 1) { _settled += delta; if (!move && _settled > 0.1) return; }
        _rotor!.RotateZ(-0.7f * dt); _star!.Act(dt); foreach (var a in _others) { a.Act(dt); if (a.Gone) { a.Dress(NewProfile("guest" + _rng.Int(100000)), _model, _look, _assets, _items); a.Begin(0); } }
    }

    /// <summary>A click on the star makes it show off.</summary>
    public override void _GuiInput(InputEvent e) { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } b && OnStar(b.Position)) { _star!.Twirl(); AcceptEvent(); } else if (e is InputEventMouseMotion m) MouseDefaultCursorShape = OnStar(m.Position) ? CursorShape.PointingHand : CursorShape.Arrow; }
    private bool OnStar(Vector2 p) { if (_star == null || _front == null || !_live) return false; var cam = _front.GetCamera3D(); Vector2 At(Vector3 w) => cam.UnprojectPosition(w) / (Vector2)_front.Size * _stage.Size + _stage.Position; var head = At(_star.Position + Vector3.Up * 2.7f); var feet = At(_star.Position); return p.Y > head.Y && p.Y < feet.Y && Math.Abs(p.X - feet.X) < (feet.Y - head.Y) * 0.3f; }

    /// <summary>A few clouds, each at its own pace.</summary>
    private sealed partial class Sky : Control
    {
        private static ShaderMaterial Tone() => Look_(false); private readonly Texture2D _cloud = GD.Load<Texture2D>("res://assets/ui/welcome-cloud.webp"); private readonly (float X, float Y, float W, bool Flip)[] _all = [(0.06f, 0.15f, 0.20f, false), (0.27f, 0.07f, 0.12f, true), (0.40f, 0.21f, 0.24f, true), (0.66f, 0.05f, 0.18f, false), (0.90f, 0.17f, 0.23f, false), (1.12f, 0.10f, 0.14f, true)]; private float _t;
        public Sky() { MouseFilter = MouseFilterEnum.Ignore; Material = Tone(); }
        public void Drift(float dt) { _t += dt; QueueRedraw(); }
        public override void _Draw()
        {
            foreach (var (x, y, w, flip) in _all) { float round = 1.3f, at = Mathf.PosMod(x + 0.15f + _t * 0.0016f * (0.5f + w * 4), round) - 0.28f, high = w * Size.X * _cloud.GetHeight() / _cloud.GetWidth(); var r = new Rect2(at * Size.X, y * Size.Y, w * Size.X, high); if (flip) { DrawSetTransform(new Vector2(r.Position.X + r.Size.X, r.Position.Y), 0, new Vector2(-1, 1)); DrawTextureRect(_cloud, new Rect2(Vector2.Zero, r.Size), false); DrawSetTransform(Vector2.Zero); } else DrawTextureRect(_cloud, r, false); }
        }
    }

    /// <summary>An ostrich with a small routine: the star on the fence, or one that strolls through the yard and stops to peck or look around.</summary>
    private sealed partial class Actor(Rng rng) : OstrichFigure
    {
        private static readonly string[] Stops = ["peck", "look_around", "preen", "idle", "peck", "look_around", "stretch"]; private static GradientTexture2D? _soft;
        public bool Star { get; init; } public bool Gone { get; private set; }
        private readonly Pose _pose = new(), _from = new(), _shown = new(); private string _doing = "", _stop = ""; private float _t, _blend = 1, _phase, _seed = rng.Unit(), _speed, _want, _left, _twirl = -1, _nextTwirl = 9, _side = 1; private int _variant; private bool _dressed;

        public void Dress(OstrichProfile p, PackedScene m, OstrichLook l, AssetLibrary a, CosmeticCatalog c)
        {
            if (!_dressed)
            {
                _dressed = true; Build(p, m, l, a, c);
                // A soft patch of shade. The ground is a picture, so nothing else can fall on it.
                _soft ??= new GradientTexture2D { Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new(.5f, .5f), FillTo = new(1, .5f), Width = 64, Height = 64, Gradient = new Gradient { Offsets = [0, .55f, 1], Colors = [new Color(0.10f, 0.12f, 0.03f, .42f), new Color(0.10f, 0.12f, 0.03f, .26f), new Color(0, 0, 0, 0)] } };
                if (!Star) AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(1.5f, 1.9f) }, Position = new Vector3(0, 0.02f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, MaterialOverride = new StandardMaterial3D { AlbedoTexture = _soft, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } });
            }
            else Become(p);
            Update(); _seed = rng.Unit();
        }

        /// <param name="place">0 comes in from the side. Anything else is somewhere in the yard already.</param>
        public void Begin(int place)
        {
            Gone = false; _side = rng.Unit() < .5f ? 1 : -1; float z = rng.Range(-3.5f, 7.2f), half = (Eye[2] - z) * 0.55f + 1.5f; float middle = Eye[0] - (Eye[2] - z) * Mathf.Tan(Mathf.DegToRad(Look[1])); Position = new Vector3(place == 0 ? middle - _side * half : middle + half * (-.85f + .42f * (place - 1)), 0, z); _want = rng.Unit() < .12f ? 4f : rng.Range(1.0f, 1.5f); _stop = ""; _left = rng.Range(2, 7); if (place > 0 && rng.Unit() < .6f) Stop();
            Rotation = new Vector3(0, _side * Mathf.Pi / 2 + rng.Range(-.2f, .2f), 0);
        }
        private void Stop() { _stop = Stops[rng.Int(Stops.Length)]; _left = rng.Range(4, 10); _variant = rng.Int(6); }
        public void Twirl() { if (_twirl < 0) _twirl = 0; }

        public void Act(float dt)
        {
            string now; if (Star)
            {
                if ((_nextTwirl -= dt) < 0) { _nextTwirl = rng.Range(14, 24); Twirl(); } now = _twirl >= 0 ? "twirl" : "perch"; if (_twirl >= 0 && (_twirl += dt / 2.6f) >= 1) _twirl = -1;
                float u = Math.Clamp((_twirl - .08f) / .84f, 0, 1); Rotation = new Vector3(0, _twirl < 0 ? .1f : .1f + Mathf.Tau * u * u * (3 - 2 * u), 0);
            }
            else
            {
                _left -= dt; if (_left < 0) { if (_stop == "" && Math.Abs(Position.X - Eye[0]) < 9) Stop(); else { _stop = ""; _left = rng.Range(4, 11); } }
                _speed = Mathf.MoveToward(_speed, _stop == "" ? _want : 0, dt * 2.2f); var go = Basis.Z with { Y = 0 }; Position += go.Normalized() * _speed * dt; float half = (Eye[2] - Position.Z) * 0.55f + 2.2f, middle = Eye[0] - (Eye[2] - Position.Z) * Mathf.Tan(Mathf.DegToRad(Look[1])); if ((Position.X - middle) * _side > half) Gone = true; now = _speed > .15f ? "move" : _stop == "" ? "idle" : _stop;
            }
            if (now != _doing) { _from.CopyFrom(_shown); _blend = _doing == "" ? 1 : 0; _doing = now; _t = 0; }
            _t += dt; _pose.Clear(); if (now == "move") { _phase += _speed / PoseLibrary.Stride(_speed) * dt; PoseLibrary.Move(_pose, _phase, _speed, _seed); } else PoseLibrary.Evaluate(now, _pose, _t, _seed, _variant); if (Star) _pose[Ch.Jaw] = 0; // nobody is talking here
            if (_blend < 1) { _blend = Math.Min(1, _blend + dt / .35f); float k = _blend * _blend * (3 - 2 * _blend); _pose.BlendFrom(_from, k); } _shown.CopyFrom(_pose); _rig.Apply(_pose);
        }
    }
}
