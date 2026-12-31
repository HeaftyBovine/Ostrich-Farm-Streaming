using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace OstrichFarm.Core.Twitch;

/// <summary>Addresses of Twitch. Tests replace them with a local stand-in.</summary>
public sealed record TwitchEndpoints(string Id = "https://id.twitch.tv", string Api = "https://api.twitch.tv/helix", string Socket = "wss://eventsub.wss.twitch.tv/ws");

public sealed record TwitchToken(string Access, string Refresh, DateTimeOffset Expires);
/// <summary>Keeps the token between sessions, protected by the operating system. Never in the database and never in a log.</summary>
public interface ITokenVault { TwitchToken? Load(); void Save(TwitchToken token); void Clear(); }
public sealed class MemoryVault : ITokenVault { private TwitchToken? _t; public TwitchToken? Load() => _t; public void Save(TwitchToken t) => _t = t; public void Clear() => _t = null; }

public sealed record DeviceCode(string Device, string UserCode, string Address, TimeSpan Interval, DateTimeOffset Expires);
public sealed record TwitchAccount(string UserId, string Login, IReadOnlyList<string> Scopes);
/// <summary>A problem that is worth showing. The message is written for the streamer.</summary>
public sealed class TwitchException(string message, HttpStatusCode? status = null) : Exception(message) { public HttpStatusCode? Status { get; } = status; }

/// <summary>Signs in with Twitch's device code flow: the streamer approves in their own browser and no password or secret ever reaches this app.</summary>
public sealed class TwitchLogin(HttpClient http, TwitchEndpoints at, ITokenVault vault, Func<string> clientId)
{
    public static readonly string[] Scopes = ["user:read:chat", "channel:manage:redemptions", "channel:moderate", "moderator:read:followers"];
    private readonly SemaphoreSlim _one = new(1, 1); private TwitchToken? _token;
    public bool HasToken => (_token ??= vault.Load()) != null;

    private async Task<(HttpStatusCode Status, JsonElement Body)> Form(string path, CancellationToken ct, params (string, string)[] fields)
    {
        using var r = await http.PostAsync(at.Id + path, new FormUrlEncodedContent(fields.Select(f => KeyValuePair.Create(f.Item1, f.Item2))), ct); return (r.StatusCode, await Body(r, ct));
    }
    internal static async Task<JsonElement> Body(HttpResponseMessage r, CancellationToken ct)
    {
        string s = await r.Content.ReadAsStringAsync(ct); if (s == "") return default;
        try { using var d = JsonDocument.Parse(s); return d.RootElement.Clone(); } catch (JsonException) { return default; }
    }
    internal static string Message(JsonElement e) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";

    public async Task<DeviceCode> Begin(CancellationToken ct)
    {
        var (status, b) = await Form("/oauth2/device", ct, ("client_id", clientId()), ("scopes", string.Join(' ', Scopes)));
        if (status != HttpStatusCode.OK) throw new TwitchException(status == HttpStatusCode.BadRequest ? "Twitch does not accept this client ID. Copy it again from the Twitch developer console, and make sure the client type is Public." : $"Twitch could not start the sign-in ({(int)status}).", status);
        return new DeviceCode(b.GetProperty("device_code").GetString()!, b.GetProperty("user_code").GetString()!, b.GetProperty("verification_uri").GetString()!, TimeSpan.FromSeconds(Math.Max(1, b.GetProperty("interval").GetInt32())), DateTimeOffset.UtcNow.AddSeconds(b.GetProperty("expires_in").GetInt32()));
    }

    /// <summary>Waits until the streamer has approved in the browser.</summary>
    public async Task Finish(DeviceCode code, CancellationToken ct)
    {
        var wait = code.Interval;
        while (DateTimeOffset.UtcNow < code.Expires)
        {
            await Task.Delay(wait, ct);
            var (status, b) = await Form("/oauth2/token", ct, ("client_id", clientId()), ("scopes", string.Join(' ', Scopes)), ("device_code", code.Device), ("grant_type", "urn:ietf:params:oauth:grant-type:device_code"));
            if (status == HttpStatusCode.OK) { Keep(b); return; }
            string m = Message(b).ToLowerInvariant();
            if (m.Contains("slow_down")) wait += TimeSpan.FromSeconds(2);
            else if (!m.Contains("authorization_pending")) throw new TwitchException(m.Contains("denied") ? "The sign-in was declined on Twitch." : "The code is no longer valid. Start the sign-in again.", status);
        }
        throw new TwitchException("The code has expired. Start the sign-in again.");
    }

    private void Keep(JsonElement b)
    {
        var t = new TwitchToken(b.GetProperty("access_token").GetString()!, b.GetProperty("refresh_token").GetString()!, DateTimeOffset.UtcNow.AddSeconds(b.GetProperty("expires_in").GetInt32()));
        // A refresh token works only once, so the new one is stored before anything uses it.
        vault.Save(t); _token = t;
    }

    /// <summary>A token that is valid for at least a few more minutes.</summary>
    /// <param name="rejected">A token Twitch has just refused. It is replaced even if it looks valid.</param>
    public async Task<string> Access(CancellationToken ct, string? rejected = null)
    {
        await _one.WaitAsync(ct);
        try
        {
            var t = _token ??= vault.Load() ?? throw new TwitchException("Not signed in.");
            if (t.Access != rejected && t.Expires > DateTimeOffset.UtcNow.AddMinutes(5)) return t.Access;
            var (status, b) = await Form("/oauth2/token", ct, ("client_id", clientId()), ("grant_type", "refresh_token"), ("refresh_token", t.Refresh));
            if (status == HttpStatusCode.OK) { Keep(b); return _token!.Access; }
            if (status is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized) { Forget(); throw new TwitchException("Twitch has ended the sign-in. Please sign in again.", HttpStatusCode.Unauthorized); }
            throw new TwitchException($"Twitch could not renew the sign-in ({(int)status}).", status);
        }
        finally { _one.Release(); }
    }

    public async Task<TwitchAccount> Validate(CancellationToken ct)
    {
        string token = await Access(ct);
        for (int attempt = 0; ; attempt++)
        {
            using var q = new HttpRequestMessage(HttpMethod.Get, at.Id + "/oauth2/validate"); q.Headers.TryAddWithoutValidation("Authorization", "OAuth " + token);
            using var r = await http.SendAsync(q, ct); var b = await Body(r, ct);
            if (r.IsSuccessStatusCode) return new TwitchAccount(b.GetProperty("user_id").GetString()!, b.GetProperty("login").GetString()!, b.GetProperty("scopes").EnumerateArray().Select(x => x.GetString()!).ToList());
            if (r.StatusCode != HttpStatusCode.Unauthorized || attempt > 0) throw new TwitchException($"Twitch did not confirm the sign-in ({(int)r.StatusCode}).", r.StatusCode);
            token = await Access(ct, token);
        }
    }

    public void Forget() { _token = null; vault.Clear(); }
    /// <summary>Signs out here and tells Twitch to cancel the token.</summary>
    public async Task SignOut(CancellationToken ct)
    {
        var t = _token ?? vault.Load(); Forget(); if (t == null) return;
        try { await Form("/oauth2/revoke", ct, ("client_id", clientId()), ("token", t.Access)); } catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { /* offline: the token runs out by itself */ }
    }
}
