using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;
using OstrichFarm.Core.Model;
using OstrichFarm.Core.Twitch;

namespace OstrichFarm.Tests;

/// <summary>A small Twitch on this computer: sign-in, rewards and live events over real HTTP and WebSocket connections.</summary>
internal sealed class FakeTwitch : IDisposable
{
    private readonly HttpListener _l = new(); public readonly string Host; public readonly ConcurrentQueue<string> Calls = new(); public readonly ConcurrentQueue<string> Bodies = new(); public readonly List<WebSocket> Sockets = new();
    public int Pending = 2, Tokens; public string ValidAccess = "", ValidRefresh = ""; public bool PointsForbidden, RejectClient; public int Keepalive = 10; public readonly ConcurrentDictionary<string, JsonElement> Rewards = new(); public string Waiting = "[]"; public int SocketsOpened; public string Stream = "[]"; public int StreamStatus = 200;
    public FakeTwitch(int fixedPort = 0) { var p = new TcpListener(IPAddress.Loopback, 0); p.Start(); int port = ((IPEndPoint)p.LocalEndpoint).Port; p.Stop(); if (fixedPort > 0) port = fixedPort; Host = $"127.0.0.1:{port}"; _l.Prefixes.Add($"http://{Host}/"); _l.Start(); _ = Task.Run(Loop); }
    public TwitchEndpoints At => new($"http://{Host}/id", $"http://{Host}/api", $"ws://{Host}/ws");
    private async Task Loop() { while (_l.IsListening) { try { var c = await _l.GetContextAsync(); _ = Task.Run(() => Serve(c)); } catch { return; } } }
    private string NewToken(int seconds = 14400) { int n = Interlocked.Increment(ref Tokens); ValidAccess = "access" + n; ValidRefresh = "refresh" + n; return $$"""{"access_token":"{{ValidAccess}}","refresh_token":"{{ValidRefresh}}","expires_in":{{seconds}},"scope":[],"token_type":"bearer"}"""; }
    private async Task Serve(HttpListenerContext c)
    {
        string path = c.Request.Url!.AbsolutePath, body = await new StreamReader(c.Request.InputStream).ReadToEndAsync(); var q = c.Request.QueryString; Calls.Enqueue($"{c.Request.HttpMethod} {c.Request.Url.PathAndQuery}"); if (body != "") Bodies.Enqueue(path + " " + body);
        if (c.Request.IsWebSocketRequest) { var ws = (await c.AcceptWebSocketAsync(null)).WebSocket; lock (Sockets) Sockets.Add(ws); int n = Interlocked.Increment(ref SocketsOpened); await SendTo(ws, "session_welcome", $$$"""{"session":{"id":"s{{{n}}}","status":"connected","keepalive_timeout_seconds":{{{Keepalive}}},"reconnect_url":null}}"""); try { await ws.ReceiveAsync(new byte[10], default); } catch { } return; }
        (int, string) r = (404, "{}"); bool ok = c.Request.Headers["Authorization"] == "Bearer " + ValidAccess && c.Request.Headers["Client-Id"] == "client";
        if (path == "/id/oauth2/device") r = RejectClient ? (400, """{"status":400,"message":"invalid client"}""") : (200, """{"device_code":"dev","expires_in":60,"interval":1,"user_code":"ABCD","verification_uri":"https://www.twitch.tv/activate?device-code=ABCD"}""");
        else if (path == "/id/oauth2/token") r = body.Contains("device_code") ? Pending-- > 0 ? (400, """{"status":400,"message":"authorization_pending"}""") : (200, NewToken()) : body.Contains("refresh_token=" + ValidRefresh) && ValidRefresh != "" ? (200, NewToken()) : (400, """{"message":"Invalid refresh token"}""");
        else if (path == "/id/oauth2/validate") r = c.Request.Headers["Authorization"] == "OAuth " + ValidAccess ? (200, $$"""{"client_id":"client","login":"toomanyhooks","user_id":"77","expires_in":5000,"scopes":{{JsonSerializer.Serialize(TwitchLogin.Scopes)}}}""") : (401, "{}");
        else if (path == "/id/oauth2/revoke") r = (200, "");
        else if (path.StartsWith("/api") && !ok) r = (401, """{"message":"Invalid OAuth token"}""");
        else if (path == "/api/streams") r = (StreamStatus, q["user_id"] == "77" ? $$"""{"data":{{Stream}} }""" : "{}");
        else if (path == "/api/eventsub/subscriptions") r = PointsForbidden && body.Contains("channel_points") ? (403, "{}") : (202, "{}");
        else if (path == "/api/channel_points/custom_rewards")
        {
            if (c.Request.HttpMethod == "GET") r = PointsForbidden ? (403, "{}") : (200, $$"""{"data":[{{string.Join(",", Rewards.Values.Select(v => v.GetRawText()))}}]}""");
            else if (c.Request.HttpMethod == "DELETE") { Rewards.TryRemove(q["id"]!, out _); r = (204, ""); }
            else { var id = q["id"] ?? "tw" + (Rewards.Count + 1); var d = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(body)!; d["id"] = JsonSerializer.SerializeToElement(id); Rewards[id] = JsonSerializer.SerializeToElement(d); r = (200, $$"""{"data":[{{Rewards[id].GetRawText()}}]}"""); }
        }
        else if (path == "/api/channel_points/custom_rewards/redemptions") r = (200, c.Request.HttpMethod == "GET" ? $$"""{"data":{{(q["reward_id"] == "tw1" ? Waiting : "[]")}}}""" : "{}");
        c.Response.StatusCode = r.Item1; var bytes = Encoding.UTF8.GetBytes(r.Item2); try { if (r.Item1 != 204) await c.Response.OutputStream.WriteAsync(bytes); c.Response.Close(); } catch { }
    }
    private int _m;
    public async Task SendTo(WebSocket ws, string kind, string payload, string extra = "", string? id = null) => await ws.SendAsync(Encoding.UTF8.GetBytes($$"""{"metadata":{"message_id":"{{id ?? "m" + ++_m}}","message_type":"{{kind}}"{{extra}}},"payload":{{payload}}}"""), WebSocketMessageType.Text, true, default);
    public Task Event(string type, string e, string? id = null) { WebSocket ws; lock (Sockets) ws = Sockets[^1]; return SendTo(ws, "notification", $$"""{"subscription":{"type":"{{type}}"},"event":{{e}}}""", $",\"subscription_type\":\"{type}\",\"subscription_version\":\"1\"", id); }
    public void Dispose() { _l.Close(); }
}

