using System;
using System.Collections.Generic;
using Godot;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Systems;
using OstrichFarm.Game.World;
using Bird = OstrichFarm.Core.Simulation.Ostrich;

namespace OstrichFarm.Game.Ostriches;

/// <summary>The body of an ostrich: model, style, colours and what it wears. It does not move by itself.</summary>
public partial class OstrichFigure : Node3D
{
    protected MeshInstance3D _mesh = null!; protected OstrichRig _rig = null!; protected Skeleton3D _skeleton = null!; private AssetLibrary _assets = null!; private CosmeticCatalog _catalog = null!;
    protected readonly Dictionary<CosmeticSlot, MeshInstance3D> _worn = new(); private OstrichLook _look = null!; private MeshInstance3D? _inside; private bool _selected; private Appearance? _appearance; private int _wardrobeVersion = -1;
    public OstrichProfile Profile { get; private set; } = null!;
    /// <summary>Height of the hat or head above the ground.</summary>
    protected float Top { get; private set; } = 2.95f;
    protected virtual bool Fading => false;
    protected virtual void Dressed() { }

    protected void Build(OstrichProfile who, PackedScene model, OstrichLook look, AssetLibrary assets, CosmeticCatalog catalog)
    {
        (Profile, _assets, _catalog) = (who, assets, catalog); var root = model.Instantiate<Node3D>(); AddChild(root);
        _mesh = AssetLibrary.Find<MeshInstance3D>(root) ?? throw new InvalidOperationException("ostrich.glb contains no mesh"); _skeleton = AssetLibrary.Find<Skeleton3D>(root) ?? throw new InvalidOperationException("ostrich.glb contains no skeleton");
        _rig = new OstrichRig(_skeleton); _mesh.Layers = _seen; _mesh.ExtraCullMargin = 1.2f; SetLook(look);
    }
    /// <summary>The same body for somebody else.</summary>
    protected void Become(OstrichProfile who) { Profile = who; _appearance = null; _wardrobeVersion = -1; }
    /// <summary>Follows changes of colours and cosmetics.</summary>
    protected void Update() { if (!ReferenceEquals(_appearance, Profile.Appearance)) Refresh(); if (_wardrobeVersion != Profile.Wardrobe.Version) Dress(); }

    private uint _seen = Layers.Both;
    /// <summary>Which cameras see it.</summary>
    protected uint SeenBy { set { if (_seen == value) return; _seen = value; _mesh.Layers = value; if (_inside != null) _inside.Layers = value; foreach (var m in _worn.Values) m.Layers = value; } }

    protected void Paint()
    {
        _mesh.MaterialOverride = Fading ? _look.Faded : _look.Solid; _mesh.CastShadow = Fading || !_look.Shadow ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
        if (_inside != null) { _inside.MaterialOverride = Fading ? _look.InsideFaded : _look.InsideSolid; _inside.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; }
        foreach (var m in _worn.Values) m.MaterialOverride = Fading ? _look.WornFaded : _look.WornSolid;
    }

    /// <summary>Changes the style. Pose, colours, cosmetics and name stay as they are.</summary>
    public void SetLook(OstrichLook look)
    {
        if (ReferenceEquals(look, _look)) return; _look = look; _mesh.Mesh = look.Body; _mesh.Skin = look.Skin; _inside?.QueueFree(); _inside = null;
        if (look.Inside != null) { _inside = new MeshInstance3D { Mesh = look.Inside, Skin = look.InsideSkin, ExtraCullMargin = 1.2f, Layers = _seen }; _skeleton.AddChild(_inside); _inside.Skeleton = new NodePath(".."); }
        Paint(); Refresh(); Selected = _selected; if (_wardrobeVersion >= 0) Dress();
    }

    public bool Selected { get => _selected; set { _selected = value; Each("highlight", value ? 1f : 0f); } }
    private void Each(string name, Variant value) { _mesh.SetInstanceShaderParameter(name, value); _inside?.SetInstanceShaderParameter(name, value); }

    private void Refresh()
    {
        var a = _appearance = Profile.Appearance;
        Scale = new Vector3(a.BodyScale, a.BodyScale * a.HeightScale, a.BodyScale);
        void C(string n, string hex) => Each(n, new Color(hex));
        C("feather_color", a.Feather); C("plume_color", a.Plume); C("neck_color", a.Neck); C("leg_color", a.Legs); C("beak_color", a.Beak);
        Each("feather_variation", a.FeatherVariation);
    }

