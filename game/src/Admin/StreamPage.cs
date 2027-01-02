using System;
using System.Linq;
using Godot;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Twitch;
using OstrichFarm.Game.Systems;

namespace OstrichFarm.Game.Admin;

/// <summary>Everything outside Ostrich Farm: the Twitch account it listens to, and the ways into OBS.</summary>
public sealed partial class StreamPage : Page
{
    public override string Title => "Twitch and OBS"; public override string About => "Your channel, and how the farm gets on stream"; private const string Console = "https://dev.twitch.tv/console/apps/create";
    public const int TwitchPart = 0, SourcesPart = 1, BroadcastPart = 2, OverlayPart = 3;
    private TwitchSettings T => S.Settings.Current.Twitch;
    protected override void Build() => Parts(_ => true, ("Twitch", Twitch), ("Browser sources", Sources), ("Broadcast", BroadcastWindow), ("Overlays", OverlayWindow));

    private void Twitch()
    {
        var t = S.Twitch; Section("Connection"); var state = Add(Ui.Heading("", 19)); state.AutowrapMode = TextServer.AutowrapMode.WordSmart; var why = Add(Ui.Note(""));
        var code = Add(new VBoxContainer()); code.AddChild(Ui.Note("Twitch has opened in your browser. Check that it shows this code, then approve.")); var big = Ui.Heading("", 34); big.HorizontalAlignment = HorizontalAlignment.Center; big.ThemeTypeVariation = "AccentLabel"; code.AddChild(big); code.AddChild(Ui.Button("Open Twitch again", () => OpenTwitch(t.Code?.Address)));
        var go = Primary("Sign in with Twitch", () => { if (T.ClientId.Trim() == "") { why.Text = "Enter your client ID below first. The three steps explain where to get it."; return; } _opened = null; t.Start(fresh: true); }); var again = Add(Ui.Button("Connect", () => t.Start())); var stop = Add(Ui.Button("Cancel", () => t.Stop())); var outB = Add(Ui.Button("Sign out", () => t.SignOut()));
        OnLive(() =>
        {
            bool wait = t.State == TwitchState.WaitingForApproval, on = t.State is TwitchState.Live or TwitchState.Connecting or TwitchState.Reconnecting, saved = t.Login.HasToken;
            state.Text = t.State switch { TwitchState.Live => $"Live on {t.Account?.Login}", TwitchState.WaitingForApproval => "Waiting for you on Twitch", TwitchState.Connecting => "Connecting", TwitchState.Reconnecting => "Connection lost, trying again", _ => saved ? "Signed in, not connected" : "Not signed in" }; state.AddThemeColorOverride("font_color", t.State == TwitchState.Live ? Ui.Good : t.Problem != "" ? Ui.Bad : Ui.Text);
            if (t.Problem != "") why.Text = t.Problem; else if (t.State == TwitchState.Live) why.Text = $"{t.Received} events received{(t.LastEvent is { } l ? $", the last at {l:HH:mm:ss}" : "")}. {string.Join(" ", t.Missing.Select(m => $"{TwitchConnection.NameOf(m.Key)}: {m.Value}"))}"; else if (wait || on) why.Text = "";
            why.Visible = why.Text != ""; code.Visible = wait && t.Code != null; big.Text = t.Code?.UserCode ?? ""; go.Visible = !wait && !on && !saved; again.Visible = !wait && !on && saved; stop.Visible = wait; outB.Visible = saved && !wait;
            if (t.Code is { } c && c.Device != _opened) { _opened = c.Device; OpenTwitch(c.Address); }
        });
        Section("Is everything working?"); var list = Add(new VBoxContainer()); list.AddThemeConstantOverride("separation", 3); var rows = new System.Collections.Generic.Dictionary<string, (TextureRect Icon, Label Text)>();
        foreach (var p in t.Parts) { var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", 8); list.AddChild(h); var pic = new TextureRect { Texture = Icons.Get("stop", 15), StretchMode = TextureRect.StretchModeEnum.KeepCentered }; h.AddChild(pic); var name = Ui.Label(p.Name, null, 14); name.CustomMinimumSize = new Vector2(168, 0); h.AddChild(name); var text = Ui.Label("", Ui.Dim, 14); text.SizeFlagsHorizontal = SizeFlags.ExpandFill; text.ClipText = true; text.MouseFilter = MouseFilterEnum.Pass; h.AddChild(text); rows[p.Type] = (pic, text); }
        OnLive(() => { foreach (var p in t.Parts) { var (pic, text) = rows[p.Type]; pic.Modulate = p.On ? Ui.Good : p.Problem != "" ? Ui.Bad : Ui.Dim; string say = p.Problem != "" ? p.Problem : !p.On ? "not connected" : p.Last is { } at ? $"{p.Received} received, last at {at:HH:mm}" : "ready"; if (text.Text != say) text.Text = text.TooltipText = say; } });
        Note("Green means that Twitch has agreed to send it. Try the rest of the way here: the event is written the way Twitch writes it and takes the same path through the app.");
        var who = Add(new LineEdit { PlaceholderText = "Name (empty: ExampleViewer)", MaxLength = 25 }); var words = Add(new LineEdit { PlaceholderText = "Message", MaxLength = 300 }); var pick = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill }; foreach (var (_, name) in TwitchSamples.All) pick.AddItem(name); var amount = new SpinBox { MinValue = 1, MaxValue = 100000, Value = 5, TooltipText = "Months, gifts, bits or raiders" }; var line = Add(new HBoxContainer()); line.AddChild(pick); line.AddChild(amount); Entry("Test a Twitch event", pick); var said = Ui.Note("");
        void Test(string kind) { if (AlertForms.Invented(S, who.Text) is not { } tester) { said.Text = "This is a real chatter. Their ostrich only says what they wrote themselves, so choose an invented name."; return; } var reward = S.Rewards.All.FirstOrDefault(r => r.Enabled && r.Id == "fence_time") ?? S.Rewards.All.FirstOrDefault(r => r.Enabled); bool ok = TwitchSamples.Post(S.Bus, kind, tester, words.Text, (int)amount.Value, T, S.Rewards, reward); said.Text = ok ? S.Alerts.Server?.Screens.Count > 0 ? "Sent." : "Sent. Alerts have nowhere to appear: open the overlay window, or add the Overlays source in OBS." : "This event has no effect with your settings."; }
        Buttons(("Send this one", () => Test(TwitchSamples.All[pick.Selected].Id)), ("Send all, one by one", () => { double at = 0; foreach (var (kind, _) in TwitchSamples.All) { GetTree().CreateTimer(at + 0.05).Timeout += () => { if (IsInstanceValid(this) && IsInsideTree()) Test(kind); }; at += 4; } })); Add(said);
        Section("Live check"); var badge = Add(new LiveBadge(S.Live, S.Twitch)); Entry("Live check", badge); var when = Add(Ui.Note("")); OnLive(() => { when.Text = LiveBadge.Clock(S.Live); when.Visible = when.Text != ""; });
        Number("Check every", 1, 10, 1, () => S.Settings.Current.Session.CheckMinutes, v => S.Settings.Change(s => s.Session.CheckMinutes = (int)v), "min"); Toggle("Close the farm when the stream ends", () => S.Settings.Current.Session.CloseWhenOffline, v => S.Settings.Change(s => s.Session.CloseWhenOffline = v), "Everyone goes home and the welcome screen returns. Before that, Twitch is asked a second time. A farm that you open without being live stays open.");
        Section("Set up once"); Note("Twitch wants to know which program is asking. You register Ostrich Farm in your own name, once. It is free.");
        Note("1. Open the Twitch developer console and sign in with your streaming account. Twitch asks for two-factor sign-in to be switched on."); Add(Ui.Button("Open the developer console", () => OS.ShellOpen(Console)));
        Note("2. Register an application. Name: anything that is not taken, such as your channel name plus Ostrich Farm. OAuth redirect URL: http://localhost. Category: Application Integration. Client type: Public. That last one matters.");
        Note("3. Open it with Manage, copy the Client ID and paste it here. There is no secret to copy: never paste a client secret anywhere in this app."); var id = new LineEdit { PlaceholderText = "Client ID", MaxLength = 60 }; Add(id); id.TextChanged += x => S.Settings.Change(s => s.Twitch.ClientId = x.Trim()); OnRefresh(() => { if (!id.HasFocus()) id.Text = T.ClientId; });
        Section("Options"); Toggle("Connect when the app starts", () => T.ConnectOnStart, v => S.Settings.Change(s => s.Twitch.ConnectOnStart = v)); Toggle("Include chatters from a shared chat", () => T.SharedChat, v => S.Settings.Change(s => s.Twitch.SharedChat = v), "When you stream together, messages from the other channels also bring ostriches.");
        Note("Accounts that never get an ostrich, separated by commas. Your own account is put in front when you sign in, followed by common bots. Take it out if you want an ostrich yourself: it wears the Broadcaster plate."); OnLive(() => { if (T.OwnListed != _listed) { _listed = T.OwnListed; Refresh(); } }); var bots = Add(new LineEdit { MaxLength = 1000 }); bots.TextChanged += x => S.Settings.Change(s => s.Twitch.IgnoredChatters = x); OnRefresh(() => { if (!bots.HasFocus()) bots.Text = T.IgnoredChatters; });
        Section("What Ostrich Farm may do", false); Note("It asks Twitch for four permissions. Read followers: new follows for alerts. Read chat: messages, subs, gifts and raids. Manage channel points: only rewards it created itself, and only if you switch that on under Redeems. Moderate: Twitch requires it for hearing about bans. Ostrich Farm bans nobody and never writes in chat.");
        Note(OperatingSystem.IsWindows() ? "The sign-in is stored encrypted, and only your Windows account can read it. Your password never reaches this app." : "On this system the sign-in is only kept until the app closes.");
    }
    private string? _opened, _listed;
    /// <summary>Only ever opens Twitch.</summary>
    public static void OpenTwitch(string? address) { if (Uri.TryCreate(address, UriKind.Absolute, out var u) && u.Scheme == "https" && (u.Host == "twitch.tv" || u.Host.EndsWith(".twitch.tv"))) OS.ShellOpen(address!); }

