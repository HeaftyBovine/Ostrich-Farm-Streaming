using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using OstrichFarm.Game.Ostriches;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Twitch;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;


/// <summary>The streamer's own list of channel point rewards.</summary>
public sealed partial class RewardsPage : Page
{
    public override string Title => "Redeems"; public override string About => "What viewers can get for channel points";
    private static readonly (RewardKind Kind, string Name)[] Kinds = [(RewardKind.ChooseItem, "An item the viewer types"), (RewardKind.RandomItem, "A random new item"), (RewardKind.Item, "One certain item"), (RewardKind.Nameplate, "A nameplate"), (RewardKind.Fence, "Jump on the fence"), (RewardKind.Roof, "Climb the barn"), (RewardKind.World, "Change the world"), (RewardKind.Look, "A look for their ostrich"), (RewardKind.Color, "New colors"), (RewardKind.Size, "A new size"), (RewardKind.Build, "A look I build myself"), (RewardKind.Behavior, "Do something")];
    private Reward? _edit; private Action _showEditor = () => { };
    protected override void Build() => Parts(_ => true, ("Rewards", List), ("Looks", Looks), ("Items", Items), ("Commands", Commands), ("Test", Test)); public const int TestPart = 4;

    /// <summary>What the streamer can write in chat.</summary>
    private void Commands()
    {
        Section("Commands in chat"); Core.Config.CommandSettings C() => S.Settings.Current.Commands; Toggle("Commands for me", () => C().Enabled, v => S.Settings.Change(s => s.Commands.Enabled = v), "They work for the Twitch account that is signed in here, and for nobody else in your chat.");
        Toggle("Also for TooManyHooks", () => C().Developer, v => S.Settings.Change(s => s.Commands.Developer = v), "The Twitch account of the person who made this app. Only these commands, nothing else.");
        Note("Write them with ! or /. Twitch keeps most messages that begin with / to itself and says \"Unrecognized command\". Then use ! instead.");
        foreach (var (title, lines) in new[] { ("Unlock", "!give @name hat beanie\n!hat beanie   (for yourself)"), ("Put on for now, without unlocking", "!equip @name look skeleton\n!equip name slime raid\nIt is gone when something else takes its place, or when the app closes."), ("Size, height and color", "!set @name size 100%\n!size 80%\n!height 110%\n!set @name color turquoise"), ("Camera", "!scene overview\n!scene barn yard") }) { Section(title); var n = Add(Ui.Note(lines)); n.AddThemeColorOverride("font_color", Ui.Text); }
        Section("Types"); Note("hat, glasses, neck, back, name (nameplate), look, size, height, color. \"none\" takes something off. Size goes from 70% to 140%, height from 80% to 120%. What a command did is in the activity list.");
    }
    private LineEdit _who = null!; public override bool Takes(string viewerId, string name) { if (_edit != null && Part == 0) return true; if (Part != TestPart) return false; _who.Text = name; return true; }

    private string Gives(Reward r)
    {
        string slot = r.Slot switch { null => "item", CosmeticSlot.Neck or CosmeticSlot.Back => r.Slot.ToString()!.ToLowerInvariant() + " item", _ => r.Slot.ToString()!.ToLowerInvariant() }; var c = S.Cosmetics.Catalog;
        return r.Kind switch { RewardKind.ChooseItem => $"The viewer names the {slot}", RewardKind.RandomItem => $"A random {slot}", RewardKind.Item => c.Get(r.Item)?.Name ?? "Nothing chosen", RewardKind.Nameplate => (S.Nameplates.Catalog.Get(r.Plate)?.Name ?? "Nothing chosen") + " nameplate", RewardKind.Fence => r.AskText ? "On the fence, says what they type" : "The ostrich jumps on the fence", RewardKind.Roof => "The ostrich climbs the barn", RewardKind.World => r.World == "" ? "The viewer names a world" : r.World == "random" ? "A random world" : "Brings " + (S.Worlds.Catalog.Get(r.World)?.Name ?? "nothing"), RewardKind.Look => r.Look == "" ? "The viewer names a look" : "Look: " + (OstrichStyles.All.FirstOrDefault(l => l.Id == r.Look).Name ?? "nothing"), RewardKind.Color => r.Color == "" ? "The viewer names a color" : "Random new colors", RewardKind.Size => r.Size switch { "" => "The viewer names a size", "random" => "A random size", "normal" => "Back to the first size", var z => $"The ostrich gets {z}" }, RewardKind.Build => Built(r.Plan), _ => $"The ostrich: {r.Behavior?.Replace('_', ' ')}, {(r.Hold ? "until something else" : $"{r.Seconds:0} s")}" };
    }