public class TwitchTests
{
    private readonly EventBus _bus = new(); private readonly List<IGameEvent> _got = new(); private readonly TwitchSettings _set = new() { ClientId = "client" }; private readonly RewardBook _book = RewardBook.From(CosmeticCatalog.Load(Files.Read("cosmetics.json")), NameplateCatalog.Load(Files.Read("nameplates.json")));
    public TwitchTests() { _bus.Subscribe<ViewerChatted>(_got.Add); _bus.Subscribe<SubscriptionReceived>(_got.Add); _bus.Subscribe<RaidReceived>(_got.Add); _bus.Subscribe<ViewerBanned>(_got.Add); _bus.Subscribe<ViewerUnbanned>(_got.Add); _bus.Subscribe<RewardRedeemed>(_got.Add); _bus.Subscribe<RewardLinked>(e => _book.Save(_book.Get(e.RewardId)! with { TwitchId = e.TwitchId })); }
    private void Until(Func<bool> f, string what, int ms = 8000) { for (int t = 0; t < ms; t += 20) { _bus.Drain(); if (f()) return; Thread.Sleep(20); } Check.True(false, what); }
    private TwitchConnection Connect(FakeTwitch t, ITokenVault? v = null) { var c = new TwitchConnection(_bus, () => _set, _book, v ?? new MemoryVault(), null, t.At); c.Start(); return c; }
    private static JsonElement J(string s) => JsonDocument.Parse(s).RootElement;
    private List<IGameEvent> T(string type, string e) => TwitchEvents.Translate(type, "id1", J(e), _set, _book).ToList();
    private static string Chat(string text, string badges = "[]", string extra = "") => $$"""{"broadcaster_user_id":"77","chatter_user_id":"5","chatter_user_name":"Fan","chatter_user_login":"fan","message_id":"c1","message":{"text":{{JsonSerializer.Serialize(text)}}},"badges":{{badges}}{{extra}}}""";
    private static string Note(string kind, string extra) => $$"""{"broadcaster_user_id":"77","chatter_user_id":"5","chatter_user_name":"Fan","chatter_user_login":"fan","chatter_is_anonymous":false,"message_id":"n1","message":{"text":"hey"},"notice_type":"{{kind}}"{{extra}}}""";

