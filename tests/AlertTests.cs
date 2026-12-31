using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using OstrichFarm.Core.Alerts;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Twitch;

namespace OstrichFarm.Tests;

public class AlertTests
{
    private readonly EventBus _bus = new(); private readonly AlertBook _book = new(); private readonly GameSettings _set = new(); private readonly AlertDirector _d; private readonly List<AlertPlay> _shown = new(); private readonly List<string> _skipped = new();
    public AlertTests() { _d = new(_bus, _book, () => _set, id => id == "r1" ? "Cool Hat" : null); _d.Started += _shown.Add; _d.Skipped += _skipped.Add; }
    private void Run(double s) { for (double t = 0; t < s; t += 0.05) { _bus.Drain(); _d.Tick(0.05); } }
    private static readonly ViewerRef Fan = new("5", "Fan");
    private SubscriptionReceived Sub(SubscriptionKind k, int n, string msg = "") => new("s", Fan, k, n, msg, EventOrigin.Twitch) { Tier = 2, Streak = 0 };

    public void Links_are_understood()
    {
        foreach (var (text, start) in new[] { ("https://www.youtube.com/watch?v=dQw4w9WgXcQ", 0f), ("youtu.be/dQw4w9WgXcQ?t=90", 90f), ("https://youtube.com/shorts/dQw4w9WgXcQ", 0f), ("https://www.youtube.com/watch?list=x&v=dQw4w9WgXcQ&t=1m30s", 90f), ("https://www.youtube.com/live/dQw4w9WgXcQ?si=abc", 0f), ("https://music.youtube.com/watch?v=dQw4w9WgXcQ", 0f) })
        { var m = MediaLink.Parse(text); Check.True(m is { Kind: MediaKind.YouTube, Source: "dQw4w9WgXcQ", Problem: "" } && m.Start == start, $"{text}: {m}"); }
        Check.Equal(MediaKind.Video, MediaLink.Parse("https://example.com/a/clip.MP4?x=1").Kind, "direct"); Check.Equal(MediaKind.Audio, MediaLink.Parse(@"""C:\My Sounds\boom.mp3""", _ => true).Kind, "quoted path"); Check.Equal(MediaKind.Image, MediaLink.Parse("/a.gif", _ => true).Kind, "gif");
        foreach (var bad in new[] { "https://www.youtube.com/@channel", "https://example.com/page", "https://youtu.be/short", "/a.exe", "https://evil.com/?youtube.com/watch?v=dQw4w9WgXcQ", "javascript:alert(1)" }) Check.True(MediaLink.Parse(bad, _ => true).Problem != "", bad); Check.True(MediaLink.Parse("/gone.mp3", _ => false).Problem.Contains("no longer"), "missing file"); Check.Equal("", MediaLink.Parse("  ").Problem, "empty is fine");
    }
    public void Pictures_and_sounds_can_be_links()
    {
        Check.Equal(MediaKind.Image, MediaLink.For(MediaKind.Image, "https://cdn.example.com/abc?w=200").Kind, "no ending"); Check.Equal(MediaKind.Audio, MediaLink.For(MediaKind.Audio, "https://cdn.example.com/sound/12").Kind, "sound without ending"); Check.Equal(MediaKind.Audio, MediaLink.For(MediaKind.Audio, "https://example.com/a.mp3").Kind, "mp3"); Check.Equal(MediaKind.Video, MediaLink.For(MediaKind.Audio, "/a.mp4", _ => true).Kind, "sound of a video");
        foreach (var (k, t) in new[] { (MediaKind.Image, "https://youtu.be/dQw4w9WgXcQ"), (MediaKind.Audio, "https://youtu.be/dQw4w9WgXcQ"), (MediaKind.Image, "https://example.com/a.mp3"), (MediaKind.Audio, "/a.png"), (MediaKind.Image, "https://example.com/"), (MediaKind.Image, "file:///etc/passwd"), (MediaKind.Image, "javascript:alert(1)") }) { var m = MediaLink.For(k, t, _ => true); Check.True(m.Problem != "" && m.Kind == MediaKind.None, $"{k} {t}: {m}"); }
        var b = new AlertBook(); b.Read("[{\"id\":\"x\",\"name\":\"n\",\"kind\":\"raid\"}]"); Check.Equal(0.72f, b.Get("x")!.Image.X, "older alerts get a place for a picture");
    }
    public void Texts_are_filled_and_unknown_facts_leave_no_gap()
    {
        var f = AlertFacts.Of(Sub(SubscriptionKind.Resub, 27, "hi {name} <b>x</b>"), 300, ""); Check.Equal("Fan is back!", f.Fill("{name} is back!"), "name"); Check.Equal("Subscribed for 2 years and 3 months", f.Fill("Subscribed for {length}\n{streak} in a row"), "line without streak is gone"); Check.Equal("27 / Tier 2 / {nonsense}", f.Fill("{months} / {TIER} / {nonsense}"), "case and typos");
        Check.Equal("hi {name} <b>x</b>", f.Fill("{message}"), "a viewer's text is not searched"); Check.Equal("", AlertFacts.Simple(AlertKind.Follow, Fan).Fill("{message}"), "a follow has no message"); Check.Equal("1 month", AlertFacts.Length(1), "one"); Check.Equal("1 year", AlertFacts.Length(12), "year"); Check.Equal("With 1 viewer", AlertFacts.Of(new RaidReceived("r", Fan, 1, EventOrigin.Twitch)).Fill("With {viewers}"), "one viewer");
    }
    public void Every_event_finds_its_alert()
    {
        foreach (var id in new[] { "reward", "first", "ban" }) _book.Save(_book.Get(id)! with { Enabled = true }); foreach (var a in _book.All.ToList()) _book.Save(a with { Seconds = 1 });
        _bus.Post(new FollowReceived("f", Fan, EventOrigin.Twitch)); _bus.Post(new FollowReceived("f2", Fan, EventOrigin.Twitch)); _bus.Post(Sub(SubscriptionKind.New, 1)); _bus.Post(Sub(SubscriptionKind.Resub, 3)); _bus.Post(Sub(SubscriptionKind.Gift, 5)); _bus.Post(new AnonymousGift("g", 10, 1, "", EventOrigin.Twitch)); _bus.Post(new CheerReceived("c", Fan, 100, "x", EventOrigin.Twitch)); _bus.Post(new RaidReceived("r", Fan, 42, EventOrigin.Twitch));
        _bus.Post(new RewardRedeemed("p", Fan, "r1", "top hat", EventOrigin.Twitch)); _bus.Post(new RewardResolved("p", "r1", Fan, true, null, "")); _bus.Post(new RewardResolved("q", "r1", Fan, false, null, "")); _bus.Post(new OstrichSpawned("5", "Fan", true)); _bus.Post(new OstrichSpawned("6", "Old", false)); _bus.Post(new OstrichAbducted("5", "Fan")); Run(40);
        Check.Equal("follow,sub,resub,gift,gift,cheer,raid,reward,first,ban", string.Join(",", _shown.Select(p => p.Alert.Id)), "order"); Check.Equal(null, _shown[4].Facts.Viewer, "an anonymous gift has no ostrich"); Check.Equal("Fan: Cool Hat|top hat", _shown[7].Facts.Fill("{name}: {reward}") + "|" + _shown[7].Facts.Fill("{message}"), "reward");
    }
    public void Bigger_events_get_their_own_alert()
    {
        _book.Save(AlertBook.Fresh(AlertKind.Raid) with { Id = "big", Min = 100 }); _book.Save(AlertBook.Fresh(AlertKind.Raid) with { Id = "off", Min = 200, Enabled = false }); AlertFacts R(int n) => AlertFacts.Of(new RaidReceived("r", Fan, n, EventOrigin.Twitch));
        Check.Equal("raid", _d.Choose(R(99))!.Id, "small"); Check.Equal("big", _d.Choose(R(100))!.Id, "big"); Check.Equal("big", _d.Choose(R(999))!.Id, "switched off"); _book.Save(AlertBook.Fresh(AlertKind.Raid) with { Id = "big2", Min = 100 }); Check.Equal(2, Enumerable.Range(0, 60).Select(_ => _d.Choose(R(500))!.Id).Distinct().Count(), "equals take turns by chance");
        _book.Save(_book.Get("reward")! with { Enabled = true }); _book.Save(AlertBook.Fresh(AlertKind.Reward) with { Id = "hat", Reward = "r1" }); Check.Equal("hat", _d.Choose(AlertFacts.Of(Fan, "r1", "", ""))!.Id, "own reward"); Check.Equal("reward", _d.Choose(AlertFacts.Of(Fan, "r2", "", ""))!.Id, "any other");
    }
    public void One_at_a_time_with_a_pause() { _set.Alerts.Pause = 2; for (int i = 0; i < 3; i++) _bus.Post(new RaidReceived("r" + i, Fan, i + 1, EventOrigin.Twitch)); Run(1); Check.Equal(1, _shown.Count, "one"); Check.Equal(2, _d.Waiting, "waiting"); Run(12); Check.Equal(null, _d.Current, "pause"); Run(2); Check.Equal(2, _shown.Count, "second"); _d.Clear(); Run(20); Check.Equal(2, _shown.Count, "cleared"); }
    public void Can_last_as_long_as_the_sound()
    {
        var a = _book.Get("raid")! with { Length = AlertLength.UntilSoundEnds, Seconds = 1, MaxSeconds = 20 }; _d.Test(a, AlertFacts.Sample(a, Fan)); Run(8); Check.True(_d.Current != null, "still playing"); _d.MediaEnded(_d.Current!.Id + 5); Run(0.2); Check.True(_d.Current != null, "somebody else's report"); _d.MediaEnded(_d.Current!.Id); Run(0.2); Check.Equal(null, _d.Current, "over");
        _d.Test(a, AlertFacts.Sample(a, Fan)); Run(22); Check.Equal(null, _d.Current, "never longer than the limit"); _d.Test(a with { Sound = "" }, AlertFacts.Sample(a, Fan)); Run(3); Check.Equal(null, _d.Current, "without sound the seconds count");
    }
    public void Without_a_screen_nothing_piles_up() { _d.HasScreen = () => false; _bus.Post(Sub(SubscriptionKind.New, 1)); Run(1); Check.Equal(0, _shown.Count + _d.Waiting, "skipped"); Check.True(_skipped[0].Contains("closed"), "explained"); _set.Alerts.Enabled = false; _d.HasScreen = () => true; _bus.Post(Sub(SubscriptionKind.New, 1)); Run(1); Check.Equal(0, _shown.Count, "switched off"); }
    public void Arranging_keeps_it_on_the_screen() { var a = _book.Get("sub")!; _d.Hold(a, AlertFacts.Sample(a, Fan)); Run(60); Check.True(_d.Current!.Held, "held"); int id = _d.Current.Id; _d.Hold(a with { Seconds = 3 }, AlertFacts.Sample(a, Fan)); Check.Equal(id, _d.Current!.Id, "same one"); _bus.Post(new RaidReceived("r", Fan, 5, EventOrigin.Twitch)); Run(1); _d.Hold(null); Run(2); Check.Equal("raid", _d.Current!.Alert.Id, "real ones follow"); }
    public void Book_survives_saving_and_bad_values()
    {
        string saved = ""; _book.Changed += j => saved = j; _book.Save(_book.Get("raid")! with { Media = " https://youtu.be/dQw4w9WgXcQ ", Head = _book.Get("raid")!.Head with { X = 0.7f } }); var b = new AlertBook(); b.Read(saved); Check.Equal(0.7f, b.Get("raid")!.Head.X, "place"); Check.Equal("https://youtu.be/dQw4w9WgXcQ", b.Get("raid")!.Media, "link"); Check.Equal(_book.All.Count, b.All.Count, "all");
        b.Read("""[{"id":"x","name":"n","kind":"raid","seconds":-4,"headline":{"size":99999,"color":"red;}","x":55}}]"""); var x = b.Get("x")!; Check.Equal(1f, x.Seconds, "seconds"); Check.Equal("#ffffff", x.Headline.Color, "color"); Check.True(x.Headline.X < 1 && x.Headline.Size == 400, "place"); b.AddMissingDefaults(); Check.Equal(10, b.All.Count, "originals are back");
        b.CopyLayout(b.Get("raid")! with { Headline = b.Get("raid")!.Headline with { X = 0.11f } }); Check.True(b.Get("sub")!.Headline.X == 0.11f && b.Get("sub")!.Headline.Text.Contains("subscribed"), "layout copied, text kept"); Check.True(b.Save(b.Get("sub")! with { Name = " " }) != null, "needs a name");
    }