    private static string Built(LookPlan? p)
    {
        if (p == null) return "Nothing chosen"; var l = new List<string>(); if (p.Style != LookPlan.Keep) l.Add(p.Style == LookPlan.Everybody ? "look of everybody" : OstrichStyles.All.FirstOrDefault(x => x.Id == p.Style).Name ?? "?"); if (p.Colors != LookPlan.Keep) l.Add(p.Colors switch { LookPlan.Original => "first colors", LookPlan.Random => "random colors", LookPlan.Own => "your colors", var c => c.Replace('_', ' ') });
        if (p.Shape != LookPlan.Keep) l.Add(p.Shape switch { LookPlan.Original => "first size", LookPlan.Random => "random size", _ => $"size {p.Size * 100:0}%, height {p.Height * 100:0}%" }); return string.Join(", ", l) is { Length: > 0 } s ? char.ToUpper(s[0]) + s[1..] : "Nothing chosen";
    }

    private void List()
    {
        Section("On Twitch"); Toggle("Keep these rewards on my channel", () => S.Settings.Current.Twitch.ManageRewards, v => { S.Settings.Change(s => s.Twitch.ManageRewards = v); if (v) S.Twitch.RequestSync(); }, "Creates, changes and removes these rewards on Twitch to match the list.");
        var status = Add(Ui.Note("")); OnLive(() => status.Text = S.Twitch.State != TwitchState.Live ? "Not connected. Sign in under Twitch and OBS." : !S.Settings.Current.Twitch.ManageRewards ? "Off. Nothing on your channel is changed." : S.Twitch.RewardStatus);
        Note("Rewards you made yourself on Twitch are never touched. When a redemption cannot be honored, for example because the viewer already owns the item, the points go back automatically.");
        Section("Your rewards"); var list = Add(new VBoxContainer()); string shown = "";
        void Fill(string _ = "")
        {
            string sig = string.Join('|', S.Rewards.All.Select(r => r.ToString())); if (sig == shown) return;
            // While a price is being typed, the row must stay where it is.
            if (list.GetChildren().OfType<Control>().Any(c => c.FindChildren("*", "LineEdit", true, false).OfType<LineEdit>().Any(l => l.HasFocus()))) return; shown = sig;
            foreach (var c in list.GetChildren()) { list.RemoveChild(c); c.QueueFree(); }
            foreach (var r in S.Rewards.All)
            {
                var box = new PanelContainer { ThemeTypeVariation = "Well" }; list.AddChild(box); var h = new MarginContainer(); foreach (var x in new[] { "left", "top", "bottom" }) h.AddThemeConstantOverride("margin_" + x, 5); box.AddChild(h);
                var rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }; rows.AddThemeConstantOverride("separation", 0); h.AddChild(rows); var a = new HBoxContainer(); var b = new HBoxContainer(); rows.AddChild(a); rows.AddChild(b);
                var name = Ui.Label(r.Title); name.SizeFlagsHorizontal = SizeFlags.ExpandFill; name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; name.TooltipText = r.Title; name.MouseFilter = MouseFilterEnum.Pass; name.AddThemeFontOverride("font", Ui.BoldFont); if (!r.Enabled) name.AddThemeColorOverride("font_color", Ui.Dim); a.AddChild(name);
                a.AddChild(Ui.Button("", () => { _edit = S.Rewards.Get(r.Id); _showEditor(); }, "Edit", "pencil", "FlatButton")); a.AddChild(Ui.Button("", () => { S.Rewards.Remove(r.Id); if (_edit?.Id == r.Id) { _edit = null; _showEditor(); } }, "Remove", "close", "FlatButton"));
                var gives = Ui.Label(Gives(r), Ui.Dim, 14); gives.SizeFlagsHorizontal = SizeFlags.ExpandFill; gives.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; b.AddChild(gives); var cost = new SpinBox { MinValue = 1, MaxValue = 1_000_000_000, Value = r.Cost, CustomMinimumSize = new Vector2(112, 0), TooltipText = "Price in channel points" }; b.AddChild(cost); cost.ValueChanged += x => Update(r.Id, y => y with { Cost = (int)x });
                var on = new CheckButton { ButtonPressed = r.Enabled, TooltipText = "On or off" }; b.AddChild(on); on.Toggled += v => Update(r.Id, x => x with { Enabled = v });
            }
        }
        S.Rewards.Changed += j => Fill(); OnRefresh(() => Fill()); OnLive(() => Fill());
        Editor(); Primary("Build a look", BuildLook); var row = Buttons(("Add reward", () => { _edit = new Reward { Title = "", Cost = 1000, Kind = RewardKind.Item, Item = S.Cosmetics.Catalog.Items[0].Id }; _showEditor(); }), ("Bring back originals", () => S.Rewards.AddMissingDefaults()));
    }
    public void BuildLook() { _edit = new Reward { Title = "", Cost = 2000, Kind = RewardKind.Build, Plan = new() { Colors = LookPlan.Own } }; OpenPart(0); _showEditor(); }
    private void Update(string id, Func<Reward, Reward> f) { if (S.Rewards.Get(id) is { } r) S.Rewards.Save(f(r)); }

    private void Editor()
    {
        var box = Add(new PanelContainer { ThemeTypeVariation = "Well", Visible = false }); var m = new MarginContainer(); foreach (var x in new[] { "left", "right", "top", "bottom" }) m.AddThemeConstantOverride("margin_" + x, 9); box.AddChild(m); var v = new VBoxContainer(); m.AddChild(v); var head = Ui.Heading("", 18); v.AddChild(head);
        HBoxContainer Line(string label, Control c) { var h = new HBoxContainer(); var l = Ui.Label(label); l.CustomMinimumSize = new Vector2(104, 0); h.AddChild(l); c.SizeFlagsHorizontal = SizeFlags.ExpandFill; h.AddChild(c); v.AddChild(h); return h; }
        OptionButton Pick(IEnumerable<string> names) { var o = new OptionButton { FitToLongestItem = false }; foreach (var n in names) o.AddItem(n); return o; }
        var items = S.Cosmetics.Catalog.Items.OrderBy(i => i.Slot).ThenBy(i => i.Name).ToList(); var plates = S.Nameplates.Catalog.Plates.ToList(); var acts = S.Behaviors.Behaviors.Where(b => b.Id is not ("enter" or "leave" or "fence_show" or "flee" or "lurk" or "roof_show")).Select(b => b.Id).ToList(); var slots = Enum.GetValues<CosmeticSlot>();
        var title = new LineEdit { MaxLength = 45, PlaceholderText = "Name on Twitch" }; Line("Title", title); var cost = new SpinBox { MinValue = 1, MaxValue = 1_000_000_000 }; Line("Price", cost); var kind = Pick(Kinds.Select(k => k.Name)); Line("It gives", kind);
        var slot = Pick(new[] { "Any kind of item" }.Concat(slots.Select(s => $"Only: {s}"))); var lSlot = Line("From", slot); var item = Pick(items.Select(i => $"{i.Name} ({i.Slot.ToString().ToLowerInvariant()})")); var lItem = Line("Item", item); var plate = Pick(plates.Select(p => p.Name)); var lPlate = Line("Nameplate", plate); var act = Pick(acts.Select(a => a.Replace('_', ' '))); var lAct = Line("Action", act); var secs = new SpinBox { MinValue = 3, MaxValue = 600, Format = "%s s" }; var hold = new CheckButton { Text = "Until something else happens" }; var lHold = Line("How long", hold); var lSecs = Line("For", secs); var ask = new CheckButton { Text = "Says what the viewer types" }; var lAsk = Line("Message", ask); var worlds = S.Worlds.Catalog.Worlds; var world = Pick(new[] { "The viewer types it", "A random one" }.Concat(worlds.Select(w => w.Name))); var lWorld = Line("World", world); var pause = new SpinBox { MinValue = 0, MaxValue = 3600, Step = 5, Format = "%s s", TooltipText = "For this long nobody else can change the world. Their points go back." }; var lPause = Line("Then rest for", pause); var looks = OstrichStyles.All; var look = Pick(new[] { "The viewer types it" }.Concat(looks.Select(l => l.Name))); var lLook = Line("Look", look);
        var color = Pick(["The viewer types it", "Random ones"]); var lColor = Line("Colors", color); string[] sizes = ["", "random", "bigger", "smaller", "taller", "shorter", "normal"]; var size = Pick(["The viewer types it", "A random one", "A bit bigger each time", "A bit smaller each time", "A bit taller each time", "A bit shorter each time", "Back to the first size"]); var lSize = Line("Size", size);
        // The builder: everything starts as "leave it", so a reward can change one thing or all of them.
        var pals = S.Profiles.PaletteIds; string[] styleIds = [LookPlan.Keep, LookPlan.Everybody, .. looks.Select(l => l.Id)], colorIds = [LookPlan.Keep, LookPlan.Own, LookPlan.Random, LookPlan.Original, .. pals], shapeIds = [LookPlan.Keep, LookPlan.Own, LookPlan.Random, LookPlan.Original];
        var bStyle = Pick(new[] { "Leave it", "Like everybody" }.Concat(looks.Select(l => l.Name))); var lStyle = Line("Look", bStyle); var bColors = Pick(new[] { "Leave them", "My own", "Random", "Their first ones" }.Concat(pals.Select(p => p.Replace('_', ' ')))); var lColors = Line("Colors", bColors); var dabs = new VBoxContainer(); dabs.AddThemeConstantOverride("separation", 4); v.AddChild(dabs);
        ColorPickerButton Dab(string what) { var b = new ColorPickerButton { EditAlpha = false, CustomMinimumSize = new Vector2(0, 28), SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = what }; var h = new HBoxContainer(); var l = Ui.Label(what, Ui.Dim, 14); l.CustomMinimumSize = new Vector2(104, 0); l.HorizontalAlignment = HorizontalAlignment.Right; h.AddChild(l); h.AddChild(b); dabs.AddChild(h); return b; }
        ColorPickerButton cFeather = Dab("Feathers"), cPlume = Dab("Plumes"), cNeck = Dab("Neck"), cLegs = Dab("Legs"), cBeak = Dab("Beak"); var bShape = Pick(["Leave it", "My own", "Random", "Their first one"]); var lShape = Line("Size", bShape); SpinBox Percent(float lo, float hi) => new() { MinValue = Math.Round(lo * 100), MaxValue = Math.Round(hi * 100), Step = 1, Format = "%s %%" }; var bSize = Percent(Paint.Smallest, Paint.Largest); var lWide = Line("Whole ostrich", bSize); var bHigh = Percent(Paint.Lowest, Paint.Highest); var lHigh = Line("Height", bHigh); bSize.TooltipText = "100% is the middle. Ostriches are born between 88% and 112%."; bHigh.TooltipText = "Stretches or squeezes only the height.";
        Button copy = null!; copy = Ui.Button("Copy from the selected ostrich", () => { if (S.Flock.SelectedId is not { } id || S.Simulation.Get(id) is not { } o) return; var a = o.Profile.Appearance; bStyle.Select(Array.IndexOf(styleIds, a.Style ?? LookPlan.Everybody)); bColors.Select(1); (cFeather.Color, cPlume.Color, cNeck.Color, cLegs.Color, cBeak.Color) = (new(a.Feather), new(a.Plume), new(a.Neck), new(a.Legs), new(a.Beak)); bShape.Select(1); bSize.Value = Math.Round(a.BodyScale * 100); bHigh.Value = Math.Round(a.HeightScale * 100); Fields(); }, "Click an ostrich in the preview first. You can change it to your taste under Ostriches, Look."); v.AddChild(copy); OnLive(() => copy.Disabled = S.Flock.SelectedId == null);
        foreach (var o in new[] { bStyle, bColors, bShape }) o.ItemSelected += _ => Fields();
        LookPlan Plan() { string H(ColorPickerButton b) => "#" + b.Color.ToHtml(false); return new() { Style = styleIds[Math.Max(0, bStyle.Selected)], Colors = colorIds[Math.Max(0, bColors.Selected)], Feather = H(cFeather), Plume = H(cPlume), Neck = H(cNeck), Legs = H(cLegs), Beak = H(cBeak), Shape = shapeIds[Math.Max(0, bShape.Selected)], Size = (float)bSize.Value / 100, Height = (float)bHigh.Value / 100 }; } hold.Toggled += _ => Fields();
        var prompt = new LineEdit { MaxLength = 200, PlaceholderText = "Automatic" }; Line("Description", prompt); var error = Ui.Note(""); error.AddThemeColorOverride("font_color", Ui.Bad); v.AddChild(error);
        void Fields() { var k = Kinds[kind.Selected].Kind; lSlot.Visible = k is RewardKind.ChooseItem or RewardKind.RandomItem; lItem.Visible = k == RewardKind.Item; lPlate.Visible = k == RewardKind.Nameplate; lAct.Visible = lHold.Visible = k == RewardKind.Behavior; lSecs.Visible = k == RewardKind.Behavior && !hold.ButtonPressed; lAsk.Visible = k == RewardKind.Fence; lWorld.Visible = lPause.Visible = k == RewardKind.World; lLook.Visible = k == RewardKind.Look; lColor.Visible = k == RewardKind.Color; lSize.Visible = k == RewardKind.Size;
            bool b = k == RewardKind.Build; lStyle.Visible = lColors.Visible = lShape.Visible = copy.Visible = b; dabs.Visible = b && bColors.Selected == 1; lWide.Visible = lHigh.Visible = b && bShape.Selected == 1; }
        kind.ItemSelected += _ => Fields(); var h2 = new HBoxContainer(); v.AddChild(h2);
        var save = Ui.Button("Save reward", () =>
        {
            if (_edit is not { } e) return; var k = Kinds[kind.Selected].Kind;
            var r = e with { Title = title.Text, Prompt = prompt.Text, Cost = (int)cost.Value, Kind = k, Slot = k is RewardKind.ChooseItem or RewardKind.RandomItem && slot.Selected > 0 ? slots[slot.Selected - 1] : null, Item = k == RewardKind.Item ? items[item.Selected].Id : null, Plate = k == RewardKind.Nameplate ? plates[plate.Selected].Id : null, Behavior = k == RewardKind.Behavior ? acts[act.Selected] : null, Seconds = (float)secs.Value, Hold = k == RewardKind.Behavior && hold.ButtonPressed, AskText = ask.ButtonPressed, World = k != RewardKind.World || world.Selected == 0 ? "" : world.Selected == 1 ? "random" : worlds[world.Selected - 2].Id, Pause = (float)pause.Value, Look = k == RewardKind.Look && look.Selected > 0 ? looks[look.Selected - 1].Id : "", Color = k == RewardKind.Color && color.Selected == 1 ? "random" : "", Size = k == RewardKind.Size ? sizes[Math.Max(0, size.Selected)] : "", Plan = k == RewardKind.Build ? Plan() : null, TwitchId = S.Rewards.Get(e.Id)?.TwitchId };
            if (S.Rewards.Save(r) is { } wrong) { error.Text = "Not saved: " + wrong + "."; error.Visible = true; return; } _edit = null; _showEditor();
        }, null, null, "PrimaryButton"); save.SizeFlagsHorizontal = SizeFlags.ExpandFill; h2.AddChild(save); var cancel = Ui.Button("Cancel", () => { _edit = null; _showEditor(); }); cancel.SizeFlagsHorizontal = SizeFlags.ExpandFill; h2.AddChild(cancel);
        _showEditor = () =>
        {
            box.Visible = _edit != null; error.Visible = false; if (_edit is not { } r) return; head.Text = r.Id == "" ? "New reward" : "Edit reward"; title.Text = r.Title; prompt.Text = r.Prompt; cost.Value = r.Cost; secs.Value = r.Seconds; hold.SetPressedNoSignal(r.Hold); ask.SetPressedNoSignal(r.AskText); world.Select(r.World == "" ? 0 : r.World == "random" ? 1 : worlds.FindIndex(w => w.Id == r.World) + 2); pause.Value = r.Pause; look.Select(r.Look == "" ? 0 : Array.FindIndex(looks, l => l.Id == r.Look) + 1); color.Select(r.Color == "" ? 0 : 1); size.Select(Math.Max(0, Array.IndexOf(sizes, r.Size)));
            var pl = r.Plan ?? new LookPlan(); bStyle.Select(Math.Max(0, Array.IndexOf(styleIds, pl.Style))); bColors.Select(Math.Max(0, Array.IndexOf(colorIds, pl.Colors))); (cFeather.Color, cPlume.Color, cNeck.Color, cLegs.Color, cBeak.Color) = (new(pl.Feather), new(pl.Plume), new(pl.Neck), new(pl.Legs), new(pl.Beak)); bShape.Select(Math.Max(0, Array.IndexOf(shapeIds, pl.Shape))); bSize.Value = Math.Round(pl.Size * 100); bHigh.Value = Math.Round(pl.Height * 100); kind.Select(Array.FindIndex(Kinds, k => k.Kind == r.Kind)); slot.Select(r.Slot is { } sl ? Array.IndexOf(slots, sl) + 1 : 0); item.Select(Math.Max(0, items.FindIndex(i => i.Id == r.Item))); plate.Select(Math.Max(0, plates.FindIndex(p => p.Id == r.Plate))); act.Select(Math.Max(0, acts.IndexOf(r.Behavior ?? "dance"))); Fields();
            CallDeferred(ScrollContainer.MethodName.EnsureControlVisible, box); title.GrabFocus();
        };
    }
    /// <summary>For pictures and the acceptance test.</summary>
    public void EditFirst(string? id = null) { _edit = id is null ? S.Rewards.All[0] : S.Rewards.Get(id); _showEditor(); }

    private void Test()
    {
        Section("Try a reward"); Note("This works like a real redemption, but no points are spent.");
        var who = _who = Add(new LineEdit { PlaceholderText = "Chatter (empty: the selected ostrich)", MaxLength = 25 }); var reward = Add(new OptionButton { FitToLongestItem = false }); var text = Add(new LineEdit { PlaceholderText = "What the viewer types, for example: top hat", MaxLength = 200 }); var result = Ui.Note(""); string sig = "";
        OnRefresh(() => { string now = string.Join('|', S.Rewards.All.Select(r => r.Title)); if (now == sig) return; sig = now; int at = reward.Selected; reward.Clear(); foreach (var r in S.Rewards.All) reward.AddItem(r.Title); if (S.Rewards.All.Count > 0) reward.Select(Math.Clamp(at, 0, S.Rewards.All.Count - 1)); });
        Primary("Redeem", () =>
        {
            if (S.Rewards.All.Count == 0) { result.Text = "There is no reward yet."; return; } var name = who.Text.Trim(); ViewerRef v;
            if (name != "") { var known = S.Simulation.Flock.FirstOrDefault(o => o.Profile.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase)); v = known != null ? new(known.Id, known.Profile.DisplayName) : new("sim:named:" + name.ToLowerInvariant(), name); }
            else if (S.Flock.SelectedId is { } id && S.Simulation.Get(id) is { } o) v = new(id, o.Profile.DisplayName); else { result.Text = "Enter a name or select an ostrich first."; return; }
            var chosen = S.Rewards.All[Math.Max(0, reward.Selected)]; bool words = chosen.Kind == RewardKind.Fence && !v.UserId.StartsWith("sim:") && text.Text.Trim() != ""; if (words) { result.Text = "A real chatter's ostrich only says what they wrote themselves. Enter an invented name to test with a message."; return; } S.Audience.Redeem(v, chosen.Id, text.Text);
        }); Add(result); S.Bus.Subscribe<RewardResolved>(e => result.Text = e.Message + (e.Accepted ? "" : ". The points would go back."));
        Section("Recent redemptions"); var log = Add(Ui.Note("")); double next = 0; OnLive(() => { double now = Time.GetTicksMsec() / 1000.0; if (now < next) return; next = now + 1; var l = S.Database.RecentRedemptions(15); log.Text = l.Count == 0 ? "None yet." : string.Join("\n", l.Select(r => r.Message + (r.Accepted ? "" : " (refund)"))); });
    }

    private void Looks()
    {
        Section("Look of the ostriches"); Tiles("styles", OstrichStyles.All.Append((OstrichStyles.Mixed, "A mix of all")), () => S.Settings.Current.Graphics.OstrichStyle, id => S.Settings.Change(s => s.Graphics.OstrichStyle = id));
        Note("For everybody without a look of their own. Colors, cosmetics, names and movements stay the same in every look. In the mix, each chatter gets one look and keeps it."); Note("One ostrich can have its own look: choose it under Ostriches, Cosmetics, or offer it as a reward. The reward \"New look for my ostrich\" is in the list and switched off at first.");
        Section("Colors and sizes for channel points"); Primary("Build a look", BuildLook); Note("Put together a look, five colors, a size and a height, and sell it as a reward. A reward can also let the viewer choose: \"New color for my ostrich\" and \"New size for my ostrich\" are in the list and switched off at first."); Note("Colors that can be typed: " + string.Join(", ", S.Profiles.PaletteIds.Select(p => p.Replace('_', ' ')).Concat(Paint.ColorNames)) + ", and codes such as #7d4fb0. Sizes: " + string.Join(", ", Paint.SizeNames.SkipLast(1)) + ", or 70 to 140 percent. \"Normal\" brings back what the ostrich was born with.");
        Section("Own looks"); Value("Ostriches here with their own look", () => $"{S.Simulation.Flock.Count(o => o.Profile.Appearance.Style != null)}");
    }

    private void Items()
    {
        Section("Item names"); Note("This is what viewers can type for a reward that lets them choose."); foreach (var slot in Enum.GetValues<CosmeticSlot>()) { Add(Ui.Label(slot.ToString())).AddThemeFontOverride("font", Ui.BoldFont); Note(string.Join(", ", S.Cosmetics.Catalog.Items.Where(i => i.Slot == slot && i.Available).Select(i => i.Name).Order())); }
        Section("In chat"); Note("!wear top hat puts on an unlocked item. !takeoff hat, !takeoff top hat or !takeoff all takes items off. !plate neon nights shows an owned nameplate, and !plate auto goes back to the automatic one. !lurk makes the ostrich lie down in the barn until its viewer writes again.");
    }
}

