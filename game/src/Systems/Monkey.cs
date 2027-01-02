using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using OstrichFarm.Core.Behavior;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Twitch;
using OstrichFarm.Game.Admin;

namespace OstrichFarm.Game.Systems;

/// <summary>
/// --monkey=ROUNDS with --smoke-test: does thousands of random things in the real app, sensible and silly ones, and looks after each
/// whether everything still adds up. --seed=N repeats a run.
/// </summary>
public sealed partial class SmokeTest
{
    private static readonly string[] Odd = ["", " ", "hi", "Kappa", "LUL LUL LUL", "@", "@@@", "@ @ x", "!lurk", "!LURK now", "!", "!wear", "!wear top hat", "!takeoff all", "!plate auto", "日本語のテスト", "مرحبا بالعالم", "👨‍👩‍👧‍👦🏳️‍🌈🦩", "Z̸̢̛a̷l̴g̵o̶", "\u202Eevil\u202C", "[b]bold[/b] [url=x]y[/url]", "{name} {0} %s %d", "<script>alert(1)</script>", "'; drop table viewers; --", "\n\n\t\r\n", "\uE000\uE001\uE100", "a\0b", "\uD83D", "https://example.com/a?b=c", new string('W', 500), string.Join(' ', Enumerable.Repeat("word", 120)), new string('\u0301', 200), "NaN", "-1", "99999999999999999999", "lunar new year", "#ff00ff", "red", "biggest", "0.0001"];

