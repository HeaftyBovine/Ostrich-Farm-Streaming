using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

/// <summary>Formatted text broken into lines, the way the page in OBS does it. Used for the preview and for typing.</summary>
public sealed class RichLayout
{
    public sealed record Piece(int From, string Text, Font Font, int Size, float X, float Width, float Lift, LetterStyle Style);
    public sealed class Line { public int From, To; public float Y, Height, Width, Baseline; public List<Piece> Pieces = new(); }
    public readonly List<Line> Lines = new(); public float Height { get; private set; } private readonly RichText _t; private readonly AlertBox _box; private readonly float _k;

    // ---- Fonts -------------------------------------------------------------------------------------

    private static readonly Dictionary<(string, bool, bool), Font> Made = new();
    private static bool Heavy(string font) => font == "" || font.StartsWith("system:");
    public static bool Bold(LetterStyle s, AlertBox b) => s.Bold ?? b.Bold ?? Heavy(Name(s, b));
    public static string Name(LetterStyle s, AlertBox b) => s.Font == "" ? b.Font : s.Font == "standard" ? "" : s.Font;
    private static Font FontOf(LetterStyle s, AlertBox b)
    {
        string name = Name(s, b); bool bold = Bold(s, b), italic = s.Italic || b.Italic; if (Made.TryGetValue((name, bold, italic), out var f)) return f; f = name == "" ? bold ? Ui.BoldFont : Ui.BodyFont : Fonts.Get(name);
        if (italic || bold && name != "") f = new FontVariation { BaseFont = f, VariationEmbolden = bold && name != "" ? 0.7f : 0, VariationTransform = italic ? new Transform2D(new Vector2(1, 0), new Vector2(0.22f, 1), Vector2.Zero) : Transform2D.Identity };
        return Made[(name, bold, italic)] = f;
    }

    // ---- Lines -------------------------------------------------------------------------------------

    private int Px(LetterStyle s) => Math.Max(4, (int)Math.Round((s.Size > 0 ? s.Size : _box.Size) * _k * (s.Script == Offset.Normal ? 1 : 0.62f)));
    private float Wide(int from, int to) { float w = 0; for (int i = from; i < to;) { int e = i + 1; var s = _t.StyleAt(i); while (e < to && _t.StyleAt(e) == s) e++; w += FontOf(s, _box).GetStringSize(_all[i..e], HorizontalAlignment.Left, -1, Px(s)).X; i = e; } return w; }
    private readonly string _all;

    public RichLayout(RichText text, AlertBox box, float k, float width)
    {
        (_t, _box, _k, _all) = (text, box, k, text.Plain); int at = 0; while (true)
        {
            int end = _all.IndexOf('\n', at); if (end < 0) end = _all.Length; int from = at; float x = 0; int i = at;
            while (i < end)
            {
                int word = i; while (word < end && _all[word] != ' ') word++; int next = word; while (next < end && _all[next] == ' ') next++; float w = Wide(i, word);
                if (x + w > width && i > from) { Close(from, i); from = i; x = 0; }
                if (w > width) { int fit = i + 1; while (fit < word && Wide(from, fit + 1) <= width) fit++; if (fit < word) { if (char.IsLowSurrogate(_all[fit])) fit++; Close(from, fit); from = i = fit; x = 0; continue; } }
                x += Wide(i, next); i = next;
            }
            Close(from, end); if (end >= _all.Length) break; at = end + 1;
        }
    }

    private void Close(int from, int to)
    {
        var l = new Line { From = from, To = to, Y = Height }; float x = 0, up = 0, down = 0; int seen = to; while (seen > from && _all[seen - 1] == ' ') seen--;
        for (int i = from; i < to || i == from;)
        {
            var s = _t.StyleAt(i); int e = i < to ? i + 1 : i; while (e < to && _t.StyleAt(e) == s) e++; var f = FontOf(s, _box); int px = Px(s); string part = _all[i..e]; float w = part == "" ? 0 : f.GetStringSize(part, HorizontalAlignment.Left, -1, px).X, lift = s.Script == Offset.Super ? 0.55f * px : s.Script == Offset.Sub ? -0.25f * px : 0;
            if (s.Script == Offset.Normal || i == from && e == to) { up = Math.Max(up, f.GetAscent(px)); down = Math.Max(down, f.GetDescent(px)); l.Height = Math.Max(l.Height, px * 1.12f); }
            l.Pieces.Add(new(i, part, f, px, x, w, lift, s)); x += w; if (e == i) break; i = e;
        }
        if (l.Height == 0) { l.Height = _box.Size * _k * 1.12f; up = l.Height * .8f; down = l.Height * .2f; } l.Baseline = (l.Height - up - down) / 2 + up; l.Width = Wide(from, seen); Lines.Add(l); Height += l.Height;
    }

