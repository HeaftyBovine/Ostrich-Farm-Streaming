using System.IO;
using System.Threading.Tasks;
using Godot;
using OstrichFarm.Game.Ostriches;

namespace OstrichFarm.Game.Systems;

/// <summary>Renders every animation at several moments for visual review:  godot --path game -- --pose-sheet=OUTPUT_DIR</summary>
public sealed partial class PoseSheet : Node
{
    private static readonly (string Name, float[] T, int Variant)[] Rows =
    [
        ("idle", [0.5f, 1.5f, 3], 0), ("move:1.3", [0, .17f, .33f, .5f, .67f, .83f], 0), ("move:4.2", [0, .17f, .33f, .5f, .67f, .83f], 0), ("move:7.5", [0, .17f, .33f, .5f, .67f, .83f], 0),
        ("rest", [2, 4], 0), ("sleep", [3, 9], 0), ("eat", [.8f, 1.2f, 1.5f, 2.6f], 0), ("drink", [.8f, 1.5f, 3.0f], 0), ("peck", [.8f, 1.2f, 1.5f, 2.6f], 0), ("investigate", [2, 4], 0), ("stretch", [1, 2.5f], 0),
        ("preen", [1.5f, 2.2f], 0), ("dust_bathe", [1.5f, 2, 2.6f], 0), ("dance", [1, 1.5f, 2], 0), ("dance", [1, 1.25f, 1.5f], 1), ("dance", [1, 1.25f, 1.5f], 2), ("socialize", [1, 2], 0), ("observe", [2, 4], 0), ("alert", [1], 0), ("flap", [1, 1.12f, 1.24f], 0), ("kick", [.4f, .65f, 1.0f], 0),
    ];

    public async Task Run(string dir, int only = -1)
    {
        Directory.CreateDirectory(dir);
        var vp = new SubViewport { Size = new Vector2I(1500, 420), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Msaa4X }; AddChild(vp);
        var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("#a9bd8c"), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = .6f };
        vp.AddChild(new WorldEnvironment { Environment = env }); vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50, 30, 0), ShadowEnabled = true });
        vp.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(60, 20) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("#8fa86c") } });
        var cam = new Camera3D { Fov = 18, Position = new Vector3(0, 2.6f, 26), RotationDegrees = new Vector3(-2.6f, 0, 0) }; vp.AddChild(cam);
        var model = GD.Load<PackedScene>("res://assets/models/ostrich.glb"); var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/ostrich.gdshader") };
        var birds = new (Node3D Root, OstrichRig Rig)[8];
        for (int i = 0; i < 8; i++) { var r = model.Instantiate<Node3D>(); vp.AddChild(r); AssetLibrary.Find<MeshInstance3D>(r)!.MaterialOverride = mat; birds[i] = (r, new OstrichRig(AssetLibrary.Find<Skeleton3D>(r)!)); }
        int n = 0;
        foreach (var (name, times, variant) in Rows)
        {
            for (int i = 0; i < 8; i++)
            {
                birds[i].Root.Position = new Vector3((i - 3.5f) * 3.6f, 0, 0); var p = new Pose(); float t = times[i % times.Length];
                if (name.StartsWith("move:")) PoseLibrary.Move(p, t, float.Parse(name[5..], System.Globalization.CultureInfo.InvariantCulture), .4f); else PoseLibrary.Evaluate(name, p, t, .4f, variant);
                birds[i].Rig.Apply(p); birds[i].Root.RotationDegrees = new Vector3(0, i < times.Length ? 75 : i < times.Length * 2 ? 20 : 150, 0);
            }
            for (int f = 0; f < 3; f++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            vp.GetTexture().GetImage().SavePng(Path.Combine(dir, $"{n++:00}-{name.Replace(':', '-')}.png"));
        }
        GetTree().Quit();
    }
}
