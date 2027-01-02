using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

/// <summary>The world on screen: which one, its light, its signs and letters, and the games that choose it.</summary>
public sealed partial class ScenePage : Page
{
    public override string Title => "Worlds"; public override string About => "Where the farm is, its signs and its light";
    private WorldSettings W => S.Settings.Current.Worlds;
    private string[] Names => S.Worlds.Catalog.Worlds.Select(w => w.Name).ToArray();
    private int IndexOf(string id) => Math.Max(0, S.Worlds.Catalog.Worlds.FindIndex(w => w.Id == id));

    public static Texture2D? Picture(string id) => ResourceLoader.Exists($"res://assets/ui/worlds/{id}.jpg") ? GD.Load<Texture2D>($"res://assets/ui/worlds/{id}.jpg") : null;

    protected override void Build() { Parts(_ => true, ("Worlds", Gallery), ("Light", Light), ("Game Link", GameLink), ("Signs", Signs), ("Fonts", FontChoices)); PartOnlyWhen(LightPart, () => !S.Scene.Light.Fixed); }
    public const int WorldsPart = 0, LightPart = 1, GameLinkPart = 2, SignsPart = 3, FontsPart = 4;

    private void Gallery()
    {
        Section("When the farm opens"); Choice("Start in", Names.Prepend("The world used last").ToArray(), () => W.Start == "" ? 0 : IndexOf(W.Start) + 1, i => S.Settings.Change(s => s.Worlds.Start = i == 0 ? "" : S.Worlds.Catalog.Worlds[i - 1].Id), "A linked game that is running still decides."); 
        foreach (var group in S.Worlds.Catalog.Worlds.GroupBy(w => w.Group))
        {
            Section(group.Key); var grid = Add(new GridContainer { Columns = 2 }); grid.AddThemeConstantOverride("h_separation", 10); grid.AddThemeConstantOverride("v_separation", 10);
            foreach (var w in group) grid.AddChild(new WorldCard(w, S));
        }
        Section("Transition"); Slider("Length", 1, 15, 0.5, () => W.TransitionSeconds, v => S.Settings.Change(s => s.Worlds.TransitionSeconds = (float)v), " s"); Note("Every world has its own transition. The change happens while the picture is completely covered. Ostriches carry on with what they are doing.");
    }

    private void GameLink()
    {
        Section("Change worlds by game"); Toggle("Automatic", () => W.AutoSwitch, v => S.Settings.Change(s => s.Worlds.AutoSwitch = v));
        var state = Add(Ui.Note("")); OnLive(() => state.Text = !W.AutoSwitch ? "Switched off. Worlds change only when you choose one." : W.Rules.Count == 0 ? "Add a program below. When it runs, the farm changes to its world. When it closes, your own world returns." : S.Worlds.ActiveProgram is { } p ? $"{p} is running, so it decides the world." : "None of these programs is running.");
        var info = Ui.Note(""); string from = ""; var list = Add(new VBoxContainer()); string shown = "?";
        void Fill()
        {
            string sig = string.Join('|', W.Rules.Select(r => r.Program)); if (sig == shown) return; shown = sig;
            foreach (var c in list.GetChildren()) c.QueueFree();
            foreach (var rule in W.Rules.ToList())
            {
                var box = new PanelContainer { ThemeTypeVariation = "Well" }; list.AddChild(box); var h = new HBoxContainer(); box.AddChild(h);
                var on = new CheckButton { ButtonPressed = rule.Enabled, TooltipText = "Use this rule" }; on.Toggled += v => S.Settings.Change(_ => rule.Enabled = v); h.AddChild(on);
                var name = Ui.Label(rule.Program); name.SizeFlagsHorizontal = SizeFlags.ExpandFill; name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; name.TooltipText = rule.Program; name.MouseFilter = MouseFilterEnum.Stop; h.AddChild(name); h.AddChild(Ui.Button("", () => { if ((rule.Path != "" ? rule.Path : ProgramWatcher.PathOf(rule.Program)) is { Length: > 0 } at) Ui.ShowFolder(at); else info.Text = $"The location of {rule.Program} is not known. Start it, or add it again with Browse."; }, "Open the folder of this program", "folder", "FlatButton"));
                var o = new OptionButton { CustomMinimumSize = new Vector2(150, 0), FitToLongestItem = false }; foreach (var n in Names) o.AddItem(n); o.Select(IndexOf(rule.World)); o.ItemSelected += i => S.Settings.Change(_ => rule.World = S.Worlds.Catalog.Worlds[(int)i].Id); h.AddChild(o);
                h.AddChild(Ui.Button("", () => { S.Settings.Change(s => s.Worlds.Rules.Remove(rule)); }, "Remove", "close", "FlatButton"));
            }
        }
        OnRefresh(Fill);

        Section("Add a program"); var file = new LineEdit { PlaceholderText = "game.exe", SizeFlagsHorizontal = SizeFlags.ExpandFill, MaxLength = 260 }; var world = new OptionButton { CustomMinimumSize = new Vector2(190, 0) }; foreach (var n in Names) world.AddItem(n);
        var running = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, FitToLongestItem = false }; var row = new HBoxContainer(); row.AddChild(running);
        void Scan() { running.Clear(); running.AddItem("Pick a running program"); try { foreach (var p in ProgramWatcher.Candidates()) running.AddItem(p + ".exe"); } catch (Exception e) { GameLog.Warn("Worlds", $"Running programs could not be listed: {e.Message}"); } }
        running.ItemSelected += i => { if (i > 0) file.Text = running.GetItemText((int)i); }; row.AddChild(Ui.Button("Refresh", Scan)); Add(row); Scan();
        var dialog = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, Title = "Choose a program", Filters = ["*.exe;Programs"] }; AddChild(dialog); dialog.FileSelected += p => { from = p; file.Text = p[(p.LastIndexOfAny(['\\', '/']) + 1)..]; };
        var pick = new HBoxContainer(); pick.AddChild(file); pick.AddChild(Ui.Button("Browse", () => dialog.PopupCentered(new Vector2I(900, 600)))); Add(pick); Row("World", null, world, false);
        Primary("Add program", () =>
        {
            string p = WorldSelector.Normalize(file.Text); if (p == "") { info.Text = "Pick a running program, browse for an .exe file, or type its name."; return; }
            if (W.Rules.Any(r => WorldSelector.Normalize(r.Program) == p)) { info.Text = $"{p}.exe is already in the list. Change its world there."; return; }
            S.Settings.Change(s => s.Worlds.Rules.Add(new WorldRule { Program = p + ".exe", Path = WorldSelector.Normalize(from) == p ? from : "", World = S.Worlds.Catalog.Worlds[world.Selected].Id })); info.Text = $"{p}.exe added."; file.Text = ""; running.Select(0);
        }); Add(info); OnLive(() => info.Visible = info.Text != "");
        Section("How it decides"); Choice("When no game decides", Names, () => IndexOf(W.Current), i => S.Settings.Change(s => s.Worlds.Current = S.Worlds.Catalog.Worlds[i].Id)); Slider("Wait before changing", 0, 60, 1, () => W.Delay, v => S.Settings.Change(s => s.Worlds.Delay = (float)v), " s"); Note("The wait skips launchers and programs that close right away. An automatic change also waits for an ostrich on the fence, for one minute at most.");
        Note("If several listed programs are open, the one in front decides. Only program names are read, the same as in Task Manager.");
    }

    /// <summary>Only offered in worlds that leave their light to the time of day.</summary>
    private void Light()
    {
        var l = S.Scene.Light;
        Section("Light");
        Number("Time of day", 0, 23.9, 0.1, () => l.Hour, v => l.SetHour((float)v), "h", true); Toggle("Day and night cycle", () => l.Cycle, v => l.Cycle = v);
        Number("Length of a full day", 1, 1440, 1, () => l.CycleMinutes, v => l.CycleMinutes = (float)v, "min");
        Buttons(("Morning", () => Set(8)), ("Noon", () => Set(13)), ("Evening", () => Set(18.6f)), ("Night", () => Set(22.5f))); Note("Ostriches rest more and look for the barn at night. The time of day returns to the scene default when the app restarts.");
    }
    private void Set(float h) { S.Scene.Light.SetHour(h); Refresh(); }
}