    // ---- OBS ---------------------------------------------------------------------------------------

    private void Sources()
    {
        var s = S.Settings.Current; Add(Ui.Note("In OBS, add a Browser source, paste one of these addresses and enter its size. All three can be used at once. They keep running while Ostrich Farm is minimized, and nothing is drawn for a source that is not in use."));
        var wrong = Add(Ui.Note("")); wrong.AddThemeColorOverride("font_color", Ui.Bad); OnLive(() => { wrong.Text = S.Alerts.Problem; wrong.Visible = wrong.Text != ""; });
        void Source(string name, string view, string what, Func<string> size, Func<string> state)
        {
            Section(name); Note(what); var h = Add(new HBoxContainer()); var address = new LineEdit { Editable = false, SizeFlagsHorizontal = SizeFlags.ExpandFill }; h.AddChild(address); Button copy = null!; copy = Ui.Button("Copy", () => { DisplayServer.ClipboardSet(S.Alerts.AddressOf(view)); copy.Text = "Copied"; GetTree().CreateTimer(1.5).Timeout += () => copy.Text = "Copy"; }, null, null, "PrimaryButton"); h.AddChild(copy); h.AddChild(Ui.Button("Try", () => OS.ShellOpen(S.Alerts.AddressOf(view)), "Opens it in your browser"));
            OnRefresh(() => address.Text = S.Alerts.AddressOf(view)); Entry(name + " browser source", address); Value("Size to enter in OBS", size); var l = Add(Ui.Note("")); OnLive(() => l.Text = state());
        }
        string Speed(FrameStream f, string view) => !S.Sources.Watched(view) ? "Not in use." : $"In use: {f.FramesPerSecond} frames per second, {f.MegabitsPerSecond:0} Mbit/s, {f.PackMs:0} ms of work per frame beside the game.";
        Source("Farm", AlertServer.Farm, "What the broadcast window shows, with every camera. It is transparent if you switch on the transparent background below.", () => $"{Math.Round(s.Broadcast.Width * s.Sources.Scale)} x {Math.Round(s.Broadcast.Height * s.Sources.Scale)}", () => Speed(S.Sources.Farm, AlertServer.Farm)); Toggle("Transparent background", () => s.Broadcast.Transparent, v => S.Settings.Change(x => x.Broadcast.Transparent = v), "Hides sky, ground and distant scenery. Also applies to the broadcast window.");
        Source("Bottom overlay", AlertServer.Bottom, "Always transparent, with a camera of its own for the lower edge of the stream. The farm above can show something else at the same time.", () => $"{Math.Round(s.Sources.BottomWidth * s.Sources.Scale)} x {Math.Round(s.Sources.BottomHeight * s.Sources.Scale)}", () => Speed(S.Sources.Bottom, AlertServer.Bottom));
        Number("Width", 320, 3840, 2, () => s.Sources.BottomWidth, v => S.Settings.Change(x => x.Sources.BottomWidth = (int)v), "px"); Number("Height", 120, 2160, 2, () => s.Sources.BottomHeight, v => S.Settings.Change(x => x.Sources.BottomHeight = (int)v), "px");
        Toggle("Keep ostriches near the front fence", () => s.Sources.KeepInStrip, v => S.Settings.Change(x => x.Sources.KeepInStrip = v), "While this source is in use. It also affects the normal view, because it is the same farm. When off, only those who happen to be at the front stand on the edge."); Buttons(("Size, fence and shadows", () => ((OverlaysPage)Panel.OpenPage("Overlays")).ShowBottom()));
        Source("Overlays", AlertServer.Overlays, "Your alerts with sound, video, pictures, text and the talking ostrich.", () => $"{s.Alerts.Width} x {s.Alerts.Height}", () => S.Alerts.ObsConnected ? "In use. Sound comes from OBS, and the overlay window stays silent." : "Not in use.");
        (string, int, int)[] sizes = [("1920 x 1080", 1920, 1080), ("2560 x 1440", 2560, 1440), ("1280 x 720", 1280, 720), ("1080 x 1080", 1080, 1080), ("1080 x 1920, upright", 1080, 1920), ("1920 x 480, strip", 1920, 480)]; Choice("Overlay size", sizes.Select(x => x.Item1).ToArray(), () => Math.Max(0, Array.FindIndex(sizes, x => x.Item2 == s.Alerts.Width && x.Item3 == s.Alerts.Height)), i => S.Settings.Change(x => (x.Alerts.Width, x.Alerts.Height) = (sizes[i].Item2, sizes[i].Item3)));
        Note("Switch on \"Control audio via OBS\" in the source if you want its volume in the mixer. Leave \"Shutdown source when not visible\" off, otherwise alerts are missed.");
        Section("Quality of farm and bottom overlay"); Choice("Frames per second", ["15", "24", "30", "60"], () => s.Sources.FrameRate switch { <= 15 => 0, <= 24 => 1, <= 30 => 2, _ => 3 }, i => S.Settings.Change(x => x.Sources.FrameRate = new[] { 15, 24, 30, 60 }[i])); Slider("Resolution", 25, 100, 5, () => s.Sources.Scale * 100, v => S.Settings.Change(x => x.Sources.Scale = (float)v / 100), "%"); Slider("Sharpness", 40, 100, 1, () => s.Sources.Quality, v => S.Settings.Change(x => x.Sources.Quality = (int)v), "%");
        Note("Set the FPS in the OBS source to the same number. A browser source costs more work than capturing the broadcast window, because every frame is packed and unpacked again. If your game suffers, lower the resolution or use the broadcast window.");
        Section("Address"); Number("Port", 1024, 65535, 1, () => s.Alerts.Port, v => S.Settings.Change(x => x.Alerts.Port = (int)v)).TooltipText = "Only change this if another program uses the number. The addresses change with it."; Note("The addresses only work on this computer. Links and files in alerts come from you alone. Nothing from chat is ever opened.");
    }

