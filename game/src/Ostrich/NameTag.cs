using System;
using System.Collections.Generic;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Ostriches;

/// <summary>Plate pictures in one texture array and one shared material, so any number of plates draw together.</summary>
public sealed class NameplateArt
{
    private readonly Dictionary<string, int> _layers = new();
    public ShaderMaterial? Material { get; }

    public NameplateArt(NameplateCatalog catalog)
    {
        var images = new Godot.Collections.Array<Image>();
        foreach (var p in catalog.Plates)
        {
            string path = $"res://assets/nameplates/{p.ImageName}.png";
            var img = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path)?.GetImage() : null;
            if (img == null || img.GetWidth() != 640 || img.GetHeight() != 192) { GameLog.Warn("Assets", $"The nameplate picture '{p.ImageName}' is missing or not 640x192. A plain name is shown instead."); continue; }
            if (img.IsCompressed()) img.Decompress();
            img.Convert(Image.Format.Rgba8); img.GenerateMipmaps(); _layers[p.Id] = images.Count; images.Add(img);
        }
        if (images.Count == 0) return;
        var tex = new Texture2DArray(); tex.CreateFromImages(images);
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/nameplate.gdshader"), RenderPriority = -1 };
        Material.SetShaderParameter("plates", tex);
    }
    /// <summary>True while names may be seen through buildings, because every one of them is wanted.</summary>
    public bool SeeThrough { get; private set; } private Shader? _normal, _through;
    public void Through(bool on)
    {
        if (on == SeeThrough) return; SeeThrough = on; if (Material == null) return; _normal ??= Material.Shader; _through ??= new Shader { Code = _normal.Code.Replace("depth_draw_never,", "depth_draw_never, depth_test_disabled,") }; Material.Shader = on ? _through : _normal;
    }
    public int LayerOf(string id) => _layers.GetValueOrDefault(id, -1);
}

