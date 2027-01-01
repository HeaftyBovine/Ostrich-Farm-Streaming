using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using Godot;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Ostriches;

/// <summary>Pictures of Twitch emotes, fetched from Twitch's own picture server when one is used for the first time. Kept until the program ends. Main thread only.</summary>
public static class EmoteStore
{
    private const int Most = 400, LargestFile = 1 << 20; private sealed class Entry { public Texture2D? Picture; public bool Failed; public ulong Used; }
    private static readonly Dictionary<string, Entry> All = new(); private static readonly SemaphoreSlim Line = new(4);
    private static readonly System.Net.Http.HttpClient Web = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(10), AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = LargestFile };
    /// <summary>A picture has arrived, or will not.</summary>
    public static event Action? Changed;
    /// <summary>For tests without Twitch.</summary>
    private static string Server => Args.Value("emote-stand-in") ?? "https://static-cdn.jtvnw.net/emoticons/v2";

    /// <summary>The picture, or null while it is on its way. Missing: it will never come, so the name has to do.</summary>
    public static Texture2D? Get(string id, out bool missing)
    {
        if (!All.TryGetValue(id, out var e)) { if (All.Count >= Most) All.Remove(All.Where(x => x.Value.Picture != null || x.Value.Failed).MinBy(x => x.Value.Used).Key ?? ""); All[id] = e = new(); if (Said.IsId(id)) Load(id, e); else e.Failed = true; }
        e.Used = Time.GetTicksMsec(); missing = e.Failed; return e.Picture;
    }

    private static async void Load(string id, Entry e)
    {
        await Line.WaitAsync();
        try
        {
            var bytes = await Web.GetByteArrayAsync($"{Server}/{id}/static/light/3.0"); var image = new Image(); bool png = bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 'P';
            if (!png || image.LoadPngFromBuffer(bytes) != Error.Ok || image.GetWidth() is < 1 or > 1024 || image.GetHeight() is < 1 or > 1024) e.Failed = true; else { image.GenerateMipmaps(); e.Picture = ImageTexture.CreateFromImage(image); }
        }
        catch (Exception x) when (x is HttpRequestException or OperationCanceledException or InvalidOperationException or IOException) { e.Failed = true; GameLog.Warn("Chat", $"The picture of an emote could not be loaded: {x.Message}"); }
        finally { Line.Release(); }
        Changed?.Invoke();
    }
}

/// <summary>Wrapped, centred text with pictures in it. What viewers write is only ever drawn as letters.</summary>
public sealed partial class EmoteText : Control
{
    private Said _said = Said.Nothing; private readonly TextParagraph _p = new() { Alignment = HorizontalAlignment.Center, BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive };
    private readonly List<(int Key, string Id)> _pictures = new(); public Color Ink { get; init; } = Colors.Black;
    public bool Small { get; set; }
    public bool HasPictures => _said.Emotes.Count > 0;
    public EmoteText() => MouseFilter = MouseFilterEnum.Ignore;
    public void Set(Said said) => _said = said;

    /// <summary>Lays the text out and returns the room it needs.</summary>
    public Vector2 Fit(Font font, int size, float maxWidth)
    {
        _p.Clear(); _p.Width = -1; _pictures.Clear(); var text = new System.Text.StringBuilder(); void Flush() { if (text.Length > 0) _p.AddString(text.ToString(), font, size); text.Clear(); }
        // A message of nothing but a few emotes shows them large.
        bool only = !Small && _said.Emotes.Count is > 0 and <= 3 && _said.Text.All(c => c == ' ' || _said.At(c) != null); float high = size * (only ? 2.6f : 1.55f); int key = 0;
        foreach (char c in _said.Text)
        {
            if (_said.At(c) is not { } e) { text.Append(c); continue; }
            var picture = EmoteStore.Get(e.Emote, out bool missing); if (missing) { text.Append(e.Text); continue; }
            Flush(); float wide = picture != null ? Math.Min(3, picture.GetWidth() / (float)picture.GetHeight()) : 1; _p.AddObject(key, new Vector2(high * wide, high), InlineAlignment.Center); _pictures.Add((key++, e.Emote));
        }
        Flush(); float natural = _p.GetNonWrappedSize().X + 2, w = Math.Min(maxWidth, natural); _p.Width = w; var s = new Vector2(w, _p.GetSize().Y); CustomMinimumSize = Size = s; QueueRedraw(); return s;
    }

    public override void _Draw()
    {
        _p.Draw(GetCanvasItem(), Vector2.Zero, Ink); if (_pictures.Count == 0) return; float y = 0; int at = 0;
        for (int line = 0; line < _p.GetLineCount() && at < _pictures.Count; line++)
        {
            var keys = _p.GetLineObjects(line); float left = (_p.Width - _p.GetLineWidth(line)) / 2, ascent = _p.GetLineAscent(line);
            foreach (var k in keys) { var r = TextServerManager.GetPrimaryInterface().ShapedTextGetObjectRect(_p.GetLineRid(line), k); var (_, id) = _pictures.Find(x => x.Key == k.AsInt32()); if (EmoteStore.Get(id, out _) is { } t) DrawTextureRect(t, new Rect2(left + r.Position.X, y + ascent + r.Position.Y, r.Size), false); at++; }
            y += _p.GetLineSize(line).Y;
        }
    }
}