    public void Sign_in_then_live_events_reach_the_farm()
    {
        using var t = new FakeTwitch(); var vault = new MemoryVault(); using var c = Connect(t, vault);
        Until(() => c.Code != null, "a code is shown"); Check.Equal("ABCD", c.Code!.UserCode, "code"); Until(() => c.State == TwitchState.Live, "goes live, problem: " + c.Problem, 12000); Check.Equal("toomanyhooks", c.Account!.Login, "account"); Check.True(vault.Load() != null, "token kept");
        t.Event("channel.chat.message", Chat("hello"), "x1").Wait(); t.Event("channel.chat.message", Chat("hello"), "x1").Wait(); t.Event("channel.ban", """{"user_id":"9","user_name":"Troll","is_permanent":true,"reason":""}""").Wait();
        Until(() => _got.OfType<ViewerBanned>().Any(), "ban arrives"); Check.Equal(1, _got.OfType<ViewerChatted>().Count(), "a repeated delivery counts once"); Check.Equal("Fan", _got.OfType<ViewerChatted>().First().Viewer.DisplayName, "name");
        Check.Equal(12, t.Bodies.Count(b => b.StartsWith("/api/eventsub")), "subscriptions"); Check.True(!t.Calls.Any(x => x.StartsWith("POST /api/channel_points") || x.StartsWith("PATCH")), "rewards are untouched without permission");
    }
    public void Expired_token_is_renewed_and_a_lost_connection_comes_back()
    {
        using var t = new FakeTwitch { ValidRefresh = "refresh0", Pending = 99 }; var vault = new MemoryVault(); vault.Save(new TwitchToken("old", "refresh0", DateTimeOffset.UtcNow.AddMinutes(-1))); using var c = Connect(t, vault);
        Until(() => c.State == TwitchState.Live, "live without a new sign-in"); Check.Equal("refresh1", vault.Load()!.Refresh, "the new refresh token is stored"); t.Sockets[0].CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", default).Wait(); Until(() => t.SocketsOpened == 2 && c.State == TwitchState.Live, "reconnects"); t.Event("channel.chat.message", Chat("back")).Wait(); Until(() => _got.Count == 1, "events flow again");
    }
    public void Own_rewards_can_be_listed() { using var t = new FakeTwitch(); using var c = Connect(t); Until(() => c.State == TwitchState.Live, "live", 12000); var l = c.AskOwnRewards(default).GetAwaiter().GetResult(); Check.True(l.All(x => x != "") && !t.Calls.Any(x => x.StartsWith("POST /api/channel_points") || x.StartsWith("PATCH")), "only reads"); Check.Info = string.Join(", ", l); }
    public void Revoked_sign_in_asks_to_sign_in_again() { using var t = new FakeTwitch(); var v = new MemoryVault(); v.Save(new TwitchToken("a", "gone", DateTimeOffset.UtcNow.AddMinutes(-1))); using var c = Connect(t, v); Until(() => c.State == TwitchState.SignedOut && c.Problem != "", "stops"); Check.True(c.Problem.Contains("sign in again") && v.Load() == null, c.Problem); }
    public void Wrong_client_id_is_explained() { using var t = new FakeTwitch { RejectClient = true }; using var c = Connect(t); Until(() => c.Problem.Contains("client ID"), "explained"); }
    public void Moving_to_another_connection_loses_nothing()
    {
        using var t = new FakeTwitch { Pending = 0 }; using var c = Connect(t); Until(() => c.State == TwitchState.Live, "live"); int subs = t.Bodies.Count(b => b.StartsWith("/api/eventsub"));
        t.SendTo(t.Sockets[0], "session_reconnect", $$$"""{"session":{"id":"s1","reconnect_url":"ws://{{{t.Host}}}/ws?again=1"}}""").Wait(); Until(() => t.SocketsOpened == 2, "second socket"); Thread.Sleep(200); t.Event("channel.chat.message", Chat("still here")).Wait(); Until(() => _got.Count == 1, "event on the new one"); Check.Equal(subs, t.Bodies.Count(b => b.StartsWith("/api/eventsub")), "no new subscriptions");
    }
    public void Silence_leads_to_a_new_connection() { using var t = new FakeTwitch { Pending = 0, Keepalive = -9 }; using var c = Connect(t); Until(() => t.SocketsOpened >= 2, "reconnects after silence"); }
    public void Rewards_are_created_answered_and_removed()
    {
        using var t = new FakeTwitch { Pending = 0, Waiting = """[{"id":"r-early","user_id":"5","user_name":"Fan","user_input":"top hat"}]""" }; t.Rewards["mine"] = J("""{"id":"mine","title":"Hydrate","cost":100,"prompt":"","is_enabled":true,"is_user_input_required":false}"""); _set.ManageRewards = true; using var c = Connect(t);
        Until(() => _book.All.All(r => r.TwitchId != null), "all linked"); Check.Equal(_book.All.Count + 1, t.Rewards.Count, "created next to the streamer's own"); Check.Equal(100, t.Rewards["mine"].GetProperty("cost").GetInt32(), "own reward unchanged");
        var hat = _book.All.First(r => r.Id == "unlock_hat"); t.Event("channel.channel_points_custom_reward_redemption.add", $$$"""{"id":"r1","user_id":"5","user_name":"Fan","user_input":"top hat","reward":{"id":"{{{hat.TwitchId}}}"}}""").Wait(); t.Event("channel.channel_points_custom_reward_redemption.add", """{"id":"r2","user_id":"5","user_name":"Fan","user_input":"","reward":{"id":"mine"}}""").Wait();
        Until(() => _got.OfType<RewardRedeemed>().Any(r => r.RedemptionId == "r1"), "redemption"); Check.True(_got.OfType<RewardRedeemed>().All(r => r.RedemptionId != "r2"), "other rewards are ignored");
        _bus.Publish(new RewardResolved("r1", hat.Id, new("5", "Fan"), false, null, "")); Until(() => t.Bodies.Any(b => b.Contains("CANCELED")), "refund"); Check.True(t.Calls.Any(x => x.StartsWith("PATCH") && x.Contains("id=r1") && x.Contains(hat.TwitchId!)), "the right one");
        _book.Save(hat with { Cost = 1234, TwitchId = hat.TwitchId }); c.RequestSync(); Until(() => t.Rewards[hat.TwitchId!].GetProperty("cost").GetInt32() == 1234, "price changed"); _book.Remove(hat.Id); c.RequestSync(); Until(() => !t.Rewards.ContainsKey(hat.TwitchId!), "deleted"); Check.True(t.Rewards.ContainsKey("mine"), "own reward still there");
    }
    public void Channel_without_points_still_gets_chat() { using var t = new FakeTwitch { Pending = 0, PointsForbidden = true }; _set.ManageRewards = true; using var c = Connect(t); Until(() => c.State == TwitchState.Live, "live"); Check.True(c.Missing.Values.Any(m => m.Contains("Affiliate")), "explained"); }

