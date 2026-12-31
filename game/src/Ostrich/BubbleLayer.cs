using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Ostriches;

/// <summary>Speech bubbles, drawn over the scene so they stay sharp and never leave the picture.</summary>
public sealed partial class BubbleLayer : CanvasLayer
{
    private readonly Dictionary<string, Bubble> _bubbles = new(), _chat = new(); private readonly List<Rect2> _placed = new(); private readonly List<string> _gone = new();
    private FlockView _flock = null!; private Camera3D _camera = null!; private SettingsService _settings = null!; private ChatBubbles _lines = null!; private bool _bottom;

    /// <param name="bottom">For the bottom overlay, which does not show the barn.</param>
    public void Setup(EventBus bus, FlockView flock, Camera3D camera, SettingsService settings, ChatBubbles lines, bool bottom = false)
    {
        (_flock, _camera, _settings, _lines, _bottom) = (flock, camera, settings, lines, bottom); Name = "Bubbles";
        bus.Subscribe<CelebrationOnStage>(e => { if (e.Title == "" && e.Message == "") return; var b = new Bubble(e.Title == "" ? "" : $"{e.DisplayName} {e.Title}", e.Message, e.Kind switch { SubscriptionKind.Gift => "#c8455f", SubscriptionKind.Resub => "#2f7f86", _ => "#7a4fb5" }, e.ViewerId); AddChild(b); _bubbles[e.EventId] = b; });
        bus.Subscribe<CelebrationEnded>(e => { if (_bubbles.Remove(e.EventId, out var b)) b.Close(); });
    }

    /// <summary>For tests: how many chat bubbles exist, and how many of them can be seen.</summary>
    public (int All, int Visible) ChatCount => (_chat.Count, _chat.Values.Count(b => b.Visible));