/// <summary>The tractor, or whatever stands in its place in this world.</summary>
public sealed partial class VehiclePage : Page
{
    public override string Title => "Vehicle"; public override string About => "Nobody has to know about this"; public override bool Secret => true; private VehicleSettings V => S.Settings.Current.Vehicle;
    protected override void Build()
    {
        var y = S.Yard.Yard; Section("Driving"); var name = Add(Ui.Heading("", 19)); Button go = null!; go = Primary("Drive", () => App.Drive(!y.Driving)); OnLive(() => { name.Text = S.Yard.VehicleName; go.Text = y.Driving ? "Stop driving" : "Drive"; });
        Note("W A S D or the arrow keys steer, Space slides, Esc stops. A game controller works too: triggers for speed, left stick to steer, A to slide. The camera stays where it is. You can drive out of the farm and up the hills behind it, and over the top if you are fast enough. At the edge of the map the vehicle bounces back. Keep the control window in front while you drive."); Value("Speed", () => $"{Math.Abs(y.Speed) * 3.6:0} km/h");
        // Each step is a little more than the one before, so that sensible values stay easy to set and silly ones are possible.
        static double Fast(double v) => 2 * Math.Pow(75, v / 100); static double Hard(double v) => v <= 0 ? 0 : 0.1 * Math.Pow(500, v / 100);
        Slider("Top speed", 0, 100, 1, () => Math.Round(Math.Log(Math.Max(2, V.TopSpeed) / 2) / Math.Log(75) * 100), v => S.Settings.Change(s => s.Vehicle.TopSpeed = (float)Fast(v)), "", "Up to 540 km/h.", text: v => $"{Fast(v) * 3.6:0} km/h"); Slider("Bump", 0, 100, 1, () => V.Bump <= 0.1f ? 0 : Math.Round(Math.Log(V.Bump / 0.1) / Math.Log(500) * 100), v => S.Settings.Change(s => s.Vehicle.Bump = (float)Hard(v)), "", "How far ostriches bounce. At 0 the vehicle passes through them. Ostriches always land safely inside the farm.", text: v => v <= 0 ? "Off" : $"{Hard(v) * 100:0}%"); Toggle("Tire marks", () => V.TireMarks, v => S.Settings.Change(s => s.Vehicle.TireMarks = v));
        Section("Damage"); Value("Broken fences", () => $"{y.Objects.Count(o => o.Down && o.Type == "fence")}"); Value("Knocked over", () => $"{y.Objects.Count(o => o.Down && o.Type != "fence")}"); Buttons(("Bring the vehicle back", () => y.BringHome()), ("Put everything back", () => { App.Drive(false); S.Yard.Restore(); }));
        Note("Damage, tire marks and the vehicle's place are never saved. They also disappear when the world changes. Ostriches walk around moved barrels, crates and the parked vehicle, but broken fences do not let them out. The front fence section holds while somebody is standing on it.");
    }
}

