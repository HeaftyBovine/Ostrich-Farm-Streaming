using System.Threading.Tasks;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Game.Ostriches;

namespace OstrichFarm.Game.Systems;

/// <summary>Photographs every nameplate exactly as the farm draws it:  godot --path game -- --nameplate-sheet=FILE.png</summary>
public sealed partial class NameplateSheet : Node
{
    public async Task Run(string file, NameplateCatalog catalog)
    {
        var vp = new SubViewport { Size = new Vector2I(1500, 1240), OwnWorld3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Msaa3D = Viewport.Msaa.Msaa4X }; AddChild(vp);
        vp.AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("#8fa86c") } });
        var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 12.4f, Position = new Vector3(0, 0, 10) }; vp.AddChild(cam);
        var art = new NameplateArt(catalog); string[] names = ["Jo", "TurboNoodle", "Extremely_Long_Name_25char"]; int row = 0;
        foreach (var p in catalog.Plates)
        {
            for (int i = 0; i < 3; i++)
            {
                var t = new NameTag { Position = new Vector3(i == 0 ? -5.6f : i == 1 ? -1.9f : 3.3f, 5.6f - row * 0.8f, 0) }; vp.AddChild(t); t.Setup(art);
                t.Show(i == 1 ? p.Name : names[i], 36, (p, p.Caption.Replace("{raider}", "SomeStreamer")), true); t.Fit(cam, vp.Size); t.Shown = true;
            }
            row++;
        }
        for (int f = 0; f < 4; f++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        vp.GetTexture().GetImage().SavePng(file); GetTree().Quit();
    }
}