    public override void _Process(double delta)
    {
        // A bubble per line of chat. A new line gets a new bubble.
        var lines = _lines.Shown; if (_chat.Count > 0 || lines.Count > 0)
        {
            _gone.Clear(); foreach (var (id, b) in _chat) { bool stays = false; foreach (var l in lines) if (l.ViewerId == id && l.At == b.At) { stays = true; break; } if (!stays) _gone.Add(id); }
            foreach (var id in _gone) { _chat[id].Close(); _chat.Remove(id); }
            foreach (var l in lines) if (!_chat.ContainsKey(l.ViewerId)) { var b = new Bubble("", l.Text, "#4b5359", l.ViewerId) { At = l.At }; AddChild(b); MoveChild(b, 0); _chat[l.ViewerId] = b; }
        }
        if (_bubbles.Count == 0 && _chat.Count == 0) return;
        var cam = _camera; var screen = cam.GetViewport().GetVisibleRect().Size; float whole = Math.Max(screen.Y * 0.024f, screen.X * 0.0135f), unit = whole * _settings.Current.Events.BubbleTextSize, m = unit * 0.6f; _placed.Clear();
        // From left to right, so neighbours are nudged apart consistently.
        foreach (var b in _bubbles.Values.OrderBy(b => _flock.Views.TryGetValue(b.ViewerId, out var v) ? v.Position.X : 0))
        {
            if (!_flock.Views.TryGetValue(b.ViewerId, out var bird) || cam.IsPositionBehind(bird.SpeechAnchor) || _lines.OnFence?.ViewerId == b.ViewerId) { b.Visible = false; continue; }
            b.Visible = true; b.Fit(unit, screen.X * (_bubbles.Count == 1 ? 0.36f : 0.27f));
            var tip = cam.UnprojectPosition(bird.SpeechAnchor); var size = b.BoxSize;
            var pos = new Vector2(Math.Clamp(tip.X - size.X / 2, m, Math.Max(m, screen.X - size.X - m)), Math.Clamp(tip.Y - size.Y - unit * 1.1f, m, Math.Max(m, screen.Y - size.Y - m)));
            foreach (var r in _placed) if (r.Grow(m * .4f).Intersects(new Rect2(pos, size))) pos.X = Math.Min(r.End.X + m * .5f, Math.Max(m, screen.X - size.X - m));
            _placed.Add(new Rect2(pos, size)); b.Place(pos, tip);
        }
        // Nothing covers the one who has the fence.
        Rect2? clear = null; if (_flock.Spotlight is { } who && _flock.Views.TryGetValue(who, out var stage) && !cam.IsPositionBehind(stage.SpeechAnchor)) { Vector2 head = cam.UnprojectPosition(stage.SpeechAnchor), feet = cam.UnprojectPosition(stage.Position); float half = Math.Max(unit * 5, (feet.Y - head.Y) * 0.32f); clear = new Rect2(head.X - half, head.Y - unit * 1.2f, 2 * half, Math.Max(1, feet.Y - head.Y + unit)); }
        float small = whole * _settings.Current.Chat.TextSize; var view = new Rect2(Vector2.Zero, screen);
        foreach (var l in lines)
        {
            // The newest is placed first. One without room above its ostrich waits until there is some.
            var b = _chat[l.ViewerId]; bool star = _lines.OnFence?.ViewerId == l.ViewerId; if (!_flock.Views.TryGetValue(l.ViewerId, out var bird) || _bottom && bird.OnRoof || cam.IsPositionBehind(bird.SpeechAnchor)) { b.Visible = false; continue; }
            var tip = cam.UnprojectPosition(bird.SpeechAnchor); if (!view.Grow(small).HasPoint(tip)) { b.Visible = false; continue; }
            float u = star ? unit : small, gap = u * 0.6f; b.Fit(u, screen.X * (star ? 0.36f : 0.2f)); var size = b.BoxSize; var pos = new Vector2(Math.Clamp(tip.X - size.X / 2, gap, Math.Max(gap, screen.X - size.X - gap)), Math.Max(gap, tip.Y - size.Y - u * 1.1f)); bool free = false;
            for (int i = 0; i < 4 && !free; i++) { free = true; foreach (var r in _placed) if (r.Intersects(new Rect2(pos, size).Grow(gap * .3f))) { free = false; pos.Y = r.Position.Y - size.Y - gap * .5f; break; } if (pos.Y < 0) { free = false; break; } }
            // Too far from its ostrich nobody would know who said it.
            if (free && (tip.Y - pos.Y - size.Y > u * 7 || !star && clear is { } keep && keep.Intersects(new Rect2(pos, size)))) free = false;
            b.Visible = free; if (!free) continue; _placed.Add(new Rect2(pos, size)); b.Place(pos, tip); b.SelfFade = star ? 1 : 1 - _flock.FadeNow;
        }
    }