    private void BroadcastWindow()
    {
        var c = S.Settings.Current;
        Section("Broadcast window"); var show = Primary("Show broadcast window", () => { if (S.Output.IsOpen) S.Output.Close(); else S.Output.Open(); }); OnLive(() => show.Text = S.Output.IsOpen ? "Hide broadcast window" : "Show broadcast window"); Note("For Window Capture or Game Capture in OBS. It takes the least work, because the picture never leaves the graphics card. It must stay open; it may sit behind other windows.");
        Section("Image"); (string N, int W, int H)[] sizes = [("1920 x 1080", 1920, 1080), ("1280 x 720", 1280, 720), ("2560 x 1440", 2560, 1440), ("3840 x 2160", 3840, 2160), ("1080 x 1920", 1080, 1920), ("1920 x 480, strip", 1920, 480), ("960 x 320", 960, 320)];
        Choice("Common sizes", sizes.Select(x => x.N).Append("Custom").ToArray(), () => { int i = Array.FindIndex(sizes, x => x.W == c.Broadcast.Width && x.H == c.Broadcast.Height); return i < 0 ? sizes.Length : i; }, i => { if (i < sizes.Length) S.Settings.Change(s => (s.Broadcast.Width, s.Broadcast.Height) = (sizes[i].W, sizes[i].H)); });
        Number("Width", 320, 3840, 2, () => c.Broadcast.Width, v => S.Settings.Change(s => s.Broadcast.Width = (int)v), "px"); Number("Height", 180, 2160, 2, () => c.Broadcast.Height, v => S.Settings.Change(s => s.Broadcast.Height = (int)v), "px"); Number("Frame rate limit", 10, 240, 1, () => c.Broadcast.FrameRate, v => S.Settings.Change(s => s.Broadcast.FrameRate = (int)v), "fps");
        Section("Window"); AppPage.StartChoice(this, "Open with the farm", () => c.Broadcast.Start, (s, v) => s.Broadcast.Start = v); Toggle("Borderless", () => c.Broadcast.Borderless, v => S.Settings.Change(s => s.Broadcast.Borderless = v)); Toggle("Fullscreen (Esc to leave)", () => c.Broadcast.Fullscreen, v => S.Settings.Change(s => s.Broadcast.Fullscreen = v));
        Toggle("Transparent background", () => c.Broadcast.Transparent, v => S.Settings.Change(s => s.Broadcast.Transparent = v), "Hides sky, ground and distant scenery."); Buttons(("Make window match image size", () => S.Output.MatchWindowToOutput()));
        string[] keys = ["", "#00ff00", "#ff00ff", "#0000ff"]; Choice("Behind a transparent picture", ["Nothing", "Green", "Magenta", "Blue"], () => Math.Max(0, Array.IndexOf(keys, c.Broadcast.KeyColor.ToLowerInvariant())), i => S.Settings.Change(s => s.Broadcast.KeyColor = keys[i]));
        Section("OBS, normal picture"); Note($"Add a Window Capture source and choose \"{BroadcastOutput.WindowTitle}\". Set Window Match Priority to \"Window title must match\". The title never changes, so OBS finds the window again after a restart. Do not minimise the broadcast window; it may sit behind other windows.");
        Section("OBS, transparent picture"); Note($"Window Capture shows black where the picture is transparent. Add a Game Capture source instead, set Mode to \"Capture specific window\", choose \"{BroadcastOutput.WindowTitle}\" and switch on \"Allow Transparency\". Place it above your game. If that stays black on your computer, set the color behind the picture to green here, use Window Capture, and add a Color Key filter to it in OBS.");
    }

    private void OverlayWindow()
    {
        Section("Overlay window"); Label info = null!; var open = Primary("Open overlay window", () => { if (S.Alerts.Window.Running) S.Alerts.Window.Close(); else info.Text = S.Alerts.OpenWindow() ?? ""; }); OnLive(() => open.Text = S.Alerts.Window.Running ? "Close overlay window" : "Open overlay window"); info = Add(Ui.Note("")); OnLive(() => info.Visible = info.Text != "");
        AppPage.StartChoice(this, "Open with the farm", () => S.Settings.Current.Alerts.Start, (s, v) => s.Alerts.Start = v); string[] back = ["#101314", "#000000", "#00ff00", "#ff00ff", "#0000ff"]; Choice("Background", ["Dark", "Black", "Green", "Magenta", "Blue"], () => Math.Max(0, Array.IndexOf(back, S.Settings.Current.Alerts.Background)), i => S.Settings.Change(s => s.Alerts.Background = back[i]));
        Section("In OBS"); Note($"Add a Window Capture source and choose \"{EventsWindow.Title}\". Set the background to green here and add a Color Key filter in OBS to remove it. The browser source for overlays needs neither, because it is transparent by itself.");
    }
}
