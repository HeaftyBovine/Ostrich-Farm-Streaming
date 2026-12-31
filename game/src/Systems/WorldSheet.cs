using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Persistence;
using OstrichFarm.Game.World;

namespace OstrichFarm.Game.Systems;

/// <summary>Photographs worlds and transitions: --world-sheet=DIR [--only=id,id] [--thumbs] [--effects]. --thumbs also writes the pictures for the control window.</summary>
public sealed partial class WorldSheet : Node
{
    public async Task Run(string dir, WorldCatalog catalog, SceneConfig config, AssetLibrary assets, string defaults)
    {
        try
        {
            Directory.CreateDirectory(dir); GetWindow().Size = new Vector2I(960, 540); string file = Path.Combine(Path.GetTempPath(), $"world-sheet-{System.Environment.ProcessId}.db"); using var db = new Database(file, _ => { });
            var settings = new SettingsService(db, defaults); var scene = new FarmScene(); AddChild(scene); GetViewport().Msaa3D = Viewport.Msaa.Msaa2X;
            var only = Args.Value("only")?.Split(','); var cam = new Camera3D(); AddChild(cam); var shot = config.Cameras.First(c => c.Name == (Args.Value("view") ?? "Overview")); var home = config.Cameras[0]; cam.Position = new Vector3(shot.Position[0], shot.Position[1], shot.Position[2]); cam.RotationDegrees = new Vector3(shot.Rotation[0], shot.Rotation[1], shot.Rotation[2]); cam.Fov = shot.Fov; cam.Far = 600; cam.Current = true;
            scene.Setup(config, assets, settings, catalog.Get("farm")!);
            var layer = new CanvasLayer(); AddChild(layer); var fx = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/transitions.gdshader") }; var curtain = new ColorRect { Material = fx, Visible = false }; curtain.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect); layer.AddChild(curtain);
            async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
            foreach (var w in catalog.Worlds.Where(w => only == null || only.Contains(w.Id)))
            {
                if (Args.Has("effects"))
                {
                    curtain.Visible = true; fx.SetShaderParameter("kind", w.Transition); fx.SetShaderParameter("aspect", 960f / 540);
                    foreach (var t in new[] { 0.1f, 0.2f, 0.3f, 0.5f, 0.72f }) { fx.SetShaderParameter("t", t); await Frames(2); GetViewport().GetTexture().GetImage().SaveJpg(Path.Combine(dir, $"fx-{w.Transition:00}-{(int)(t * 100):00}.jpg"), 0.9f); }
                    continue;
                }
                scene.SetWorld(w); await Frames(6); var img = GetViewport().GetTexture().GetImage(); img.SaveJpg(Path.Combine(dir, w.Id + ".jpg"), 0.92f);
                if (Args.Has("thumbs")) { img.Resize(384, 216, Image.Interpolation.Lanczos); img.SaveJpg(ProjectSettings.GlobalizePath($"res://assets/ui/worlds/{w.Id}.jpg"), 0.88f); }
                GD.Print("world ", w.Id);
            }
        }
        catch (Exception e) { GD.PrintErr(e.ToString()); }
        OS.Kill(OS.GetProcessId()); // a tool run: nothing to save, and a normal quit waits for the video driver
    }
}