    public float Widest => Lines.Max(l => l.Width);
    private static float Start(Line l, float width, AlertAlign a) => a == AlertAlign.Center ? (width - l.Width) / 2 : a == AlertAlign.Right ? width - l.Width : 0;

    public void Draw(CanvasItem c, Vector2 at, float width)
    {
        int edge = (int)Math.Round(_box.Outline * 2 * _k); foreach (bool rim in new[] { true, false }) { if (rim && edge <= 0) continue; foreach (var l in Lines) { float x0 = at.X + Start(l, width, _box.Align); foreach (var p in l.Pieces) { if (p.Text == "") continue; var o = new Vector2(x0 + p.X, at.Y + l.Y + l.Baseline - p.Lift); var col = new Color(p.Style.Color == "" ? _box.Color : p.Style.Color); if (rim) { c.DrawStringOutline(p.Font, o, p.Text, HorizontalAlignment.Left, -1, p.Size, edge, new Color(_box.OutlineColor)); continue; } c.DrawString(p.Font, o, p.Text, HorizontalAlignment.Left, -1, p.Size, col); if (p.Style.Underline || _box.Underline) c.DrawLine(o + new Vector2(0, p.Size * .12f), o + new Vector2(p.Width, p.Size * .12f), col, Math.Max(1, p.Size * .06f)); } } }
    }

    // ---- Typing ------------------------------------------------------------------------------------

    private Line LineOf(int i) => Lines.LastOrDefault(l => l.From <= i) ?? Lines[0];
    private static float XIn(Line l, int i) { foreach (var p in l.Pieces) if (i <= p.From + p.Text.Length) return p.X + (i <= p.From ? 0 : p.Font.GetStringSize(p.Text[..(i - p.From)], HorizontalAlignment.Left, -1, p.Size).X); return l.Pieces.Count == 0 ? 0 : l.Pieces[^1].X + l.Pieces[^1].Width; }
    /// <summary>Where the cursor stands before letter i.</summary>
    public Rect2 Caret(int i, float width) { var l = LineOf(i); return new(Start(l, width, _box.Align) + XIn(l, i), l.Y, 1, l.Height); }
    public int Hit(Vector2 p, float width)
    {
        var l = Lines.LastOrDefault(l => l.Y <= p.Y) ?? Lines[0]; float x = p.X - Start(l, width, _box.Align), best = 1e9f; int hit = l.From; int last = l.To; if (l != Lines[^1] && last > l.From && last < _all.Length && _all[last] != '\n') last--;
        for (int i = l.From; i <= last; i++) { if (i < _all.Length && char.IsLowSurrogate(_all[i])) continue; float d = Math.Abs(XIn(l, i) - x); if (d < best) (best, hit) = (d, i); } return hit;
    }
    public IEnumerable<Rect2> Marked(int a, int b, float width) { foreach (var l in Lines) { int f = Math.Max(a, l.From), t = Math.Min(b, l.To); if (f > t || f == t && !(a <= l.From && b > l.To)) continue; float s = Start(l, width, _box.Align), x = XIn(l, f); yield return new(s + x, l.Y, Math.Max(5, XIn(l, t) - x), l.Height); } }
}

/// <summary>A field for typing formatted text. What is marked can be formatted by the buttons around it.</summary>
public sealed partial class RichEdit : Control
{
    private RichText _t = RichText.Parse(""); private AlertBox _box = new(); private int _caret, _anchor; private bool _drag; private double _blink; private string _marks = ""; private RichLayout? _l; private const float Pad = 10;
    /// <summary>The text with marks, after typing or formatting.</summary>
    public event Action<string>? Edited; public event Action? Moved;
    public RichEdit() { FocusMode = FocusModeEnum.All; MouseDefaultCursorShape = CursorShape.Ibeam; ClipContents = true; CustomMinimumSize = new Vector2(0, 118); FocusEntered += QueueRedraw; FocusExited += QueueRedraw; Resized += Again; }