/// <summary>Writing in the world, and fonts.</summary>
public sealed partial class ScenePage
{
    private WorldText? Sel => S.Texts.Get(S.Signs.SelectedId);
    private void Edit(Func<WorldText, WorldText> f) { if (Sel is { } t) S.Texts.Save(f(t)); }

    internal static readonly List<(string Id, string Name)> Installed = OS.GetSystemFonts().Order().Select(f => ("system:" + f, f)).ToList();
    private static List<(string Id, string Name)> All(params (string, string)[] first) => first.Concat(Fonts.Shipped).Concat(Fonts.Files().Select(f => ("file:" + f, f + " (added)"))).Concat(Installed).ToList();

    private void Signs()
    {
        Section("Signs in this world"); var list = Add(new ItemList { CustomMinimumSize = new Vector2(0, 140), AllowReselect = true }); var ids = new List<string>(); string sig = "";
        void Fill()
        {
            var all = S.Texts.In(S.Worlds.Current.Id).ToList(); string now = string.Join('|', all.Select(t => t.Id + t.Text + t.Hidden)); if (now != sig) { sig = now; list.Clear(); ids = all.Select(t => t.Id).ToList(); foreach (var t in all) { int i = list.AddItem(t.Text.Replace("\\n", " ").Replace('\n', ' ') + (t.Hidden ? "  (removed)" : "")); if (t.Hidden) list.SetItemCustomFgColor(i, Ui.Dim); } }
            int at = ids.IndexOf(S.Signs.SelectedId ?? ""); if (at < 0) list.DeselectAll(); else if (!list.IsSelected(at)) { list.Select(at); list.EnsureCurrentIsVisible(); }
        }
        list.ItemSelected += i => { S.Signs.Select(ids[(int)i]); Refresh(); }; OnRefresh(Fill); OnLive(Fill); S.Signs.SelectionChanged += Refresh; S.Texts.Changed += _ => Refresh(); Note("Or click a sign in the preview.");
        Buttons(("Add sign here", () => { S.Signs.Select(S.Texts.Add(S.Worlds.Current.Id, "New sign", [0, 2.2f, -4]).Id); Refresh(); }), ("Add in all worlds", () => { S.Signs.Select(S.Texts.Add("", "New sign", [0, 2.2f, -4]).Id); Refresh(); }));
        var pizzas = Add(new VBoxContainer()); Block(pizzas, Toppings); OnRefresh(() => pizzas.Visible = S.Worlds.Current.Pizzas.Count > 0); OnLive(() => pizzas.Visible = S.Worlds.Current.Pizzas.Count > 0);
        Section("Selected sign"); var none = Add(Ui.Note("Nothing selected.")); var box = Add(new VBoxContainer()); var outer = BeginGroup(box);
        var text = Add(new TextEdit { CustomMinimumSize = new Vector2(0, 62), WrapMode = TextEdit.LineWrappingMode.Boundary, PlaceholderText = "Text on the sign" }); text.TextChanged += () => Edit(t => t with { Text = text.Text, Hidden = false }); OnRefresh(() => { if (!text.HasFocus() && Sel is { } t && text.Text != t.Text.Replace("\\n", "\n")) text.Text = t.Text.Replace("\\n", "\n"); });
        Slider("Size", 0.08, 3, 0.02, () => Sel?.Size ?? 0.4, v => Edit(t => t with { Size = (float)v }), " m"); FontRow("Font", () => Sel?.Font ?? "", v => Edit(t => t with { Font = v }), ("", "Same as all signs"));
        Color("Color", () => new Color(Sel?.Color ?? "#ffffff"), c => Edit(t => t with { Color = "#" + c.ToHtml(false) })); Toggle("Outline", () => Sel?.Outline is { Length: > 0 }, v => Edit(t => t with { Outline = v ? "#2a211b" : "" })); Color("Outline color", () => new Color(Sel?.Outline is { Length: > 0 } o ? o : "#2a211b"), c => Edit(t => t with { Outline = "#" + c.ToHtml(false) }));
        Toggle("Board behind it", () => Sel?.Board is { Length: > 0 }, v => Edit(t => t with { Board = v ? "#8a6238" : "" })); Color("Board color", () => new Color(Sel?.Board is { Length: > 0 } b ? b : "#8a6238"), c => Edit(t => t with { Board = "#" + c.ToHtml(false) }));
        void Axis(string label, int i, double lo, double hi) => Number(label, lo, hi, 0.05, () => Sel?.Position[i] ?? 0, v => Edit(t => { var p = t.Position.ToArray(); p[i] = (float)v; return t with { Position = p }; }), "m"); Axis("Left and right", 0, -60, 60); Axis("Height", 1, 0, 30); Axis("Back and front", 2, -60, 30);
        Number("Turn", -180, 180, 1, () => Sel?.Yaw ?? 0, v => Edit(t => t with { Yaw = (float)v }), "°"); Toggle("Readable from both sides", () => Sel?.BothSides ?? false, v => Edit(t => t with { BothSides = v }));
        var act = Buttons(("Remove", () => { if (Sel is { } t) { S.Texts.Remove(t.Id); if (S.Texts.Get(t.Id) == null) S.Signs.Select(null); Refresh(); } }), ("Original", () => { if (Sel is { } t) { S.Texts.Restore(t.Id); Refresh(); } })); EndGroup(outer);
        OnRefresh(() => { box.Visible = Sel != null; none.Visible = Sel == null; if (Sel is { } t) ((Button)act.GetChild(1)).Disabled = !S.Texts.IsShipped(t.Id) || !S.Texts.IsChanged(t.Id); });
    }