    /// <summary>Text is set through Label.Text only, so nothing a viewer writes is interpreted.</summary>
    private sealed partial class Bubble : Control
    {
        private static readonly Color Paper = new("#fffdf7"), Ink = new("#2a2521");
        private readonly Label _title = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center }, _text = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center };
        // The caption says what happened and stands on a plate of its own. The bubble with the tail holds only what the viewer wrote.
        private Rect2 _plate, _paper; private readonly Color _accent; private float _unit, _width; private Vector2 _tip; private bool _closing;
        public string ViewerId { get; }
        public Vector2 BoxSize { get; private set; }

        /// <summary>Which line of chat it shows.</summary>
        public double At { get; init; }
        /// <summary>1 is solid. Others step back while somebody has the fence.</summary>
        public float SelfFade { set { if (!_closing && Math.Abs(Modulate.A - value) > 0.004f) Modulate = new Color(1, 1, 1, value); } }

        public Bubble(string title, string message, string accent, string viewerId)
        {
            ViewerId = viewerId; MouseFilter = MouseFilterEnum.Ignore; _accent = new Color(accent);
            _title.Text = title; _title.Visible = title != ""; _text.Text = message; _text.Visible = message != "";
            _title.AddThemeColorOverride("font_color", Colors.White); _text.AddThemeColorOverride("font_color", Ink); AddChild(_title); AddChild(_text);
        }

        public override void _Ready() { Scale = Vector2.Zero; CreateTween().SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out).TweenProperty(this, "scale", Vector2.One, 0.35); }
        public void Close() { if (_closing) return; _closing = true; var t = CreateTween(); t.TweenProperty(this, "modulate:a", 0f, 0.25); t.TweenCallback(Callable.From(QueueFree)); }

        public void Fit(float unit, float maxWidth)
        {
            if (Math.Abs(unit - _unit) < 0.01f && Math.Abs(maxWidth - _width) < 0.5f) return;
            (_unit, _width) = (unit, maxWidth); float pad = unit * 0.8f; int big = Math.Max(8, (int)(unit * 1.05f)), small = Math.Max(8, (int)unit);
            var font = Fonts.Bubbles; _title.AddThemeFontOverride("font", font); _text.AddThemeFontOverride("font", font); float Natural(Label l, int size) => l.Visible ? font.GetStringSize(l.Text, HorizontalAlignment.Left, -1, size).X + 4 : 0;
            _title.AddThemeFontSizeOverride("font_size", big); _text.AddThemeFontSizeOverride("font_size", small);
            const TextServer.LineBreakFlag breaks = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive; float y = 0, wide = 0;
            Rect2 Set(Label l, int size, float side, float top, float least) { if (!l.Visible) return default; float w = Math.Min(maxWidth - 2 * side, Math.Max(least, Natural(l, size))), h = font.GetMultilineStringSize(l.Text, HorizontalAlignment.Center, w, size, -1, breaks).Y; l.CustomMinimumSize = new Vector2(w, 0); l.Size = new Vector2(w, h); var r = new Rect2(0, y, w + 2 * side, h + 2 * top); l.Position = new Vector2(side, y + top); y = r.End.Y + unit * .3f; wide = Math.Max(wide, r.Size.X); return r; }
            _plate = Set(_title, big, pad, pad * .4f, 0); _paper = Set(_text, small, pad, pad * .8f, unit * 6);
            Rect2 Mid(Rect2 r, Label l) { float x = (wide - r.Size.X) / 2; l.Position += new Vector2(x, 0); return r with { Position = new Vector2(x, r.Position.Y) }; } _plate = Mid(_plate, _title); _paper = Mid(_paper, _text);
            BoxSize = new Vector2(wide, y - unit * .3f); QueueRedraw();
        }

        public void Place(Vector2 pos, Vector2 tip) { Position = pos; _tip = tip - pos; PivotOffset = new Vector2(Math.Clamp(_tip.X, 0, BoxSize.X), BoxSize.Y); QueueRedraw(); }

        public override void _Draw()
        {
            float r = _unit * 0.9f, line = Math.Max(2, _unit * 0.13f), y = BoxSize.Y;
            StyleBoxFlat Box(Color c, float round) { var b = new StyleBoxFlat { BgColor = c, CornerDetail = 12, AntiAliasing = true }; b.SetCornerRadiusAll((int)round); return b; }
            if (_title.Visible) DrawStyleBox(Box(_accent, _unit * .35f), _plate);
            if (!_text.Visible) return; float left = _paper.Position.X, x = Math.Clamp(_tip.X, left + r * 1.6f, _paper.End.X - r * 1.6f);
            var shadow = Box(_accent, r); shadow.ShadowColor = new Color(0, 0, 0, 0.22f); shadow.ShadowSize = (int)(_unit * .5f); shadow.ShadowOffset = new Vector2(0, _unit * .2f); DrawStyleBox(shadow, _paper.Grow(line));
            // The tail only when the ostrich is below the bubble.
            bool tail = _tip.Y > y + 2; float w = _unit * .7f; var end = new Vector2(Math.Clamp(_tip.X, x - w * 2, x + w * 2), Math.Min(_tip.Y, y + _unit * 1.6f));
            if (tail) DrawColoredPolygon([new(x - w - line, y), new(x + w + line, y), end + new Vector2(0, line * 1.8f)], _accent);
            DrawStyleBox(Box(Paper, r), _paper);
            if (tail) DrawColoredPolygon([new(x - w, y - 1), new(x + w, y - 1), end], Paper);
        }
    }
}