    public void Live_or_not_is_known_without_connecting()
    {
        using var t = new FakeTwitch { ValidRefresh = "refresh0" }; var v = new MemoryVault(); v.Save(new TwitchToken("old", "refresh0", DateTimeOffset.UtcNow.AddMinutes(-1))); using var c = new TwitchConnection(_bus, () => _set, _book, v, null, t.At); Check.True(!c.AskLive(default).Result.Live, "offline");
        t.Stream = """[{"id":"1","user_id":"77","type":"live","title":"Farming","game_name":"Stardew Valley","viewer_count":42,"started_at":"2026-12-31T18:30:00Z"}]"""; var i = c.AskLive(default).Result; Check.True(i is { Live: true, Title: "Farming", Game: "Stardew Valley", Viewers: 42 } && i.Started == new DateTimeOffset(2026, 12, 31, 18, 30, 0, TimeSpan.Zero), i.ToString());
        Check.True(t.SocketsOpened == 0 && c.State == TwitchState.SignedOut && c.Account?.Login == "toomanyhooks", "no connection was opened"); t.StreamStatus = 503; try { _ = c.AskLive(default).Result; Check.True(false, "no answer is an error, not offline"); } catch (AggregateException e) when (e.InnerException is TwitchException) { }
    }
    public void Welcome_screen_can_sign_in_without_connecting() { using var t = new FakeTwitch { Pending = 1 }; var v = new MemoryVault(); using var c = new TwitchConnection(_bus, () => _set, _book, v, null, t.At); c.Start(fresh: true, connect: false); Until(() => c.Code != null, "code"); Until(() => c.Account != null && c.State == TwitchState.SignedOut, "signed in", 12000); Check.True(c.Login.HasToken && t.SocketsOpened == 0, "no connection"); c.Start(); Until(() => c.State == TwitchState.Live, "connects later"); }
    public void Stream_end_ends_the_watch_through_the_live_connection()
    {
        using var t = new FakeTwitch { Pending = 0, Stream = """[{"type":"live","started_at":"2026-01-01T18:30:00Z"}]""" }; using var c = Connect(t); int ended = 0; var w = new StreamWatch(_bus, c.AskLive, () => c.Login.HasToken, () => 10); w.Ended += () => ended++; Until(() => c.State == TwitchState.Live, "connected"); Until(() => { w.Tick(0.02); return w.State == LiveState.Live; }, "live");
        t.Event("stream.offline", """{"broadcaster_user_id":"77"}""").Wait(); Until(() => w.Confirming, "noticed"); Until(() => { w.Tick(1); return ended == 1; }, "ended"); Check.Equal(LiveState.Offline, w.State, "offline, although the list still shows the stream");
    }
    public void Every_subscription_is_reported_with_its_state() { using var t = new FakeTwitch { Pending = 0, PointsForbidden = true }; using var c = Connect(t); Until(() => c.State == TwitchState.Live, "live"); Check.True(c.Parts.Count == 12 && c.Parts.Count(p => p.On) == 11 && c.Parts.Single(p => !p.On).Name == "Channel points", string.Join(",", c.Parts.Where(p => !p.On).Select(p => p.Name))); t.Event("channel.chat.message", Chat("x")).Wait(); Until(() => c.Parts.First(p => p.Type == "channel.chat.message").Received == 1, "counted"); }
    public void Timeouts_carry_their_end_and_other_rewards_get_an_alert()
    {
        var b = (ViewerBanned)T("channel.ban", """{"user_id":"9","user_name":"T","is_permanent":false,"banned_at":"2026-12-31T18:00:00Z","ends_at":"2026-12-31T18:10:00Z"}""")[0]; Check.Equal(new DateTimeOffset(2026, 12, 31, 18, 10, 0, TimeSpan.Zero), b.Until!.Value, "end"); Check.True(((ViewerBanned)T("channel.ban", """{"user_id":"9","user_name":"T","is_permanent":true,"ends_at":null}""")[0]).Until == null, "bans have none");
        Check.True(T("channel.channel_points_custom_reward_redemption.add", """{"id":"r2","user_id":"5","user_name":"Fan","user_input":"now","reward":{"id":"mine","title":"Hydrate"}}""")[0] is OtherRewardRedeemed { Title: "Hydrate", Input: "now" }, "other reward");
        Check.True(T("channel.chat.message_delete", """{"target_user_id":"5","message_id":"c1"}""")[0] is ChatRemoved { MessageId: "c1" } && T("channel.chat.clear_user_messages", """{"target_user_id":"5"}""")[0] is ChatRemoved { ViewerId: "5" } && T("channel.chat.clear", "{}")[0] is ChatRemoved { ViewerId: null, MessageId: null }, "deleted messages"); Check.True(T("stream.online", """{"started_at":"2026-12-31T18:00:00Z"}""")[0] is StreamChanged { Live: true, Started: not null } && T("stream.offline", "{}")[0] is StreamChanged { Live: false }, "stream");
    }

