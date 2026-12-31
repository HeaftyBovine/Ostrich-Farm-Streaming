using System.Linq;
using Godot;
using OstrichFarm.Core.Config;

namespace OstrichFarm.Game.Systems;

/// <summary>Filters and adjustments for the finished picture. It draws the stage into the picture. Speech bubbles are drawn afterwards and stay clean.</summary>
public sealed partial class PictureFilter : ColorRect
{
    /// <summary>The position in this list is the number the shader knows the filter by.</summary>
    public static readonly (string Id, string Name)[] Filters =
    [
        ("none", "None"), ("film", "Warm film"), ("cinema", "Cinema"), ("mono", "Black and white"), ("sepia", "Old photo"), ("candy", "Candy"), ("dream", "Dream"), ("comic", "Comic"), ("oil", "Oil paint"), ("pixel", "Pixel art"),
        ("handheld", "Old handheld"), ("tube", "Tube TV"), ("tape", "Video tape"), ("night", "Night vision"), ("thermal", "Heat camera"), ("dots", "Newsprint"), ("sketch", "Pencil sketch"), ("blueprint", "Blueprint"), ("neon", "Neon lines"),
    ];
    public static int Number(string id) => System.Math.Max(0, System.Array.FindIndex(Filters, f => f.Id == id));

    private readonly ShaderMaterial _look = new() { Shader = GD.Load<Shader>("res://assets/shaders/filter.gdshader") };
    private SettingsService _settings = null!; private bool _bottom;

    public void Setup(SettingsService settings, SubViewport stage, bool bottom = false)
    {
        _bottom = bottom;         _settings = settings; Name = "Filter"; MouseFilter = MouseFilterEnum.Ignore; Material = _look; SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); _look.SetShaderParameter("screen", stage.GetTexture()); settings.Changed += Apply; Apply();
    }

    private void Apply()
    {
        var g = _settings.Current.Graphics; int kind = g.FilterStrength > 0 ? Number(g.Filter) : 0; bool plain = kind == 0 && g is { Brightness: 1, Contrast: 1, Saturation: 1, Warmth: 0, Vignette: 0, Grain: 0, Sharpen: 0, Fringe: 0 };
        _look.SetShaderParameter("plain", plain); _look.SetShaderParameter("see_through", _bottom || _settings.Current.SeeThrough); _look.SetShaderParameter("kind", kind); _look.SetShaderParameter("strength", g.FilterStrength); _look.SetShaderParameter("px", _bottom ? _settings.Current.Sources.BottomWidth / 1920f : System.Math.Max(_settings.Current.Broadcast.Height / 1080f, _settings.Current.Broadcast.Width / 1920f));
        _look.SetShaderParameter("grade", new Vector4(g.Brightness, g.Contrast, g.Saturation, g.Warmth)); _look.SetShaderParameter("extra", new Vector4(g.Vignette, g.Grain, g.Sharpen, g.Fringe));
    }
}