    private int A => Math.Min(_caret, _anchor); private int Z => Math.Max(_caret, _anchor);
    public bool HasSelection => A != Z;
    /// <summary>The look at the cursor, or of the first marked letter.</summary>
    public LetterStyle Here => _t.StyleAt(HasSelection ? A : Math.Max(0, _caret - 1));
    public bool All(Func<LetterStyle, bool> f) { if (_t.Length == 0) return f(LetterStyle.Plain); for (int i = HasSelection ? A : 0; i < (HasSelection ? Z : _t.Length); i++) if (!f(_t.StyleAt(i))) return false; return true; }

    public void Load(AlertBox box)
    {
        if (box.Text != _marks) { _t = RichText.Parse(box.Text); _marks = box.Text; _caret = Math.Min(_caret, _t.Length); _anchor = Math.Min(_anchor, _t.Length); } _box = box; Again();
    }
    public void Forget() { _caret = _anchor = 0; }
    /// <summary>Letters are shown at a size that is comfortable to type, with all differences kept.</summary>
    private float K => Math.Min(1, 25 / _box.Size);
    private float Room => Math.Max(30, Size.X - 2 * Pad);
    private void Again() { _l = null; QueueRedraw(); }
    private RichLayout L => _l ??= new RichLayout(_t, _box, K, Room);
    private Vector2 Origin { get { float y = Pad; float over = L.Height + 2 * Pad - Size.Y; if (over > 0) y -= Math.Clamp(L.Caret(_caret, Room).End.Y + 2 * Pad - Size.Y, 0, over); return new(Pad, y); } }