    private static JsonElement J(string s) => JsonDocument.Parse(s).RootElement;
    private static List<IGameEvent> T(string type, string e) => TwitchEvents.Translate(type, "id1", J(e), new TwitchSettings(), RewardBook.From(null, null)).ToList();
    private static string Note(string kind, string about, string anon = "false") => $$"""{"broadcaster_user_id":"77","chatter_user_id":"5","chatter_user_name":"Fan","chatter_is_anonymous":{{anon}},"message_id":"n1","message":{"text":"hey"},"notice_type":"{{kind}}","{{kind}}":{{about}}}""";
    public void Twitch_details_arrive()
    {
        var r = (SubscriptionReceived)T("channel.chat.notification", Note("resub", """{"cumulative_months":27,"streak_months":4,"duration_months":1,"sub_tier":"3000","is_prime":false}"""))[0]; Check.True(r is { Count: 27, Streak: 4, Tier: 3, Prime: false }, r.ToString()); Check.True(((SubscriptionReceived)T("channel.chat.notification", Note("resub", """{"cumulative_months":2,"streak_months":null,"sub_tier":"1000","is_prime":true}"""))[0]) is { Streak: 0, Prime: true }, "hidden streak");
        var g = (SubscriptionReceived)T("channel.chat.notification", Note("sub_gift", """{"recipient_user_name":"Lucky","cumulative_total":9,"sub_tier":"1000","community_gift_id":null}"""))[0]; Check.True(g is { Recipient: "Lucky", TotalGifts: 9, Count: 1 }, g.ToString()); Check.True(T("channel.chat.notification", Note("community_sub_gift", """{"total":20,"sub_tier":"1000","cumulative_total":null}""", "true"))[0] is AnonymousGift { Count: 20 }, "anonymous"); Check.Equal(0, T("channel.chat.notification", Note("sub_gift", """{"community_gift_id":"c"}""", "true")).Count, "part of the twenty");
        Check.True(T("channel.follow", """{"user_id":"5","user_name":"Fan"}""")[0] is FollowReceived { Viewer.DisplayName: "Fan" }, "follow"); var c = T("channel.chat.message", """{"chatter_user_id":"5","chatter_user_name":"Fan","message_id":"m","message":{"text":"Cheer100 go"},"cheer":{"bits":100}}"""); Check.True(c.Count == 2 && c[1] is CheerReceived { Bits: 100 }, "bits"); Check.Equal(1, T("channel.chat.message", """{"chatter_user_id":"5","chatter_user_name":"Fan","message_id":"m","message":{"text":"x"},"cheer":null}""").Count, "no bits");
    }
}

