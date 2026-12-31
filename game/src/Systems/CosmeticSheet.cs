using System.IO;
using System.Threading.Tasks;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Model;
using OstrichFarm.Game.Ostriches;

namespace OstrichFarm.Game.Systems;

/// <summary>Photographs every cosmetic on a standing ostrich:  godot --path game -- --cosmetic-sheet=OUTPUT_DIR [--pose=eat]</summary>
public sealed partial class CosmeticSheet : Node
{
    public async Task Run(string dir, CosmeticCatalog catalog, AssetLibrary assets)
    {
        Directory.CreateDirectory(dir);
        var vp = new SubViewport { Size = new Vector2I(400, 300), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Msaa4X }; AddChild(vp);
        vp.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("#b7c9a0"), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = .55f, TonemapMode = Godot.Environment.ToneMapper.Filmic, TonemapWhite = 3.2f } });
        vp.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-48, 35, 0), LightEnergy = 1.1f, ShadowEnabled = true });
        var cam = new Camera3D { Fov = 24 }; vp.AddChild(cam);
        var model = GD.Load<PackedScene>("res://assets/models/ostrich.glb"); var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/ostrich.gdshader") };
        string pose = Args.Value("pose") ?? "idle"; float t = float.Parse(Args.Value("time") ?? "0.5", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var item in catalog.Items)
        {
            if (assets.Cosmetic(item.ModelName) is not { } c) continue;
            var root = model.Instantiate<Node3D>(); vp.AddChild(root); var mesh = AssetLibrary.Find<MeshInstance3D>(root)!; mesh.MaterialOverride = mat; mesh.SetInstanceShaderParameter("hide_crest", item.Slot == CosmeticSlot.Hat ? 1f : 0f);
            var sk = AssetLibrary.Find<Skeleton3D>(root)!; var m = new MeshInstance3D { Mesh = c.Mesh, Skin = c.Skin, MaterialOverride = assets.PropMaterial }; sk.AddChild(m); m.Skeleton = new NodePath("..");
            var p = new Pose(); if (pose.StartsWith("move")) PoseLibrary.Move(p, t, 4.2f, .4f); else PoseLibrary.Evaluate(pose, p, t, .4f, 0); if (pose == "idle") p.Clear(); new OstrichRig(sk).Apply(p);
            bool whole = item.Slot == CosmeticSlot.Back || pose != "idle";
            for (int k = 0; k < 2; k++)
            {
                float yaw = Mathf.DegToRad(whole ? (k == 0 ? 60 : 205) : (k == 0 ? 25 : 100)); var look = whole ? new Vector3(0, 1.55f, 0) : item.Slot == CosmeticSlot.Neck ? new Vector3(0, 1.98f, .68f) : new Vector3(0, 2.74f, .74f);
                cam.Position = look + new Vector3(Mathf.Sin(yaw), whole ? .32f : .12f, Mathf.Cos(yaw)) * (whole ? 6.6f : item.Slot == CosmeticSlot.Neck ? 3.2f : 2.1f); cam.LookAt(look);
                for (int f = 0; f < 2; f++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                vp.GetTexture().GetImage().SavePng(Path.Combine(dir, $"{(int)item.Slot}-{item.Id}-{k}.png"));
            }
            root.Free();
        }
        GetTree().Quit();
    }
}
