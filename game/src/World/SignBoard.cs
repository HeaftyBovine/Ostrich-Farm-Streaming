using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.World;

/// <summary>All writing in the world on screen. Click one in the preview to edit it.</summary>
public sealed partial class SignBoard : Node3D
{
    private sealed class Sign { public required Node3D Root; public required Vector2 Half; public YardObject? Carrier; public Transform3D Home; }
    private readonly Dictionary<string, Sign> _signs = new(); private readonly MeshInstance3D _frame = new() { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
    private TextBook _book = null!; private FarmScene _scene = null!; private VehicleYard _yard = null!;
    public string? SelectedId { get; private set; }
    public event Action? SelectionChanged;
    public int Count => _signs.Count;

    public void Setup(TextBook book, FarmScene scene, VehicleYard yard)
    {
        (_book, _scene, _yard) = (book, scene, yard); Name = "Signs"; AddChild(_frame); _frame.MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1, 0.85f, 0.35f, 0.9f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        book.Changed += _ => Build(); scene.WorldChanged += Build; Fonts.Changed += Build; yard.Yard.WasReset += () => { foreach (var s in _signs.Values) s.Root.Transform = s.Home; }; Build();
    }

    private void Build()
    {
        foreach (var s in _signs.Values) s.Root.QueueFree(); _signs.Clear();
        foreach (var t in _book.In(_scene.World.Id)) if (!t.Hidden && t.Text.Trim() != "") _signs[t.Id] = Make(t);
        if (SelectedId != null && !_signs.ContainsKey(SelectedId)) Select(null); else Frame();
    }

    private Sign Make(WorldText t)
    {
        const int px = 96; var root = new Node3D { Name = "Text", Position = new Vector3(t.Position[0], t.Position[1], t.Position[2]), RotationDegrees = new Vector3(t.Tilt, t.Yaw, 0), RotationOrder = EulerOrder.Yxz }; AddChild(root);
        var font = Fonts.Get(t.Font != "" ? t.Font : Fonts.SignFont(_scene.World.SignFont)); float pixel = t.Size / (px * 0.72f); string text = t.Text.Replace("\\n", "\n"); var size = font.GetMultilineStringSize(text, HorizontalAlignment.Center, -1, px); var half = size * pixel / 2;
        for (int side = 0; side < (t.BothSides ? 2 : 1); side++)
            root.AddChild(new Label3D { Text = text, Font = font, FontSize = px, PixelSize = pixel, Modulate = new Color(t.Color), OutlineModulate = new Color(t.Outline == "" ? t.Color : t.Outline), OutlineSize = t.Outline == "" ? 0 : 14, HorizontalAlignment = HorizontalAlignment.Center, DoubleSided = false, NoDepthTest = false, RotationDegrees = new Vector3(0, side * 180, 0), Position = new Vector3(0, 0, side == 0 ? 0.012f : -(t.Board != "" ? 0.1f : 0.7f) - 0.012f), TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, RenderPriority = -2, OutlineRenderPriority = -3 });
        if (t.Board != "")
        {
            half += new Vector2(t.Size * 0.45f, t.Size * 0.12f); var wood = new StandardMaterial3D { AlbedoColor = new Color(t.Board), Roughness = 1 }; root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(half.X * 2, half.Y * 2, 0.07f), Material = wood }, Position = new Vector3(0, 0, -0.04f) });
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(half.X * 2 + 0.09f, half.Y * 2 + 0.09f, 0.05f), Material = new StandardMaterial3D { AlbedoColor = new Color(t.Board).Darkened(0.4f), Roughness = 1 } }, Position = new Vector3(0, 0, -0.055f) });
        }
        return new Sign { Root = root, Half = half, Home = root.Transform, Carrier = _yard.Carrier(root.Position) };
    }

    public void Select(string? id) { if (id != null && !_signs.ContainsKey(id) && _book.Get(id) == null) id = null; if (SelectedId == id) return; SelectedId = id; Frame(); SelectionChanged?.Invoke(); }

    /// <summary>A thin frame around the selected text.</summary>
    private void Frame()
    {
        if (SelectedId == null || !_signs.TryGetValue(SelectedId, out var s)) { _frame.Visible = false; return; }
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles); var h = s.Half + Vector2.One * 0.1f; const float w = 0.035f;
        void Bar(float x0, float y0, float x1, float y1) { foreach (var (x, y) in new[] { (x0, y0), (x1, y0), (x1, y1), (x0, y0), (x1, y1), (x0, y1) }) st.AddVertex(new Vector3(x, y, 0.03f)); }
        Bar(-h.X, h.Y - w, h.X, h.Y); Bar(-h.X, -h.Y, h.X, -h.Y + w); Bar(-h.X, -h.Y, -h.X + w, h.Y); Bar(h.X - w, -h.Y, h.X, h.Y); _frame.Mesh = st.Commit(); _frame.Visible = true;
    }

    public override void _Process(double delta)
    {
        Visible = !_scene.Bare;
        foreach (var s in _signs.Values) if (s.Carrier is { Down: true } c) s.Root.Transform = _yard.Delta(c) * s.Home;
        if (_frame.Visible && SelectedId != null && _signs.TryGetValue(SelectedId, out var sel)) _frame.Transform = sel.Root.Transform;
    }

    public (string Id, float Distance)? HitTest(Vector3 origin, Vector3 dir)
    {
        (string, float)? best = null; if (_scene.Bare) return null;
        foreach (var (id, s) in _signs)
        {
            var inv = s.Root.Transform.AffineInverse(); var o = inv * origin; var d = inv.Basis * dir; if (Math.Abs(d.Z) < 1e-4f) continue; float t = -o.Z / d.Z; if (t <= 0) continue; var p = o + d * t; float m = 0.06f + t * 0.004f;
            if (Math.Abs(p.X) < s.Half.X + m && Math.Abs(p.Y) < s.Half.Y + m && (best == null || t < best.Value.Item2)) best = (id, t);
        }
        return best;
    }
}