public class AlertServerTests : IDisposable
{
    private readonly AlertServer _s = new(0, p => p == "/" ? new("page"u8.ToArray(), "text/html") : null); private readonly HttpClient _h = new(); private readonly string _file = Path.GetTempFileName() + ".mp3"; private string At => $"http://localhost:{_s.Port}";
    public AlertServerTests() { File.WriteAllBytes(_file, Enumerable.Range(0, 200_000).Select(i => (byte)i).ToArray()); _s.Share([_file]); }
    public void Dispose() { _s.Dispose(); _h.Dispose(); File.Delete(_file); }
    private static void Until(Func<bool> f, string what) { for (int i = 0; i < 250; i++) { if (f()) return; Thread.Sleep(20); } Check.True(false, what); }
    private async Task<(ClientWebSocket, ConcurrentQueue<string>)> Screen(bool obs, string? origin = null)
    {
        var w = new ClientWebSocket(); w.Options.SetRequestHeader("Origin", origin ?? At); await w.ConnectAsync(new Uri(At.Replace("http", "ws") + $"/live?obs={(obs ? 1 : 0)}"), default); var q = new ConcurrentQueue<string>();
        _ = Task.Run(async () => { var b = new byte[70000]; try { while (true) { var r = await w.ReceiveAsync(b.AsMemory(), default); q.Enqueue(r.MessageType == WebSocketMessageType.Binary ? $"<{r.Count}>" : Encoding.UTF8.GetString(b, 0, r.Count)); } } catch { } }); return (w, q);
    }

