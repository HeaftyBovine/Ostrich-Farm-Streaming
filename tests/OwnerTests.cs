using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Simulation;
using OstrichFarm.Core.Twitch;
using System.Text.Json;

namespace OstrichFarm.Tests;

public class OwnerCommandTests
{
    private readonly World _w = new(); private readonly List<CommandDone> _said = new(); private readonly NameplateService _plates; private string _scene = ""; private int _n;
    public OwnerCommandTests()
    {
        var items = new CosmeticsService(_w.Bus, _w.Sim, _w.Store, new MemoryLog(), CosmeticCatalog.Load(Files.Read("cosmetics.json")), 3); _plates = new(_w.Bus, _w.Sim, _w.Store, new MemoryLog(), new MemoryRaids(), NameplateCatalog.Load(Files.Read("nameplates.json")), _w.Settings);
        _ = new OwnerCommands(_w.Bus, _w.Sim, _w.Store, items, _plates, _w.Settings, new([new("gold", "Gold statue"), new("skeleton", "Skeleton"), new("normal", "Normal")], () => ["Overview", "Barn yard", "Top down", "Gate"], s => _scene = s, new(PaletteCatalog.Load(Files.Read("palettes.json")))), () => "1", n => n.Equals("oldfriend", StringComparison.OrdinalIgnoreCase) ? new ViewerRef("77", "OldFriend") : null);
        _w.Bus.Subscribe<CommandDone>(_said.Add); _w.Chat("5", "Pal"); _w.Run(5);
    }
    private void Say(string text, string id = "1", string login = "streamer", ChatPart[]? parts = null) { _w.Bus.Post(new ChatCommand($"c{_n++}", new(id, login), login, text, EventOrigin.Twitch) { Parts = parts }); _w.Run(0.1); }
    private OstrichProfile P(string id) => _w.Sim.ProfileFor(new(id, id));

    public void Gifts_are_owned_and_worn() { Say("/give @pal hat beanie"); Check.True(P("5").Wardrobe.Owns("beanie") && P("5").Wardrobe.In(CosmeticSlot.Hat) == "beanie", "given"); Say("!hat mushroom cap"); Check.True(P("1").Wardrobe.Owns("mushroom_cap"), "for oneself"); Say("/give name slime raid"); Check.Equal("raid_slime", _plates.Resolve(P("1").Plates)!.Value.Plate.Id, "plate"); Say("/look skeleton"); Check.Equal("skeleton", P("1").Appearance.Style, "look"); Check.True(_said.Count == 4 && _said.All(s => s.Ok), string.Join("; ", _said.Select(s => s.Text))); }
    public void Lent_things_are_not_owned_and_go_with_the_next()
    {
        var p = P("5"); Say("!give @Pal hat crown"); Say("/equip @Pal hat beanie"); Check.True(!p.Wardrobe.Owns("beanie") && p.Wardrobe.Shown[CosmeticSlot.Hat] == "beanie" && p.Wardrobe.Worn[CosmeticSlot.Hat] == "crown", "over the crown"); Say("!give @Pal hat straw hat"); Check.Equal("straw_hat", p.Wardrobe.Shown[CosmeticSlot.Hat], "gone"); Say("!equip @Pal hat beanie"); Say("!equip @Pal hat none"); Check.True(!p.Wardrobe.Shown.ContainsKey(CosmeticSlot.Hat), "off");
        Say("!equip @Pal look gold"); Check.Equal("gold", p.Borrowed, "look"); Check.True(p.Appearance.Style == null, "not kept"); Say("!give @Pal look skeleton"); Check.True(p.Borrowed == null && p.Appearance.Style == "skeleton", "replaced"); Say("!equip @Pal name royal gold"); Check.Equal("royal_gold", _plates.Resolve(p.Plates)!.Value.Plate.Id, "plate"); Check.True(!p.Plates.Owned.ContainsKey("royal_gold"), "lent"); Say("!give @Pal name neon"); Check.Equal("neon", _plates.Resolve(p.Plates)!.Value.Plate.Id, "replaced");
    }
    public void Shape() { Say("/set @Pal size 120%"); Check.Equal(1.2f, P("5").Appearance.BodyScale, "size"); Say("/size 80"); Check.Equal(0.8f, P("1").Appearance.BodyScale, "own"); Say("/set @Pal size 999%"); Check.Equal(Paint.Largest, P("5").Appearance.BodyScale, "limit"); Say("/height 110%"); Check.Equal(1.1f, P("1").Appearance.HeightScale, "height"); Say("/set @Pal color turquoise"); Check.Equal("#3dbfb8", P("5").Appearance.Feather, "color"); }
    public void Camera() { Say("/scene barn yard"); Check.Equal("Barn yard", _scene, "scene"); Say("!scene moon base"); Check.True(!_said[^1].Ok && _said[^1].Text.Contains("Top down"), "says what there is"); }
    public void Nobody_else() { foreach (var (id, login) in new[] { ("5", "pal"), ("9", "toomanyhooks_"), ("9", "TooManyHooks"), ("", "toomanyhooks") }) { Say("/give hat crown", id, login); Say("/scene gate", id, login); } Check.Equal(0, _said.Count, "answers"); Check.Equal("", _scene, "camera"); Say("/scene gate", "9", "toomanyhooks"); Check.Equal("Gate", _scene, "the developer"); _w.Settings.Commands.Developer = false; Say("/scene overview", "9", "toomanyhooks"); Check.Equal("Gate", _scene, "switched off"); _w.Settings.Commands.Enabled = false; Say("/scene overview"); Check.Equal("Gate", _scene, "all off"); }
    public void Who_is_meant() { Say("!give @oldfriend hat crown"); Check.True(P("77").Wardrobe.Owns("crown"), "from earlier"); Say("!give @newface hat crown"); Check.True(!_said[^1].Ok, "unknown"); Say("!give @newface hat crown", parts: [new("!give "), new("@NewFace") { UserId = "88", Login = "newface" }, new(" hat crown")]); Check.True(P("88").Wardrobe.Owns("crown"), "Twitch knows"); Check.Equal("NewFace", P("88").DisplayName, "name"); }
    public void Mistakes_are_explained() { foreach (var t in new[] { "/give", "/give @", "/give @Pal", "/give @Pal hat", "/give @Pal shoes red", "/hat unicorn horn", "/size huuuge", "/height up", "/equip name nothing like it" }) { int n = _said.Count; Say(t); Check.True(_said.Count == n + 1 && !_said[^1].Ok, t); } int m = _said.Count; Say("!so @Pal"); Say("/me waves"); Say("!"); Check.Equal(m, _said.Count, "other commands are left alone"); }
    public void Twitch_sends_them_even_from_accounts_without_an_ostrich()
    {
        using var d = JsonDocument.Parse("""{"broadcaster_user_id":"1","chatter_user_id":"1","chatter_user_login":"streamer","chatter_user_name":"Streamer","message_id":"m","message":{"text":"!hat beanie","fragments":[{"type":"text","text":"!hat beanie"}]},"badges":[]}"""); var s = new TwitchSettings { IgnoredChatters = "streamer" }; var l = TwitchEvents.Translate("channel.chat.message", "x", d.RootElement, s, RewardBook.From(null, null)).ToList();
        Check.True(l.Count == 1 && l[0] is ChatCommand { Login: "streamer", Text: "!hat beanie" }, "only the command"); Check.True(OwnerCommands.Is("/size 100%") && !OwnerCommands.Is("size 100%") && !OwnerCommands.Is("/ban x"), "recognised");
    }
}