    public void Chat_is_translated() { var m = (ViewerChatted)T("channel.chat.message", Chat("hi [b]", """[{"set_id":"moderator","id":"1","info":""},{"set_id":"vip","id":"1","info":""}]"""))[0]; Check.True(m is { Text: "hi [b]", MessageId: "c1" } && m.Roles == (ViewerRoles.Moderator | ViewerRoles.Vip), "message"); }
    public void Bots_and_shared_chat_are_skipped() { Check.Equal(0, T("channel.chat.message", Chat("x").Replace("\"fan\"", "\"Nightbot\"")).Count, "bot"); string s = Chat("x", extra: ",\"source_broadcaster_user_id\":\"88\""); Check.Equal(0, T("channel.chat.message", s).Count, "shared"); _set.SharedChat = true; Check.Equal(1, T("channel.chat.message", s).Count, "allowed"); }
    public void Subscriptions_and_gifts_are_translated()
    {
        SubscriptionReceived One(string k, string x) => (SubscriptionReceived)T("channel.chat.notification", Note(k, x)).Single();
        Check.True(One("sub", ",\"sub\":{}") is { Kind: SubscriptionKind.New, Message: "hey" }, "sub"); Check.True(One("resub", ",\"resub\":{\"cumulative_months\":14}") is { Kind: SubscriptionKind.Resub, Count: 14 }, "resub"); Check.True(One("community_sub_gift", ",\"community_sub_gift\":{\"total\":5}") is { Kind: SubscriptionKind.Gift, Count: 5 }, "gifts"); Check.True(One("sub_gift", ",\"sub_gift\":{\"community_gift_id\":null}") is { Kind: SubscriptionKind.Gift, Count: 1 }, "single");
        Check.Equal(0, T("channel.chat.notification", Note("sub_gift", ",\"sub_gift\":{\"community_gift_id\":\"g\"}")).Count, "recipients of a community gift"); Check.Equal(0, T("channel.chat.notification", Note("sub", "").Replace("\"chatter_is_anonymous\":false", "\"chatter_is_anonymous\":true")).Count, "anonymous"); Check.Equal(0, T("channel.chat.notification", Note("announcement", "")).Count, "others");
    }
    public void Raids_and_bans_are_translated() { Check.True(T("channel.raid", """{"from_broadcaster_user_id":"8","from_broadcaster_user_name":"Pal","viewers":40}""")[0] is RaidReceived { Viewers: 40 }, "raid"); Check.True(T("channel.ban", """{"user_id":"9","user_name":"T","is_permanent":false}""")[0] is ViewerBanned { Permanent: false }, "timeout"); Check.True(T("channel.unban", """{"user_id":"9","user_name":"T"}""")[0] is ViewerUnbanned, "unban"); }
}