    /// <summary>Shows exactly what the wardrobe says is worn, and nothing else.</summary>
    private void Dress()
    {
        var w = Profile.Wardrobe; _wardrobeVersion = w.Version;
        foreach (var m in _worn.Values) m.QueueFree();
        _worn.Clear(); float top = 2.95f;
        foreach (var (slot, id) in w.Worn)
        {
            if (_catalog.Get(id) is not { } item || _assets.Cosmetic(item.ModelName) is not { } c) continue;
            var m = new MeshInstance3D
            {
                Mesh = _look.Wear(c.Mesh), Skin = c.Skin, MaterialOverride = Fading ? _look.WornFaded : _look.WornSolid, ExtraCullMargin = 1.2f, Layers = _seen,
                CastShadow = !_look.Shadow || slot is CosmeticSlot.Glasses or CosmeticSlot.Neck ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On,
            };
            _skeleton.AddChild(m); m.Skeleton = new NodePath("..");
            _worn[slot] = m; top = Math.Max(top, c.Mesh.GetAabb().End.Y);
        }
        Each("hide_crest", _worn.ContainsKey(CosmeticSlot.Hat) ? 1f : 0f);
        Top = top; Dressed();
    }

}

/// <summary>Draws one ostrich. Reads simulation state and never writes to it.</summary>
public sealed partial class OstrichView : OstrichFigure
{
    private const float BlendSeconds = 0.35f;
    private readonly Pose _pose = new(), _from = new(), _shown = new();
    private readonly NameTag _tag = new();
    private NameplateService _plates = null!;
    private NameplateSettings _nameSettings = new();
    private string _shownName = "";
    private int _plateVersion = -1;
    private string _animation = "";
    private float _time, _blend = 1, _phase, _seed, _pending;
    private int _variant, _skip;


    /// <summary>On the barn or on the way up.</summary>
    public bool OnRoof { get; private set; }
    private float _faded;
    public Bird Bird { get; private set; } = null!;

    /// <summary>0 is normal, 1 is invisible. Used while somebody else has the fence.</summary>
    public void Fade(float amount)
    {
        if (amount == _faded) return;
        bool was = _faded > 0.001f, now = amount > 0.001f; _faded = amount; _tag.Fade(1 - amount); _low?.Fade(1 - amount);
        if (was == now) return;
        Paint();
    }

    protected override bool Fading => _faded > 0.001f;
    // The name moves up to clear tall hats and balloons.
    protected override void Dressed() { _tag.Position = new Vector3(0, Top + 0.17f, 0.35f); if (_low != null) _low.Position = _tag.Position; }
    /// <summary>The name for the bottom overlay source. Names are sized for one camera, so a second camera needs its own.</summary>
    private NameTag? _low; private NameplateArt _art = null!;
    public void SetBottomName(bool on)
    {
        if (on == (_low != null)) return; if (!on) { _low!.QueueFree(); _low = null; return; }
        _low = new NameTag(); AddChild(_low); _low.Setup(_art); _low.Position = _tag.Position; Layers.Set(_low, Layers.OnlyBottom); Label(); _low.Shown = false;
    }
    public void Setup(Bird bird, PackedScene model, OstrichLook look, AssetLibrary assets, CosmeticCatalog catalog, NameplateService plates, NameplateArt art)
    {
        _plates = plates; Bird = bird; Name = "Ostrich"; Build(bird.Profile, model, look, assets, catalog);
        _seed = new Rng(Rng.StableHash(bird.Id)).Unit(); _phase = _seed; _skip = (int)(_seed * 97);
        AddChild(_tag); _tag.Setup(_art = art);
    }

    public void ApplySettings(NameplateSettings s) { _nameSettings = s; Label(); if (!s.Visible) { _tag.Shown = false; if (_low != null) _low.Shown = false; } }

    private void Label()
    {
        var p = Bird.Profile; _plateVersion = p.Plates.Version; _shownName = p.DisplayName;
        foreach (var tag in new[] { _tag, _low }) { if (tag == null) continue; tag.Show(p.DisplayName, _nameSettings.FontSize, _nameSettings.ShowPlates ? _plates.Resolve(p.Plates) : null, _nameSettings.ShowCaptions); if (_faded > 0) tag.Fade(1 - _faded); }
    }

    private static bool InView(Plane[] planes, Vector3 at, float reach) { foreach (var p in planes) if (p.DistanceTo(at) > reach) return false; return true; }
    public void Sync(float dt, Plane[] planes, Vector3 camera, float fullRateDistance)
    {
        var b = Bird.Body;
        Update();
        if (_shownName != Bird.Profile.DisplayName || _plateVersion != Bird.Profile.Plates.Version) Label();
        Position = b.Position.ToGodot() + Vector3.Up * b.Bounce;
        // Bounced by the vehicle: a turn and a wobble, no harm done.
        Rotation = new Vector3(-b.Slope * 0.95f - b.Tumble, b.Yaw + b.Spin * 1.6f + b.Twirl, b.Spin * 0.45f);
        if (Bird.Carried || _sway.LengthSquared() > 1e-5f) Swing(dt);
        // The bottom overlay has no barn, so nobody may float where it would be.
        OnRoof = b.Raised && Bird.Behavior.Current?.Roof != null; SeenBy = OnRoof ? 1u : Layers.Both;

        // Time always advances, so skipped birds stay in step with their movement when they are next posed.
        _pending += dt;
        var eye = Position + Vector3.Up * 1.4f;
        bool visible = InView(planes, eye, 1.6f);
        int every = !visible ? 12 : camera.DistanceTo(eye) > fullRateDistance ? 3 : 1;
        if (b.Raised || b.Dazed || Bird.Abducted || Bird.Carried || _low != null && b.Position.Z > 1) every = 1;
        if (++_skip % every != 0) return;
        Animate(_pending); _pending = 0;
    }

