using System.Globalization;
using System.Text.RegularExpressions;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;

namespace OstrichFarm.Core.Simulation;

/// <summary>
/// Chat commands for the streamer: /give and /equip for cosmetics, nameplates and looks, /set for size, height and color, /scene for the camera.
/// They work for two accounts only, recognised by what Twitch itself says about the sender. Nothing else can be reached from here.
/// Twitch keeps most messages that begin with a slash to itself, so an exclamation mark does the same.
/// </summary>
public sealed class OwnerCommands
{
    public const string Developer = "toomanyhooks";
    /// <summary>What the drawing side offers. Scene returns false if there is none by that name.</summary>
    public sealed record Stage(IReadOnlyList<Choosable> Looks, Func<IReadOnlyList<string>> Scenes, Action<string> Scene, ProfileFactory Profiles);
    private readonly FarmSimulation _sim; private readonly IProfileStore _store; private readonly CosmeticsService _items; private readonly NameplateService _plates; private readonly GameSettings _settings; private readonly Stage _stage; private readonly Func<string?> _own; private readonly Func<string, ViewerRef?> _find;

    private static readonly Dictionary<string, string> Kinds = new()
    {
        ["hat"] = "hat", ["hats"] = "hat", ["glasses"] = "glasses", ["neck"] = "neck", ["back"] = "back", ["name"] = "name", ["nameplate"] = "name", ["plate"] = "name", ["look"] = "look", ["style"] = "look",
        ["size"] = "size", ["height"] = "height", ["color"] = "color", ["colors"] = "color", ["colour"] = "color", ["colours"] = "color",
    };

    /// <param name="own">The user id of the account that is signed in.</param>
    /// <param name="find">A chatter of earlier days by exact name.</param>
    public OwnerCommands(EventBus bus, FarmSimulation sim, IProfileStore store, CosmeticsService items, NameplateService plates, GameSettings settings, Stage stage, Func<string?> own, Func<string, ViewerRef?> find)
    {
        (_sim, _store, _items, _plates, _settings, _stage, _own, _find) = (sim, store, items, plates, settings, stage, own, find);
        bus.Subscribe<ChatCommand>(e => { if (Allowed(e) && Run(e) is { } r) bus.Publish(new CommandDone(e.Viewer.DisplayName, r.Text, r.Ok)); });
    }

    private bool Allowed(ChatCommand e) => _settings.Commands.Enabled && e.Viewer.UserId != "" && (e.Viewer.UserId == _own() || _settings.Commands.Developer && e.Login.Equals(Developer, StringComparison.Ordinal));

