using Godot;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.World;

/// <summary>Developer overlay: walkable area and current paths. Off by default because it appears in the broadcast.</summary>
public sealed partial class NavigationDebugView : Node3D
{
    private readonly ImmediateMesh _lines = new(), _area = new();
    private GodotNavigation _nav = null!;
    private FarmSimulation _sim = null!;

    public void Setup(GodotNavigation nav, FarmSimulation sim)
    {
        (_nav, _sim) = (nav, sim); Name = "NavigationDebug"; Visible = false;
        StandardMaterial3D Mat(Color c) => new() { AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        AddChild(new MeshInstance3D { Mesh = _area, MaterialOverride = Mat(new Color(0.2f, 0.6f, 1, 0.25f)), Position = Vector3.Up * 0.06f });
        AddChild(new MeshInstance3D { Mesh = _lines, MaterialOverride = Mat(new Color(1, 0.85f, 0.2f)), Position = Vector3.Up * 0.12f });
        nav.Baked += DrawArea;
    }

    private void DrawArea()
    {
        _area.ClearSurfaces();
        if (_nav.Mesh == null || _nav.Mesh.GetPolygonCount() == 0) return;
        var v = _nav.Mesh.GetVertices(); _area.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < _nav.Mesh.GetPolygonCount(); i++)
        {
            var p = _nav.Mesh.GetPolygon(i);
            for (int k = 2; k < p.Length; k++) { _area.SurfaceAddVertex(v[p[0]]); _area.SurfaceAddVertex(v[p[k - 1]]); _area.SurfaceAddVertex(v[p[k]]); }
        }
        _area.SurfaceEnd();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _lines.ClearSurfaces(); bool any = false;
        foreach (var o in _sim.Flock)
        {
            if (!o.Body.HasPath) continue;
            if (!any) { _lines.SurfaceBegin(Mesh.PrimitiveType.Lines); any = true; }
            var from = o.Body.Position.ToGodot();
            for (int i = o.Body.NextIndex; i < o.Body.Path.Count; i++) { var to = o.Body.Path[i].ToGodot(); _lines.SurfaceAddVertex(from); _lines.SurfaceAddVertex(to); from = to; }
        }
        if (any) _lines.SurfaceEnd();
    }
}