    private Vector3 _sway, _swayBy, _was; private bool _hung; private const float Pinch = 1.75f;
    /// <summary>Hangs from the back and swings behind the hand that carries it.</summary>
    private void Swing(float dt)
    {
        dt = Math.Min(dt, 0.05f); var at = Position; var v = _hung && Bird.Carried && dt > 0 ? (at - _was) / dt : Vector3.Zero; _was = at; _hung = Bird.Carried; var goal = Bird.Carried ? new Vector3(-v.Z, 0, v.X).LimitLength(7) * -0.09f : Vector3.Zero;
        _swayBy += ((goal - _sway) * 60 - _swayBy * 6) * dt; _sway += _swayBy * dt; if (!Bird.Carried && _sway.Length() < 0.01f && _swayBy.Length() < 0.05f) _sway = _swayBy = Vector3.Zero; if (_sway.Length() < 1e-4f) return;
        var q = new Basis(_sway.Normalized(), _sway.Length()); var up = Vector3.Up * Pinch; Transform = new Transform3D(q * Basis, at + up - q * up);
    }

    private void Animate(float dt)
    {
        var body = Bird.Body; float v = body.Speed / Bird.Profile.Appearance.BodyScale;
        string wanted = Bird.Carried ? "held" : body.Hopping || body.Dazed || Bird.Abducted ? "jump" : body.Climbing ? "climb" : body.Twirling ? "twirl" : v > 0.25f ? "move" : Bird.Behavior.Animation;
        if (wanted != _animation)
        {
            _from.CopyFrom(_shown); _blend = _animation == "" ? 1 : 0; _animation = wanted; _time = 0;
            _variant = (int)(Bird.Rng.NextULong() % 6);
        }
        _time += dt; _phase += v / PoseLibrary.Stride(v) * dt;
        _pose.Clear();
        if (wanted == "held") PoseLibrary.Held(_pose, _time, _seed, Math.Min(1, _swayBy.Length() * .5f)); else if (wanted == "jump") PoseLibrary.Jump(_pose, body.Hopping ? body.HopProgress : 0.45f + 0.12f * Mathf.Sin(_time * 14), _time); else if (wanted == "move") PoseLibrary.Move(_pose, _phase, v, _seed); else PoseLibrary.Evaluate(wanted, _pose, _time, _seed, _variant);
        // Getting up and lying down take longer than changing a gesture.
        float seconds = Math.Abs(_from[Ch.BodyY] - _pose[Ch.BodyY]) > .4f ? .8f : BlendSeconds;
        if (_blend < 1) { _blend = Math.Min(1, _blend + dt / seconds); float k = _blend * _blend * (3 - 2 * _blend); _pose.BlendFrom(_from, k); }
        _shown.CopyFrom(_pose);
        _rig.Apply(_pose);
    }

    /// <summary>
    /// Screen rectangle the nameplate would occupy, or null when it should not be shown at all.
    /// </summary>
    public (Rect2 Rect, float Distance)? NameplateArea(Camera3D camera, Vector2 screen, bool bottom, float limit)
    {
        var tag = bottom ? _low : _tag; if (!_nameSettings.Visible || tag == null || bottom && OnRoof) return null;
        // Whoever is on the fence always has a name. At the very lowest setting nobody else has.
        float d = bottom ? 30 - tag.GlobalPosition.Z : camera.GlobalPosition.DistanceTo(tag.GlobalPosition); bool star = Bird.Body.Raised && !OnRoof; if (!star && (limit < 0 || d > limit && !Selected && !OnRoof)) return null;
        return tag.Fit(camera, screen) is { } rect ? (rect, star || Selected && !bottom ? 0 : d) : null;
    }
    /// <summary>Moves the name up on the picture by this much, so that it does not cover another one.</summary>
    public void LiftName(bool bottom, float pixels) => (bottom ? _low : _tag)?.LiftTo(pixels);

    /// <summary>Where a speech bubble should point: just above the name.</summary>
    public Vector3 SpeechAnchor => _tag.GlobalPosition + _tag.Lifted + Vector3.Up * 0.24f;
    public bool BottomNameShown { get => _low?.Shown == true; set { if (_low != null) _low.Shown = value; } }
    public float NameDrawnAbove => _tag.DrawnAbove;
    public bool NameplateShown { get => _tag.Shown; set => _tag.Shown = value; }

    /// <summary>Distance along a ray to this ostrich, or null. Used for click selection in the preview.</summary>
    public float? HitTest(Vector3 origin, Vector3 dir)
    {
        var pts = Geometry3D.GetClosestPointsBetweenSegments(origin, origin + dir * 300, Position + Vector3.Up * 0.4f, Position + Vector3.Up * 2.5f);
        return pts[0].DistanceTo(pts[1]) < 0.6f ? origin.DistanceTo(pts[0]) : null;
    }
}