    /// <summary>Whether a message is written like one of these commands, so that it does not appear in a bubble.</summary>
    public static bool Is(string text) => Split(text) is ({ } w, _) && (w is "give" or "equip" or "set" or "scene" || Kinds.ContainsKey(w));
    private static (string? Word, string More) Split(string text) { text = text.Trim(); if (text.Length < 2 || text[0] is not ('/' or '!')) return (null, ""); var p = text[1..].Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries); return p.Length == 0 ? (null, "") : (p[0].ToLowerInvariant(), p.Length > 1 ? p[1].Trim() : ""); }

    /// <summary>Null for anything that is not one of these commands.</summary>
    private (string Text, bool Ok)? Run(ChatCommand e)
    {
        var (word, rest) = Split(e.Text); if (word == null) return null; if (word == "scene") return Scene(rest); string? kind = null;
        if (word is not ("give" or "equip" or "set")) { if (!Kinds.TryGetValue(word, out kind)) return null; word = "give"; }
        // [@name] [type] item
        var who = e.Viewer; if (rest.StartsWith('@')) { var p = rest[1..].Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries); if (p.Length == 0) return ("Who is meant? Write the name right behind the @.", false); rest = p.Length > 1 ? p[1].Trim() : ""; if (Who(p[0], e) is not { } v) return ($"Nobody called {SpeechText.Clean(p[0], 30, "")} has been here.", false); who = v; }
        if (kind == null) { var p = rest.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries); if (p.Length == 0 || !Kinds.TryGetValue(p[0].ToLowerInvariant(), out kind)) return ("The type is missing: hat, glasses, neck, back, name, look, size, height or color.", false); rest = p.Length > 1 ? p[1].Trim() : ""; }
        if (rest == "") return ($"Which {kind}?", false); var profile = _sim.ProfileFor(who); bool lend = word == "equip"; var r = Change(profile, kind, rest, lend); if (r.Ok) _store.MarkDirty(profile); return ($"{who.DisplayName}: {r.Text}", r.Ok);
    }

    /// <summary>Twitch marks mentions with the account they mean. Otherwise the name of somebody who is or was in the farm.</summary>
    private ViewerRef? Who(string name, ChatCommand e)
    {
        name = name.TrimStart('@').TrimEnd(',', ':'); if (e.Parts?.FirstOrDefault(p => p.UserId != "" && (p.Login.Equals(name, StringComparison.OrdinalIgnoreCase) || p.Text.TrimStart('@').Equals(name, StringComparison.OrdinalIgnoreCase))) is { } m) return new ViewerRef(m.UserId, m.Text.TrimStart('@'));
        if (_sim.Flock.FirstOrDefault(o => o.Profile.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } o) return new ViewerRef(o.Id, o.Profile.DisplayName); return _find(name);
    }

    private (string Text, bool Ok) Change(OstrichProfile p, string kind, string item, bool lend)
    {
        bool none = item.ToLowerInvariant() is "none" or "off" or "nothing" or "remove";
        if (Enum.TryParse<CosmeticSlot>(kind, true, out var slot))
        {
            if (none) { p.Wardrobe.TakeOff(slot); return ($"wears no {kind} item any more", true); } if (_items.Catalog.Find(item, slot) is not { } i) return ($"no single {kind} item is called that", false);
            if (!lend) { _items.Set(p, slot, i.Id); return ($"has been given {i.Name}", true); } if (p.Wardrobe.Owns(i.Id)) p.Wardrobe.Wear(slot, i.Id); else p.Wardrobe.Lend(slot, i.Id); return ($"wears {i.Name}" + (p.Wardrobe.Owns(i.Id) ? "" : " for now"), true);
        }
        switch (kind)
        {
            case "name":
                if (none || item.Equals("auto", StringComparison.OrdinalIgnoreCase)) { _plates.Set(p, null); return ("has the usual nameplate again", true); } if ((item.Equals("vip", StringComparison.OrdinalIgnoreCase) ? _plates.Catalog.Of(PlateKind.Vip)[0] : _plates.Catalog.Find(item)) is not { } plate) return ("no single nameplate is called that", false);
                if (!lend || _plates.MayWear(p.Plates, plate)) { _plates.Set(p, plate.Id); return ($"has the nameplate {plate.Name}", true); } p.Plates.Lent = plate.Id; return ($"has the nameplate {plate.Name} for now", true);
            case "look":
                if (none) { p.Borrowed = null; p.Appearance = p.Appearance with { Style = null }; return ("looks like everybody else", true); } if (Choosable.Find(_stage.Looks, item) is not { } look) return ("no single look is called that", false);
                if (lend) { p.Borrowed = look.Id; return ($"has the look {look.Name} for now", true); } p.Borrowed = null; p.Appearance = p.Appearance with { Style = look.Id }; return ($"has the look {look.Name}", true);
            case "height":
                var m = Regex.Match(item, @"^(\d{1,3})\s*%?$"); if (!m.Success) { if (item.ToLowerInvariant() is not ("tall" or "short" or "taller" or "shorter" or "normal")) return ("write the height in percent, for example 110%", false); break; }
                p.Appearance = Paint.Tall(p.Appearance, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) / 100f); return ($"is {p.Appearance.HeightScale * 100:0}% tall", true);
            case "color": if (Paint.Colored(_stage.Profiles, p, item, Random.Shared) is not { } c) return ("no color is called that", false); p.Appearance = c.Look; return ($"has new colors: {c.Name}", true);
        }
        if (Paint.Sized(_stage.Profiles, p, item, Random.Shared) is not { } s) return ("write the size in percent, for example 100%", false); p.Appearance = s.Look; return ($"has a new size: {s.Name}", true);
    }

    private (string, bool) Scene(string name)
    {
        var all = _stage.Scenes().Select(n => new Choosable(n, n)).ToList(); if (Choosable.Find(all, name) is not { } to) return ($"There is no scene by that name. There are: {string.Join(", ", all.Select(a => a.Name))}.", false); _stage.Scene(to.Id); return ($"Scene: {to.Name}", true);
    }
}