/// <summary>A viewer's name with its plate and caption. Keeps a readable size on screen at any distance.</summary>
public sealed partial class NameTag : Node3D
{
    private const float Base = 0.0062f, PlateHeight = 3.0f, Left = 182, Right = 168; // plate height in text sizes; space for ornaments in picture pixels
    private static readonly QuadMesh Quad = new() { Size = Vector2.One, CustomAabb = new Aabb(-Vector3.One * 3, Vector3.One * 6) };
    private readonly Label3D _name = Text(1, 0), _caption = Text(3, 2);
    private readonly MeshInstance3D _plate = new() { Mesh = Quad, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
    private NameplateArt _art = null!;
    private float _textWidth, _pixel = Base;
    private bool _hasPlate, _captionFits;
    private string _captionText = "";

    private static Label3D Text(int priority, int outline) => new()
    {
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, PixelSize = Base, OutlineSize = 12, AlphaCut = Label3D.AlphaCutMode.Disabled, RenderPriority = priority, OutlineRenderPriority = outline,
        TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    /// <summary>1 is fully visible.</summary>
    public void Fade(float a)
    {
        static Color A(Color c, float a) => new(c, a);
        _name.Modulate = A(_name.Modulate, a); _name.OutlineModulate = A(_name.OutlineModulate, a); _caption.Modulate = A(_caption.Modulate, a); _caption.OutlineModulate = A(_caption.OutlineModulate, a); _plate.SetInstanceShaderParameter("opacity", a);
    }

    public void Setup(NameplateArt art) { _art = art; AddChild(_plate); AddChild(_name); AddChild(_caption); _plate.MaterialOverride = art.Material; }

    public void Show(string name, int fontSize, (NameplateDefinition Plate, string Caption)? plate, bool captions)
    {
        int layer = plate is { } p ? _art.LayerOf(p.Plate.Id) : -1; _hasPlate = layer >= 0 && _art.Material != null;
        _name.Text = name; _name.FontSize = fontSize; _caption.FontSize = Math.Max(10, fontSize * 5 / 9);
        _name.Modulate = new Color(_hasPlate ? plate!.Value.Plate.Text : "#fffaf0"); _name.OutlineModulate = _hasPlate ? new Color(plate!.Value.Plate.Outline) : new Color(0.12f, 0.10f, 0.08f, 0.85f); _name.OutlineSize = _hasPlate ? 8 : 12;
        _captionText = _hasPlate && captions ? plate!.Value.Caption : ""; _caption.Text = _captionText; _caption.Modulate = new Color("#fffaf0"); _caption.OutlineModulate = new Color(0.10f, 0.09f, 0.08f, 0.95f);
        _name.Font = _caption.Font = Fonts.Names; _textWidth = Fonts.Names.GetStringSize(name, HorizontalAlignment.Left, -1, fontSize).X;
        if (_hasPlate) _plate.SetInstanceShaderParameter("layer", (float)layer);
        Resize(_pixel);
    }

    /// <summary>Size in label pixels, without the scale.</summary>
    private Vector2 Extent
    {
        get
        {
            if (!_hasPlate) return new Vector2(_textWidth, _name.FontSize * 1.1f);
            float h = _name.FontSize * PlateHeight, k = h / 192; return new Vector2(Math.Max(448 * k, _textWidth + (Left + Right) * k), h * .62f + (_captionText != "" ? _name.FontSize * .55f : 0));
        }
    }

    private void Resize(float pixel)
    {
        _pixel = pixel; _name.PixelSize = _caption.PixelSize = pixel;
        _caption.Offset = new Vector2(0, -_name.FontSize * 1.22f);
        if (_hasPlate) { float h = _name.FontSize * PlateHeight, k = h / 192; _plate.SetInstanceShaderParameter("shape", new Vector3(Extent.X, h, (Right - Left) / 2 * k) * pixel); }
    }

    /// <summary>Screen rectangle of the tag, after adjusting its size to the distance. Null when it is behind the camera or outside the picture.</summary>
    public Rect2? Fit(Camera3D camera, Vector2 screen)
    {
        var at = GlobalPosition; _up = camera.GlobalBasis.Y; if (camera.IsPositionBehind(at)) return null;
        var c = camera.UnprojectPosition(at); float metre = camera.UnprojectPosition(at + camera.GlobalBasis.Y).DistanceTo(c), natural = _name.FontSize * Base * (_metre = metre), tall = Math.Max(screen.Y, screen.X * 0.5625f); // a flat strip gets names as large as a normal picture
        // Near names would fill the screen and far ones would be specks, so the size on screen is kept in a narrow band.
        float band = _name.FontSize / 36f * tall, pixel = Base * Math.Clamp(natural, 0.017f * band, 0.030f * band) / Math.Max(natural, 0.01f);
        if (Math.Abs(pixel - _pixel) > _pixel * 0.01f) Resize(pixel);
        // Too small to read: the plate alone says enough.
        _captionFits = _captionText != "" && _caption.FontSize * pixel * metre > 0.0115f * tall;
        var size = Extent * pixel * metre; HalfHeight = size.Y / 2 / metre; _base = Above ? Math.Max(0, HalfHeight - 0.15f) : 0; var rect = new Rect2(c - size / 2 - new Vector2(0, _base * metre), size);
        return rect.Intersects(new Rect2(Vector2.Zero, screen)) ? rect : null;
    }

    /// <summary>Stands on top of the head. For small ostriches, whose names are much larger than they are.</summary>
    public bool Above { get; set; } private float _base;
    /// <summary>In metres.</summary>
    public float HalfHeight { get; private set; }
    private float _lift, _liftTo, _metre = 1; private Vector3 _up = Vector3.Up;
    /// <summary>Upwards on the picture, in pixels.</summary>
    public void LiftTo(float pixels) { _liftTo = pixels / Math.Max(1, _metre) + _base; if (!Shown && _lift != _liftTo) { _lift = _liftTo; Put(); } }
    private void Put() => _name.Position = _caption.Position = _plate.Position = GlobalBasis.Inverse() * (_up * _lift);
    /// <summary>For the acceptance test: where the name is drawn, above the place where it belongs.</summary>
    public float DrawnAbove => _name.Position.Length();
    public Vector3 Lifted => _up * _lift;
    public override void _Process(double delta)
    {
        // Without depth, names are also seen through walls and trees. The plate has its own switch in the shared material.
        if (_name.NoDepthTest != _art.SeeThrough) _name.NoDepthTest = _caption.NoDepthTest = _art.SeeThrough; if (_lift == 0 && _liftTo == 0) return;
        _lift = Mathf.Lerp(_lift, _liftTo, 1 - MathF.Exp(-(float)delta * 9)); if (Math.Abs(_lift - _liftTo) < 0.002f) _lift = _liftTo; Put();
    }

    /// <summary>Name, plate and caption always appear and disappear together.</summary>
    public bool Shown { get => _name.Visible; set { _name.Visible = value; _plate.Visible = value && _hasPlate; _caption.Visible = value && _captionFits; } }
}