    /// <summary>Only in a world with pizzas for signs.</summary>
    private void Toppings()
    {
        var world = S.Worlds.Catalog.Worlds.First(w => w.Pizzas.Count > 0); PizzaSettings P() => S.Settings.Current.Worlds.Pizza; var signs = world.Pizzas; int which = 0; IEnumerable<string> Chosen() => which == 0 ? signs.Select(p => p.Id) : [signs[which - 1].Id];
        Section("Toppings"); Choice("Pizza", signs.Select(p => p.Name).Prepend("All of them").ToArray(), () => which, i => { which = i; Refresh(); }); var grid = Add(new GridContainer { Columns = 2 }); grid.AddThemeConstantOverride("h_separation", 6); grid.AddThemeConstantOverride("v_separation", 6);
        foreach (var (id, name) in Pizza.Toppings)
        {
            var b = Ui.Button(name, () => { }, null, null, "TabOff"); b.SizeFlagsHorizontal = SizeFlags.ExpandFill; grid.AddChild(b); Entry(name + " on the pizza signs", b); bool On() => Chosen().All(s => P().Of(s).Contains(id));
            b.Pressed += () => { bool want = !On(); S.Settings.Change(s => { foreach (var sign in Chosen().ToList()) s.Worlds.Pizza.Set(sign, id, want); }); }; OnRefresh(() => b.ThemeTypeVariation = On() ? "TabOn" : "TabOff");
        }
        Slider("How much", 20, 200, 10, () => P().Amount * 100, v => S.Settings.Change(s => s.Worlds.Pizza.Amount = (float)v / 100), "%"); Buttons(("Only cheese", () => S.Settings.Change(s => { foreach (var x in Chosen().ToList()) s.Worlds.Pizza.Signs[x] = []; })), ("Pineapple and ham", () => S.Settings.Change(s => { foreach (var x in Chosen().ToList()) s.Worlds.Pizza.Signs.Remove(x); })));
    }