    /// <summary>--endurance: the same few things over and over. Memory has to level out.</summary>
    private async Task Endurance()
    {
        long Mb() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return System.Environment.WorkingSet / 1048576; } _s.Settings.Change(s => s.Worlds.TransitionSeconds = 1); var worlds = new List<long>(); var farms = new List<long>();
        for (int i = 0; i < 24; i++) { foreach (var w in new[] { "western", "cyberpunk", "farm" }) { _s.Worlds.Choose(w); await Until(() => _s.Worlds.Next == null && _s.Worlds.Current.Id == w, 20); } if (i % 4 == 3) worlds.Add(Mb()); }
        for (int i = 0; i < 24; i++) { _s.Audience.ReturningViewers(30); await Wait(4); _app.CloseFarm("again"); await Wait(0.3); _app.OpenFarm(); await Until(() => _app.Farm != null, 30); _s = _app.Farm!; if (i % 4 == 3) farms.Add(Mb()); }
        Check("Changing worlds 72 times does not fill the memory", worlds[^1] - worlds[1] < 60, string.Join(", ", worlds) + " MB"); Check("Opening and closing the farm 24 times does not fill the memory", farms[^1] - farms[1] < 60, string.Join(", ", farms) + " MB");
    }

    private async Task Monkey(int rounds)
    {
        int seed = int.TryParse(Args.Value("seed"), out int given) ? given : 1; var r = new Rng((ulong)seed); string last = ""; var trail = new Queue<string>(); var errors = new List<string>(); int closed = 0; void Listen(LogEntry e) { if (e.Level == LogLevel.Error) lock (errors) errors.Add($"{last}: {e.Source}: {e.Message}"); }
        string Text() => r.Unit() < 0.15f ? string.Concat(Enumerable.Range(0, r.Int(40)).Select(_ => (char)r.Int(0xFFFF))) : Odd[r.Int(Odd.Length)]; T One<T>(IReadOnlyList<T> l) => l[r.Int(l.Count)];
        string Typed() => System.Text.Encoding.UTF8.GetString(System.Text.Encoding.UTF8.GetBytes(Text())); // a keyboard makes no broken characters
        ViewerRef Who() => r.Unit() < 0.1f ? new($"sim:odd{r.Int(30)}", Text()) : _s.Audience.Named(r.Int(70)); GameLog.Added += Listen; _s.Settings.Change(s => { s.Population.MaxActive = 40; s.Worlds.TransitionSeconds = 1; }); _s.Audience.ReturningViewers(30);
        for (int n = 0; n < rounds; n++)
        {
            if (_app.Farm == null) { closed++; await Wait(r.Range(0, 0.5f)); _app.OpenFarm(); if (!await Until(() => _app.Farm != null, 60)) { Check("The farm opens again", false, $"round {n}"); return; } _s = _app.Farm!; GameLog.Added -= Listen; GameLog.Added += Listen; }
            var s = _s; var sim = s.Simulation; var admin = _app.Admin!; string? bird = sim.Flock.Count > 0 ? One(sim.Flock).Id : null; int what = r.Int(40);
            try
            {
                switch (what)
                {
                    case 0 or 1 or 2 or 3 or 4: last = "chat"; for (int i = r.Int(8); i >= 0; i--) s.Audience.SayAs(Who(), r.Unit() < 0.3f ? $"@{Who().DisplayName} {Text()}" : Text(), (ViewerRoles)r.Int(8)); break;
                    case 5: last = "flood"; for (int i = 0; i < 400; i++) s.Audience.Say(Who(), Text()); break;
                    case 6: last = "world"; s.Worlds.Choose(One(s.Worlds.Catalog.Worlds).Id); break;
                    case 7: last = "ban"; s.Bus.Post(new ViewerBanned(Guid.NewGuid().ToString(), bird != null ? new(bird, "x") : Who(), r.Unit() < .5f, Text(), EventOrigin.Simulated)); break;
                    case 8: last = "unban"; foreach (var b in sim.Barred.ToArray()) s.Bus.Post(new ViewerUnbanned(new(b, "x"))); break;
                    case 9: last = "subscription"; for (int i = r.Int(5); i >= 0; i--) s.Audience.Subscribe(Who(), (SubscriptionKind)r.Int(3), r.Int(100), Text()); break;
                    case 10 or 11 or 12: last = "redeem"; var rw = One(s.Rewards.All); last += " " + rw.Id; s.Audience.Redeem(Who(), rw.Id, Text()); break;
                    case 13: last = "raid"; s.Audience.Raid(Text(), r.Int(30)); break;
                    case 14: last = "twitch sample"; TwitchSamples.Post(s.Bus, One(TwitchSamples.All).Id, Who(), Text(), r.Int(1000), s.Settings.Current.Twitch, s.Rewards); break;
                    case 15 or 16: last = "behavior"; if (bird != null) { string id = One(s.Behaviors.Behaviors).Id; last += " " + id; sim.RequestBehavior(bird, new BehaviorRequest(id, r.Unit() < .5f ? BehaviorPriority.Administrative : BehaviorPriority.ViewerCommand, "monkey") { Hold = r.Unit() < .5f }); } break;
                    case 17: last = "pick up"; if (bird != null) { s.Flock.Select(bird); admin.Preview.Test = true; admin.Preview.Grip(bird); } break;
                    case 18: last = "put down"; admin.Preview.Test = false; break;
                    case 19: last = "fence"; s.Celebrations.BringToFront(Who()); break;
                    case 20: last = "free"; if (bird != null) OstrichesPage.Free(s, bird); break;
                    case 21: last = "barn"; s.Roof.Enqueue(Who()); break;
                    case 22: last = "bed"; if (bird != null) s.Lurk.PutToBed(bird, "put to bed by you"); break;
                    case 23: last = "send home"; if (bird != null) sim.SendHome(bird, "monkey"); break;
                    case 24: last = "unstick"; if (bird != null) sim.Unstick(bird); break;
                    case 25: last = "drive"; _app.Drive(r.Unit() < .7f); _driving = true; (_throttle, _steer) = (r.Range(-1, 1), r.Range(-1, 1)); break;
                    case 26: last = "stop driving"; _driving = false; _app.Drive(false); if (r.Unit() < .5f) s.Yard.Restore(); else s.Yard.Yard.BringHome(); break;
                    case 27 or 28 or 29: last = "setting " + Twist(s, r, Typed); break;
                    case 30: last = "camera"; s.Camera.Apply(One(s.Camera.Presets().ToList()).Preset, r.Unit() < .5f); break;
                    case 31: last = "stop shows"; s.Celebrations.Cancel(); break;
                    case 32: last = "friendship"; if (bird != null) s.Social.Set(bird, Who().UserId, r.Int(1000)); break;
                    case 33: last = "alert"; s.Alerts.Director.Test(One(s.Alerts.Book.All), Core.Alerts.AlertFacts.Sample(One(s.Alerts.Book.All), AlertForms.Tester)); break;
                    case 34 when r.Unit() < 0.25f: last = "close farm"; _driving = false; _app.CloseFarm(Typed()); break;
                    default: last = Press(admin, r, Typed); break;
                }
            }
            catch (Exception e) { errors.Add($"{last}: {e}"); }
            trail.Enqueue(last); if (trail.Count > 12) trail.Dequeue(); await Wait(r.Unit() < .1f ? r.Range(0.5f, 3) : r.Range(0.01f, 0.2f)); if (_app.Farm is not { } now) continue; _s = now;
            foreach (var o in now.Simulation.Flock) { var p = o.Body.Position; if (!float.IsFinite(p.X + p.Y + p.Z + o.Body.Yaw + o.Body.Speed + o.Body.Bounce)) errors.Add($"{last}: {o.Id} at {p}"); else if (!o.Abducted && (p.X is < -20 or > 36 || Math.Abs(p.Z) > 20 || p.Y > 12)) errors.Add($"{last}: {o.Id} outside at {p}, {o.Behavior.Current?.Definition.Id}"); }
            var v = now.Yard.Yard; if (!float.IsFinite(v.Position.X + v.Position.Y + v.Position.Z)) errors.Add($"{last}: vehicle at {v.Position}"); if (now.Flock.Views.Count != now.Simulation.Flock.Count) errors.Add($"{last}: {now.Flock.Views.Count} drawn, {now.Simulation.Flock.Count} in the farm: {string.Join(" ", now.Simulation.Flock.Select(o => o.Id).Concat(now.Flock.Views.Keys).GroupBy(x => x).Where(g => g.Count() != 2).Select(g => $"{g.Key} x{g.Count()} {now.Simulation.Get(g.Key)?.Behavior.Current?.Definition.Id}"))}");
            if (n % 250 == 0) GD.Print($"AT {n} {System.Environment.WorkingSet / 1048576} MB, {GC.GetTotalMemory(false) / 1048576} managed, {Performance.GetMonitor(Performance.Monitor.ObjectNodeCount):0} nodes, {now.Simulation.Flock.Count} ostriches, last {last}"); if (errors.Count > 0) { GD.Print($"MONKEY round {n} after {string.Join(" > ", trail)}"); foreach (var e in errors.Distinct().Take(3)) GD.Print("MONKEY    " + e); _failed++; errors.Clear(); if (_failed > 25) break; }
        }
        GameLog.Added -= Listen; Check($"{rounds} random actions with seed {seed} leave everything in order", _failed == 0, $"closed and opened {closed} times, {System.Environment.WorkingSet / 1048576} MB");
    }

    /// <summary>Sets any setting to anything.</summary>
    private static string Twist(Services s, Rng r, Func<string> text)
    {
        string name = ""; s.Settings.Change(all =>
        {
            var groups = typeof(GameSettings).GetProperties().Where(p => p.PropertyType.IsClass && p.PropertyType != typeof(string) && p.Name is not ("Twitch" or "Updates" or "Alerts" or "Storage")).ToList(); var g = groups[r.Int(groups.Count)]; var fields = g.PropertyType.GetProperties().Where(p => p.CanWrite && p.Name is not "MaxActive").ToList(); if (fields.Count == 0) return; var f = fields[r.Int(fields.Count)]; name = $"{g.Name}.{f.Name}"; var t = f.PropertyType; var at = g.GetValue(all); double x = r.Int(8) switch { 0 => double.NaN, 1 => 0, 2 => -1, 3 => 1e9, 4 => double.PositiveInfinity, _ => r.Range(0, 100) };
            object? v = t == typeof(bool) ? r.Unit() < .5f : t == typeof(float) ? (float)x : t == typeof(int) ? double.IsFinite(x) ? (int)x : 0 : t == typeof(string) ? text() : t.IsEnum ? Enum.ToObject(t, r.Int(5)) : null; if (v != null) { f.SetValue(at, v); name += $" = {v}"; }
        }); return name.Length > 80 ? name[..80] : name;
    }

    private static readonly string[] Hands = ["open", "folder", "browse", "choose", "sign in", "twitch", "github", "download", "install", "link", "file", "restore", "send report", "form"];
    /// <summary>Uses any control on any page.</summary>
    private static string Press(AdminPanel admin, Rng r, Func<string> text)
    {
        string[] pages = ["Worlds", "Events", "Graphics", "App and storage", "Developer tools", "Scenes", "Dashboard", "Redeems", "Overlays", "Ostriches", "Feedback", "Vehicle"]; var page = r.Unit() < .4f ? admin.OpenPage(pages[r.Int(pages.Length)]) : admin.Showing; if (r.Unit() < .4f) page.OpenPart(r.Int(6));
        var all = page.FindChildren("*", "Control", true, false).OfType<Control>().Where(c => c.IsVisibleInTree() && c is BaseButton { Disabled: false } or Godot.Range or LineEdit or ItemList).Where(c => c is not ScrollBar).ToList(); if (all.Count == 0) return "nothing to press"; var x = all[r.Int(all.Count)]; string where = $"{page.Title}: {x.GetClass()} ";
        switch (x)
        {
            case OptionButton { ItemCount: > 0 } o: int k = r.Int(o.ItemCount); o.Select(k); o.EmitSignal(OptionButton.SignalName.ItemSelected, k); return where + o.GetItemText(k);
            case BaseButton b: string t = (b as Button)?.Text + b.TooltipText; if (Hands.Any(h => t.Contains(h, StringComparison.OrdinalIgnoreCase))) return where + "left alone"; if (b.ToggleMode) b.ButtonPressed = !b.ButtonPressed; else b.EmitSignal(BaseButton.SignalName.Pressed); return where + t;
            case Godot.Range g: g.Value = r.Int(4) switch { 0 => g.MinValue, 1 => g.MaxValue, _ => r.Range((float)g.MinValue, (float)g.MaxValue) }; return where + g.Value;
            case LineEdit l when l.Editable: l.Text = text(); l.EmitSignal(LineEdit.SignalName.TextChanged, l.Text); if (r.Unit() < .5f) l.EmitSignal(LineEdit.SignalName.TextSubmitted, l.Text); return where + l.PlaceholderText;
            case ItemList { ItemCount: > 0 } i: int m = r.Int(i.ItemCount); i.Select(m); i.EmitSignal(ItemList.SignalName.ItemSelected, m); return where + i.GetItemText(m);
        }
        return where;
    }
}
