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
    private readonly Dictionary<string, Bubble> _bubbles = new(); private readonly Dictionary<ChatBubbles.Line, Bubble> _chat = new(ReferenceEqualityComparer.Instance); private readonly List<Rect2> _placed = new(); private readonly List<ChatBubbles.Line> _gone = new();
    private FlockView _flock = null!; private Camera3D _camera = null!; private SettingsService _settings = null!; private ChatBubbles _lines = null!; private bool _bottom;

    /// <param name="bottom">For the bottom overlay, which has sizes of its own.</param>
    public void Setup(EventBus bus, FlockView flock, Camera3D camera, SettingsService settings, ChatBubbles lines, bool bottom = false)
    {
        (_flock, _camera, _settings, _lines, _bottom) = (flock, camera, settings, lines, bottom); Name = "Bubbles";
        bus.Subscribe<CelebrationOnStage>(e => { if (e.Title == "" && e.Message == "") return; var b = new Bubble(e.Title == "" ? "" : $"{e.DisplayName} {e.Title}", e.Said, e.Kind switch { SubscriptionKind.Gift => "#c8455f", SubscriptionKind.Resub => "#2f7f86", _ => "#7a4fb5" }, e.ViewerId); AddChild(b); _bubbles[e.EventId] = b; });
        EmoteStore.Changed += Again;
        bus.Subscribe<CelebrationEnded>(e => { if (_bubbles.Remove(e.EventId, out var b)) b.Close(); });
    }

    /// <summary>Emotes have arrived: bubbles that hold some are laid out again.</summary>
    private void Again() { foreach (var b in _bubbles.Values.Concat(_chat.Values)) b.Again(); }
    public override void _ExitTree() => EmoteStore.Changed -= Again;

    /// <summary>For tests: how many chat bubbles exist, and how many of them can be seen.</summary>
    public (int All, int Visible) ChatCount => (_chat.Count, _chat.Values.Count(b => b.Visible));

    public override void _Process(double delta)
    {
        var over = _settings.Current.Overlay; if (_bottom && Visible != over.Bubbles) Visible = over.Bubbles;
        // A bubble per line of chat. A new line gets a new bubble.
        var lines = _lines.Shown; if (_chat.Count > 0 || lines.Count > 0)
        {
            _gone.Clear(); foreach (var (id, _) in _chat) { bool stays = false; foreach (var l in lines) if (ReferenceEquals(l, id)) { stays = true; break; } if (!stays) _gone.Add(id); }
            foreach (var id in _gone) { _chat[id].Close(); _chat.Remove(id); }
            foreach (var l in lines) if (!_chat.ContainsKey(l)) { var b = new Bubble("", l.Said, "#4b5359", l.ViewerId); AddChild(b); MoveChild(b, 0); _chat[l] = b; }
        }
        if (_bubbles.Count == 0 && _chat.Count == 0) return;
        var cam = _camera; var screen = cam.GetViewport().GetVisibleRect().Size; float whole = Math.Max(screen.Y * 0.024f, screen.X * 0.0135f), unit = whole * _settings.Current.Events.BubbleTextSize * (_bottom ? over.FenceTextSize : 1), m = unit * 0.6f; _placed.Clear();
        float? above = Conversation(cam, screen, unit, m);
        // From left to right, so neighbours are nudged apart consistently.
        foreach (var b in _bubbles.Values.OrderBy(b => _flock.Views.TryGetValue(b.ViewerId, out var v) ? v.Position.X : 0))
        {
            if (!_flock.Views.TryGetValue(b.ViewerId, out var bird) || cam.IsPositionBehind(bird.SpeechAnchor) || _lines.OnFence?.ViewerId == b.ViewerId) { b.Visible = false; continue; }
            b.Visible = true; b.Fit(unit, screen.X * (_bubbles.Count == 1 ? 0.36f : 0.27f));
            var tip = cam.UnprojectPosition(bird.SpeechAnchor); var size = b.BoxSize;
            var pos = new Vector2(Math.Clamp(tip.X - size.X / 2, m, Math.Max(m, screen.X - size.X - m)), Math.Clamp((above is { } roof && b.ViewerId == _lines.Stack[0].ViewerId ? roof - m * .6f : tip.Y - unit * 1.1f) - size.Y, m, Math.Max(m, screen.Y - size.Y - m)));
            foreach (var r in _placed) if (r.Grow(m * .4f).Intersects(new Rect2(pos, size))) pos.X = Math.Min(r.End.X + m * .5f, Math.Max(m, screen.X - size.X - m));
            _placed.Add(new Rect2(pos, size)); b.Place(pos, above != null && b.ViewerId == _lines.Stack[0].ViewerId ? pos + size / 2 : tip);
        }
        // Nothing covers the one who has the fence.
        Rect2? clear = null; if (_flock.Spotlight is { } who && _flock.Views.TryGetValue(who, out var stage) && !cam.IsPositionBehind(stage.SpeechAnchor)) { Vector2 head = cam.UnprojectPosition(stage.SpeechAnchor), feet = cam.UnprojectPosition(stage.Position); float half = Math.Max(unit * 5, (feet.Y - head.Y) * 0.32f); clear = new Rect2(head.X - half, head.Y - unit * 1.2f, 2 * half, Math.Max(1, feet.Y - head.Y + unit)); }
        float small = whole * _settings.Current.Chat.TextSize * (_bottom ? over.BubbleSize : 1); var view = new Rect2(Vector2.Zero, screen);
        foreach (var l in lines)
        {
            // The newest is placed first. One without room above its ostrich waits until there is some.
            if (above != null && l.ViewerId == _lines.Stack[0].ViewerId) continue; var b = _chat[l]; bool star = _lines.OnFence?.ViewerId == l.ViewerId; if (!_flock.Views.TryGetValue(l.ViewerId, out var bird) || cam.IsPositionBehind(bird.SpeechAnchor)) { b.Visible = false; continue; }
            var tip = cam.UnprojectPosition(bird.SpeechAnchor); if (!view.Grow(small).HasPoint(tip)) { b.Visible = false; continue; }
            float u = star ? unit : small, gap = u * 0.6f; b.Fit(u, screen.X * (star ? 0.36f : 0.2f)); var size = b.BoxSize; var pos = new Vector2(Math.Clamp(tip.X - size.X / 2, gap, Math.Max(gap, screen.X - size.X - gap)), Math.Max(gap, tip.Y - size.Y - u * 1.1f)); bool free = false;
            for (int i = 0; i < 4 && !free; i++) { free = true; foreach (var r in _placed) if (r.Intersects(new Rect2(pos, size).Grow(gap * .3f))) { free = false; pos.Y = r.Position.Y - size.Y - gap * .5f; break; } if (pos.Y < 0) { free = false; break; } }
            // Too far from its ostrich nobody would know who said it.
            if (free && (tip.Y - pos.Y - size.Y > u * 7 || !star && clear is { } keep && keep.Intersects(new Rect2(pos, size)))) free = false;
            b.Visible = free; if (!free) continue; _placed.Add(new Rect2(pos, size)); b.Place(pos, tip); b.SelfFade = star ? 1 : 1 - _flock.FadeNow;
        }
    }

    /// <summary>Everything said on the fence in one column: the newest right above the ostrich, older messages on top of it. Returns the upper end, or null without a history.</summary>
    private const float Older = 0.86f; private bool _beside; private string _besideFor = "";
    private float? Conversation(Camera3D cam, Vector2 screen, float unit, float m)
    {
        var stack = _lines.Stack; if (stack.Count == 0) { _besideFor = ""; return null; } bool seen = _flock.Views.TryGetValue(stack[0].ViewerId, out var bird) && !cam.IsPositionBehind(bird.SpeechAnchor); if (!seen) { foreach (var l in stack) if (_chat.TryGetValue(l, out var b)) b.Visible = false; return null; }
        // Keeps room for the caption of a subscription.
        float room = m; foreach (var b in _bubbles.Values) if (b.ViewerId == stack[0].ViewerId) { b.Fit(unit, screen.X * 0.36f); room += b.BoxSize.Y + m * .6f; }
        var tip = cam.UnprojectPosition(bird!.SpeechAnchor); float width = screen.X * 0.34f, side = screen.X * 0.29f, need = 0; int last = stack.Count - 1;
        if (_besideFor != stack[0].ViewerId) { _besideFor = stack[0].ViewerId; _beside = false; }
        // Without enough room above its head, the whole conversation moves beside the ostrich and stays there for this turn.
        if (!_beside) { for (int i = 0; i <= last; i++) if (_chat.TryGetValue(stack[i], out var b)) { b.Past = i != last; b.Fit(unit * (i == last ? 1 : Older), width); need += b.BoxSize.Y + m * .5f; } _beside = need > tip.Y - unit * 1.1f - room; }
        bool right = tip.X + unit * 10.5f + side <= screen.X - m || tip.X < screen.X / 2; float edge = right ? tip.X + unit * 10.5f : tip.X - unit * 10.5f, top = _beside ? Math.Min(screen.Y - m, tip.Y + unit * 13) : tip.Y - unit * 1.1f; var head = cam.UnprojectPosition(bird.SpeechAnchor - Vector3.Up * 0.75f); if (_beside) room = m;
        for (int i = last; i >= 0; i--)
        {
            if (!_chat.TryGetValue(stack[i], out var b)) continue; bool newest = i == last; b.Past = !newest; b.Fit(unit * (newest ? 1 : Older), _beside ? side : width); var size = b.BoxSize; float y = top - size.Y;
            // What no longer fits is left out. The newest is always there.
            if (!newest && y < room) { b.Visible = false; for (int k = i - 1; k >= 0; k--) if (_chat.TryGetValue(stack[k], out var c)) c.Visible = false; break; }
            float x = !_beside ? tip.X - size.X / 2 : right ? edge : edge - size.X; var at = new Vector2(Math.Clamp(x, m, Math.Max(m, screen.X - size.X - m)), Math.Max(m, y)); b.Visible = true; b.SelfFade = newest ? 1 : Math.Max(0.6f, 0.94f - 0.09f * (last - 1 - i)); b.Place(at, !newest ? at + size / 2 : _beside ? head : tip, newest && _beside); _placed.Add(new Rect2(at, size)); top = at.Y - m * .5f;
        }
        if (_beside) top = tip.Y - unit * 1.1f + m * .6f;
        return top;
    }

    /// <summary>Text is set through Label.Text only, so nothing a viewer writes is interpreted.</summary>
    private sealed partial class Bubble : Control
    {
        private static readonly Color Paper = new("#fffdf7"), Ink = new("#2a2521");
        private readonly Label _title = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center }; private readonly EmoteText _text = new() { Ink = Ink };
        // The caption says what happened and stands on a plate of its own. The bubble with the tail holds only what the viewer wrote.
        private Rect2 _plate, _paper; private readonly Color _accent; private float _unit, _width; private Vector2 _tip; private bool _closing;
        public string ViewerId { get; }
        public Vector2 BoxSize { get; private set; }

        /// <summary>An older message of a conversation: emotes alone are not drawn large.</summary>
        public bool Past { set { if (_text.Small == value) return; _text.Small = value; _unit = 0; } }
        /// <summary>Laid out anew, because a picture has arrived.</summary>
        public void Again() { if (_text.HasPictures) _unit = 0; }
        /// <summary>1 is solid. Others step back while somebody has the fence.</summary>
        public float SelfFade { set { if (!_closing && Math.Abs(Modulate.A - value) > 0.004f) Modulate = new Color(1, 1, 1, value); } }

        public Bubble(string title, Said message, string accent, string viewerId)
        {
            ViewerId = viewerId; MouseFilter = MouseFilterEnum.Ignore; _accent = new Color(accent);
            _title.Text = title; _title.Visible = title != ""; _text.Set(message); _text.Visible = message.Text != "";
            _title.AddThemeColorOverride("font_color", Colors.White); AddChild(_title); AddChild(_text);
        }

        public override void _Ready() { Scale = Vector2.Zero; CreateTween().SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out).TweenProperty(this, "scale", Vector2.One, 0.35); }
        public void Close() { if (_closing) return; _closing = true; var t = CreateTween(); t.TweenProperty(this, "modulate:a", 0f, 0.25); t.TweenCallback(Callable.From(QueueFree)); }

        public void Fit(float unit, float maxWidth)
        {
            if (Math.Abs(unit - _unit) < 0.01f && Math.Abs(maxWidth - _width) < 0.5f) return;
            (_unit, _width) = (unit, maxWidth); float pad = unit * 0.8f; int big = Math.Max(8, (int)(unit * 1.05f)), small = Math.Max(8, (int)unit);
            var font = Fonts.Bubbles; _title.AddThemeFontOverride("font", font); float Natural(Label l, int size) => l.Visible ? font.GetStringSize(l.Text, HorizontalAlignment.Left, -1, size).X + 4 : 0;
            _title.AddThemeFontSizeOverride("font_size", big); 
            const TextServer.LineBreakFlag breaks = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive; float y = 0, wide = 0;
            Rect2 Set(Label l, int size, float side, float top, float least) { if (!l.Visible) return default; float w = Math.Min(maxWidth - 2 * side, Math.Max(least, Natural(l, size))), h = font.GetMultilineStringSize(l.Text, HorizontalAlignment.Center, w, size, -1, breaks).Y; l.CustomMinimumSize = new Vector2(w, 0); l.Size = new Vector2(w, h); var r = new Rect2(0, y, w + 2 * side, h + 2 * top); l.Position = new Vector2(side, y + top); y = r.End.Y + unit * .3f; wide = Math.Max(wide, r.Size.X); return r; }
            _plate = Set(_title, big, pad, pad * .4f, 0); _paper = default; if (_text.Visible)
            {
                float top = pad * .8f; var s = _text.Fit(font, small, maxWidth - 2 * pad); float w = Math.Max(s.X, unit * 2.4f); _paper = new Rect2(0, y, w + 2 * pad, s.Y + 2 * top); _text.Position = new Vector2(pad + (w - s.X) / 2, y + top); y = _paper.End.Y + unit * .3f; wide = Math.Max(wide, _paper.Size.X);
            }
            Rect2 Mid(Rect2 r, Control l) { float x = (wide - r.Size.X) / 2; l.Position += new Vector2(x, 0); return r with { Position = new Vector2(x, r.Position.Y) }; } _plate = Mid(_plate, _title); _paper = Mid(_paper, _text);
            BoxSize = new Vector2(wide, y - unit * .3f); QueueRedraw();
        }

        private bool _toSide;
        public void Place(Vector2 pos, Vector2 tip, bool toSide = false) { _toSide = toSide; Position = pos; _tip = tip - pos; PivotOffset = new Vector2(Math.Clamp(_tip.X, 0, BoxSize.X), BoxSize.Y); QueueRedraw(); }

        public override void _Draw()
        {
            float r = _unit * 0.9f, line = Math.Max(2, _unit * 0.13f), y = BoxSize.Y;
            StyleBoxFlat Box(Color c, float round) { var b = new StyleBoxFlat { BgColor = c, CornerDetail = 12, AntiAliasing = true }; b.SetCornerRadiusAll((int)round); return b; }
            if (_title.Visible) DrawStyleBox(Box(_accent, _unit * .35f), _plate);
            if (!_text.Visible) return; float left = _paper.Position.X, x = Math.Clamp(_tip.X, left + r * 1.6f, _paper.End.X - r * 1.6f);
            var shadow = Box(_accent, r); shadow.ShadowColor = new Color(0, 0, 0, 0.22f); shadow.ShadowSize = (int)(_unit * .5f); shadow.ShadowOffset = new Vector2(0, _unit * .2f); DrawStyleBox(shadow, _paper.Grow(line));
            // The tail only when the ostrich is below the bubble.
            if (_toSide)
            {
                // Points sideways at the head.
                bool lefty = _tip.X < _paper.Position.X; float ex = lefty ? _paper.Position.X : _paper.End.X, dir = lefty ? -1 : 1, h = _unit * .6f, cy = Math.Clamp(_tip.Y, _paper.Position.Y + h + r * .6f, Math.Max(_paper.Position.Y + h + r * .6f, _paper.End.Y - h - r * .6f)); var point = new Vector2(ex + dir * _unit * 1.5f, Math.Clamp(_tip.Y, cy - _unit, cy + _unit));
                DrawColoredPolygon([new(ex, cy - h - line), new(ex, cy + h + line), point + new Vector2(dir * line * 1.8f, 0)], _accent); DrawStyleBox(Box(Paper, r), _paper); DrawColoredPolygon([new(ex - dir, cy - h), new(ex - dir, cy + h), point], Paper); return;
            }
            bool tail = _tip.Y > y + 2; float w = _unit * .7f; var end = new Vector2(Math.Clamp(_tip.X, x - w * 2, x + w * 2), Math.Min(_tip.Y, y + _unit * 1.6f));
            if (tail) DrawColoredPolygon([new(x - w - line, y), new(x + w + line, y), end + new Vector2(0, line * 1.8f)], _accent);
            DrawStyleBox(Box(Paper, r), _paper);
            if (tail) DrawColoredPolygon([new(x - w, y - 1), new(x + w, y - 1), end], Paper);
        }
    }
}