    private void FontRow(string label, Func<string> get, Action<string> set, params (string, string)[] first)
    {
        var o = new OptionButton { CustomMinimumSize = new Vector2(210, 0), FitToLongestItem = false }; var fonts = All(first).DistinctBy(f => f.Id).ToList(); void Items() { o.Clear(); foreach (var f in fonts) o.AddItem(f.Name); } Items(); Row(label, null, o);
        o.ItemSelected += i => set(fonts[(int)i].Id); OnRefresh(() => { var now = All(first).DistinctBy(f => f.Id).ToList(); if (now.Count != fonts.Count) { fonts = now; Items(); } int at = fonts.FindIndex(f => f.Id == get()); o.Select(Math.Max(0, at)); });
    }
    private void FontChoices()
    {
        FontSettings F() => S.Settings.Current.Fonts; void Choose(string title, string sample, Func<string> get, Action<GameSettings, string> set, params (string, string)[] first)
        {
            Section(title); FontRow("Font", get, v => S.Settings.Change(s => set(s, v)), first); var l = Add(Ui.Label(sample, null, 26)); l.ClipText = true; string last = "?"; OnRefresh(() => { string id = get() == "auto" ? S.Worlds.Current.SignFont : get(); if (id == last) return; last = id; l.AddThemeFontOverride("font", Fonts.Get(id)); });
        }
        Choose("Names over ostriches", "TurboNoodle 123", () => F().Names, (s, v) => s.Fonts.Names = v); Choose("Speech bubbles", "I love this farm!", () => F().Bubbles, (s, v) => s.Fonts.Bubbles = v); Choose("Signs", "OSTRICH FARM", () => F().Signs, (s, v) => s.Fonts.Signs = v, ("auto", "Matches the world")); Note("A single sign can have its own font: select it under Signs.");
        Section("Your own fonts"); var info = Ui.Note("Fonts installed in Windows are already in the lists above. You can also add a .ttf or .otf file."); var d = new FileDialog { FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, Title = "Choose a font", Filters = ["*.ttf,*.otf,*.woff2;Fonts"] }; AddChild(d); d.FileSelected += p => { try { info.Text = Fonts.Add(p) is { } id ? $"{id[5..]} added. You find it in the lists above." : "This is not a font file."; } catch (System.IO.IOException e) { info.Text = $"The font could not be copied: {e.Message}"; } Refresh(); };
        Add(info); Buttons(("Add font file", () => d.PopupCentered(new Vector2I(900, 600))), ("Open fonts folder", () => { System.IO.Directory.CreateDirectory(Fonts.Folder); Ui.ShowFolder(Fonts.Folder); })); Note("If a font lacks a letter, such as in Japanese names, the standard font steps in. Make sure a font's licence allows use on stream.");
    }
}
