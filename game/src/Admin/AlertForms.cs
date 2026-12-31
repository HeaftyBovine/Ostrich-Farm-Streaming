using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Events;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

/// <summary>Parts used by both the Overlays page and the editor.</summary>
public static partial class AlertForms
{
    /// <summary>
    /// Tests are shown for an invented viewer. A real chatter's ostrich never says anything its viewer has not written, not even in a test.
    /// </summary>
    public static ViewerRef Tester => new("sim:named:exampleviewer", "ExampleViewer");
    /// <summary>For tests with words: the invented viewer of that name, or null when a real chatter has it.</summary>
    public static ViewerRef? Invented(Services s, string name) { name = name.Trim(); if (name == "") name = Tester.DisplayName; return s.Simulation.Flock.Any(o => !o.Id.StartsWith("sim:") && o.Profile.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase)) ? null : new("sim:named:" + name.ToLowerInvariant(), name); }

    private static readonly float[] Lengths = [3, 5, 8, 10, 12, 15, 20, 30, 45, 60, 90, 120];
    private static string Say(float s) => s < 60 || s % 60 != 0 ? $"{s:0.#} s" : $"{s / 60:0} min";
    /// <summary>How long an alert stays: common times, or as long as its sound and video. Returns the field and how to refresh it.</summary>
    public static (OptionButton Field, Action Sync) Duration(Func<Alert?> get, Action<Alert> save)
    {
        var o = new OptionButton { TooltipText = "How long this alert stays", FitToLongestItem = false }; var shown = new List<float>();
        void Sync()
        {
            if (get() is not { } a || o.GetPopup().Visible) return; bool sound = a.Length == AlertLength.UntilSoundEnds; var want = sound ? Lengths.ToList() : Lengths.Append(a.Seconds).Distinct().Order().ToList(); if (!want.SequenceEqual(shown) || o.ItemCount == 0) { shown = want; o.Clear(); foreach (var s in want) o.AddItem(Say(s)); o.AddItem("With its sound and video"); }
            o.Select(sound ? want.Count : want.IndexOf(a.Seconds));
        }
        o.ItemSelected += i => { if (get() is { } a) save(i < shown.Count ? a with { Length = AlertLength.Seconds, Seconds = shown[(int)i] } : a with { Length = AlertLength.UntilSoundEnds }); }; Sync(); return (o, Sync);
    }

    /// <summary>The window for choosing a sound file.</summary>
    public static FileDialog SoundFile(Control owner, Action<string> set)
    {
        var d = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, Title = "Choose a sound", Filters = [string.Join(", ", MediaLink.Extensions([MediaKind.Audio]).Select(x => "*" + x)) + " ; Sounds"] }; d.FileSelected += p => set(p); owner.AddChild(d, false, Node.InternalMode.Back); return d;
    }

    /// <summary>One way to choose sound, picture and video, with one button per choice: nothing, something included, a file, or a link.</summary>
    public sealed partial class Source : VBoxContainer
    {
        private readonly List<(Button Button, string Mode)> _modes = new(); private readonly Func<string> _get; private readonly Action<string> _set; private readonly Func<string, MediaLink> _read; private readonly Func<string> _problem; private readonly string _what; private readonly (string Id, string Name)[] _included;
        private readonly OptionButton _pick = new() { FitToLongestItem = false }; private readonly HBoxContainer _file = new(); private readonly LineEdit _name = new() { Editable = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, PlaceholderText = "No file chosen" }, _url; private readonly Button _folder; private readonly Label _verdict = Ui.Note(""); private readonly FileDialog _dialog; private string _mode = ""; private string _key = "";

        public Source(string what, string hint, MediaKind[] files, Func<string> get, Action<string> set, Func<string, MediaLink> read, Func<string> problem, params (string Id, string Name)[] included)
        {
            (_what, _get, _set, _read, _problem, _included) = (what, get, set, read, problem, included); AddThemeConstantOverride("separation", 7); var group = new ButtonGroup(); void Mode(string text, string mode) { var b = new CheckBox { Text = text, ButtonGroup = group }; b.Pressed += () => Choose(mode); AddChild(b); _modes.Add((b, mode)); }
            _dialog = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, Title = $"Choose a {what}", Filters = [string.Join(", ", MediaLink.Extensions(files).Select(x => "*" + x)) + " ; " + "Files that work here"] }; _dialog.FileSelected += p => { _mode = "file"; set(p); Sync(""); }; AddChild(_dialog, false, InternalMode.Back);
            Mode($"No {what}", "none"); if (included.Length > 0) { Mode("Included with the app", "builtin"); foreach (var x in included) _pick.AddItem(x.Name); _pick.ItemSelected += i => set(included[(int)i].Id); AddChild(Inset(_pick)); }
            Mode("A file on this computer", "file"); _file.AddChild(_name); _file.AddChild(Ui.Button("Choose", Browse)); _folder = Ui.Button("", () => Ui.ShowFolder(get()), "Open the folder of this file", "folder"); _file.AddChild(_folder); AddChild(Inset(_file)); Mode("A link", "link"); _url = new LineEdit { PlaceholderText = hint, MaxLength = 2000, ClearButtonEnabled = true }; _url.TextChanged += t => { _mode = "link"; set(t.Trim()); }; AddChild(Inset(_url)); AddChild(_verdict);
        }
        private static MarginContainer Inset(Control c) { var m = new MarginContainer(); m.AddThemeConstantOverride("margin_left", 28); c.SizeFlagsHorizontal = SizeFlags.ExpandFill; m.AddChild(c); return m; }
        private void Browse() => _dialog.PopupCentered(new Vector2I(900, 600)); private static bool Web(string s) => s.Contains("://");
        private string Now => _get() is not { Length: > 0 } s ? _mode == "" ? "none" : _mode : s.StartsWith("builtin:") ? "builtin" : _mode == "link" || Web(s) ? "link" : "file";
        private void Choose(string mode) { string was = Now; if (mode == was) { if (mode == "file" && _get() == "") Browse(); return; } _mode = mode; _set(mode == "builtin" ? _included[0].Id : ""); Sync(_key); if (mode == "file") Browse(); else if (mode == "link") _url.GrabFocus(); }
        /// <summary>Key: which alert is shown. Another one starts afresh.</summary>
        public void Sync(string key)
        {
            if (key != "" && key != _key) { _key = key; _mode = ""; if (_url.HasFocus()) _url.ReleaseFocus(); } string s = _get(), now = Now; foreach (var (b, m) in _modes) b.SetPressedNoSignal(m == now);
            _pick.GetParent<Control>()?.SetDeferred(CanvasItem.PropertyName.Visible, now == "builtin"); if (now == "builtin") _pick.Select(Math.Max(0, Array.FindIndex(_included, x => x.Id == s))); ((Control)_file.GetParent()).Visible = now == "file"; _name.Text = now == "file" ? Path.GetFileName(s) : ""; _name.TooltipText = s; _folder.Visible = s != ""; ((Control)_url.GetParent()).Visible = now == "link"; if (!_url.HasFocus() && _url.Text != s) _url.Text = now == "link" ? s : ""; Judge();
        }
        public void Judge()
        {
            string s = _get(); if (s == "" || s.StartsWith("builtin:")) { _verdict.Visible = false; return; } var m = _read(s); string p = m.Problem != "" ? m.Problem : _problem();
            _verdict.Text = p != "" ? p : !m.IsFile && m.Kind != MediaKind.YouTube ? "This link can be used. Press Play to check that it loads." : m.Kind switch { MediaKind.YouTube => "YouTube video found.", MediaKind.Video => _what == "sound" ? "The sound of this video is used." : "Video found.", MediaKind.Audio => "Sound found.", MediaKind.Image => "Picture found.", _ => "" }; _verdict.Visible = _verdict.Text != ""; _verdict.AddThemeColorOverride("font_color", p != "" ? Ui.Bad : Ui.Good);
        }
    }
}