    public void Format(Func<LetterStyle, LetterStyle> f) { if (HasSelection) _t.Change(A, Z - A, f); else _t.Change(0, _t.Length, f); Tell(); }
    public string Without(Func<LetterStyle, LetterStyle> f) { var c = _t.Clone(); c.Change(0, c.Length, f); return c.ToMarks(); }
    public void Type(string text) { var s = Here; if (HasSelection) { int a = A; _t.Remove(a, Z - a); _caret = _anchor = a; } _caret = _anchor = _caret + _t.Insert(_caret, text, s); Tell(); }
    private void Tell() { _marks = _t.ToMarks(); Again(); _blink = 0; Edited?.Invoke(_marks); Moved?.Invoke(); }
    private void Go(int to, bool mark) { _caret = Math.Clamp(to, 0, _t.Length); if (_caret > 0 && _caret < _t.Length && char.IsLowSurrogate(_t.Plain[_caret])) _caret += to > _anchor ? 1 : -1; if (!mark) _anchor = _caret; _blink = 0; QueueRedraw(); Moved?.Invoke(); }
    private int Word(int from, int step) { string s = _t.Plain; int i = from; while (i + (step < 0 ? -1 : 0) is var c && c >= 0 && c < s.Length && !char.IsLetterOrDigit(s[c])) i += step; while (i + (step < 0 ? -1 : 0) is var c && c >= 0 && c < s.Length && char.IsLetterOrDigit(s[c])) i += step; return i; }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } b) { if (b.Pressed) { GrabFocus(); int i = L.Hit(b.Position - Origin, Room); if (b.DoubleClick) { _anchor = Word(i, -1); if (_t.Length > 0 && i > 0 && !char.IsLetterOrDigit(_t.Plain[i - 1])) _anchor = i; Go(Word(_anchor, 1), true); } else { Go(i, b.ShiftPressed); _drag = true; } } else _drag = false; AcceptEvent(); return; }
        if (e is InputEventMouseMotion m) { if (_drag) Go(L.Hit(m.Position - Origin, Room), true); return; }
        if (e is not InputEventKey { Pressed: true } k) return; bool c = k.CtrlPressed || k.MetaPressed, s = k.ShiftPressed; int Up(int d) { var r = L.Caret(_caret, Room); float y = d < 0 ? r.Position.Y - 2 : r.End.Y + 2; return y < 0 ? 0 : y > L.Height ? _t.Length : L.Hit(new(r.Position.X, y), Room); } int LineEnd(bool end) { var y = L.Caret(_caret, Room).GetCenter().Y; return L.Hit(new(end ? 1e6f : -1e6f, y), Room); }
        void Cut(int a, int z) { if (a == z) return; _t.Remove(a, z - a); _caret = _anchor = a; Tell(); }
        switch (k.Keycode)
        {
            case Key.Left: Go(!s && !c && HasSelection ? A : c ? Word(_caret, -1) : _caret - 1, s); break; case Key.Right: Go(!s && !c && HasSelection ? Z : c ? Word(_caret, 1) : _caret + 1, s); break; case Key.Up: Go(Up(-1), s); break; case Key.Down: Go(Up(1), s); break;
            case Key.Home: Go(c ? 0 : LineEnd(false), s); break; case Key.End: Go(c ? _t.Length : LineEnd(true), s); break;
            case Key.Backspace: if (HasSelection) Cut(A, Z); else if (_caret > 0) Cut(c ? Word(_caret, -1) : _caret - (_caret > 1 && char.IsLowSurrogate(_t.Plain[_caret - 1]) ? 2 : 1), _caret); break;
            case Key.Delete: if (HasSelection) Cut(A, Z); else if (_caret < _t.Length) Cut(_caret, c ? Word(_caret, 1) : Math.Min(_t.Length, _caret + (char.IsHighSurrogate(_t.Plain[_caret]) ? 2 : 1))); break;
            case Key.Enter or Key.KpEnter: Type("\n"); break; case Key.Escape: _anchor = _caret; ReleaseFocus(); break;
            case Key.A when c: _anchor = 0; Go(_t.Length, true); break; case Key.C when c: if (HasSelection) DisplayServer.ClipboardSet(_t.Plain[A..Z]); break; case Key.X when c: if (HasSelection) { DisplayServer.ClipboardSet(_t.Plain[A..Z]); Cut(A, Z); } break; case Key.V when c: Type(DisplayServer.ClipboardGet()); break;
            default: if (k.Unicode >= 32 && !(k.CtrlPressed ^ k.AltPressed) && !k.MetaPressed) { Type(char.ConvertFromUtf32((int)k.Unicode)); break; } return;
        }
        AcceptEvent();
    }

    public override void _Process(double delta) { if (!HasFocus()) return; bool was = _blink % 1.1 < .6; _blink += delta; if (was != _blink % 1.1 < .6) QueueRedraw(); }
    public override void _Draw()
    {
        // On the color it will stand on, so that dark letters can be read.
        var back = new Color(_box.Back != "" ? _box.Back : "#30383c"); DrawStyleBox(new StyleBoxFlat { BgColor = back, BorderColor = HasFocus() ? Ui.Accent : Ui.Line, BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6 }, new Rect2(Vector2.Zero, Size)); var o = Origin;
        if (HasSelection) foreach (var r in L.Marked(A, Z, Room)) DrawRect(new Rect2(r.Position + o, r.Size), new Color("#3f8fe0", HasFocus() ? .55f : .35f));
        L.Draw(this, o, Room); if (HasFocus() && _blink % 1.1 < .6) { var c = L.Caret(_caret, Room); DrawLine(o + c.Position, o + new Vector2(c.Position.X, c.End.Y), back.Luminance > .5f ? Colors.Black : Colors.White, 2); }
    }
}

/// <summary>Draws a capsule in the preview, with the same rules as the page.</summary>
public static class CapsuleArt
{
    public static void Draw(CanvasItem c, AlertBox b, Vector2 at, Vector2 size, System.Numerics.Vector2? aim, float k)
    {
        if (Capsule.Get(b.Capsule) is not { } kind) return; var back = new Color(b.Back == "" ? kind.Back : b.Back);
        foreach (var p in Capsule.Shape(kind.Id, size.X / k, size.Y / k, aim, b.EdgeWidth))
        {
            var pts = p.Points.Select(v => at + new Vector2(v.X, v.Y) * k).ToArray(); var col = p.Edge ? new Color(b.Edge) : p.Tone < 0 ? back.Lerp(Colors.Black, -p.Tone) : back.Lerp(Colors.White, p.Tone); col.A = b.BackOpacity;
            if (p.Line > 0) c.DrawPolyline(p.Closed ? [.. pts, pts[0], pts[1]] : pts, col, Math.Max(1, p.Line * k), true); else if (Geometry2D.TriangulatePolygon(pts).Length > 0) c.DrawColoredPolygon(pts, col);
        }
    }
}