public class WordListTests
{
    public void Finds_what_people_write_instead() { var l = new WordList("# a note\nbadger*\nsly fox\nnewt\n\n"); Check.Equal(3, l.Count, "words"); foreach (var (a, b) in new[] { ("you badger!", "you ******!"), ("BADGERING", "*********"), ("b4dg3r", "******"), ("b.a.d.g.e.r", "***********"), ("baaadgerrr", "**********"), ("newts newt", "***** ****"), ("newton", "newton"), ("knewt", "knewt"), ("slyfox", "******"), ("a sly  fox here", "a ***  *** here"), ("hello", "hello"), ("", "") }) Check.Equal(b, l.Cover(a), a); }
    public void The_shipped_list_is_usable() { var l = new WordList(Files.Read("blocked-words.txt")); Check.True(l.Count > 30, $"{l.Count}"); foreach (var t in new[] { "hello everybody", "what a spicy night in Pakistan", "the raccoon ate it", "assassin class", "I love this farm!", "a fig tree", "respect", "nightbot", "the keys are here", "keys", "snigger", "fagioli soup", "retired", "Nigeria", "Niger" }) Check.Equal(t, l.Cover(t), "harmless"); }
    public void Long_messages_take_no_time() { var l = new WordList(Files.Read("blocked-words.txt")); var t = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 50; i++) { l.Cover(new string('n', 500)); l.Cover(string.Concat(Enumerable.Repeat("f.a.", 125))); } Check.True(t.ElapsedMilliseconds < 2000, $"{t.ElapsedMilliseconds} ms"); }
    public void It_joins_the_own_words() { var was = SpeechText.List; try { SpeechText.List = new("badger"); var e = new EventSettings { BlockedWords = "newt" }; Check.Equal("****** and ****", SpeechText.Clean("badger and newt", 100, e.Blocked), "both"); e.WordList = false; Check.Equal("badger and ****", SpeechText.Clean("badger and newt", 100, e.Blocked), "only the own ones"); } finally { SpeechText.List = was; } }
}
