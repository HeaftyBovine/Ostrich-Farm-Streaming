using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using OstrichFarm.Core.Config;
using OstrichFarm.Core.Events;

namespace OstrichFarm.Core.Twitch;

public enum TwitchState { SignedOut, WaitingForApproval, Connecting, Live, Reconnecting }

/// <summary>
/// Everything between Twitch and the event bus. Runs on background threads and only ever posts to the bus,
/// so a slow or broken connection cannot hold up the farm.
/// </summary>
public sealed class TwitchConnection : IDisposable
{
    private readonly HttpClient _http; private readonly TwitchEndpoints _at; private readonly EventBus _bus; private readonly Func<TwitchSettings> _settings; private readonly RewardBook _rewards; private readonly Action<string> _log;
    private readonly EventDeduplicator _seen = new(8192); private CancellationTokenSource? _run; private readonly ConcurrentDictionary<string, string> _answered = new(); private readonly SemaphoreSlim _sync = new(1, 1);
    private readonly ConcurrentQueue<string> _gone = new(); private volatile bool _disposed;

    public TwitchLogin Login { get; }
    public TwitchState State { get; private set; }
    public DeviceCode? Code { get; private set; }
    private TwitchAccount? _account;
    public TwitchAccount? Account { get => _account; private set { bool other = value != null && value.UserId != _account?.UserId; _account = value; if (other) SignedIn?.Invoke(value!); } }
    /// <summary>Raised on a background thread when an account becomes known.</summary>
    public event Action<TwitchAccount>? SignedIn;
    /// <summary>What is wrong, in words for the streamer. Empty when all is well.</summary>
    public string Problem { get; private set; } = "";
    /// <summary>Parts that Twitch refused, such as channel points on a channel without them.</summary>
    public IReadOnlyDictionary<string, string> Missing => _missing;
    private readonly ConcurrentDictionary<string, string> _missing = new();
    public string RewardStatus { get; private set; } = "";
    public DateTime? LastEvent { get; private set; }
    public int Received { get; private set; }