    public void Page_and_files_are_served()
    {
        Check.Equal("page", _h.GetStringAsync(At + "/").Result, "page"); string url = At + "/media/" + AlertServer.Key(_file); Check.Equal(200_000, _h.GetByteArrayAsync(url).Result.Length, "whole file");
        var q = new HttpRequestMessage(HttpMethod.Get, url); q.Headers.Range = new RangeHeaderValue(1000, 1099); var r = _h.Send(q); Check.Equal(HttpStatusCode.PartialContent, r.StatusCode, "part"); var b = r.Content.ReadAsByteArrayAsync().Result; Check.True(b.Length == 100 && b[0] == unchecked((byte)1000), "right part"); Check.Equal("bytes 1000-1099/200000", r.Content.Headers.ContentRange!.ToString(), "range");
        q = new HttpRequestMessage(HttpMethod.Get, url); q.Headers.Range = new RangeHeaderValue(900_000, null); Check.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, _h.Send(q).StatusCode, "past the end");
    }
    public void Nothing_else_can_be_read()
    {
        foreach (var p in new[] { "/media/../../etc/passwd", "/media/%2e%2e%2f%2e%2e%2fetc%2fpasswd", "/media/" + Path.GetFileName(_file), "/etc/passwd", "/font/../x" }) Check.Equal(HttpStatusCode.NotFound, _h.GetAsync(At + p).Result.StatusCode, p); _s.Share([]); Check.Equal(HttpStatusCode.NotFound, _h.GetAsync(At + "/media/" + AlertServer.Key(_file)).Result.StatusCode, "no longer shared");
        var q = new HttpRequestMessage(HttpMethod.Get, At + "/"); q.Headers.Host = "evil.example"; Check.Equal(HttpStatusCode.Forbidden, _h.Send(q).StatusCode, "a foreign name that points here"); Check.Equal(HttpStatusCode.MethodNotAllowed, _h.PostAsync(At + "/", new StringContent("")).Result.StatusCode, "no writing");
        bool refused = false; try { Screen(false, "https://evil.example").Wait(); } catch (AggregateException) { refused = true; } Check.True(refused && _s.Screens.Count == 0, "foreign pages cannot listen");
    }
    public void Only_one_screen_makes_sound_and_obs_comes_first()
    {
        var reports = new ConcurrentQueue<string>(); _s.Reported += (k, i, t) => reports.Enqueue($"{k} {i} {t}"); _s.Greeting = () => ["hello"]; var (w, a) = Screen(false).Result; Until(() => a.Any(x => x.Contains("\"on\":true")), "the window alone has sound"); Check.Equal("hello", a.First(), "greeting first"); var (o, b) = Screen(true).Result; Until(() => b.Any(x => x.Contains("\"on\":true")) && a.Last().Contains("\"on\":false"), "OBS takes over");
        void Say(ClientWebSocket s, string t) => s.SendAsync(Encoding.UTF8.GetBytes(t), WebSocketMessageType.Text, true, default).Wait(); Say(w, """{"type":"ended","id":3}"""); Say(w, "rubbish"); Say(w, """{"type":"problem","id":3,"text":"no"}"""); Until(() => reports.Count == 1, "report"); Say(o, """{"type":"ended","id":3}"""); Until(() => reports.Count == 2, "end"); Check.Equal("problem 3 no|ended 3 ", string.Join("|", reports), "only the one with sound decides");
        _s.Send("all"); _s.SendPicture(new byte[60000]); Until(() => a.Contains("all") && b.Contains("all") && a.Contains("<60000>") && b.Contains("<60000>"), "everybody sees it"); o.Abort(); Until(() => a.Last().Contains("\"on\":true"), "sound returns to the window"); w.Abort(); Until(() => _s.Screens.Count == 0, "gone");
    }
    public void Farm_pictures_wait_for_slow_browsers()
    {
        async Task<(ClientWebSocket, ConcurrentQueue<int>)> View(string v) { var w = new ClientWebSocket(); w.Options.SetRequestHeader("Origin", At); await w.ConnectAsync(new Uri(At.Replace("http", "ws") + "/live?view=" + v), default); var q = new ConcurrentQueue<int>(); _ = Task.Run(async () => { var b = new byte[9000]; try { while (true) q.Enqueue((await w.ReceiveAsync(b.AsMemory(), default)).Count); } catch { } }); return (w, q); }
        _s.Greeting = () => ["hello"]; var (f, a) = View("farm").Result; var (g, b) = View("bottom").Result; Until(() => _s.Watching("farm").Length == 1 && _s.Watching("bottom").Length == 1, "both"); Check.Equal(0, _s.Screens.Count, "they show no alerts"); _s.Send("alert"); _s.SendPicture(new byte[7]);
        Check.True(_s.SendFrame("farm", new byte[100]) && _s.SendFrame("farm", new byte[100]) && !_s.SendFrame("farm", new byte[100]) && !_s.Ready("farm"), "two at most"); Until(() => a.Count == 2, "two pictures"); Check.Equal(0, b.Count, "the other view gets none"); f.SendAsync("{\"type\":\"drawn\"}"u8.ToArray(), WebSocketMessageType.Text, true, default).Wait(); Until(() => _s.Ready("farm"), "ready again"); Check.True(_s.SendFrame("farm", new byte[50]), "next"); Until(() => a.Count == 3 && a.All(n => n is 100 or 50), "only pictures arrived"); f.Abort(); g.Abort();
    }
    public void Taken_port_is_reported() => Check.Throws<System.Net.Sockets.SocketException>(() => new AlertServer(_s.Port, _ => null), "second server");
}