/// <summary>A picture button for one world.</summary>
public sealed partial class WorldCard : VBoxContainer
{
    private readonly WorldConfig _w; private readonly Services _s; private readonly StyleBoxFlat _frame = new() { DrawCenter = false }; private readonly Label _name;

    public WorldCard(WorldConfig w, Services s)
    {
        (_w, _s) = (w, s); SizeFlagsHorizontal = SizeFlags.ExpandFill; AddThemeConstantOverride("separation", 3);
        var b = new TextureButton { TextureNormal = ScenePage.Picture(w.Id), IgnoreTextureSize = true, StretchMode = TextureButton.StretchModeEnum.KeepAspectCovered, CustomMinimumSize = new Vector2(150, 98), SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipContents = true, MouseDefaultCursorShape = CursorShape.PointingHand, TooltipText = $"Change to {w.Name}" }; AddChild(b); b.Pressed += () => s.Worlds.Choose(w.Id);
        var edge = new Panel { MouseFilter = MouseFilterEnum.Ignore }; edge.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); edge.AddThemeStyleboxOverride("panel", _frame); b.AddChild(edge); _frame.SetBorderWidthAll(3);
        bool over = false; void Look() { bool now = (s.Worlds.Next ?? s.Worlds.Current).Id == w.Id; _frame.BorderColor = now ? Ui.Skin.Fit(new Color(w.Accent)) : over || b.HasFocus() ? Ui.Text : Colors.Transparent; _name!.Text = now ? w.Name + (s.Worlds.Next != null ? ", changing" : ", on screen") : w.Name; _name.AddThemeColorOverride("font_color", now ? Ui.Skin.Fit(new Color(w.Accent)) : Ui.Text); }
        _name = Ui.Label(w.Name, null, 14); _name.ClipText = true; AddChild(_name); b.MouseEntered += () => { over = true; Look(); }; b.MouseExited += () => { over = false; Look(); }; b.FocusEntered += Look; b.FocusExited += Look;
        double next = 0; TreeEntered += Look; b.Pressed += Look; s.Bus.Subscribe<Core.Events.WorldChanged>(_ => Look()); _tick = d => { if ((next -= d) <= 0) { next = 0.3; Look(); } };
    }
    private readonly Action<double> _tick;
    public override void _Process(double delta) { if (IsVisibleInTree()) _tick(delta); }
}