    public TwitchConnection(EventBus bus, Func<TwitchSettings> settings, RewardBook rewards, ITokenVault vault, Action<string>? log = null, TwitchEndpoints? at = null, HttpMessageHandler? handler = null)
    {
        (_bus, _settings, _rewards, _log, _at) = (bus, settings, rewards, log ?? (_ => { }), at ?? new TwitchEndpoints());
        _http = new HttpClient(handler ?? new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(10) }) { Timeout = TimeSpan.FromSeconds(20) };
        Login = new TwitchLogin(_http, _at, vault, () => _settings().ClientId.Trim());
        bus.Subscribe<RewardResolved>(e => { if (!e.RedemptionId.StartsWith("sim:") && _rewards.Get(e.RewardId)?.TwitchId is { } reward) _ = Answer(e.RedemptionId, reward, e.Accepted); });
        rewards.Removed += r => { if (r.TwitchId != null) { _gone.Enqueue(r.TwitchId); } };
    }

    // ---- Signing in and out ----------------------------------------------------------------------

    /// <summary>Starts a sign-in, or connects with the saved one. Without connecting, it only signs in: that is all the welcome screen needs.</summary>
    public void Start(bool fresh = false, bool connect = true)
    {
        Stop(); if (_settings().ClientId.Trim() == "") { Problem = "Enter your Twitch client ID first."; return; }
        Problem = ""; var cts = _run = new CancellationTokenSource(); _ = Task.Run(() => Run(fresh, connect, cts.Token));
    }
    public void Stop() { _run?.Cancel(); _run = null; State = TwitchState.SignedOut; Code = null; }
    public void SignOut() { Stop(); Account = null; Problem = ""; _missing.Clear(); _ = Login.SignOut(CancellationToken.None); }

    private async Task Run(bool fresh, bool connect, CancellationToken ct)
    {
        try
        {
            if (fresh || !Login.HasToken)
            {
                State = TwitchState.WaitingForApproval; Code = await Login.Begin(ct); await Login.Finish(Code, ct); Code = null;
            }
            if (!connect) { Account = await Login.Validate(ct); State = TwitchState.SignedOut; return; }
            int failures = 0;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    State = failures == 0 ? TwitchState.Connecting : TwitchState.Reconnecting; Account = await Login.Validate(ct); if (TwitchLogin.Scopes.Except(Account.Scopes).Any()) { Login.Forget(); throw new TwitchException("Some permissions are missing. Please sign in again.", HttpStatusCode.Unauthorized); }
                    await Session(() => failures = 0, ct);
                }
                catch (TwitchException e) when (e.Status == HttpStatusCode.Unauthorized) { throw; }
                catch (Exception e) when (!ct.IsCancellationRequested) { Problem = e is TwitchException ? e.Message : "No connection to Twitch. Trying again."; _log($"Connection lost: {e.GetType().Name}: {e.Message}"); }
                ct.ThrowIfCancellationRequested(); State = TwitchState.Reconnecting; failures++;
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(60, Math.Pow(2, Math.Min(failures, 6)) * 0.5)) + TimeSpan.FromMilliseconds(Random.Shared.Next(400)), ct);
            }
        }
        catch (OperationCanceledException) { /* stopped on purpose */ }
        catch (Exception e) { if (ct.IsCancellationRequested) return; Problem = e is TwitchException ? e.Message : "Twitch could not be reached. Check your internet connection."; State = TwitchState.SignedOut; Code = null; _log($"Sign-in ended: {e.GetType().Name}: {e.Message}"); }
    }

    // ---- Requests --------------------------------------------------------------------------------

    private async Task<(HttpStatusCode Status, JsonElement Body)> Api(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        string? rejected = null;
        for (int attempt = 0; ; attempt++)
        {
            string token = await Login.Access(ct, rejected); using var q = new HttpRequestMessage(method, _at.Api + path); q.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token); q.Headers.TryAddWithoutValidation("Client-Id", _settings().ClientId.Trim());
            if (body != null) q.Content = JsonContent.Create(body);
            using var r = await _http.SendAsync(q, ct); var b = await TwitchLogin.Body(r, ct);
            if (r.StatusCode == HttpStatusCode.Unauthorized && attempt == 0) { rejected = token; continue; }
            if (r.StatusCode == HttpStatusCode.TooManyRequests && attempt < 3) { await Task.Delay(TimeSpan.FromSeconds(2 + attempt * 3), ct); continue; }
            return (r.StatusCode, b);
        }
    }

    /// <summary>Whether the channel is live. Works without the live connection. Throws when Twitch gives no answer.</summary>
    public async Task<LiveInfo> AskLive(CancellationToken ct)
    {
        if (_settings().ClientId.Trim() == "") throw new TwitchException("Enter your Twitch client ID first.");
        string id = (Account ??= await Login.Validate(ct)).UserId; var (status, b) = await Api(HttpMethod.Get, $"/streams?user_id={id}", null, ct);
        if (status != HttpStatusCode.OK || b.ValueKind != JsonValueKind.Object || !b.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) throw new TwitchException($"Twitch did not say whether you are live ({(int)status}).");
        foreach (var s in data.EnumerateArray())
        {
            string T(string n) => s.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : ""; if (T("type") is not ("live" or "")) continue;
            return new LiveInfo(true, DateTimeOffset.TryParse(T("started_at"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var at) ? at : null, T("title"), T("game_name"), s.TryGetProperty("viewer_count", out var n) && n.ValueKind == JsonValueKind.Number ? n.GetInt32() : 0);
        }
        return new LiveInfo(false);
    }

    /// <summary>The titles of all channel point rewards that were not made by this app. Only reads. Throws when Twitch gives no answer.</summary>
    public async Task<List<string>> AskOwnRewards(CancellationToken ct)
    {
        if (_settings().ClientId.Trim() == "" || !Login.HasToken) throw new TwitchException("Sign in with Twitch first, or type the name of the reward.");
        string id = (Account ??= await Login.Validate(ct)).UserId; var (status, b) = await Api(HttpMethod.Get, $"/channel_points/custom_rewards?broadcaster_id={id}", null, ct); if (status == HttpStatusCode.Forbidden) throw new TwitchException("Channel points need a Twitch Affiliate or Partner channel.");
        if (status != HttpStatusCode.OK || b.ValueKind != JsonValueKind.Object || !b.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) throw new TwitchException($"Twitch did not send your rewards ({(int)status}).");
        var ours = _rewards.All.Select(r => r.TwitchId).OfType<string>().ToHashSet(); string T(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        return data.EnumerateArray().Where(e => !ours.Contains(T(e, "id")) && T(e, "title") != "").Select(e => T(e, "title")).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    // ---- Live events -----------------------------------------------------------------------------

    private async Task Session(Action connected, CancellationToken ct)
    {
        var socket = await Open(_at.Socket, ct); ClientWebSocket? next = null;
        try
        {
            var hello = await Read(socket, TimeSpan.FromSeconds(15), ct) ?? throw new TwitchException("Twitch closed the connection."); var session = hello.GetProperty("payload").GetProperty("session");
            var patience = Patience(session); await Subscribe(session.GetProperty("id").GetString()!, ct);
            State = TwitchState.Live; Problem = ""; connected(); _log($"Connected as {Account!.Login}."); _ = Task.Run(() => AfterConnect(ct), ct); var checkAt = DateTime.UtcNow.AddHours(1);
            while (true)
            {
                var m = await Read(socket, patience, ct); if (m is not { } msg) return;
                var meta = msg.GetProperty("metadata"); string kind = meta.GetProperty("message_type").GetString()!;
                if (kind == "notification") Deliver(meta, msg.GetProperty("payload"));
                else if (kind == "revocation") { string t = msg.GetProperty("payload").GetProperty("subscription").GetProperty("type").GetString()!; _missing[t] = "Twitch has withdrawn this permission."; _log($"Revoked: {t}"); }
                else if (kind == "session_reconnect")
                {
                    // The new connection must greet us before the old one is closed, otherwise events are lost.
                    string url = msg.GetProperty("payload").GetProperty("session").GetProperty("reconnect_url").GetString()!; if (!Trusted(url)) throw new TwitchException("Twitch sent an unexpected address.");
                    next = await Open(url, ct); var again = await Read(next, TimeSpan.FromSeconds(15), ct) ?? throw new TwitchException("Twitch closed the connection."); patience = Patience(again.GetProperty("payload").GetProperty("session"));
                    var old = socket; socket = next; next = null; old.Abort(); old.Dispose(); _log("Moved to a new connection.");
                }
                // Twitch asks for a check every hour.
                if (DateTime.UtcNow > checkAt) { checkAt = DateTime.UtcNow.AddHours(1); await Login.Validate(ct); }
            }
        }
        finally { socket.Abort(); socket.Dispose(); next?.Dispose(); }
    }

    private bool Trusted(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && Uri.TryCreate(_at.Socket, UriKind.Absolute, out var ours) && (u.Host == ours.Host || u is { Scheme: "wss" } && u.Host.EndsWith(".twitch.tv", StringComparison.OrdinalIgnoreCase));
    private static TimeSpan Patience(JsonElement session) => TimeSpan.FromSeconds((session.TryGetProperty("keepalive_timeout_seconds", out var k) && k.ValueKind == JsonValueKind.Number ? k.GetInt32() : 30) + 10);
    private static async Task<ClientWebSocket> Open(string url, CancellationToken ct) { var s = new ClientWebSocket(); using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromSeconds(15)); try { await s.ConnectAsync(new Uri(url), limit.Token); return s; } catch { s.Dispose(); throw; } }

    private static async Task<JsonElement?> Read(ClientWebSocket s, TimeSpan patience, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(patience); var buffer = new byte[16384]; using var all = new MemoryStream();
        try
        {
            while (true)
            {
                var r = await s.ReceiveAsync(buffer, limit.Token); if (r.MessageType == WebSocketMessageType.Close) return null;
                all.Write(buffer, 0, r.Count); if (all.Length > 1_000_000) throw new TwitchException("Twitch sent an oversized message."); if (r.EndOfMessage) break;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new TwitchException("Twitch has gone quiet. Connecting again."); }
        using var d = JsonDocument.Parse(Encoding.UTF8.GetString(all.GetBuffer(), 0, (int)all.Length)); return d.RootElement.Clone();
    }

    private static readonly (string Type, string Condition, string Name)[] Wanted =
    [
        ("channel.chat.message", "chat", "Chat"), ("channel.chat.notification", "chat", "Subscriptions and gifts"), ("channel.raid", "raid", "Raids"), ("channel.follow", "moderator", "Follows"), ("channel.ban", "own", "Bans and timeouts"), ("channel.unban", "own", "Lifted bans"), ("channel.channel_points_custom_reward_redemption.add", "own", "Channel points"),
        ("channel.chat.message_delete", "chat", "Deleted messages"), ("channel.chat.clear_user_messages", "chat", "Cleared viewers"), ("channel.chat.clear", "chat", "Cleared chat"), ("stream.online", "own", "Stream starts"), ("stream.offline", "own", "Stream ends"),
    ];
    /// <summary>One kind of event: whether Twitch sends it, and what has arrived so far.</summary>
    public sealed record Part(string Type, string Name, bool On, string Problem, int Received, DateTime? Last);
    private readonly ConcurrentDictionary<string, (int Count, DateTime Last)> _counts = new(); private readonly ConcurrentDictionary<string, bool> _on = new();
    public IReadOnlyList<Part> Parts => [.. Wanted.Select(w => { bool any = _counts.TryGetValue(w.Type, out var c); return new Part(w.Type, w.Name, State == TwitchState.Live && _on.ContainsKey(w.Type) && !_missing.ContainsKey(w.Type), _missing.GetValueOrDefault(w.Type, ""), c.Count, any ? c.Last : null); })];
    public static string NameOf(string type) => Wanted.FirstOrDefault(w => w.Type == type).Name ?? type;

    private async Task Subscribe(string session, CancellationToken ct)
    {
        string id = Account!.UserId; _missing.Clear(); _on.Clear();
        // Twitch gives ten seconds for the first one, so they are sent together.
        await Task.WhenAll(Wanted.Select(async w =>
        {
            object condition = w.Condition switch { "chat" => new { broadcaster_user_id = id, user_id = id }, "raid" => new { to_broadcaster_user_id = id }, "moderator" => new { broadcaster_user_id = id, moderator_user_id = id }, _ => new { broadcaster_user_id = id } };
            var (status, b) = await Api(HttpMethod.Post, "/eventsub/subscriptions", new { type = w.Type, version = w.Type == "channel.follow" ? "2" : "1", condition, transport = new { method = "websocket", session_id = session } }, ct);
            if ((int)status is >= 200 and < 300 || status == HttpStatusCode.Conflict) { _on[w.Type] = true; return; }
            _missing[w.Type] = w.Type.Contains("channel_points") && status == HttpStatusCode.Forbidden ? "Channel points need a Twitch Affiliate or Partner channel." : $"Twitch refused it ({(int)status}{(TwitchLogin.Message(b) is { Length: > 0 } m ? ": " + m : "")})."; _log($"{w.Type}: {_missing[w.Type]}");
        }));
        if (_missing.ContainsKey("channel.chat.message")) throw new TwitchException("Twitch does not let Ostrich Farm read the chat. " + _missing["channel.chat.message"]);
    }

    private void Deliver(JsonElement meta, JsonElement payload)
    {
        string id = meta.GetProperty("message_id").GetString()!; if (!_seen.Accept(id)) return;
        LastEvent = DateTime.Now; Received++; string type = meta.GetProperty("subscription_type").GetString()!; _counts.AddOrUpdate(type, (1, DateTime.Now), (_, c) => (c.Count + 1, DateTime.Now));
        try { foreach (var e in TwitchEvents.Translate(type, id, payload.GetProperty("event"), _settings(), _rewards)) _bus.Post(e); }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException) { _log($"An event of type {type} could not be read: {e.Message}"); }
    }

    // ---- Channel points --------------------------------------------------------------------------

    private async Task AfterConnect(CancellationToken ct) { try { if (_settings().ManageRewards) await SyncRewards(ct); await CatchUp(ct); } catch (Exception e) when (!ct.IsCancellationRequested) { _log($"Rewards: {e.Message}"); } catch (OperationCanceledException) { } }

    /// <summary>Redemptions made while the app was closed are still waiting on Twitch.</summary>
    private async Task CatchUp(CancellationToken ct)
    {
        foreach (var r in _rewards.All.Where(r => r.TwitchId != null))
        {
            var (status, b) = await Api(HttpMethod.Get, $"/channel_points/custom_rewards/redemptions?broadcaster_id={Account!.UserId}&reward_id={r.TwitchId}&status=UNFULFILLED&first=50", null, ct);
            if (status == HttpStatusCode.OK) foreach (var e in b.GetProperty("data").EnumerateArray()) if (Waiting(e, r) is { } red) _bus.Post(red);
        }
    }
    private static RewardRedeemed? Waiting(JsonElement e, Reward r) => new(e.GetProperty("id").GetString()!, new ViewerRef(e.GetProperty("user_id").GetString()!, e.GetProperty("user_name").GetString()!), r.Id, e.TryGetProperty("user_input", out var i) ? i.GetString() : "", EventOrigin.Twitch);

    /// <summary>Marks a redemption as done, or cancels it, which gives the points back.</summary>
    private async Task Answer(string redemption, string reward, bool accepted)
    {
        if (Account == null || !_answered.TryAdd(redemption, reward)) return;
        for (int attempt = 0; attempt < 4 && !_disposed; attempt++)
        {
            try
            {
                var (status, b) = await Api(HttpMethod.Patch, $"/channel_points/custom_rewards/redemptions?id={redemption}&broadcaster_id={Account.UserId}&reward_id={reward}", new { status = accepted ? "FULFILLED" : "CANCELED" }, CancellationToken.None);
                if ((int)status is >= 200 and < 300 || status == HttpStatusCode.NotFound) return;
                _log($"Redemption could not be {(accepted ? "completed" : "refunded")} ({(int)status} {TwitchLogin.Message(b)})."); if ((int)status < 500) return;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or TwitchException) { _log($"Redemption: {e.Message}"); }
            await Task.Delay(TimeSpan.FromSeconds(2 << attempt));
        }
        _answered.TryRemove(redemption, out _);
    }

    /// <summary>Asks for the rewards on Twitch to be brought in line. Does nothing unless the streamer allowed it.</summary>
    public void RequestSync() { if (State == TwitchState.Live && _settings().ManageRewards && _run is { } run) _ = Task.Run(async () => { try { await SyncRewards(run.Token); } catch (OperationCanceledException) { } catch (Exception e) { RewardStatus = "The rewards could not be sent to Twitch."; _log($"Rewards: {e.Message}"); } }); }

    /// <summary>Only rewards created by this app are read, changed or deleted. The streamer's other rewards are never touched.</summary>
    private async Task SyncRewards(CancellationToken ct)
    {
        await _sync.WaitAsync(ct);
        try
        {
            RewardStatus = "Sending rewards to Twitch."; string root = $"/channel_points/custom_rewards?broadcaster_id={Account!.UserId}"; var (status, b) = await Api(HttpMethod.Get, root + "&only_manageable_rewards=true", null, ct);
            if (status == HttpStatusCode.Forbidden) { RewardStatus = "Channel points need a Twitch Affiliate or Partner channel."; return; }
            if (status != HttpStatusCode.OK) { RewardStatus = $"Twitch refused ({(int)status} {TwitchLogin.Message(b)})."; return; }
            var there = b.GetProperty("data").EnumerateArray().ToDictionary(e => e.GetProperty("id").GetString()!, e => e); int sent = 0; var problems = new List<string>();
            while (_gone.TryDequeue(out var gone)) if (there.Remove(gone)) { await Api(HttpMethod.Delete, $"{root}&id={gone}", null, ct); sent++; }
            foreach (var r in _rewards.All)
            {
                string? id = r.TwitchId != null && there.ContainsKey(r.TwitchId) ? r.TwitchId : there.Where(t => t.Value.GetProperty("title").GetString()!.Equals(r.Title, StringComparison.OrdinalIgnoreCase)).Select(t => t.Key).FirstOrDefault();
                string prompt = r.Prompt != "" ? r.Prompt : Describe(r); var body = new { title = r.Title, cost = r.Cost, prompt, is_enabled = r.Enabled, is_user_input_required = r.NeedsText, should_redemptions_skip_request_queue = false };
                if (id != null && Same(there[id], r, prompt)) { if (r.TwitchId != id) Link(r, id); continue; }
                (status, b) = await Api(id == null ? HttpMethod.Post : HttpMethod.Patch, id == null ? root : $"{root}&id={id}", body, ct);
                if ((int)status is < 200 or >= 300) { problems.Add($"{r.Title}: {TwitchLogin.Message(b)}"); _log($"Reward '{r.Title}': {(int)status} {TwitchLogin.Message(b)}"); continue; }
                sent++; if (id == null) id = b.GetProperty("data")[0].GetProperty("id").GetString(); if (r.TwitchId != id) Link(r, id!);
            }
            RewardStatus = problems.Count > 0 ? "Not accepted by Twitch. " + string.Join(" ", problems.Take(3)) : sent == 0 ? "Twitch is up to date." : $"Twitch updated, {DateTime.Now:HH:mm}.";
        }
        finally { _sync.Release(); }
    }
    /// <summary>The list belongs to the main thread, so the new id travels over the bus.</summary>
    private void Link(Reward r, string id) => _bus.Post(new RewardLinked(r.Id, id));
    private static bool Same(JsonElement t, Reward r, string prompt) => t.GetProperty("title").GetString() == r.Title && t.GetProperty("cost").GetInt32() == r.Cost && (t.TryGetProperty("prompt", out var p) ? p.GetString() ?? "" : "") == prompt && t.GetProperty("is_enabled").GetBoolean() == r.Enabled && t.GetProperty("is_user_input_required").GetBoolean() == r.NeedsText;
    private static string Describe(Reward r) => r.Kind switch
    {
        RewardKind.ChooseItem => $"Type the name of the {(r.Slot?.ToString().ToLowerInvariant() ?? "cosmetic")} your ostrich should get. It keeps it for good.", RewardKind.RandomItem => "Your ostrich gets a random item it does not have yet.", RewardKind.Item => "Your ostrich gets this item for good.",
        RewardKind.Nameplate => "Your ostrich gets this nameplate for good.", RewardKind.Fence => r.AskText ? "Your ostrich jumps on the fence and says what you type here." : "Your ostrich jumps on the fence and gets the spotlight.",
        RewardKind.Roof => "Your ostrich climbs on top of the barn.", RewardKind.World => r.World == "" ? "Type the name of a world, for example Western, Pirate Cove or Zoo." : r.World == "random" ? "Brings a random world." : "Changes the world.",
        RewardKind.Look => r.Look == "" ? "Type a look for your ostrich, for example Gold, Skeleton or Hologram. Type Normal to change back." : "Changes the look of your ostrich.",
        RewardKind.Color => r.Color == "" ? "Type a color for your ostrich, for example red, turquoise or #7d4fb0. Type normal to change back." : "Your ostrich gets random new colors.",
        RewardKind.Size => r.Size switch { "" => "Type a size for your ostrich: tiny, small, big, giant, tall or short. Type normal to change back.", "random" => "Your ostrich gets a random size.", "normal" => "Your ostrich gets its first size back.", var s => $"Your ostrich gets {s}." }, RewardKind.Build => "Your ostrich gets this look.", _ => r.Hold ? "Your ostrich does this until it has something else to do." : "Your ostrich does this for a while.",
    };

    public void Dispose() { _disposed = true; Stop(); _http.Dispose(); }
}
